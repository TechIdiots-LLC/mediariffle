using System.Text;
using System.Text.Json.Nodes;
using MediaRiffle.Server.Api;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Library;
using MediaRiffle.Server.Llm;
using MediaRiffle.Server.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Server.Mixes;

/// <summary>Asks the model: the instructions, the question and the shape of the answer.</summary>
public delegate Task<JsonObject> AskModel(string system, string question, JsonObject schema);

public sealed record MixResult(string Name, List<int> Tracks);

/// <summary>
/// An AI playlist: the model picks from numbered songs that are in the library, so it can't name one that isn't. When
/// there are more songs than fit in a question, it picks artists first, then from their songs.
/// </summary>
public static class MixBuilder
{
    public const int MinSongs = 5, MaxSongs = 100, MaxDescription = 500;
    private const int MaxOffered = 500, MaxArtists = 40;

    private sealed record Song(int Id, string Title, string Artist, string? Album, int? Year, string? Genre);

    private const string System =
        "You put together playlists from a person's own music library. You choose only from the numbered list you are given, " +
        "using what you know about the music as well as the details in the list. Answer with JSON only.";

    public static async Task<MixResult> BuildAsync(AppDbContext db, string userId, IQueryable<MediaFile> files, string description, int count,
        int contextTokens, AskModel ask, Action<string> step, CancellationToken ct)
    {
        files = files.Where(f => f.Kind == MediaKind.Track);
        step("Looking through your music…");
        await ReadGenresAsync(db, ct);
        var songs = await files.Select(f => new Song(f.Id, f.Title,
                f.TrackArtist ?? db.Albums.Where(a => a.Id == f.AlbumId).Join(db.Artists, a => a.ArtistId, x => x.Id, (a, x) => x.Name).FirstOrDefault() ?? "Unknown artist",
                db.Albums.Where(a => a.Id == f.AlbumId).Select(a => a.Title).FirstOrDefault(),
                db.Albums.Where(a => a.Id == f.AlbumId).Select(a => a.Year).FirstOrDefault(), f.Genre))
            .ToListAsync(ct);
        if (songs.Count == 0) throw new LlmException("There's no music to choose from here.");
        var history = await PlayHistoryEndpoints.ForAsync(db, userId, files, ct);
        // Smart shuffle's order: when not all fit, those the user likes and hasn't heard lately are the ones offered
        List<Song> Shuffled(IEnumerable<Song> from) => SmartShuffle.Order(from, s => history.GetValueOrDefault(s.Id), s => s.Artist, DateTime.UtcNow);

        var wish = description.Length > 0 ? description : "a varied mix this person will enjoy";
        var room = Room(contextTokens) - Cost(wish);
        var offered = Fit(Shuffled(songs), (s, n) => SongLine(s, n, history.GetValueOrDefault(s.Id)), room, MaxOffered);
        if (offered.Count < songs.Count)
        {
            step("Choosing artists…");
            var chosen = await ArtistsAsync(Shuffled(songs), wish, room, ask);
            // Their songs first; the rest fill what room is left, so a narrow choice still leaves something to pick from
            var theirs = Shuffled(songs.Where(s => chosen.Contains(s.Artist)));
            if (theirs.Count < count * 3) theirs.AddRange(Shuffled(songs.Where(s => !chosen.Contains(s.Artist))).Take(count * 3 - theirs.Count));
            offered = Fit(theirs, (s, n) => SongLine(s, n, history.GetValueOrDefault(s.Id)), room, MaxOffered);
        }

        step($"Choosing from {offered.Count} songs…");
        count = Math.Min(count, offered.Count);
        var answer = await ask(System,
            $"""
            Make a playlist of {count} songs for this request: {wish}

            - Fitting the request matters most.
            - After that, prefer higher ratings (0-100%, how much of the song this person usually plays), and include some they have never played.
            - Put them in a good listening order, without the same artist twice in a row where possible.
            - Give the playlist a short name.
            - "songs" is the numbers of the songs, each once.

            The songs: number. artist - title (album, year; genre) rating
            {string.Join('\n', offered.Select(o => o.Line))}
            """,
            Schema("songs", count, withName: true));

        var picked = Numbers(answer["songs"]).Where(n => n >= 1 && n <= offered.Count).Distinct().Take(count).Select(n => offered[n - 1].Item.Id).ToList();
        if (picked.Count == 0) throw new LlmException("The model didn't pick any of the songs. Try again, or describe it another way.");
        var name = ListEndpoints.Clean((answer["name"] as JsonValue)?.ToString());
        if (name.Length > UserTag.MaxLength) name = name[..UserTag.MaxLength].Trim();
        return new MixResult(name.Length > 0 ? name : "AI playlist", picked);
    }

    private static async Task<HashSet<string>> ArtistsAsync(List<Song> songs, string wish, int room, AskModel ask)
    {
        var artists = songs.GroupBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ToList();
        var offered = Fit(artists, (a, n) => ArtistLine(a.Key, [.. a], n), room, int.MaxValue);
        var answer = await ask(System,
            $"""
            A playlist is wanted for this request: {wish}

            Which of these artists have songs that could fit it? Pick up to {MaxArtists}, the best fits first. "artists" is their numbers.

            The artists: number. artist (songs in the library; years; genres)
            {string.Join('\n', offered.Select(o => o.Line))}
            """,
            Schema("artists", MaxArtists, withName: false));
        return Numbers(answer["artists"]).Where(n => n >= 1 && n <= offered.Count).Take(MaxArtists).Select(n => offered[n - 1].Item.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Songs scanned before genres were kept get theirs from the tags already read.</summary>
    private static async Task ReadGenresAsync(AppDbContext db, CancellationToken ct)
    {
        while (true)
        {
            var some = await db.MediaFiles.Where(f => f.Kind == MediaKind.Track && f.Genre == null).Take(500).Select(f => new { f.Id, f.ProbeJson }).ToListAsync(ct);
            if (some.Count == 0) return;
            foreach (var g in some.GroupBy(f => GenreOf(string.IsNullOrEmpty(f.ProbeJson) ? new ProbeResult() : ProbeResult.Parse(f.ProbeJson))))
            {
                var ids = g.Select(f => f.Id).ToList();
                await db.MediaFiles.Where(f => ids.Contains(f.Id)).ExecuteUpdateAsync(s => s.SetProperty(f => f.Genre, g.Key), ct);
            }
        }
    }

    /// <summary>The genre tag, or "" when there's none (null is for a file whose tags haven't been looked at).</summary>
    internal static string GenreOf(ProbeResult probe) => probe.Tag("genre") ?? "";

    private static string SongLine(Song s, int n, Listening history)
    {
        var details = string.Join("; ", new[] { string.Join(", ", new[] { Short(s.Album), s.Year?.ToString() }.Where(x => !string.IsNullOrEmpty(x))), Short(s.Genre) }
            .Where(x => !string.IsNullOrEmpty(x)));
        var rating = SmartShuffle.Rating(history) is { } r ? $"{r}%" : history.LastUtc is null ? "never played" : "";
        return $"{n}. {Short(s.Artist)} - {Short(s.Title)}{(details.Length > 0 ? $" ({details})" : "")} {rating}".TrimEnd();
    }

    private static string ArtistLine(string name, List<Song> songs, int n)
    {
        var years = songs.Select(s => s.Year).OfType<int>().ToList();
        var genres = songs.Where(s => !string.IsNullOrEmpty(s.Genre)).GroupBy(s => s.Genre!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).Take(2).Select(g => Short(g.Key));
        var details = new[] { songs.Count.ToString(), years.Count == 0 ? "" : years.Min() == years.Max() ? $"{years.Min()}" : $"{years.Min()}-{years.Max()}", string.Join(", ", genres) };
        return $"{n}. {Short(name)} ({string.Join("; ", details.Where(x => x.Length > 0))})";
    }

    /// <summary>On one line, and not too long: tags can hold anything.</summary>
    private static string Short(string? s)
    {
        s = string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length > 80 ? s[..80] : s;
    }

    /// <summary>What a question may cost, in <see cref="Cost"/>'s measure, leaving a quarter of the context to think and answer in.</summary>
    internal static int Room(int contextTokens) => (contextTokens - Math.Clamp(contextTokens / 4, 1024, 16384)) * 3 - 2500;

    /// <summary>About three letters to a token, and a token for each letter outside ASCII.</summary>
    private static int Cost(string s) => s.Sum(c => char.IsAscii(c) ? 1 : 3) + 1;

    /// <summary>The first items whose numbered lines fit.</summary>
    private static List<(T Item, string Line)> Fit<T>(IEnumerable<T> items, Func<T, int, string> line, int room, int most)
    {
        var fit = new List<(T, string)>();
        foreach (var item in items)
        {
            var text = line(item, fit.Count + 1);
            if (fit.Count >= most || (room -= Cost(text)) < 0) break;
            fit.Add((item, text));
        }
        return fit;
    }

    private static JsonObject Schema(string list, int most, bool withName)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        if (withName) { properties["name"] = new JsonObject { ["type"] = "string" }; required.Add("name"); }
        properties[list] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "integer" }, ["maxItems"] = most };
        required.Add(list);
        return new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false };
    }

    /// <summary>The whole numbers in a list, also when the model wrote them as text.</summary>
    private static IEnumerable<int> Numbers(JsonNode? list) =>
        (list as JsonArray ?? []).Select(x => int.TryParse((x as JsonValue)?.ToString(), out var n) ? n : 0);
}

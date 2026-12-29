using MediaRiffle.Server.Api;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Media;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Server.Library;

/// <summary>A show or movie to suggest: <paramref name="Why"/> is new, unwatched or again (last watched <paramref name="Watched"/>).</summary>
public sealed record Suggestion(int Id, string Title, int? Year, string Image, string Why, DateTime? Watched);

/// <summary>
/// The home page's Suggested row, for one user: what's new, then what they never started, then (when that doesn't fill
/// it) what they haven't watched for longest. The choice changes daily, not with every visit.
/// </summary>
public static class Suggestions
{
    private const int Count = 20, MaxNew = 6;
    private const int NewDays = 30, NotAgainDays = 30;
    /// <summary>The day's choice of what to watch again is made from this many, those longest unseen.</summary>
    private const int AgainFrom = 40;

    private sealed record Item(int Id, DateTime Added, DateTime? Watched);

    public static async Task<List<Suggestion>> ForAsync(AppDbContext db, string userId, bool movies, IReadOnlySet<int> libraries, DateTime now)
    {
        var kind = movies ? MediaKind.Movie : MediaKind.Episode;
        var files = HiddenEndpoints.NotHidden(db, userId, db.MediaFiles.Where(f => f.Kind == kind && libraries.Contains(f.LibraryId)
            && (movies ? f.MovieId : f.ShowId) != null));
        var added = await files.GroupBy(f => (movies ? f.MovieId : f.ShowId)!.Value)
            .Select(g => new { Id = g.Key, Added = g.Max(f => f.AddedUtc) }).ToListAsync();
        // Opened and closed again isn't watched
        var seen = (await db.Progress.Where(p => p.UserId == userId && (p.Finished || p.PositionSeconds > 30))
                .Join(files, p => p.MediaFileId, f => f.Id, (p, f) => new
                {
                    Id = (movies ? f.MovieId : f.ShowId)!.Value, p.UpdatedUtc, p.Finished, p.LeftContinue, p.PositionSeconds, f.DurationSeconds,
                }).ToListAsync())
            .ToLookup(p => p.Id);

        // Something under way is on Continue watching already
        var items = added.Where(a => !seen[a.Id].Any(p => !p.Finished && !p.LeftContinue && !PlaybackEndpoints.NearlyDone(p.PositionSeconds, p.DurationSeconds)))
            .Select(a => new Item(a.Id, a.Added, seen[a.Id].Select(p => (DateTime?)p.UpdatedUtc).Max())).ToList();

        var seed = userId.Aggregate((uint)DateOnly.FromDateTime(now).DayNumber, (h, c) => h * 31 + c);
        var unwatched = items.Where(i => i.Watched is null).ToList();
        var fresh = unwatched.Where(i => i.Added >= now.AddDays(-NewDays)).OrderByDescending(i => i.Added).ThenBy(i => i.Id).Take(MaxNew).ToList();
        var chosen = fresh.Concat(unwatched.Except(fresh).OrderBy(i => Draw(i.Id, seed)))
            .Concat(items.Where(i => i.Watched < now.AddDays(-NotAgainDays)).OrderBy(i => i.Watched).Take(AgainFrom).OrderBy(i => Draw(i.Id, seed)))
            .Take(Count).ToList();

        var ids = chosen.Select(i => i.Id).ToList();
        var names = movies
            ? await db.Movies.Where(m => ids.Contains(m.Id)).Select(m => new { m.Id, m.Title, m.Year }).ToDictionaryAsync(m => m.Id)
            : await db.Shows.Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.Title, Year = (int?)null }).ToDictionaryAsync(s => s.Id);
        return chosen.Where(i => names.ContainsKey(i.Id)).Select(i => new Suggestion(i.Id, names[i.Id].Title, names[i.Id].Year,
            $"/api/images/{(movies ? "movie" : "show")}/{i.Id}?v={ImageService.Version}",
            i.Watched is not null ? "again" : i.Added >= now.AddDays(-NewDays) ? "new" : "unwatched",
            i.Watched is { } w ? DateTime.SpecifyKind(w, DateTimeKind.Utc) : null)).ToList();
    }

    /// <summary>An item's place in the day's order. It depends on nothing else in the library, so watching one doesn't reshuffle the rest.</summary>
    private static uint Draw(int id, uint seed)
    {
        var x = (uint)id * 2654435761u ^ seed;
        x = (x ^ (x >> 16)) * 0x85ebca6bu;
        x = (x ^ (x >> 13)) * 0xc2b2ae35u;
        return x ^ (x >> 16);
    }
}

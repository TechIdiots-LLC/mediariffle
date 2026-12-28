using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MediaRiffle.Server.Api;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Llm;
using MediaRiffle.Server.Mixes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Tests;

public class MixTests : IAsyncLifetime
{
    private readonly SqliteConnection conn = new("Data Source=:memory:");
    private AppDbContext db = null!;
    private readonly List<string> asked = [];

    public async Task InitializeAsync()
    {
        conn.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new AppUser { Id = "me", UserName = "me" });
        var lib = new MediaLibrary { Name = "L", Path = "/l", Kind = Server.Options.LibraryKind.Music };
        db.Libraries.Add(lib);
        await db.SaveChangesAsync();
        // Ten artists with 30 songs each; artist 7 is the jazz one
        for (var a = 0; a < 10; a++)
        {
            var artist = new Artist { LibraryId = lib.Id, Name = $"Artist {a}" };
            db.Artists.Add(artist);
            await db.SaveChangesAsync();
            var album = new Album { LibraryId = lib.Id, ArtistId = artist.Id, Title = "Album", Year = 1990 + a, GroupKey = $"{a}" };
            db.Albums.Add(album);
            await db.SaveChangesAsync();
            for (var i = 0; i < 30; i++)
                db.MediaFiles.Add(new MediaFile
                {
                    LibraryId = lib.Id, AlbumId = album.Id, Kind = MediaKind.Track, RelativePath = $"{a}/{i}.mp3", Title = $"Song {a}-{i}", DurationSeconds = 200,
                    ProbeJson = $$$"""{"format":{"tags":{"GENRE":"{{{(a == 7 ? "Jazz" : "Rock")}}}"}},"streams":[]}""",
                });
            await db.SaveChangesAsync();
        }
    }

    public Task DisposeAsync() { db.Dispose(); conn.Dispose(); return Task.CompletedTask; }

    private Task<MixResult> Build(int context, Func<string, JsonObject> answer, int count = 10) =>
        MixBuilder.BuildAsync(db, "me", db.MediaFiles, "quiet jazz", count, context,
            (_, question, _) => { asked.Add(question); return Task.FromResult(answer(question)); }, _ => { }, default);

    private static JsonObject Json(string s) => JsonNode.Parse(s)!.AsObject();

    [Fact]
    public async Task ThePicksAreTheSongsBehindTheNumbers()
    {
        var mix = await Build(65536, _ => Json("""{"name":"Night, Jazz","songs":[3,1,3,9999,"2",0,-1,"x"]}"""));
        Assert.Equal("Night Jazz", mix.Name);
        Assert.Equal(3, mix.Tracks.Count);
        var third = Regex.Match(Assert.Single(asked), @"^\s*3\. .* - (Song \S+)", RegexOptions.Multiline).Groups[1].Value;
        Assert.Equal(third, (await db.MediaFiles.FindAsync(mix.Tracks[0]))!.Title);
        // The genres of songs scanned before they were kept are read from their tags
        Assert.Contains("(Album, 1997; Jazz) never played", asked[0]);
    }

    [Fact]
    public async Task ABigLibraryGoesByArtistsFirst()
    {
        var mix = await Build(4096, q => q.Contains("The artists:")
            ? Json($$"""{"artists":[{{Regex.Match(q, @"(\d+)\. Artist 7 \(30; 1997; Jazz\)").Groups[1].Value}}]}""")
            : Json("""{"name":"Jazz","songs":[1,2,3]}"""));
        Assert.Equal(2, asked.Count);
        var ids = mix.Tracks;
        Assert.All(await db.MediaFiles.Where(f => ids.Contains(f.Id)).ToListAsync(), f => Assert.StartsWith("Song 7-", f.Title));
        Assert.All(asked, q => Assert.True(q.Length < 4096 * 3));
    }

    [Theory]
    [InlineData("""{"name":"x","songs":[]}""")]
    [InlineData("""{"name":"x"}""")]
    [InlineData("""{"songs":"1, 2"}""")]
    public async Task PickingNothingIsAnError(string answer) =>
        await Assert.ThrowsAsync<LlmException>(() => Build(65536, _ => Json(answer)));

    [Fact]
    public async Task SongsGoOnAListOnceAndInOrder()
    {
        var ids = await db.MediaFiles.OrderByDescending(f => f.Id).Take(3).Select(f => f.Id).ToListAsync();
        Assert.Equal(("Mine", 3), await ListEndpoints.AddTracksAsync(db, "me", "Mine", ids));
        Assert.Equal(("Mine", 1), await ListEndpoints.AddTracksAsync(db, "me", "mine", [ids[0], 1, 99999]));
        Assert.Equal([.. ids, 1], await db.UserTags.Where(t => t.Tag == "Mine").OrderBy(t => t.CreatedUtc).Select(t => t.MediaFileId!.Value).ToListAsync());
    }
}

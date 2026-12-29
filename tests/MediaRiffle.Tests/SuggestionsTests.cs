using MediaRiffle.Server.Data;
using MediaRiffle.Server.Library;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Tests;

public class SuggestionsTests : IAsyncLifetime
{
    private readonly SqliteConnection conn = new("Data Source=:memory:");
    private AppDbContext db = null!;
    private MediaLibrary lib = null!, off = null!;
    private readonly DateTime now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    public async Task InitializeAsync()
    {
        conn.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(new AppUser { Id = "me", UserName = "me" }, new AppUser { Id = "you", UserName = "you" });
        db.Libraries.AddRange(lib = new MediaLibrary { Name = "L", Path = "/l" }, off = new MediaLibrary { Name = "Off", Path = "/off" });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        conn.Dispose();
    }

    private async Task<int> Movie(string title, double addedDaysAgo, MediaLibrary? library = null)
    {
        var movie = new Movie { LibraryId = (library ?? lib).Id, Title = title, Year = 1999, GroupKey = title };
        db.Movies.Add(movie);
        await db.SaveChangesAsync();
        db.MediaFiles.Add(new MediaFile { LibraryId = movie.LibraryId, RelativePath = title + ".mkv", Kind = MediaKind.Movie, MovieId = movie.Id,
            Title = title, DurationSeconds = 6000, AddedUtc = now.AddDays(-addedDaysAgo) });
        await db.SaveChangesAsync();
        return movie.Id;
    }

    private async Task Watched(int movie, double daysAgo, double position = 6000, bool finished = true, bool left = false, string user = "me")
    {
        var file = await db.MediaFiles.SingleAsync(f => f.MovieId == movie);
        db.Progress.Add(new PlaybackProgress { UserId = user, MediaFileId = file.Id, PositionSeconds = position, Finished = finished,
            LeftContinue = left, UpdatedUtc = now.AddDays(-daysAgo) });
        await db.SaveChangesAsync();
    }

    private Task<List<Suggestion>> Suggest(bool movies = true, DateTime? at = null) =>
        Suggestions.ForAsync(db, "me", movies, new HashSet<int> { lib.Id }, at ?? now);

    [Fact]
    public async Task NewOnesFirst_ThenUnwatched_ThenThoseNotSeenForLong()
    {
        var again = await Movie("Again", 900);
        await Watched(again, 400);
        var lately = await Movie("Lately", 900);
        await Watched(lately, 5);
        var never = await Movie("Never", 900);
        await Watched(never, 5, user: "you");
        var older = await Movie("Older new", 9);
        var newest = await Movie("Newest", 1);

        var s = await Suggest();

        Assert.Equal([newest, older, never, again], s.Select(x => x.Id));
        Assert.Equal(["new", "new", "unwatched", "again"], s.Select(x => x.Why));
        Assert.Equal(now.AddDays(-400), s[3].Watched);
        Assert.Equal(1999, s[0].Year);
    }

    [Fact]
    public async Task LeavesOutWhatIsUnderWayHiddenOrSwitchedOff()
    {
        await Watched(await Movie("Under way", 900), 200, position: 1000, finished: false);
        await Movie("Elsewhere", 900, off);
        db.Hidden.Add(new HiddenItem { UserId = "me", MovieId = await Movie("Hidden", 900), CreatedUtc = now });
        // Only opened: still unwatched. Taken off Continue watching: can come back, once it's been a while
        var opened = await Movie("Opened", 900);
        await Watched(opened, 1, position: 10, finished: false);
        var left = await Movie("Left", 900);
        await Watched(left, 200, position: 1000, finished: false, left: true);

        Assert.Equal([opened, left], (await Suggest()).Select(x => x.Id));
    }

    [Fact]
    public async Task WatchedOnesComeFromThoseLongestUnseen()
    {
        var ids = new List<int>();
        for (var i = 0; i < 60; i++)
        {
            ids.Add(await Movie($"M{i}", 2000));
            await Watched(ids[i], 1000 - i * 10);
        }
        var s = await Suggest();
        Assert.Equal(20, s.Count);
        Assert.Subset(ids.Take(40).ToHashSet(), s.Select(x => x.Id).ToHashSet());
    }

    [Fact]
    public async Task TheChoiceStaysForTheDay_AndWatchingOneDoesNotReshuffleTheRest()
    {
        for (var i = 0; i < 50; i++) await Movie($"M{i}", 900);
        var first = (await Suggest()).Select(x => x.Id).ToList();
        Assert.Equal(first, (await Suggest(at: now.AddHours(3))).Select(x => x.Id));
        Assert.NotEqual(first, (await Suggest(at: now.AddDays(1))).Select(x => x.Id));

        await Watched(first[4], 0);
        Assert.Equal(first.Where((_, i) => i != 4), (await Suggest()).Take(19).Select(x => x.Id));
    }

    [Fact]
    public async Task AShowCountsAsWatchedByItsLastEpisodeWatched()
    {
        async Task<int> Show(string title, params double?[] watchedDaysAgo)
        {
            var show = new Show { LibraryId = lib.Id, Title = title, Folder = title };
            db.Shows.Add(show);
            await db.SaveChangesAsync();
            for (var i = 0; i < watchedDaysAgo.Length; i++)
            {
                var f = new MediaFile { LibraryId = lib.Id, RelativePath = $"{title}/{i}.mkv", Kind = MediaKind.Episode, ShowId = show.Id,
                    Title = $"{i}", DurationSeconds = 1500, AddedUtc = now.AddDays(-900) };
                db.MediaFiles.Add(f);
                await db.SaveChangesAsync();
                if (watchedDaysAgo[i] is { } d)
                    db.Progress.Add(new PlaybackProgress { UserId = "me", MediaFileId = f.Id, PositionSeconds = 1500, Finished = true, UpdatedUtc = now.AddDays(-d) });
            }
            await db.SaveChangesAsync();
            return show.Id;
        }
        var long_ago = await Show("Long ago", 500, 300, null);
        await Show("Following", 500, 2, null);
        var never = await Show("Never", null, null);

        var s = await Suggest(movies: false);

        Assert.Equal([never, long_ago], s.Select(x => x.Id));
        Assert.Equal(now.AddDays(-300), s[1].Watched);
    }
}

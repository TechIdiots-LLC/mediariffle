using MediaRiffle.Server.Api;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Library;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Tests;

public class SmartShuffleTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection conn = new("Data Source=:memory:");
    private AppDbContext db = null!;
    private int song, other, movie;

    public async Task InitializeAsync()
    {
        conn.Open();
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(new AppUser { Id = "me", UserName = "me" }, new AppUser { Id = "you", UserName = "you" });
        var lib = new MediaLibrary { Name = "L", Path = "/l" };
        db.Libraries.Add(lib);
        await db.SaveChangesAsync();
        MediaFile File(string path, MediaKind kind) => new() { LibraryId = lib.Id, RelativePath = path, Title = path, Kind = kind, DurationSeconds = 200 };
        var a = File("a.mp3", MediaKind.Track); var b = File("b.mp3", MediaKind.Track); var m = File("m.mkv", MediaKind.Movie);
        db.MediaFiles.AddRange(a, b, m);
        await db.SaveChangesAsync();
        (song, other, movie) = (a.Id, b.Id, m.Id);
    }

    public Task DisposeAsync() { db.Dispose(); conn.Dispose(); return Task.CompletedTask; }

    private Task Record(double position, bool skipped) => PlayHistoryEndpoints.RecordAsync(db, "me", song, 200, position, skipped, Now);

    [Fact]
    public async Task PlaysAndSkipsAreCounted()
    {
        await Record(195, false);
        await Record(180, true);    // Next during the last seconds: played through
        await Record(50, true);
        var s = Assert.Single(await db.TrackStats.ToListAsync());
        Assert.Equal((2, 1, 2.25), (s.Plays, s.Skips, s.CompletionSum));
        Assert.Equal(Now, s.LastPlayedUtc);
    }

    [Theory]
    [InlineData(1, true)]              // looking for a song
    [InlineData(10, false)]            // barely started
    [InlineData(double.NaN, true)]
    public async Task WhatSaysNothingIsntRecorded(double position, bool skipped)
    {
        await Record(position, skipped);
        Assert.Empty(await db.TrackStats.ToListAsync());
    }

    [Fact]
    public async Task StoppingPartwayIsHeardButNotRated()
    {
        await Record(60, false);
        var history = await PlayHistoryEndpoints.ForAsync(db, "me", db.MediaFiles);
        Assert.Equal(Now, history[song].LastUtc);
        Assert.Null(SmartShuffle.Rating(history[song]));
    }

    [Fact]
    public async Task HistoryIsTheUsersOwnAndTakesInVideosAndFavorites()
    {
        await Record(200, false);
        db.Progress.Add(new PlaybackProgress { UserId = "me", MediaFileId = movie, PositionSeconds = 50, UpdatedUtc = Now });
        db.UserTags.Add(new UserTag { UserId = "me", Tag = UserTag.Favorites, MediaFileId = other });
        await db.SaveChangesAsync();
        var mine = await PlayHistoryEndpoints.ForAsync(db, "me", db.MediaFiles);
        Assert.Equal(1, mine[song].Times);
        Assert.Equal(0.25, mine[movie].CompletionSum);
        Assert.True(mine[other].Favorite);
        Assert.Empty(await PlayHistoryEndpoints.ForAsync(db, "you", db.MediaFiles));
        // As the queue asks for a category: a union
        var union = db.MediaFiles.Where(f => f.Id == song).Union(db.MediaFiles.Where(f => f.Id == other)).Where(f => f.Size == 0);
        Assert.Equal([song, other], (await PlayHistoryEndpoints.ForAsync(db, "me", union)).Keys.Order());
    }

    [Fact]
    public void RatingsFollowWhatIsPlayedThrough()
    {
        Assert.Null(SmartShuffle.Rating(default));
        var loved = new Listening(6, 6, Now, false);
        var skipped = new Listening(0.3, 6, Now, false);
        Assert.True(SmartShuffle.Rating(loved) > 80);
        Assert.True(SmartShuffle.Rating(skipped) < 20);
        Assert.True(SmartShuffle.Rating(skipped with { Favorite = true }) > SmartShuffle.Rating(skipped));
    }

    [Fact]
    public void UnplayedComesBeforeLikedLongAgoBeforeJustPlayed()
    {
        var never = SmartShuffle.Weight(default, Now);
        var liked = SmartShuffle.Weight(new Listening(5, 5, Now.AddDays(-60), false), Now);
        var justNow = SmartShuffle.Weight(new Listening(5, 5, Now, false), Now);
        var skipped = SmartShuffle.Weight(new Listening(0.2, 5, Now.AddDays(-60), false), Now);
        Assert.True(liked > skipped);
        Assert.True(never > skipped);
        Assert.True(skipped > justNow);
    }

    [Fact]
    public void EverythingIsThereOnceAndArtistsAreSpread()
    {
        // Ten artists, ten songs each
        var songs = Enumerable.Range(0, 100).ToList();
        var order = SmartShuffle.Order(songs, _ => default, x => $"artist {x % 10}", Now, new Random(1));
        Assert.Equal(songs, order.Order());
        var backToBack = order.Take(60).Zip(order.Skip(1)).Count(p => p.First % 10 == p.Second % 10);
        Assert.Equal(0, backToBack);
    }

    [Fact]
    public void JustPlayedSongsSinkInTheOrder()
    {
        var random = new Random(2);
        double sum = 0;
        for (var i = 0; i < 50; i++)
            sum += SmartShuffle.Order(Enumerable.Range(0, 100), x => x == 0 ? new Listening(3, 3, Now, false) : default, _ => null, Now, random).IndexOf(0);
        Assert.True(sum / 50 > 80);
    }
}

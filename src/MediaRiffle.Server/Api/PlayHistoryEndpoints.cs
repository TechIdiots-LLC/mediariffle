using System.Security.Claims;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Library;
using MediaRiffle.Server.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Server.Api;

/// <summary>
/// What each user plays through and what they skip, which gives a song its rating and Smart shuffle its order. Only
/// the user's own plays count, and only they see them.
/// </summary>
public static class PlayHistoryEndpoints
{
    /// <summary>A song left at <paramref name="Position"/> seconds; <paramref name="Skipped"/> when the user went on to the next.</summary>
    public sealed record PlayedRequest(int FileId, double Position, bool Skipped);

    /// <summary>This much of a song is all of it.</summary>
    private const double PlayedThrough = 0.85;
    /// <summary>Skipped sooner (seconds), it's someone looking for a song, not judging it.</summary>
    private const double MinSkipSeconds = 3;
    /// <summary>Stopped partway, it counts as played lately after this many seconds.</summary>
    private const double MinHeardSeconds = 30;

    public static void MapPlayHistoryEndpoints(this WebApplication app)
    {
        app.MapPost("/api/played", async (PlayedRequest req, ClaimsPrincipal me, UserManager<AppUser> users, AppDbContext db) =>
        {
            var file = await db.MediaFiles.Where(f => f.Id == req.FileId && f.Kind == MediaKind.Track)
                .Select(f => new { f.Id, f.DurationSeconds }).FirstOrDefaultAsync();
            if (file is null) return Results.NotFound();
            await RecordAsync(db, users.GetUserId(me)!, file.Id, file.DurationSeconds, req.Position, req.Skipped, DateTime.UtcNow);
            return Results.Ok();
        }).RequireAuthorization().AllowDevices();
    }

    public static async Task RecordAsync(AppDbContext db, string userId, int fileId, double duration, double position, bool skipped, DateTime now)
    {
        if (!double.IsFinite(position) || duration <= 0) return;
        var part = Math.Clamp(position / duration, 0, 1);
        var through = part >= PlayedThrough;
        // Stopping the music partway says nothing about the song, only that it was heard
        if (!through && position < (skipped ? MinSkipSeconds : MinHeardSeconds)) return;

        var s = await db.TrackStats.FirstOrDefaultAsync(x => x.UserId == userId && x.MediaFileId == fileId);
        if (s is null) db.TrackStats.Add(s = new TrackStats { UserId = userId, MediaFileId = fileId });
        if (through) { s.Plays++; s.CompletionSum += 1; }
        else if (skipped) { s.Skips++; s.CompletionSum += part; }
        s.LastPlayedUtc = now;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// The user's history with these files, for the ones that have any: songs from <see cref="TrackStats"/>, videos from
    /// where they stopped, and what's in Favorites (itself, or its show, album or artist).
    /// </summary>
    public static async Task<Dictionary<int, Listening>> ForAsync(AppDbContext db, string userId, IQueryable<MediaFile> files, CancellationToken ct = default)
    {
        var history = await db.TrackStats.Where(s => s.UserId == userId && files.Any(f => f.Id == s.MediaFileId))
            .ToDictionaryAsync(s => s.MediaFileId, s => new Listening(s.CompletionSum, s.Plays + s.Skips, s.LastPlayedUtc, false), ct);
        var videos = await db.Progress.Where(p => p.UserId == userId)
            .Join(files.Where(f => f.Kind != MediaKind.Track), p => p.MediaFileId, f => f.Id,
                (p, f) => new { f.Id, p.Finished, p.PositionSeconds, f.DurationSeconds, p.UpdatedUtc }).ToListAsync(ct);
        foreach (var v in videos)
            history[v.Id] = new Listening(v.Finished ? 1 : v.DurationSeconds > 0 ? Math.Clamp(v.PositionSeconds / v.DurationSeconds, 0, 1) : 0, 1, v.UpdatedUtc, false);
        var favorites = db.UserTags.Where(t => t.UserId == userId && t.Tag == UserTag.Favorites);
        foreach (var id in await ListEndpoints.FilesIn(db, favorites, files).Select(f => f.Id).ToListAsync(ct))
            history[id] = history.GetValueOrDefault(id) with { Favorite = true };
        return history;
    }
}

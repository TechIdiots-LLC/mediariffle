using System.Security.Claims;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Llm;
using MediaRiffle.Server.Mixes;
using MediaRiffle.Server.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Server.Api;

/// <summary>AI playlists: asking for one, following it while the model works, and what it picked.</summary>
public static class MixEndpoints
{
    public sealed record MixRequest(string? Description, int Count, QueueScope? From);

    public static void MapMixEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/mix").RequireAuthorization();

        // The one being made, or the last one made; { state: "none" } when there isn't one
        g.MapGet("", async (ClaimsPrincipal me, UserManager<AppUser> users, MixMaker maker, AppDbContext db) =>
        {
            var userId = users.GetUserId(me)!;
            var mix = maker.Get(userId);
            if (mix is null) return Results.Ok(new { state = "none" });
            if (mix.Result is not { } made)
                return Results.Ok(new { state = mix.Error is null ? "working" : "failed", step = mix.Step, error = mix.Error, mix.Description, mix.Count });
            // `order`: the songs' ids as the model put them (`tracks` is in no order)
            var tracks = await MusicEndpoints.TrackRows(db, userId, db.MediaFiles.Where(f => made.Tracks.Contains(f.Id)));
            return Results.Ok(new { state = "done", made.Name, order = made.Tracks, tracks, mix.Description, mix.Count });
        });

        g.MapPost("", (MixRequest req, ClaimsPrincipal me, UserManager<AppUser> users, MixMaker maker, LlmSettingsStore llm) =>
        {
            if (!llm.Current.Ready) return Results.BadRequest(new { error = "AI is off on this server; an admin sets it up under Admin → AI." });
            var description = (req.Description ?? "").Trim();
            if (description.Length > MixBuilder.MaxDescription) return Results.BadRequest(new { error = $"Describe it in at most {MixBuilder.MaxDescription} characters." });
            if (req.Count is < MixBuilder.MinSongs or > MixBuilder.MaxSongs) return Results.BadRequest(new { error = $"Ask for {MixBuilder.MinSongs} to {MixBuilder.MaxSongs} songs." });
            maker.Start(users.GetUserId(me)!, me.IsInRole(Roles.Admin), description, req.Count, (req.From ?? new QueueScope()) with { Tab = Library.Tabs.Music });
            return Results.Ok(new { state = "working" });
        }).RequireRateLimiting("play");

        // Stops the one being made, or forgets the last
        g.MapDelete("", (ClaimsPrincipal me, UserManager<AppUser> users, MixMaker maker) => { maker.Remove(users.GetUserId(me)!); return Results.Ok(); });
    }
}

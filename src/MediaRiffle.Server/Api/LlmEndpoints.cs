using System.Diagnostics;
using System.Text.Json.Nodes;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Llm;
using MediaRiffle.Server.Security;

namespace MediaRiffle.Server.Api;

/// <summary>Admin → AI: the language model server MediaRiffle may ask, and a test of it.</summary>
public static class LlmEndpoints
{
    /// <summary>The settings from the page. Key: null keeps the saved one, "" forgets it. It's never sent back.</summary>
    public sealed record LlmRequest(bool Enabled, LlmApi Api, string? Url, string? BackupUrl, string? Model, string? Think, int? Context, int TimeoutSeconds, string? Key);

    public static void MapLlmEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin/llm").RequireAuthorization("Admin").AddEndpointFilter(Mfa.RequireForAdmin);

        g.MapGet("", (LlmSettingsStore store) => View(store.Current));

        g.MapPut("", async (LlmRequest req, LlmSettingsStore store, AppDbContext db) =>
        {
            var (settings, error) = LlmSettings.Check(new LlmSettings
            {
                Enabled = req.Enabled, Api = req.Api, Url = req.Url ?? "", BackupUrl = req.BackupUrl ?? "", Model = req.Model ?? "",
                Think = req.Think ?? "", Context = req.Context, TimeoutSeconds = req.TimeoutSeconds,
                ProtectedKey = req.Key is null ? store.Current.ProtectedKey : req.Key.Trim() is { Length: > 0 } key ? store.Protect(key) : null,
            });
            if (settings is null) return Results.BadRequest(new { error });
            await store.SaveAsync(db, settings);
            return Results.Ok(View(settings));
        });

        // A small question to each of the saved servers, whether it's switched on or not
        g.MapPost("/test", async (LlmSettingsStore store, LlmClient llm, CancellationToken ct) =>
        {
            var s = store.Current;
            if (s.Url.Length == 0 || s.Model.Length == 0) return Results.BadRequest(new { error = "Give a server's address and a model first." });
            var servers = new[] { s.Url, s.BackupUrl }.Where(u => u.Length > 0).Distinct();
            return Results.Ok(await Task.WhenAll(servers.Select(url => TestAsync(llm, s with { Url = url, BackupUrl = "" }, store.ApiKey(s), ct))));
        });
    }

    private static object View(LlmSettings s) =>
        new { s.Enabled, api = s.Api.ToString(), s.Url, s.BackupUrl, s.Model, s.Think, s.Context, s.TimeoutSeconds, hasKey = s.ProtectedKey is not null };

    private static async Task<object> TestAsync(LlmClient llm, LlmSettings s, string? key, CancellationToken ct)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["sum"] = new JsonObject { ["type"] = "integer" } },
            ["required"] = new JsonArray("sum"),
        };
        var clock = Stopwatch.StartNew();
        try
        {
            var answer = await llm.AskAsync(s, key, "You answer with JSON.", "What is 2 + 3? Answer as {\"sum\": number}.", schema, ct);
            var ok = answer["sum"]?.ToString() == "5";
            return new { url = s.Url, ok, message = ok ? $"{s.Model} answered in {clock.Elapsed.TotalSeconds:0.0} s" : $"{s.Model} answered {answer.ToJsonString()} to 2 + 3" };
        }
        catch (LlmException ex) { return new { url = s.Url, ok = false, message = ex.Message }; }
    }
}

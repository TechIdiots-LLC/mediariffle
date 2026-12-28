using System.Collections.Concurrent;
using MediaRiffle.Server.Api;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Library;
using MediaRiffle.Server.Llm;

namespace MediaRiffle.Server.Mixes;

/// <summary>An AI playlist being made, or the last one made, for one user.</summary>
public sealed class Mix(string description, int count)
{
    public string Description { get; } = description;
    public int Count { get; } = count;
    public volatile string Step = "Waiting for its turn…";
    public volatile string? Error;
    public volatile MixResult? Result;
    internal CancellationTokenSource Cancel { get; } = new();
}

/// <summary>
/// Makes AI playlists in the background, since a model can take minutes: one at a time, and one per user (a new one
/// replaces it). Kept in memory; saving one as a list is what keeps it.
/// </summary>
public sealed class MixMaker(IServiceScopeFactory scopes, LlmSettingsStore settings, LlmClient llm, LibraryCatalog catalog,
    IHostApplicationLifetime life, ILogger<MixMaker> log)
{
    private readonly ConcurrentDictionary<string, Mix> _mixes = new();
    private readonly SemaphoreSlim _turn = new(1, 1);

    public Mix? Get(string userId) => _mixes.GetValueOrDefault(userId);

    public Mix Start(string userId, bool isAdmin, string description, int count, QueueScope scope)
    {
        var mix = new Mix(description, count);
        Remove(userId);
        _mixes[userId] = mix;
        _ = Task.Run(() => RunAsync(mix, userId, isAdmin, scope));
        return mix;
    }

    public void Remove(string userId)
    {
        if (_mixes.TryRemove(userId, out var mix)) mix.Cancel.Cancel();
    }

    private async Task RunAsync(Mix mix, string userId, bool isAdmin, QueueScope scope)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(mix.Cancel.Token, life.ApplicationStopping);
        var ct = stop.Token;
        try
        {
            await _turn.WaitAsync(ct);
            try
            {
                using var services = scopes.CreateScope();
                var db = services.ServiceProvider.GetRequiredService<AppDbContext>();
                var s = settings.Current;
                var key = settings.ApiKey(s);
                mix.Result = await MixBuilder.BuildAsync(db, userId, QueueFiles.In(db, catalog, userId, scope), mix.Description, mix.Count,
                    s.Context ?? LlmSettings.DefaultContext, (system, question, schema) => llm.AskAsync(s, key, system, question, schema, ct), x => mix.Step = x, ct);
            }
            finally { _turn.Release(); }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { mix.Error = "Cancelled."; }
        catch (LlmServerException ex)
        {
            log.LogWarning("An AI playlist couldn't be made: {Reason}", ex.Message);
            // Which server, and what it said, is for admins
            mix.Error = isAdmin ? ex.Message : "The AI server couldn't answer. Try again later, or tell an admin.";
        }
        catch (LlmException ex) { mix.Error = ex.Message; }
        catch (Exception ex)
        {
            log.LogError(ex, "An AI playlist failed");
            mix.Error = "Something went wrong making the playlist; the server's log says what.";
        }
    }
}

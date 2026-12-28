using System.Text.Json;
using System.Text.Json.Serialization;
using MediaRiffle.Server.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace MediaRiffle.Server.Llm;

public enum LlmApi { Ollama, OpenAI }

/// <summary>The language model an admin set under Admin → AI: which server to ask, and how.</summary>
public sealed record LlmSettings
{
    public const int DefaultContext = 8192;

    public bool Enabled { get; init; }
    public LlmApi Api { get; init; } = LlmApi.Ollama;
    /// <summary>The server's address, without a path: http://host:11434.</summary>
    public string Url { get; init; } = string.Empty;
    /// <summary>Another server with the same API, model and key, asked when the first can't answer.</summary>
    public string BackupUrl { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    /// <summary>"" for the model's own way, else off, low, medium or high.</summary>
    public string Think { get; init; } = string.Empty;
    /// <summary>The model's context window in tokens; null for the server's own setting (taken to be <see cref="DefaultContext"/>).</summary>
    public int? Context { get; init; }
    public int TimeoutSeconds { get; init; } = 300;
    /// <summary>The API key, encrypted with the server's data protection keys.</summary>
    public string? ProtectedKey { get; init; }

    [JsonIgnore]
    public bool Ready => Enabled && Url.Length > 0 && Model.Length > 0;

    /// <summary>Cleaned up, or what's wrong with them.</summary>
    public static (LlmSettings? Settings, string? Error) Check(LlmSettings s)
    {
        var (url, backup) = (Address(s.Url), Address(s.BackupUrl));
        if (url is null || backup is null) return (null, "An address looks like http://server:11434.");
        s = s with { Url = url, BackupUrl = backup, Model = (s.Model ?? "").Trim(), Think = (s.Think ?? "").Trim().ToLowerInvariant() };
        if (!Enum.IsDefined(s.Api)) return (null, "Pick Ollama or OpenAI-style.");
        if (s.Think is not ("" or "off" or "low" or "medium" or "high")) return (null, "Thinking is the model's own, off, low, medium or high.");
        if (s.Context is < 2048 or > 1048576) return (null, "The context is 2048 to 1048576 tokens, or empty.");
        if (s.TimeoutSeconds is < 10 or > 1800) return (null, "Give an answer 10 to 1800 seconds.");
        if (s.Enabled && (s.Url.Length == 0 || s.Model.Length == 0)) return (null, "To switch it on, give a server's address and a model.");
        return (s, null);
    }

    /// <summary>The address as it's kept ("" for none), or null when it isn't one. A pasted "/v1" goes: it's added back.</summary>
    private static string? Address(string? raw)
    {
        var s = (raw ?? "").Trim().TrimEnd('/');
        if (s.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) s = s[..^3].TrimEnd('/');
        if (s.Length == 0) return "";
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.UserInfo.Length == 0 && u.Query.Length == 0 && u.Fragment.Length == 0
            ? s : null;
    }
}

/// <summary>Keeps the settings: in the database (a <see cref="ServerSetting"/>), and in memory since every page asks if it's on.</summary>
public sealed class LlmSettingsStore(IServiceScopeFactory scopes, IDataProtectionProvider protection, ILogger<LlmSettingsStore> log)
{
    private const string Key = "llm";
    private readonly IDataProtector _protector = protection.CreateProtector("MediaRiffle.Llm.Key");
    private volatile LlmSettings _current = new();

    public LlmSettings Current => _current;

    public async Task InitializeAsync()
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.ServerSettings.Where(s => s.Key == Key).Select(s => s.Value).FirstOrDefaultAsync();
        if (saved is null) return;
        try { _current = JsonSerializer.Deserialize<LlmSettings>(saved) ?? new(); }
        catch (JsonException ex) { log.LogWarning(ex, "The saved AI settings couldn't be read; set them again under Admin → AI"); }
    }

    public async Task SaveAsync(AppDbContext db, LlmSettings settings)
    {
        var row = await db.ServerSettings.FirstOrDefaultAsync(s => s.Key == Key);
        if (row is null) db.ServerSettings.Add(row = new ServerSetting { Key = Key });
        row.Value = JsonSerializer.Serialize(settings);
        await db.SaveChangesAsync();
        _current = settings;
    }

    public string Protect(string key) => _protector.Protect(key);

    /// <summary>The API key, or null when there's none (or it was encrypted with keys this server no longer has).</summary>
    public string? ApiKey(LlmSettings settings)
    {
        if (settings.ProtectedKey is null) return null;
        try { return _protector.Unprotect(settings.ProtectedKey); }
        catch (System.Security.Cryptography.CryptographicException)
        {
            log.LogWarning("The saved AI key can't be decrypted (the data folder's keys changed?); enter it again under Admin → AI");
            return null;
        }
    }
}

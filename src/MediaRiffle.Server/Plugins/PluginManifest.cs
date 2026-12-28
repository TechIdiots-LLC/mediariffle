using System.Text.Json;
using System.Text.RegularExpressions;
using MediaRiffle.Server.Games;

namespace MediaRiffle.Server.Plugins;

/// <summary>Files a plugin needs that it can't include: an admin adds them, into a folder named for the group.</summary>
public sealed record PluginFileGroup
{
    /// <summary>Names the group and its folder.</summary>
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>For the admin: where to find the files.</summary>
    public string? Hint { get; init; }
    /// <summary>What to take, e.g. "*.sc2", "vocals/*.wav": compared with the end of a file's path, which is also what's kept of it.</summary>
    public List<string> Accept { get; init; } = [];
    /// <summary>Files the plugin can't do without, by the name they're kept under.</summary>
    public List<string> Required { get; init; } = [];

    /// <summary>The part of a path to keep a file under, by the first pattern it fits; null when the plugin doesn't take it.</summary>
    public string? Match(string path)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pattern in Accept)
        {
            var wanted = pattern.Split('/');
            if (wanted.Length > parts.Length) continue;
            var tail = parts[^wanted.Length..];
            if (!tail.Zip(wanted).All(x => Fits(x.First, x.Second))) continue;
            return tail.All(p => EmulatorFiles.SafeName(p) == p) ? string.Join('/', tail) : null;
        }
        return null;
    }

    private static bool Fits(string name, string pattern) =>
        Regex.IsMatch(name, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Singleline);
}

public sealed record PluginFiles
{
    /// <summary>Where the plugin reads them, beside its own files: "original" is original/&lt;group&gt;/…, listed in original/index.json.</summary>
    public string At { get; init; } = "files";
    public List<PluginFileGroup> Groups { get; init; } = [];
}

/// <summary>A plugin's plugin.json (docs/plugins.md).</summary>
public sealed partial record PluginManifest
{
    /// <summary>The manifest version this server reads.</summary>
    public const int Current = 1;

    public int Manifest { get; init; }
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string? Description { get; init; }
    /// <summary>Where it shows: "game" is a tile on the Games tab, the only kind so far.</summary>
    public string Kind { get; init; } = "";
    /// <summary>The page to open.</summary>
    public string Entry { get; init; } = "index.html";
    /// <summary>The tile's picture.</summary>
    public string? Image { get; init; }
    public PluginFiles? Files { get; init; }

    /// <summary>Reads and checks a plugin.json; throws <see cref="PackageException"/> with what's wrong with it.</summary>
    public static PluginManifest Read(string json)
    {
        PluginManifest? m;
        try { m = JsonSerializer.Deserialize<PluginManifest>(json, JsonSerializerOptions.Web); }
        catch (JsonException ex) { throw new PackageException("plugin.json can't be read: " + ex.Message); }
        if (m is null) throw new PackageException("plugin.json is empty.");
        if (m.Manifest != Current)
            throw new PackageException($"The plugin is made for another MediaRiffle: its manifest is version {m.Manifest}, this one reads {Current}.");
        if (!IsId(m.Id)) throw new PackageException("plugin.json: id must be lowercase letters, digits and dashes.");
        if (string.IsNullOrWhiteSpace(m.Name) || string.IsNullOrWhiteSpace(m.Version)) throw new PackageException("plugin.json: name and version are needed.");
        if (m.Kind != "game") throw new PackageException($"plugin.json: this MediaRiffle has no place for the kind \"{m.Kind}\" (only \"game\").");
        if (!IsPath(m.Entry) || (m.Image is not null && !IsPath(m.Image))) throw new PackageException("plugin.json: entry and image must be files in the plugin.");
        if (m.Files is { } files)
        {
            if (!IsId(files.At)) throw new PackageException("plugin.json: files.at must be lowercase letters, digits and dashes.");
            if (files.Groups is null || files.Groups.Any(g => g is null || !IsId(g.Id) || string.IsNullOrWhiteSpace(g.Name) || g.Accept is not { Count: > 0 }
                    || g.Required is null || !g.Accept.Concat(g.Required).All(IsPath))
                || files.Groups.DistinctBy(g => g.Id).Count() != files.Groups.Count)
                throw new PackageException("plugin.json: each group of files needs an id of its own, a name and what to accept.");
        }
        return m;
    }

    public static bool IsId(string? id) => id is not null && Id_().IsMatch(id);

    /// <summary>A relative path that stays inside its folder.</summary>
    public static bool IsPath(string? path) => !string.IsNullOrEmpty(path) && path.Length <= 400 && !path.Contains('\\') && !path.Contains(':')
        && !path.Any(char.IsControl) && path.Split('/').All(p => p is not ("" or "." or ".."));

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,39}\z")]
    private static partial Regex Id_();
}

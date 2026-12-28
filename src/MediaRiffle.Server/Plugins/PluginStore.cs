using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using MediaRiffle.Server.Games;
using MediaRiffle.Server.Library;
using MediaRiffle.Server.Options;
using Microsoft.Extensions.Options;

namespace MediaRiffle.Server.Plugins;

public sealed record Plugin(PluginManifest Manifest, bool Enabled);

/// <summary>
/// The plugins an admin added, in the data folder's plugins/, a folder each: app/ is the plugin itself, files/ what the
/// admin added for it, kept when the plugin is updated. A plugin is only files for the browser; nothing of it runs on
/// the server.
/// </summary>
public sealed class PluginStore
{
    public const long MaxPackage = 200L * 1024 * 1024, MaxFile = 1024L * 1024 * 1024;
    private const long MaxUnpacked = 500L * 1024 * 1024;
    private const long CheckEvery = 64L * 1024 * 1024;
    private const int MaxEntries = 20000;
    private const string OffMarker = "disabled";

    private readonly string _root;
    private readonly long _reserve;
    private readonly ILogger<PluginStore> _log;
    private readonly ConcurrentDictionary<string, Plugin> _plugins = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _changing = new(1, 1);

    public PluginStore(IOptions<MediaRiffleOptions> options, ILogger<PluginStore> log)
    {
        _root = options.Value.PluginDirectory;
        _reserve = (long)(options.Value.Transcoding.MinFreeGB * 1024 * 1024 * 1024);
        _log = log;
        if (!Directory.Exists(_root)) return;
        foreach (var dir in Directory.EnumerateDirectories(_root))
        {
            var id = Path.GetFileName(dir);
            if (!PluginManifest.IsId(id)) continue;
            try
            {
                // Stopped halfway through an update: the version from before goes back
                if (!Directory.Exists(AppFolder(id)) && Directory.Exists(AppFolder(id) + ".old")) Directory.Move(AppFolder(id) + ".old", AppFolder(id));
                var path = Path.Combine(AppFolder(id), "plugin.json");
                if (!File.Exists(path)) continue;
                var manifest = PluginManifest.Read(File.ReadAllText(path));
                if (manifest.Id == id) _plugins[id] = new Plugin(manifest, !File.Exists(Path.Combine(dir, OffMarker)));
            }
            catch (Exception ex) when (ex is PackageException or IOException or UnauthorizedAccessException)
            {
                log.LogWarning("The plugin in {Folder} isn't used: {Reason}", dir, ex.Message);
            }
        }
    }

    public IReadOnlyList<Plugin> All => _plugins.Values.OrderBy(p => p.Manifest.Name, StringComparer.OrdinalIgnoreCase).ToList();
    public Plugin? Get(string id) => _plugins.GetValueOrDefault(id);
    /// <summary>Whether there's a game to show on the Games tab.</summary>
    public bool HasGames => _plugins.Values.Any(p => p.Enabled && p.Manifest.Kind == "game");

    private string AppFolder(string id) => Path.Combine(_root, id, "app");
    private string FilesFolder(string id) => Path.Combine(_root, id, "files");

    // ── The plugin itself ──

    /// <summary>Puts a plugin's zip in place, over an earlier version of it. Throws <see cref="PackageException"/> when it isn't one.</summary>
    public async Task<PluginManifest> InstallAsync(Stream zip, CancellationToken ct)
    {
        await _changing.WaitAsync(ct);
        var work = Path.Combine(_root, ".install");
        try
        {
            RemoveFolder(work);
            Directory.CreateDirectory(work);
            CheckSpace(0);
            var package = Path.Combine(work, "plugin.zip");
            await using (var to = File.Create(package)) await CopyAsync(zip, to, MaxPackage, ct);
            var staged = Path.Combine(work, "app");
            var manifest = await UnpackAsync(package, staged, ct);

            var app = AppFolder(manifest.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(app)!);
            RemoveFolder(app + ".old");
            if (Directory.Exists(app)) Directory.Move(app, app + ".old");
            try { Directory.Move(staged, app); }
            catch
            {
                if (Directory.Exists(app + ".old")) Directory.Move(app + ".old", app);
                throw;
            }
            _plugins[manifest.Id] = new Plugin(manifest, Get(manifest.Id)?.Enabled ?? true);
            try { RemoveFolder(app + ".old"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _log.LogInformation("Plugin {Id} {Version} added", manifest.Id, manifest.Version);
            return manifest;
        }
        finally
        {
            try { RemoveFolder(work); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _changing.Release();
        }
    }

    private async Task<PluginManifest> UnpackAsync(string package, string to, CancellationToken ct)
    {
        try
        {
            await using var file = File.OpenRead(package);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            if (zip.GetEntry("plugin.json") is not { } entry || entry.Length > 1024 * 1024)
                throw new PackageException("That isn't a MediaRiffle plugin: a zip with plugin.json at its top.");
            PluginManifest manifest;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) manifest = PluginManifest.Read(await reader.ReadToEndAsync(ct));
            if (zip.Entries.Count > MaxEntries) throw new PackageException("The plugin has too many files.");

            long left = MaxUnpacked;
            foreach (var e in zip.Entries.Where(e => !e.FullName.EndsWith('/')))
            {
                if (!PluginManifest.IsPath(e.FullName) || LibraryFiles.Resolve(to, e.FullName) is not { } path)
                    throw new PackageException("The plugin has a file outside its folder.");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var from = e.Open();
                await using var target = File.Create(path);
                left -= await CopyAsync(from, target, left, ct);
            }
            if (!File.Exists(Path.Combine(to, manifest.Entry)) || (manifest.Image is not null && !File.Exists(Path.Combine(to, manifest.Image))))
                throw new PackageException("The plugin's page or picture, named in plugin.json, isn't in it.");
            return manifest;
        }
        catch (InvalidDataException) { throw new PackageException("That isn't a zip file, or it's damaged."); }
    }

    public async Task<bool> SetEnabledAsync(string id, bool enabled)
    {
        await _changing.WaitAsync();
        try
        {
            if (Get(id) is not { } plugin) return false;
            var marker = Path.Combine(_root, id, OffMarker);
            if (enabled) File.Delete(marker); else await File.WriteAllTextAsync(marker, "");
            _plugins[id] = plugin with { Enabled = enabled };
            return true;
        }
        finally { _changing.Release(); }
    }

    /// <summary>Removes a plugin and the files an admin added for it.</summary>
    public async Task<bool> RemoveAsync(string id)
    {
        await _changing.WaitAsync();
        try
        {
            if (!_plugins.TryRemove(id, out _)) return false;
            RemoveFolder(Path.Combine(_root, id));
            _log.LogInformation("Plugin {Id} removed", id);
            return true;
        }
        finally { _changing.Release(); }
    }

    // ── What an admin added for it ──

    /// <summary>The files added for a group, by the path they're kept under.</summary>
    public List<(string Path, long Size)> Files(string id, PluginFileGroup group)
    {
        var dir = Path.Combine(FilesFolder(id), group.Id);
        if (!Directory.Exists(dir)) return [];
        return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => !f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
            .Select(f => (Path.GetRelativePath(dir, f.FullName).Replace('\\', '/'), f.Length))
            .OrderBy(f => f.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The required files not added yet.</summary>
    public static List<string> Missing(PluginFileGroup group, IEnumerable<(string Path, long Size)> files)
    {
        var have = files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return group.Required.Where(r => !have.Contains(r)).ToList();
    }

    /// <summary>Every file added, as the plugin asks for them: "&lt;group&gt;/&lt;path&gt;".</summary>
    public List<string> Index(Plugin plugin) =>
        (plugin.Manifest.Files?.Groups ?? []).SelectMany(g => Files(plugin.Manifest.Id, g).Select(f => $"{g.Id}/{f.Path}")).ToList();

    /// <summary>Keeps a file for a group, over an earlier one of that name in any case. Returns the path it's kept under.</summary>
    public async Task<string> AddFileAsync(string id, PluginFileGroup group, string path, Stream content, long? length, CancellationToken ct)
    {
        if (group.Match(path) is not { } name) throw new PackageException($"{group.Name} doesn't take a file of that name.");
        CheckSpace(length ?? 0);
        var dir = Path.Combine(FilesFolder(id), group.Id);
        var earlier = Files(id, group).Select(f => f.Path).FirstOrDefault(f => f.Equals(name, StringComparison.OrdinalIgnoreCase));
        name = earlier ?? name;
        var target = LibraryFiles.Resolve(dir, name) ?? throw new PackageException("That isn't a file name.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var part = $"{target}.{Guid.NewGuid():N}.part";
        try
        {
            await using (var to = File.Create(part)) await CopyAsync(content, to, MaxFile, ct);
            File.Move(part, target, overwrite: true);
        }
        finally { File.Delete(part); }
        return name;
    }

    public void RemoveFiles(string id, PluginFileGroup group) => RemoveFolder(Path.Combine(FilesFolder(id), group.Id));

    // ── Serving ──

    /// <summary>A file of the plugin, or one added for it (under files.at), on disk; null when there's none.</summary>
    public (string Path, bool Added)? Find(Plugin plugin, string path)
    {
        if (!PluginManifest.IsPath(path)) return null;
        var (id, at) = (plugin.Manifest.Id, plugin.Manifest.Files?.At);
        var added = at is not null && path.StartsWith(at + "/", StringComparison.Ordinal);
        var full = added ? LibraryFiles.Resolve(FilesFolder(id), path[(at!.Length + 1)..]) : LibraryFiles.Resolve(AppFolder(id), path);
        return full is not null && File.Exists(full) ? (full, added) : null;
    }

    // ── Helpers ──

    // The same reserve the streams keep: a full disk stops the database
    private void CheckSpace(long more)
    {
        if (_reserve <= 0) return;
        long free;
        try { free = new DriveInfo(Path.GetFullPath(_root)).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return; }
        if (free - more < _reserve) throw new PackageException("There isn't enough free space on the server's disk.");
    }

    private async Task<long> CopyAsync(Stream from, Stream to, long limit, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long total = 0, next = CheckEvery;
        int read;
        while ((read = await from.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > limit) throw new PackageException("The file is too large.");
            if (total >= next) { CheckSpace(0); next += CheckEvery; }
            await to.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        return total;
    }

    private static void RemoveFolder(string dir)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
}

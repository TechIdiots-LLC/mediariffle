using System.Text;
using System.Threading.Channels;
using MediaRiffle.Server.Data;
using MediaRiffle.Server.Media;
using MediaRiffle.Server.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediaRiffle.Server.Library;

/// <summary>
/// Keeps the database in step with the library folders: new and changed video files are probed with ffprobe and
/// filed under their show/season or movie, files that are gone are dropped. Runs at start, when an admin asks, and for
/// each library every so often: its own interval (Admin → Libraries → Edit), or ScanIntervalMinutes. Replaces TongueD's
/// prep_sql_shows/prep_sql_movies.
/// </summary>
public sealed partial class LibraryScanner : BackgroundService
{
    private readonly IServiceScopeFactory scopes;
    private readonly IOptions<MediaRiffleOptions> options;
    private readonly Ffmpeg ffmpeg;
    private readonly LibraryCatalog catalog;
    private readonly ILogger<LibraryScanner> log;
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public LibraryScanner(IServiceScopeFactory scopes, IOptions<MediaRiffleOptions> options, Ffmpeg ffmpeg, LibraryCatalog catalog, ILogger<LibraryScanner> log)
    {
        this.scopes = scopes;
        this.options = options;
        this.ffmpeg = ffmpeg;
        this.catalog = catalog;
        this.log = log;
        // A library added, re-pathed or enabled is scanned straight away
        catalog.Changed += (_, _) => RequestScan();
    }

    public bool IsScanning { get; private set; }
    public DateTime? LastScanUtc { get; private set; }
    public string LastResult { get; private set; } = "Not scanned yet";
    /// <summary>What the running scan is doing, e.g. "Movies: 340 of 1601 files read"; null when idle.</summary>
    public string? Progress { get; private set; }

    /// <summary>How each library's last (or current) scan went, by library id, for Admin → Libraries.</summary>
    public IReadOnlyDictionary<int, LibraryScanStatus> Status => _status;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, LibraryScanStatus> _status = new();

    // What the next scan covers: every library, or only these (Admin → Libraries → a library's Scan)
    private volatile bool _all;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> _only = new();

    /// <summary>Asks for a scan of every library as soon as the current one (if any) is done.</summary>
    public void RequestScan()
    {
        _all = true;
        _requests.Writer.TryWrite(true);
    }

    /// <summary>Asks for a scan of one library as soon as the current one (if any) is done.</summary>
    public void RequestScan(int libraryId)
    {
        _only[libraryId] = 0;
        _status[libraryId] = new("queued", "Waiting to scan…", DateTime.UtcNow);
        _requests.Writer.TryWrite(true);
    }

    /// <summary>Raised after each scan (Games.GameArt looks for the new games' box art).</summary>
    public event EventHandler? Scanned;

    // When each library's last scan ended, for its interval
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, DateTime> _scanned = new();

    /// <summary>The server's rescan interval in minutes (ScanIntervalMinutes), for a library without its own.</summary>
    public int DefaultIntervalMinutes => Math.Max(0, options.Value.ScanIntervalMinutes);

    /// <summary>A library's rescan interval in minutes: its own, else the server's; 0 for only at start and when asked.</summary>
    public int IntervalOf(LibraryInfo lib) => lib.ScanIntervalMinutes is { } own ? Math.Max(0, own) : DefaultIntervalMinutes;

    /// <summary>When a library's interval next rescans it; null when it has none, or hasn't been scanned yet.</summary>
    public DateTime? NextScanUtc(LibraryInfo lib) =>
        IntervalOf(lib) is var minutes and > 0 && _scanned.TryGetValue(lib.Id, out var at) ? at.AddMinutes(minutes) : null;

    /// <summary>Whether a library's interval is up (one with an interval but never scanned, as after a failed scan, is).</summary>
    public bool IsDue(LibraryInfo lib, DateTime now) =>
        IntervalOf(lib) > 0 && (NextScanUtc(lib) is not { } next || next <= now);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await ffmpeg.CheckAsync())
            LastResult = "ffprobe isn't available, so files can't be scanned";
        RequestScan();
        while (!stoppingToken.IsCancellationRequested)
        {
            // Woken by a request, or after a minute to see whose interval is up
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            wait.CancelAfter(TimeSpan.FromMinutes(1));
            try { await _requests.Reader.ReadAsync(wait.Token); }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { /* a minute went by */ }
            catch (OperationCanceledException) { break; }
            var now = DateTime.UtcNow;
            foreach (var lib in catalog.Enabled.Where(l => IsDue(l, now))) _only[lib.Id] = 0;

            // Every library, or only those asked for (or due) one by one
            var all = _all;
            _all = false;
            var only = _only.Keys.ToHashSet();
            foreach (var id in only) _only.TryRemove(id, out _);
            if (!all && only.Count == 0) continue;

            IsScanning = true;
            try { LastResult = await ScanAllAsync(all ? null : only, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                log.LogError(ex, "Library scan failed");
                LastResult = "Scan failed: " + ex.Message;
            }
            finally
            {
                IsScanning = false;
                Progress = null;
                LastScanUtc = DateTime.UtcNow;
                Scanned?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private async Task<string> ScanAllAsync(IReadOnlySet<int>? only, CancellationToken ct)
    {
        var summary = new StringBuilder();
        foreach (var lib in catalog.Enabled.Where(l => only is null || only.Contains(l.Id)))
        {
            Progress = $"{lib.Name}: looking for files…";
            if (!Directory.Exists(lib.Path))
            {
                // A share that isn't mounted (or a path the service account can't see) must not empty the library
                log.LogWarning("Library {Name}: folder {Path} isn't available; skipped, nothing removed", lib.Name, lib.Path);
                summary.Append($"{lib.Name}: folder not available. ");
                _status[lib.Id] = new("unavailable", "The folder isn't available (not mounted, or this server's account can't see it); nothing was removed.", DateTime.UtcNow);
                _scanned[lib.Id] = DateTime.UtcNow;   // tried again at its next interval, not every minute
                continue;
            }
            _status[lib.Id] = new("scanning", "Scanning…", DateTime.UtcNow);
            try
            {
                var (added, updated, removed, failed) = await ScanLibraryAsync(lib, ct);
                log.LogInformation("Library {Name}: {Added} added, {Updated} updated, {Removed} removed, {Failed} unreadable", lib.Name, added, updated, removed, failed);
                var result = $"{added} added, {updated} updated, {removed} removed, {failed} unreadable";
                summary.Append($"{lib.Name}: {result}. ");
                _status[lib.Id] = new(failed > 0 ? "warning" : "ok", result, DateTime.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _status[lib.Id] = new("error", "Scan failed: " + ex.Message, DateTime.UtcNow);
                throw;
            }
            finally { _scanned[lib.Id] = DateTime.UtcNow; }   // its interval counts from when this ends, however it ends
        }
        return summary.Length == 0 ? "No libraries configured" : summary.ToString().Trim();
    }

    /// <summary>
    /// A library with each of its kinds: its games (ROMs and disc images, by the game rules), then its media: audio for
    /// Music, videos for Shows and Movies (with both, an episode by its name or season folder, else a movie). A kind
    /// taken off the library takes what was filed under it away; files are filed again under the kind they are now.
    /// </summary>
    private async Task<(int Added, int Updated, int Removed, int Failed)> ScanLibraryAsync(LibraryInfo lib, CancellationToken ct)
    {
        int added = 0, updated = 0, removed = 0, failed = 0;
        if (lib.Has(LibraryKind.Games)) (added, updated, removed, failed) = await ScanGamesAsync(lib, ct);
        else
        {
            using var scope = scopes.CreateScope();
            removed += await scope.ServiceProvider.GetRequiredService<AppDbContext>().Games.Where(g => g.LibraryId == lib.Id).ExecuteDeleteAsync(ct);
        }
        if (lib.Kinds.Any(k => k != LibraryKind.Games))
        {
            var m = await ScanMediaAsync(lib, ct);
            added += m.Added; updated += m.Updated; removed += m.Removed; failed += m.Failed;
        }
        return (added, updated, removed, failed);
    }

    /// <summary>What a file in the library is filed as: null when none of its kinds takes it.</summary>
    public static MediaKind? KindOf(LibraryInfo lib, string relativePath)
    {
        if (MediaNameParser.IsAudio(relativePath)) return lib.Has(LibraryKind.Music) ? MediaKind.Track : null;
        if (!MediaNameParser.IsVideo(relativePath)) return null;
        bool shows = lib.Has(LibraryKind.Shows), movies = lib.Has(LibraryKind.Movies);
        if (!shows && !movies) return null;
        return shows && (!movies || MediaNameParser.LooksLikeEpisode(relativePath)) ? MediaKind.Episode : MediaKind.Movie;
    }

    private async Task<(int Added, int Updated, int Removed, int Failed)> ScanMediaAsync(LibraryInfo lib, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var root = Path.GetFullPath(lib.Path);

        var onDisk = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        var enumeration = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        // With Games too: a disc game's audio tracks (beside its .cue) aren't music
        var discFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*", enumeration))
        {
            if (lib.Has(LibraryKind.Games) && path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) discFolders.Add(Path.GetDirectoryName(path)!);
            if (KindOf(lib, path) is not null) candidates.Add(path);
        }
        foreach (var path in candidates)
        {
            if (MediaNameParser.IsAudio(path) && discFolders.Contains(Path.GetDirectoryName(path)!)) continue;
            var info = new FileInfo(path);
            // Release "sample" clips aren't the episode or movie
            if (MediaNameParser.IsVideo(path) && info.Name.Contains("sample", StringComparison.OrdinalIgnoreCase) && info.Length < 200L * 1024 * 1024) continue;
            onDisk[Path.GetRelativePath(root, path).Replace('\\', '/')] = info;
        }

        var known = await db.MediaFiles.Where(f => f.LibraryId == lib.Id).ToDictionaryAsync(f => f.RelativePath, StringComparer.Ordinal, ct);
        var toProbe = onDisk.Where(kv => !known.TryGetValue(kv.Key, out var f) ||
                                         f.Size != kv.Value.Length || f.ModifiedUtc != kv.Value.LastWriteTimeUtc || f.ProbeError is not null)
                            .ToList();

        // Probing reads the start of every file, slow over a network share; a few at a time
        var probes = new Dictionary<string, (string? Json, string? Error)>();
        int read = 0;
        Progress = toProbe.Count == 0 ? $"{lib.Name}: {onDisk.Count} files, none new or changed" : $"{lib.Name}: 0 of {toProbe.Count} files read";
        await Parallel.ForEachAsync(toProbe, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct }, async (kv, token) =>
        {
            var result = await ffmpeg.ProbeAsync(kv.Value.FullName, token);
            lock (probes) probes[kv.Key] = result;
            Progress = $"{lib.Name}: {Interlocked.Increment(ref read)} of {toProbe.Count} files read";
        });
        if (toProbe.Count > 0) Progress = $"{lib.Name}: saving…";

        int added = 0, updated = 0, failed = 0;
        foreach (var (rel, info) in toProbe)
        {
            var (json, error) = probes[rel];
            var isNew = !known.TryGetValue(rel, out var file);
            // Recently added: found now, unless this is the library's first scan, where the file's own time says more
            file ??= new MediaFile { LibraryId = lib.Id, RelativePath = rel,
                AddedUtc = known.Count == 0 && info.LastWriteTimeUtc < DateTime.UtcNow ? info.LastWriteTimeUtc : DateTime.UtcNow };
            file.Size = info.Length;
            file.ModifiedUtc = info.LastWriteTimeUtc;
            file.ScannedUtc = DateTime.UtcNow;
            file.Missing = false;
            file.ProbeError = error;
            if (json is not null)
            {
                file.ProbeJson = json;
                var probe = ProbeResult.Parse(json);
                file.DurationSeconds = probe.DurationSeconds;
                file.Container = probe.FormatName;
                file.VideoCodec = probe.Video?.Codec ?? string.Empty;
                file.Width = probe.Video?.Width ?? 0;
                file.Height = probe.Video?.Height ?? 0;
            }
            else failed++;

            await FileAsync(db, lib, file, ct);

            if (isNew) { db.MediaFiles.Add(file); added++; } else updated++;
            await db.SaveChangesAsync(ct);   // per file, so the shows and movies it created are found by the next
        }

        // Files the library's kinds now take as something else (a kind added or taken off: a Shows library given
        // Movies) are filed again as that, and episodes filed before the parser knew better (e.g. a show's other series,
        // "UK - Season 01", once merged into its own seasons) under their season; the file isn't read again
        {
            var seasons = await db.Seasons.Where(s => s.Show!.LibraryId == lib.Id).ToDictionaryAsync(s => s.Id, ct);
            var probed = toProbe.Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var file in known.Values.Where(f => onDisk.ContainsKey(f.RelativePath) && !probed.Contains(f.RelativePath)))
            {
                var kind = KindOf(lib, file.RelativePath);
                if (kind == file.Kind)
                {
                    if (kind != MediaKind.Episode) continue;
                    var ep = MediaNameParser.ParseEpisode(file.RelativePath);
                    if (ep is null || (file.SeasonId is { } sid && seasons.TryGetValue(sid, out var s) && s.Series == ep.Series && s.Number == ep.Season))
                        continue;
                }
                await FileAsync(db, lib, file, ct);
                await db.SaveChangesAsync(ct);
                updated++;
            }
        }

        var gone = known.Values.Where(f => !onDisk.ContainsKey(f.RelativePath)).ToList();
        db.MediaFiles.RemoveRange(gone);
        await db.SaveChangesAsync(ct);

        // Shows, seasons and movies left without any file
        await db.Seasons.Where(s => s.Show!.LibraryId == lib.Id && !db.MediaFiles.Any(f => f.SeasonId == s.Id)).ExecuteDeleteAsync(ct);
        await db.Shows.Where(s => s.LibraryId == lib.Id && !db.MediaFiles.Any(f => f.ShowId == s.Id)).ExecuteDeleteAsync(ct);
        await db.Movies.Where(m => m.LibraryId == lib.Id && !db.MediaFiles.Any(f => f.MovieId == m.Id)).ExecuteDeleteAsync(ct);
        await db.Albums.Where(a => a.LibraryId == lib.Id && !db.MediaFiles.Any(f => f.AlbumId == a.Id)).ExecuteDeleteAsync(ct);
        await db.Artists.Where(a => a.LibraryId == lib.Id && !db.Albums.Any(x => x.ArtistId == a.Id)).ExecuteDeleteAsync(ct);
        return (added, updated, gone.Count, failed);
    }

    /// <summary>
    /// Files a music track under its album and the album's artist, from its tags, else its folders and name. An album
    /// is the tracks in one folder with the same album tag. Without an album artist tag, the album's artist is its
    /// tracks' artist, or "Various Artists" once they differ.
    /// </summary>
    public static async Task FileTrackAsync(AppDbContext db, LibraryInfo lib, MediaFile file, CancellationToken ct)
    {
        file.Kind = MediaKind.Track;
        var fromPath = MediaNameParser.ParseTrack(file.RelativePath);
        var probe = string.IsNullOrEmpty(file.ProbeJson) ? new ProbeResult() : ProbeResult.Parse(file.ProbeJson);

        var trackArtist = probe.Tag("artist") ?? fromPath.Artist;
        // Sure of the album's artist from an album artist tag, or from Artist/Album folders on an untagged file
        var (albumArtist, sure) = probe.Tag("album_artist", "albumartist", "album artist") is { } aa ? (aa, true)
            : probe.Tag("artist") is { } a ? (a, false)
            : fromPath.Artist is { } fa ? (fa, true)
            : ("Unknown artist", false);
        var albumTitle = probe.Tag("album") ?? fromPath.Album ?? "Unknown album";
        var groupKey = $"{fromPath.Folder}|{albumTitle.ToLowerInvariant()}";

        var album = await db.Albums.FirstOrDefaultAsync(x => x.LibraryId == lib.Id && x.GroupKey == groupKey, ct);
        if (album is null)
        {
            album = new Album
            {
                LibraryId = lib.Id, GroupKey = groupKey, Folder = fromPath.Folder, Title = albumTitle,
                ArtistId = (await ArtistAsync(db, lib.Id, albumArtist, ct)).Id, ArtistFromAlbumTag = sure,
            };
            db.Albums.Add(album);
        }
        else if (sure && !album.ArtistFromAlbumTag)
        {
            album.ArtistId = (await ArtistAsync(db, lib.Id, albumArtist, ct)).Id;
            album.ArtistFromAlbumTag = true;
        }
        else if (!album.ArtistFromAlbumTag &&
                 !string.Equals(await db.Artists.Where(x => x.Id == album.ArtistId).Select(x => x.Name).FirstAsync(ct), albumArtist, StringComparison.OrdinalIgnoreCase))
        {
            album.ArtistId = (await ArtistAsync(db, lib.Id, Artist.Various, ct)).Id;
        }
        album.Year ??= Year(probe.Tag("date", "year", "originaldate"));
        await db.SaveChangesAsync(ct);

        file.AlbumId = album.Id;
        file.TrackArtist = trackArtist;
        file.Genre = Mixes.MixBuilder.GenreOf(probe);
        file.DiscNumber = LeadingNumber(probe.Tag("disc", "discnumber")) ?? fromPath.Disc;
        file.TrackNumber = LeadingNumber(probe.Tag("track", "tracknumber")) ?? fromPath.Track;
        file.Title = probe.Tag("title") ?? fromPath.Title;
        file.ShowId = null;
        file.SeasonId = null;
        file.MovieId = null;
    }

    private static async Task<Artist> ArtistAsync(AppDbContext db, int libraryId, string name, CancellationToken ct)
    {
        var artist = await db.Artists.FirstOrDefaultAsync(a => a.LibraryId == libraryId && a.Name == name, ct);
        if (artist is not null) return artist;
        artist = new Artist { LibraryId = libraryId, Name = name };
        db.Artists.Add(artist);
        await db.SaveChangesAsync(ct);
        return artist;
    }

    /// <summary>"3/12" → 3, "03" → 3; null when it doesn't start with a number.</summary>
    internal static int? LeadingNumber(string? tag)
    {
        var digits = new string((tag ?? "").TrimStart().TakeWhile(char.IsAsciiDigit).ToArray());
        return digits.Length is > 0 and <= 4 && int.TryParse(digits, out var n) && n > 0 ? n : null;
    }

    /// <summary>The year in a date tag: "1969", "1969-09-26", "2003-01-01T00:00:00Z".</summary>
    internal static int? Year(string? tag) =>
        tag is { Length: >= 4 } && int.TryParse(tag[..4], out var y) && y is > 1000 and < 3000 ? y : null;

    /// <summary>Files a file under what the library's kinds take it as (see <see cref="KindOf"/>).</summary>
    private static Task FileAsync(AppDbContext db, LibraryInfo lib, MediaFile file, CancellationToken ct) => KindOf(lib, file.RelativePath) switch
    {
        MediaKind.Track => FileTrackAsync(db, lib, file, ct),
        MediaKind.Episode => FileEpisodeAsync(db, lib, file, ct),
        _ => FileMovieAsync(db, lib, file, ct),
    };

    public static async Task FileEpisodeAsync(AppDbContext db, LibraryInfo lib, MediaFile file, CancellationToken ct)
    {
        file.Kind = MediaKind.Episode;
        var ep = MediaNameParser.ParseEpisode(file.RelativePath);
        if (ep is null)
        {
            // A video directly in the Shows folder: its own one-episode show
            ep = new EpisodeInfo(MediaNameParser.CleanTitle(Path.GetFileNameWithoutExtension(file.RelativePath)), 1, null,
                MediaNameParser.CleanTitle(Path.GetFileNameWithoutExtension(file.RelativePath)));
        }
        var folder = file.RelativePath.Split('/')[0];
        var show = await db.Shows.FirstOrDefaultAsync(s => s.LibraryId == lib.Id && s.Folder == folder, ct);
        if (show is null)
        {
            show = new Show { LibraryId = lib.Id, Folder = folder, Title = MediaNameParser.CleanTitle(ep.Show) };
            db.Shows.Add(show);
            await db.SaveChangesAsync(ct);
        }
        var season = await db.Seasons.FirstOrDefaultAsync(s => s.ShowId == show.Id && s.Series == ep.Series && s.Number == ep.Season, ct);
        if (season is null)
        {
            season = new Season { ShowId = show.Id, Number = ep.Season, Series = ep.Series, Title = Season.TitleFor(ep.Series, ep.Season) };
            db.Seasons.Add(season);
            await db.SaveChangesAsync(ct);
        }
        file.ShowId = show.Id;
        file.SeasonId = season.Id;
        file.EpisodeNumber = ep.Episode;
        file.Title = ep.Title;
        file.MovieId = null;
        file.AlbumId = null;
    }

    private static async Task FileMovieAsync(AppDbContext db, LibraryInfo lib, MediaFile file, CancellationToken ct)
    {
        file.Kind = MediaKind.Movie;
        var mv = MediaNameParser.ParseMovie(file.RelativePath);
        var movie = await db.Movies.FirstOrDefaultAsync(m => m.LibraryId == lib.Id && m.GroupKey == mv.GroupKey, ct);
        if (movie is null)
        {
            movie = new Movie { LibraryId = lib.Id, GroupKey = mv.GroupKey, Title = mv.Title, Year = mv.Year };
            db.Movies.Add(movie);
            await db.SaveChangesAsync(ct);
        }
        file.MovieId = movie.Id;
        file.PartNumber = mv.Part;
        file.Title = mv.Title;
        file.ShowId = null;
        file.SeasonId = null;
        file.AlbumId = null;
    }
}

/// <param name="State">ok, warning (some files unreadable), scanning, unavailable (folder missing) or error.</param>
public sealed record LibraryScanStatus(string State, string Message, DateTime Utc);

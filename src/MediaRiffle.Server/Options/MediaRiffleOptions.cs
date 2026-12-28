namespace MediaRiffle.Server.Options;

public enum LibraryKind { Shows, Movies, Music, Games }

/// <summary>
/// A folder of media: a "Shows" library holds Show/Season NN/episode files, a "Movies" library holds movie files, a
/// "Music" library holds Artist/Album/track files (read from their tags when they have them), a "Games" library holds
/// game files for the browser's emulator, in folders named for their systems where the extension doesn't say.
/// </summary>
public sealed class LibraryOptions
{
    /// <summary>Shown in the UI and used in URLs; must be unique.</summary>
    public string Name { get; set; } = string.Empty;
    public LibraryKind Kind { get; set; }
    /// <summary>Absolute folder path. Only files under it are ever read or streamed.</summary>
    public string Path { get; set; } = string.Empty;
}

/// <summary>The video encoder used when a file has to be transcoded.</summary>
public enum VideoEncoder { Libx264, Nvenc, Qsv, Vaapi }

public sealed class TranscodingOptions
{
    /// <summary>Folder of the ffmpeg and ffprobe executables, or empty to find them on PATH.</summary>
    public string FfmpegFolder { get; set; } = string.Empty;
    public VideoEncoder Encoder { get; set; } = VideoEncoder.Libx264;
    /// <summary>For Vaapi: the render device, e.g. /dev/dri/renderD128.</summary>
    public string VaapiDevice { get; set; } = "/dev/dri/renderD128";
    /// <summary>
    /// Transcoded video is scaled down to at most this height. 2160 allows 4K transcodes (raise MaxVideoKbps to about
    /// 25000 with it), which want a hardware encoder.
    /// </summary>
    public int MaxHeight { get; set; } = 1080;
    /// <summary>
    /// HDR video (HDR10, HLG) converted to ordinary H.264 is tone-mapped, so it isn't washed out. Needs an ffmpeg with
    /// the zscale filter (libzimg), as most builds have; costs CPU time.
    /// </summary>
    public bool ToneMapHdr { get; set; } = true;
    /// <summary>
    /// Tone-map HDR with libplacebo when this ffmpeg has it and a Vulkan GPU works (checked at start): better HDR10, and
    /// Dolby Vision's metadata applied, which Dolby Vision 5 needs to look right. Off: zscale (with ToneMapHdr).
    /// </summary>
    public bool UseLibplacebo { get; set; } = true;
    /// <summary>
    /// With a GPU encoder (Qsv, Vaapi, Nvenc): decode on that GPU too, and scale and tone-map HDR there, so the picture
    /// never leaves it (several times faster than decoding 4K on the CPU). Only for what the GPU was found to decode at
    /// start; burned-in subtitles and Dolby Vision 5 still decode on the CPU, as does a stream the GPU fails on.
    /// </summary>
    public bool HardwareDecoding { get; set; } = true;
    /// <summary>Peak video bitrate of a transcode, in kbit/s.</summary>
    public int MaxVideoKbps { get; set; } = 10000;
    /// <summary>Streams transcoding or remuxing at once, across all users; more are refused until one ends.</summary>
    public int MaxSessions { get; set; } = 4;
    public int MaxSessionsPerUser { get; set; } = 2;
    /// <summary>Length of each HLS segment, in seconds.</summary>
    public int SegmentSeconds { get; set; } = 4;
    /// <summary>A stream nobody has fetched from for this long is stopped and its files deleted.</summary>
    public int IdleTimeoutSeconds { get; set; } = 90;
    /// <summary>
    /// Free space, in GB, kept on the disk the streams are written to. A remux copies the whole file as fast as it
    /// reads it, so a long one can fill a small disk (and the database on it stops working). Below this, the stream
    /// using the most space is stopped, and no new one starts. 0 turns the check off.
    /// </summary>
    public double MinFreeGB { get; set; } = 3;
}

/// <summary>
/// Sign-in with Google (OpenID Connect), for accounts that have linked a Google account. Off unless both are set;
/// they come from an OAuth client of type "Web application" in the Google Cloud console.
/// </summary>
public sealed class GoogleOptions
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    public bool Enabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>Two-step verification (a passkey or an authenticator app's code) for the Admin section.</summary>
public sealed class AdminMfaOptions
{
    /// <summary>
    /// Admin asks for a passkey or a code first (and has an admin without either set one up). Turn off only to get back
    /// in when the only admin has lost every way to verify; another admin can instead reset it under Admin → Users.
    /// </summary>
    public bool Required { get; set; } = true;
    /// <summary>How long a check lasts before Admin asks again, in hours.</summary>
    public int Hours { get; set; } = 12;
}

/// <summary>Admin → Updates: where to look for new releases, and how often.</summary>
public sealed class UpdatesOptions
{
    /// <summary>GitLab (the project) or GitHub (its mirror): the same releases, and where the updater downloads from.</summary>
    public Updates.UpdateSource Source { get; set; } = Updates.UpdateSource.GitLab;
    /// <summary>Offer pre-releases (1.2.0-rc.1) too.</summary>
    public bool Prereleases { get; set; }
    /// <summary>How often to look for a new release, in hours; 0 only when an admin asks (Admin → Updates → Check now).</summary>
    public int CheckHours { get; set; } = 12;
}

public sealed class GamesOptions
{
    /// <summary>
    /// Box art for games without a picture beside them, from the libretro-thumbnails project
    /// (thumbnails.libretro.com), matched by name and kept in the data folder (gameart/) once fetched.
    /// </summary>
    public bool BoxArt { get; set; } = true;

    /// <summary>
    /// How much space each user's game saves and save states may take, in MB (the data folder's gamesaves/); 0 for no
    /// limit. A save or state that would go over it is refused, with how much is used.
    /// </summary>
    public int SpacePerUserMB { get; set; }

    /// <summary>How many save states each user keeps of a game, the oldest going as new ones come; 0 for all of them.</summary>
    public int StatesPerGame { get; set; }
}

public sealed class MediaRiffleOptions
{
    public const string Section = "MediaRiffle";

    public UpdatesOptions Updates { get; set; } = new();

    public GamesOptions Games { get; set; } = new();

    public AdminMfaOptions AdminMfa { get; set; } = new();

    public List<LibraryOptions> Libraries { get; set; } = new();
    public TranscodingOptions Transcoding { get; set; } = new();
    public GoogleOptions Google { get; set; } = new();

    /// <summary>
    /// Where the database, keys, thumbnails and transcodes live. Defaults to /var/lib/mediariffle on Linux and
    /// %ProgramData%\MediaRiffle on Windows; the service account needs read/write access to it.
    /// </summary>
    public string DataDirectory { get; set; } = string.Empty;

    /// <summary>How often the libraries are rescanned for new or changed files, in minutes (0 = only at start and on request).</summary>
    public int ScanIntervalMinutes { get; set; } = 60;

    /// <summary>
    /// Extract files' subtitle tracks ahead of time, in the background while nothing is streaming (newest files first),
    /// so turning one on is instant: getting a track out reads the whole file, minutes for a 4K disc rip. Off: only
    /// the first time a track is turned on (PGS ones show five minutes at a time until then).
    /// </summary>
    public bool PrepareSubtitles { get; set; } = true;

    /// <summary>The most the kept subtitle tracks may take, in GB (the least recently used go first; preparing stops there).</summary>
    public double SubtitleCacheGB { get; set; } = 5;

    /// <summary>
    /// Proxies trusted to set X-Forwarded-For/-Proto (e.g. nginx on 127.0.0.1). Needed behind a reverse proxy so
    /// rate limiting sees the real client and secure cookies know the request was HTTPS.
    /// </summary>
    public List<string> TrustedProxies { get; set; } = new() { "127.0.0.1", "::1" };

    /// <summary>
    /// How many proxies sit in front of the app: 1 for nginx or Apache alone, 2 for HAProxy → Apache. Each
    /// one's address must be in <see cref="TrustedProxies"/>.
    /// </summary>
    public int ForwardLimit { get; set; } = 1;

    public string ResolvedDataDirectory => string.IsNullOrWhiteSpace(DataDirectory)
        ? (OperatingSystem.IsWindows()
            ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MediaRiffle")
            : "/var/lib/mediariffle")
        : DataDirectory;

    public string TranscodeDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "transcode");
    public string ImageDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "images");
    /// <summary>Users' own profile pictures.</summary>
    public string AvatarDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "avatars");
    /// <summary>Music converted for browsers that can't play the file itself (kept, oldest dropped past a size).</summary>
    public string AudioDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "audio");
    public string KeysDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "keys");
    /// <summary>Box art fetched for games (libretro-thumbnails), kept for good: by system, then the name it was found under.</summary>
    public string GameArtDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "gameart");
    /// <summary>The browser emulator (EmulatorJS and its cores) and the BIOS files an admin added: never shipped with MediaRiffle.</summary>
    public string EmulatorDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "emulatorjs");
    /// <summary>Users' game saves and save states, a folder each.</summary>
    public string GameSaveDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "gamesaves");
    /// <summary>Plugins an admin added, and the files added for them (Admin → Plugins).</summary>
    public string PluginDirectory => System.IO.Path.Combine(ResolvedDataDirectory, "plugins");
    public string DatabasePath => System.IO.Path.Combine(ResolvedDataDirectory, "mediariffle.db");
}

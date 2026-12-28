using Microsoft.AspNetCore.Identity;

namespace MediaRiffle.Server.Data;

public sealed class AppUser : IdentityUser
{
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>The best quality this user may stream (a Quality.Ladder id), or null for no limit.</summary>
    public string? MaxQuality { get; set; }
    /// <summary>
    /// How the user likes Auto to pick (their own choice, within <see cref="MaxQuality"/>): "high", "medium", "low", or
    /// null for by the connection. See Media.Quality.Preferences.
    /// </summary>
    public string? PreferredQuality { get; set; }
    /// <summary>The order of the home page's sections, hidden ones marked (see Media.HomeLayout); null for the default.</summary>
    public string? HomeLayout { get; set; }
    /// <summary>
    /// The language to turn subtitles on in when a video starts and has a track in it (a Media.Languages id: "en"), or
    /// null for off.
    /// </summary>
    public string? SubtitleLanguage { get; set; }
    /// <summary>
    /// The language to start a video in when it has an audio track in it and its default is another (a Media.Languages
    /// id: "en"), or null for each file's own default.
    /// </summary>
    public string? AudioLanguage { get; set; }
    /// <summary>
    /// An authenticator app is set up (its key is Identity's authenticator key). Not Identity's TwoFactorEnabled, which
    /// would make every sign-in ask for a code: two-step verification guards Admin, not signing in.
    /// </summary>
    public bool AuthenticatorEnabled { get; set; }
    /// <summary>
    /// A PIN others on a shared device must enter to switch into this account (Switch user), hashed like a password;
    /// null for none.
    /// </summary>
    public string? SwitchPinHash { get; set; }
    /// <summary>
    /// The picture beside the user's name: "emoji:    public string? SwitchPinHash { get; set; }lt;n    public string? SwitchPinHash { get; set; }gt;" (one of the built-in ones), "photo:    public string? SwitchPinHash { get; set; }lt;version    public string? SwitchPinHash { get; set; }gt;" (their own, in the
    /// data folder's avatars), or null for the built-in one their id picks. See Security.Avatars.
    /// </summary>
    public string? Avatar { get; set; }
}

/// <summary>A one-time invitation to create an account. Only the token's SHA-256 is stored.</summary>
public sealed class Invite
{
    public int Id { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string CreatedByUserId { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime? UsedUtc { get; set; }
}

/// <summary>
/// A TV, console or other app signed in to an account with a code (Profile → Linked devices) instead of a browser
/// cookie. It sends its token as <c>Authorization: Bearer …</c>; only the token's SHA-256 is stored, as with invites.
/// See Security.DeviceTokens.
/// </summary>
public sealed class LinkedDevice
{
    public const int MaxName = 40;
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    /// <summary>What the device calls itself ("Xbox 360"), shown when linking it and under Linked devices.</summary>
    public string Name { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;
    public string? LastAddress { get; set; }
}

/// <summary>
/// A folder of media, added and changed by admins (Admin → Libraries). Like MediaLibraryManager's monitored folders:
/// a comma-separated list of tags applies to everything in it, and the tags are the categories viewers browse and
/// shuffle by.
/// </summary>
public sealed class MediaLibrary
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>The first of its <see cref="KindList"/> (what a library had before it could have several).</summary>
    public Options.LibraryKind Kind { get; set; }
    /// <summary>
    /// What the folder holds, comma-separated ("Shows, Movies"): a scan files each file under the one it is (see
    /// LibraryScanner). Null for <see cref="Kind"/> alone.
    /// </summary>
    public string? Kinds { get; set; }
    /// <summary>Absolute folder: a local path, a mount point, or a UNC path on Windows.</summary>
    public string Path { get; set; } = string.Empty;
    /// <summary>Comma-separated, e.g. "Cartoons, Kids". See <see cref="TagList"/>.</summary>
    public string? Tags { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>How often it's rescanned, in minutes (0: only at start and when asked); null for the server's ScanIntervalMinutes.</summary>
    public int? ScanIntervalMinutes { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public IReadOnlyList<string> TagList => ParseTags(Tags);

    /// <summary>Its kinds, in their order (Shows, Movies, Music, Games); at least <see cref="Kind"/>.</summary>
    public IReadOnlyList<Options.LibraryKind> KindList
    {
        get
        {
            var kinds = (Kinds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(k => Enum.TryParse<Options.LibraryKind>(k, true, out var kind) ? kind : (Options.LibraryKind?)null)
                .OfType<Options.LibraryKind>().ToList();
            return kinds.Count == 0 ? [Kind] : kinds.Distinct().Order().ToArray();
        }
    }

    /// <summary>Sets the kinds (one at least): <see cref="Kind"/> the first, <see cref="Kinds"/> all of them.</summary>
    public void SetKinds(IEnumerable<Options.LibraryKind> kinds)
    {
        var list = kinds.Distinct().Order().ToList();
        Kind = list[0];
        Kinds = list.Count == 1 ? null : string.Join(", ", list);
    }

    public static IReadOnlyList<string> ParseTags(string? raw) =>
        raw is null ? [] : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Trimmed, without duplicates (ignoring case), joined with ", "; null when there are none.</summary>
    public static string? NormalizeTags(string? raw)
    {
        var tags = ParseTags(raw);
        return tags.Count == 0 ? null : string.Join(", ", tags);
    }
}

public sealed class Show
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>The show's folder, relative to the library.</summary>
    public string Folder { get; set; } = string.Empty;
    public List<Season> Seasons { get; set; } = new();
}

public sealed class Season
{
    public int Id { get; set; }
    public int ShowId { get; set; }
    public Show? Show { get; set; }
    /// <summary>0 for specials or a folder without a season number.</summary>
    public int Number { get; set; }
    /// <summary>Another series of the show ("UK", "All Stars": a spin-off or a version abroad), or "" for the show's own.</summary>
    public string Series { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>"Season 2", "Specials", "UK · Season 2".</summary>
    public static string TitleFor(string series, int number)
    {
        var season = number == 0 ? "Specials" : $"Season {number}";
        return series.Length == 0 ? season : $"{series} · {season}";
    }
}

public sealed class Movie
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int? Year { get; set; }
    /// <summary>A key that groups the parts of one movie (cd1, cd2, …): its folder, or its file name without the part.</summary>
    public string GroupKey { get; set; } = string.Empty;
    public List<MediaFile> Parts { get; set; } = new();
}

/// <summary>An artist in a Music library: an album's artist ("Various Artists" for a compilation).</summary>
public sealed class Artist
{
    public const string Various = "Various Artists";

    public int Id { get; set; }
    public int LibraryId { get; set; }
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// An album in a Music library: the tracks in one folder with the same album tag (or, untagged, the folder itself).
/// </summary>
public sealed class Album
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public int ArtistId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int? Year { get; set; }
    /// <summary>Groups its tracks: the folder, and the album tag lowercased ("Rock/Abbey Road|abbey road").</summary>
    public string GroupKey { get; set; } = string.Empty;
    /// <summary>The folder its tracks are in, relative to the library, for its cover art.</summary>
    public string Folder { get; set; } = string.Empty;
    /// <summary>Its artist came from album artist tags (or folders), not guessed from the first track's artist.</summary>
    public bool ArtistFromAlbumTag { get; set; }
}

public enum MediaKind { Episode, Movie, Track }

/// <summary>One video file in a library, with what ffprobe found in it.</summary>
public sealed class MediaFile
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    /// <summary>Path relative to the library folder, with '/' separators.</summary>
    public string RelativePath { get; set; } = string.Empty;
    public MediaKind Kind { get; set; }

    public int? ShowId { get; set; }
    public int? SeasonId { get; set; }
    public int? EpisodeNumber { get; set; }
    public int? MovieId { get; set; }
    public int PartNumber { get; set; } = 1;

    /// <summary>A music track's album, disc and track number, and its own artist (on a compilation, not the album's).</summary>
    public int? AlbumId { get; set; }
    public int? DiscNumber { get; set; }
    public int? TrackNumber { get; set; }
    public string? TrackArtist { get; set; }
    /// <summary>A track's genre tag, "" when it has none; null when it was scanned before genres were kept (see Mixes.MixBuilder).</summary>
    public string? Genre { get; set; }

    public string Title { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTime ModifiedUtc { get; set; }

    public double DurationSeconds { get; set; }
    public string Container { get; set; } = string.Empty;
    public string VideoCodec { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>ffprobe's JSON for the file, parsed again when playing (streams, languages, dispositions).</summary>
    public string ProbeJson { get; set; } = string.Empty;
    /// <summary>Set when ffprobe couldn't read the file; it is listed but not playable.</summary>
    public string? ProbeError { get; set; }
    public DateTime ScannedUtc { get; set; }
    /// <summary>
    /// When it came into the library, for Recently added: when a scan first found it, or (found by the library's first
    /// scan, when everything is new at once) the file's own time.
    /// </summary>
    public DateTime AddedUtc { get; set; }
    /// <summary>The file was gone at the last scan.</summary>
    public bool Missing { get; set; }
}

/// <summary>
/// One game in a Games library, played in the browser's emulator: a ROM (or a zip of one), or a disc game's .cue or
/// .m3u, whose tracks and discs go with it. Kept apart from <see cref="MediaFile"/>: nothing here is probed or streamed.
/// </summary>
public sealed class Game
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    /// <summary>Relative to the library root, with forward slashes.</summary>
    public string RelativePath { get; set; } = string.Empty;
    /// <summary>Library.GameSystems' id for its system, e.g. "snes".</summary>
    public string System { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    /// <summary>A picture found beside it (box art), relative to the library; null when there's none.</summary>
    public string? ImagePath { get; set; }
    /// <summary>
    /// The libretro-thumbnails name its box art was found under (kept in the data folder's gameart/, see
    /// Games.GameArt); null when none was found, or it hasn't been looked for (<see cref="ArtCheckedUtc"/> null).
    /// </summary>
    public string? ArtName { get; set; }
    public DateTime? ArtCheckedUtc { get; set; }
    /// <summary>With a disc game's tracks or discs.</summary>
    public long Size { get; set; }
    public DateTime ModifiedUtc { get; set; }
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A user's playing of one game: its in-game save (the cartridge's battery save, the memory card: a file under the data
/// folder's gamesaves/), kept on the server so it follows them from device to device. Goes by the game's system and
/// file name rather than its library entry, so it stays when the game is moved or its library scanned again.
/// </summary>
public sealed class GamePlay
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string System { get; set; } = string.Empty;
    /// <summary>The game's file name (without its folders).</summary>
    public string FileName { get; set; } = string.Empty;
    public DateTime LastPlayedUtc { get; set; }
    public long SaveSize { get; set; }
    public DateTime? SaveUtc { get; set; }
    /// <summary>FNV-1a of the save, which the game page compares with the one in its browser; null when there's none.</summary>
    public string? SaveHash { get; set; }
    /// <summary>Taken off Continue playing (its ×); playing it again puts it back.</summary>
    public bool LeftContinue { get; set; }
}

/// <summary>
/// A save state a user made of a game (the emulator's Save State), with the screenshot taken with it: files beside the
/// play's save (state-{Id}, state-{Id}.pic).
/// </summary>
public sealed class GameSaveState
{
    public int Id { get; set; }
    public int PlayId { get; set; }
    public DateTime CreatedUtc { get; set; }
    public long Size { get; set; }
    /// <summary>The screenshot's type (image/png, image/jpeg, image/webp); null when there's none.</summary>
    public string? PictureType { get; set; }
    public long PictureSize { get; set; }
}

/// <summary>
/// How a user's controller is mapped to one system's buttons in the emulator: the same letters as the console's
/// (EmulatorJS's own mapping: an Xbox A presses A), the same places (the bottom button presses the console's bottom
/// one), or their own mapping from the emulator's Controls menu. Kept here, so it follows them to every game of the
/// system and every device.
/// </summary>
public sealed class GameControls
{
    public string UserId { get; set; } = string.Empty;
    /// <summary>Library.GameSystems' id.</summary>
    public string System { get; set; } = string.Empty;
    /// <summary>"letter", "position" or "custom".</summary>
    public string Layout { get; set; } = "letter";
    /// <summary>For "custom": EmulatorJS's controls (players 0-3, its button numbers), as JSON.</summary>
    public string? Mapping { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>
/// A user's own tag on a show, a movie, an artist, an album, a single track or a game (exactly one of the ids):
/// everything a user tagged the same way is one of their lists, as the admins' library tags are everyone's categories;
/// a list of tracks is a playlist. Favorites is the list named <see cref="Favorites"/>. Goes with what it tags, and with
/// the user.
/// </summary>
public sealed class UserTag : IListEntry
{
    public const string Favorites = "Favorites";
    public const int MaxLength = 50;

    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public int? ShowId { get; set; }
    public int? MovieId { get; set; }
    public int? ArtistId { get; set; }
    public int? AlbumId { get; set; }
    /// <summary>A single track (music only; an episode is listed with its show).</summary>
    public int? MediaFileId { get; set; }
    public int? GameId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Something a user doesn't want to see: a show, a movie, an artist, an album, or one episode or track (exactly one of
/// the ids). It's still listed, greyed out, but left out of Play all, Shuffle, Continue watching and the next episode.
/// Only that user is affected.
/// </summary>
public sealed class HiddenItem
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int? ShowId { get; set; }
    public int? MovieId { get; set; }
    public int? ArtistId { get; set; }
    public int? AlbumId { get; set; }
    public int? MediaFileId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Where a user stopped in a file.</summary>
public sealed class PlaybackProgress
{
    public string UserId { get; set; } = string.Empty;
    public int MediaFileId { get; set; }
    public double PositionSeconds { get; set; }
    public bool Finished { get; set; }
    /// <summary>Taken off Continue watching (its ×); playing it again puts it back. The place is kept either way.</summary>
    public bool LeftContinue { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>
/// How a user has played one song: what its rating and Smart shuffle go by (see Library.SmartShuffle). Goes with the
/// user, and with the file.
/// </summary>
public sealed class TrackStats
{
    public string UserId { get; set; } = string.Empty;
    public int MediaFileId { get; set; }
    /// <summary>Times it played to (nearly) the end.</summary>
    public int Plays { get; set; }
    /// <summary>Times the user went on to the next one before that.</summary>
    public int Skips { get; set; }
    /// <summary>How much of it was played each of those times (0-1), added up.</summary>
    public double CompletionSum { get; set; }
    public DateTime LastPlayedUtc { get; set; }
}

public enum RequestKind { Movie, Show, Music, Other }

/// <summary>
/// Something a user would like added to the library (Requests): what it is, and anything that helps find or buy it.
/// An admin ticks it off once it's in. Goes with the user who asked.
/// </summary>
public sealed class MediaRequest
{
    public const int MaxTitle = 200;
    public const int MaxNotes = 1000;
    public const int MaxLink = 500;

    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int? Year { get; set; }
    public RequestKind Kind { get; set; }
    /// <summary>Edition, format, season, where it was seen: whatever helps.</summary>
    public string? Notes { get; set; }
    /// <summary>A web page for it (a store, IMDb, a listing): http or https only.</summary>
    public string? Link { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>When an admin ticked it off (it's in the library, or can't be had); null while it's wanted.</summary>
    public DateTime? DoneUtc { get; set; }
}

/// <summary>A setting an admin changes in the browser, by name, as JSON.</summary>
public sealed class ServerSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

/// <summary>Something a list or category holds: exactly one of these ids is set.</summary>
public interface ITagged
{
    int? ShowId { get; }
    int? MovieId { get; }
    int? ArtistId { get; }
    int? AlbumId { get; }
    int? MediaFileId { get; }
    int? GameId { get; }
}

/// <summary>An entry of a list or category: its name, and when it was put on (a list's songs play in that order).</summary>
public interface IListEntry : ITagged
{
    string Tag { get; set; }
    DateTime CreatedUtc { get; set; }
}

/// <summary>
/// One entry of a category made from an admin's list (Make category on the list's page): everyone sees the category
/// beside the libraries' tags, and it holds what the list held. Like <see cref="UserTag"/> but nobody's: it goes with
/// what it tags, and is removed by an admin.
/// </summary>
public sealed class CategoryItem : IListEntry
{
    public int Id { get; set; }
    public string Tag { get; set; } = string.Empty;
    public int? ShowId { get; set; }
    public int? MovieId { get; set; }
    public int? ArtistId { get; set; }
    public int? AlbumId { get; set; }
    public int? MediaFileId { get; set; }
    public int? GameId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

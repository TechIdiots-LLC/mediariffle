using MediaRiffle.Server.Data;
using MediaRiffle.Server.Library;

namespace MediaRiffle.Server.Api;

/// <summary>What to play from: a category, one of the user's lists, a library, a show, an album or an artist; and only a tab's part of it.</summary>
public sealed record QueueScope(string? Tag = null, string? List = null, int? Library = null, int? Show = null, int? Album = null, int? Artist = null, string? Tab = null);

public static class QueueFiles
{
    /// <summary>
    /// The playable files of a scope in the enabled libraries, without what the user hid; everything when it names
    /// nothing.
    /// </summary>
    public static IQueryable<MediaFile> In(AppDbContext db, LibraryCatalog catalog, string userId, QueueScope scope)
    {
        var enabled = catalog.Enabled.Select(l => l.Id).ToHashSet();
        var q = HiddenEndpoints.NotHidden(db, userId, db.MediaFiles.Where(f => f.ProbeError == null && f.ProbeJson != ""));
        if (Tabs.Kinds(scope.Tab) is { } kinds) q = q.Where(f => kinds.Contains(f.Kind));
        if (scope.Show is { } sid) q = q.Where(f => f.ShowId == sid);
        else if (scope.Album is { } alid) q = q.Where(f => f.AlbumId == alid);
        else if (scope.Artist is { } arid) q = q.Where(f => db.Albums.Any(a => a.Id == f.AlbumId && a.ArtistId == arid));
        else if (scope.Library is { } lid) q = q.Where(f => f.LibraryId == lid);
        else if (scope.Tag?.Trim() is { Length: > 0 } tag)
        {
            // The tagged libraries' files, and what a category made from a list holds
            var ids = catalog.WithTag(tag);
            var made = db.CategoryItems.Where(c => c.Tag == tag);
            q = q.Where(f => ids.Contains(f.LibraryId)).Union(ListEndpoints.FilesIn(db, made, q));
        }
        else if (scope.List?.Trim() is { Length: > 0 } list)
            q = ListEndpoints.FilesIn(db, db.UserTags.Where(t => t.UserId == userId && t.Tag == list), q);
        return q.Where(f => enabled.Contains(f.LibraryId));
    }
}

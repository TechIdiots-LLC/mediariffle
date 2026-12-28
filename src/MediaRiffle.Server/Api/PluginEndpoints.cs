using MediaRiffle.Server.Games;
using MediaRiffle.Server.Plugins;
using MediaRiffle.Server.Security;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace MediaRiffle.Server.Api;

public sealed record PluginEnabledRequest(bool Enabled);

/// <summary>
/// Plugins (docs/plugins.md): the tiles for the tabs, Admin → Plugins (adding them, and the files they need), and
/// /plugins/&lt;id&gt;/, where a plugin's own files are, with what the admin added beside them.
/// </summary>
public static class PluginEndpoints
{
    private static readonly FileExtensionContentTypeProvider Types = new();

    static PluginEndpoints()
    {
        Types.Mappings[".mjs"] = "text/javascript";
        Types.Mappings[".opus"] = "audio/ogg";
        Types.Mappings[".flac"] = "audio/flac";
        Types.Mappings[".m4a"] = "audio/mp4";
    }

    public static void MapPluginEndpoints(this WebApplication app)
    {
        app.MapGet("/api/plugins", (PluginStore store) => store.All.Where(p => p.Enabled).Select(p => new
        {
            p.Manifest.Id, p.Manifest.Name, p.Manifest.Description, p.Manifest.Kind,
            url = Url(p.Manifest, p.Manifest.Entry),
            image = p.Manifest.Image is { } image ? Url(p.Manifest, image) : null,
            // Whether an admin has yet to add files it can't do without
            incomplete = p.Manifest.Files?.Groups.Any(g => PluginStore.Missing(g, store.Files(p.Manifest.Id, g)).Count > 0) ?? false,
        })).RequireAuthorization();

        // Its pages, scripts and the added files, for signed-in users: the added ones are the admin's own copies
        app.MapMethods("/plugins/{id}/{**path}", [HttpMethods.Get, HttpMethods.Head], (string id, string? path, HttpContext ctx, PluginStore store) =>
        {
            if (ctx.User.Identity?.IsAuthenticated != true)
                return ctx.Request.Headers.Accept.ToString().Contains("text/html") ? Results.Redirect("/#/login") : Results.Unauthorized();
            if (store.Get(id) is not { Enabled: true } plugin) return Results.NotFound();
            // Checked again on each use, so an update or another file applies at once
            ctx.Response.Headers.CacheControl = "private, no-cache";
            if (string.IsNullOrEmpty(path)) return Results.Redirect(Url(plugin.Manifest, plugin.Manifest.Entry));
            if (plugin.Manifest.Files is { } files && path == files.At + "/index.json") return Results.Json(store.Index(plugin));
            if (store.Find(plugin, path) is not { } found) return Results.NotFound();

            var type = Types.TryGetContentType(found.Path, out var known) ? known : "application/octet-stream";
            // An added file is data for the plugin, never a page or script of this site
            if (found.Added && !type.StartsWith("audio/") && type is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif")) type = "application/octet-stream";
            if (type.StartsWith("text/")) type += "; charset=utf-8";
            var info = new FileInfo(found.Path);
            var tag = new EntityTagHeaderValue($"\"{info.LastWriteTimeUtc.Ticks:x}-{info.Length:x}\"");
            return Results.File(found.Path, type, lastModified: info.LastWriteTimeUtc, entityTag: tag, enableRangeProcessing: true);
        });

        var admin = app.MapGroup("/api/admin/plugins").RequireAuthorization("Admin").AddEndpointFilter(Mfa.RequireForAdmin);

        admin.MapGet("", (PluginStore store) => store.All.Select(p => new
        {
            p.Manifest.Id, p.Manifest.Name, p.Manifest.Version, p.Manifest.Description, p.Enabled,
            url = Url(p.Manifest, p.Manifest.Entry),
            groups = (p.Manifest.Files?.Groups ?? []).Select(g =>
            {
                var files = store.Files(p.Manifest.Id, g);
                return new { g.Id, g.Name, g.Hint, g.Accept, files = files.Count, bytes = files.Sum(f => f.Size), missing = PluginStore.Missing(g, files), needed = g.Required.Count > 0 };
            }),
        }));

        // A plugin's zip: a new one, or another version of one that's there (its files stay)
        admin.MapPost("/upload", async (HttpContext ctx, PluginStore store, CancellationToken ct) =>
        {
            ctx.Features.Get<IHttpMaxRequestBodySizeFeature>()?.MaxRequestBodySize = PluginStore.MaxPackage;
            try
            {
                var added = await store.InstallAsync(ctx.Request.Body, ct);
                return Results.Ok(new { result = $"Added {added.Name} {added.Version}." });
            }
            catch (PackageException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        admin.MapPut("/{id}/enabled", async (string id, PluginEnabledRequest req, PluginStore store) =>
            await store.SetEnabledAsync(id, req.Enabled) ? Results.Ok() : Results.NotFound());

        admin.MapDelete("/{id}", async (string id, PluginStore store) => await store.RemoveAsync(id) ? Results.Ok() : Results.NotFound());

        // One file for a group; ?path= is its path in the folder the admin picked, of which the matching end is kept
        admin.MapPost("/{id}/files/{group}", async (string id, string group, string? path, HttpContext ctx, PluginStore store, CancellationToken ct) =>
        {
            if (Group(store, id, group) is not { } g) return Results.NotFound();
            ctx.Features.Get<IHttpMaxRequestBodySizeFeature>()?.MaxRequestBodySize = PluginStore.MaxFile;
            try { return Results.Ok(new { path = await store.AddFileAsync(id, g, path ?? "", ctx.Request.Body, ctx.Request.ContentLength, ct) }); }
            catch (PackageException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });

        admin.MapDelete("/{id}/files/{group}", (string id, string group, PluginStore store) =>
        {
            if (Group(store, id, group) is not { } g) return Results.NotFound();
            store.RemoveFiles(id, g);
            return Results.Ok();
        });
    }

    private static PluginFileGroup? Group(PluginStore store, string id, string group) =>
        store.Get(id)?.Manifest.Files?.Groups.FirstOrDefault(g => g.Id == group);

    private static string Url(PluginManifest plugin, string path) => $"/plugins/{plugin.Id}/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";
}

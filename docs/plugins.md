# Plugins

A plugin adds something to MediaRiffle without being part of it. For now that's one kind: a game that runs in the
browser, with a tile on the Games tab.

A plugin is a zip of web files (HTML, JavaScript, pictures) and a `plugin.json`. Nothing of it runs on the server. Its
pages do run as part of the site, signed in as whoever opens them, so one could do anything that user can: **add only
plugins you trust**.

## Adding one

1. Admin → Plugins → **Add or update a plugin**, and pick its zip. Its tile is on the Games tab, under Browser games
   (Customize moves or hides that section).
2. If the plugin needs files it can't include, such as those of a game you own, its table lists them. Pick the
   **Folder** they're in, or the **Files**: only what the plugin asks for is sent. They're kept on the server and given
   only to signed-in users.

A newer zip of the same plugin updates it and keeps its files. **Switch off** hides a plugin and keeps everything;
**Remove** deletes it and the files added for it.

All of it is in `plugins/<id>/` in the data folder: `app/` is the plugin, `files/` what you added. Plugins are at most
200 MB, a file for one 1 GB. Nothing is written when free space would fall below `Transcoding.MinFreeGB`.

### Behind a reverse proxy

Files are uploaded one at a time. nginx takes 1 MB by default: add `client_max_body_size 1g;` to the `location`. IIS
takes 30 MB (`maxAllowedContentLength`).

## Making one

`plugin.json`, at the top of the zip:

```json
{
  "manifest": 1,
  "id": "my-game",
  "name": "My game",
  "version": "1.0.0",
  "description": "One line, shown under Admin and when the mouse is over the tile.",
  "kind": "game",
  "entry": "index.html",
  "image": "tile.svg",
  "files": {
    "at": "original",
    "groups": [
      {
        "id": "data",
        "name": "The game's data",
        "hint": "The DATA folder of your copy.",
        "accept": ["*.dat", "sounds/*.wav"],
        "required": ["large.dat"]
      }
    ]
  }
}
```

| Field | What |
| --- | --- |
| `manifest` | The version of this format: `1`. |
| `id` | Lowercase letters, digits and dashes, at most 40. An update has the same one. |
| `kind` | `game`: a tile on the Games tab. |
| `entry` | The page the tile opens; `index.html` unless given. |
| `image` | The tile's picture, square; without one the tile shows the name. |
| `files` | What an admin has to add; leave it out when there's nothing. |
| `files.at` | The folder the plugin reads them from, beside its own files. |
| `accept` | Patterns for the end of a file's path, in any case. The parts a pattern names are kept: `*.dat` keeps `large.dat` of `GAME/DATA/large.dat`, `sounds/*.wav` keeps `sounds/hit.wav`. |
| `required` | Files it can't do without, by the name they're kept under. Until they're there the tile says so. |

The plugin is at `/plugins/<id>/`, and should use relative addresses. With `"at": "original"`, a file added to the group
`data` is at `original/data/large.dat` (named as it was uploaded, so compare names without case), and
`original/index.json` lists them all: `["data/large.dat", "data/sounds/hit.wav"]`. Parts of a file can be asked for
(`Range`), so audio can start in the middle.

The page's Content Security Policy allows only this site's own files: scripts from files (no inline script, no
`eval`), WebAssembly, workers, and style blocks. A link to `/#/games` leads back.

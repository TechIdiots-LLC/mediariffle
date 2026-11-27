# AGENTS.md

MediaRiffle is a self-hosted media server: libraries of shows, movies, music and games, played in the browser with
on-the-fly transcoding (ffmpeg, on the CPU or a GPU), accounts and lists. It's ASP.NET Core on .NET 10 with SQLite,
and ships as Windows installers and zips, `.deb`s, Linux tarballs and a Proxmox LXC template. README.md is the
overview; docs/ covers installing and configuring.

## Layout

- `src/MediaRiffle.Server/` is the whole app. `Program.cs` wires it up; `Api/` has the endpoints, `Library/` the
  scanning, `Media/` and `Streaming/` ffmpeg and playback (`Media/Ffmpeg.cs` builds the ffmpeg command lines),
  `Games/` the emulators, `Security/` accounts and sign-in, `Updates/` Admin → Updates, `Data/` the EF Core context,
  entities and `Migrations/`, `Options/` the settings classes.
- `src/MediaRiffle.Server/wwwroot/` is the web UI: plain JavaScript modules, no build step. `wwwroot/lib/` is
  third-party (hls.js, libpgs): don't edit it.
- `tests/MediaRiffle.Tests/` are the tests. `build/` makes the packages (`Package.ps1`, the NSIS installer).
- `deploy/linux/` and `deploy/windows/` have the service files, default settings and the updaters; `proxmox/` builds
  and tests the template.

## Building and testing

Needs the .NET 10 SDK, and ffmpeg and ffprobe on `PATH` for anything that plays media.

```bash
dotnet test
dotnet run --project src/MediaRiffle.Server
```

Development settings go in `src/MediaRiffle.Server/appsettings.Development.json`. A database change is an EF Core
migration: `dotnet tool restore`, then `dotnet ef migrations add <Name> -p src/MediaRiffle.Server -o Data/Migrations`.
Never edit a migration that's been released.

## Things to know

- **Settings** live in `/etc/mediariffle/appsettings.json` (Linux) or `%ProgramData%\MediaRiffle\appsettings.json`
  (Windows), not the `appsettings.json` beside the program, which upgrades replace. A new setting goes in
  `Options/`, in `deploy/*/appsettings.json` if it needs a default there, and in docs/configuration.md.
- **Transcoding** depends on the encoder setting (`Libx264` on the CPU, `Vaapi` or `Qsv` on Intel, `Nvenc` on
  NVIDIA). A change to how ffmpeg is run must keep every encoder working; `GpuDecodingTests`, `UhdHdrTests` and
  `PlaybackPlannerTests` cover the command lines.
- **The server must not stop quietly.** The Linux service uses `Restart=always`, because an unhandled exception once
  ended the process with exit code 0. A remux once filled the disk, so streams stop being written when free space
  falls below `MinFreeGB` (`Streaming/StreamSessionManager.cs`); keep new writers behind the same check.
- **Ad blockers break pages.** Browser extensions block files and URLs named like beacon, analytics, track, pixel,
  ads or telemetry, even our own. Don't use those words in file names under `wwwroot/` or in API paths.

## Conventions

- One change per commit. Never push; the maintainer pushes and releases.
- Don't change `<Version>` in `MediaRiffle.Server.csproj` or move CHANGELOG.md sections; the bump pipeline does that.
  Add a line for each user-visible change under `## master` in CHANGELOG.md, above the `_...Add new stuff here..._`
  placeholder.
- Comments in code are one short line; the reasoning goes in docs/. Docs say what to do, plainly, without defending
  obvious choices.
- No real hostnames, IP addresses, share paths, tokens or container numbers in the repo.

# Changelog

## master
### ✨ Features and improvements
- _...Add new stuff here..._

### 🐞 Bug fixes
- _...Add new stuff here..._

## 0.25.0
### ✨ Features and improvements
- **Suggested**: a row on the Shows and Movies tabs, beside Continue watching, of what you could watch next: what's
  new, then what you haven't watched, then what you haven't seen for longest. It changes daily, leaves out what you've
  hidden, and Customize moves or hides it.

### 🐞 Bug fixes
- **Loading… no longer sits over the picture**: it's in the controls now, where the stream's kind is shown (in full
  screen, with the controls), and goes by whether the video is moving, so it can't stay behind while it plays or after
  changing the quality or audio while paused. Only what went wrong still shows over the picture.

## 0.24.0
### ✨ Features and improvements
- **Smart shuffle**: beside Play all and Shuffle everywhere, a shuffle that goes by what you've played, as in Media
  Library Manager: more of what you play through, less of what you skip, what you haven't played lately (or ever)
  first, and songs by one artist kept apart. Songs you've played show your rating, a percentage worked out from the
  same history, on album pages and lists; it's yours alone, and a favorite rates higher.
- **AI server settings**: Admin → AI sets the language model MediaRiffle may ask: an Ollama or OpenAI-style server
  with its model, key, thinking, context and time limit, a backup server for when the first can't answer, and a test.
  Off until an admin sets it up.
- **AI playlists**: with a model set up under Admin → AI, the Music tab (and a list, category, library or artist)
  offers ✨ AI playlist: say what you'd like to hear and how many songs, and the model picks them from your own music,
  going by genre, year and your ratings. Play the result, or save it as a list. docs/ai.md says how it chooses.

### 🐞 Bug fixes

## 0.23.0
### ✨ Features and improvements
- **Plugins**: Admin → Plugins adds a plugin, a zip that brings something of its own to MediaRiffle; for now that's a
  game that runs in the browser, with a tile on the Games tab (which then shows without a Games library too). Files a
  plugin needs but can't include, such as those of a game you own, are added there as well, and only signed-in users
  get them. docs/plugins.md says how to make one.

### 🐞 Bug fixes

## 0.22.0
### ✨ Features and improvements
- **HDR on an NVIDIA GPU**: with the `Nvenc` encoder, HDR (Dolby Vision 5 included) is now decoded and scaled on the
  card too, and only the scaled frames come back for libplacebo to tone-map, as with `Vaapi`; before, it was all
  decoded on the CPU. The package has `/usr/lib/mediariffle/install-nvidia-libs`, which installs the Proxmox node's
  NVIDIA driver version's libraries in the container, and docs/proxmox.md sets up the node and the container for an
  NVIDIA card.
- **Episodes play on**: an episode started from its show's page, or from Continue watching, goes on to the next one
  when it ends, as Play all does, through to the show's last episode (it doesn't start over). Stop after this, or
  Cancel in the countdown, stays on the one playing.
- **Rescan every 5 or 10 minutes**: Look for new files (Admin → Libraries → Edit) offers them too, for a folder that
  gets new files often.
- **Long names in full**: show, movie and music names on their tiles take up to two lines instead of one, so the end
  of a long one (which film in a series it is) still shows, and the whole name shows when the mouse is over a tile.
- **Look it up on IMDb**: show and movie tiles have an IMDb button in the picture's corner (when the mouse is over
  the tile, or always on a touch screen), and a show's page, a movie's page and the player have an IMDb link. Each
  opens IMDb's title search for the name (and a movie's year) in a new tab.

### 🐞 Bug fixes

## 0.21.0
### ✨ Features and improvements
- **Recently added** on the Shows and Movies tabs: what came into the libraries last, newest first. A show is there
  once, with how many new episodes came, so a season added at once doesn't fill the row. Files from before count from
  when they were first scanned (or the file's own time, for what the first scan found); Customize moves or hides it.
- **How often each library is rescanned**: Admin → Libraries → Edit → Look for new files, from every 15 minutes to
  once a week, only when asked, or the server's default (ScanIntervalMinutes, an hour unless changed). Each library's
  status says when it's next scanned.

### 🐞 Bug fixes

## 0.20.0
### ✨ Features and improvements
- **Audio in your language**: Profile → Audio picks a language videos start in. When a video's default audio is in
  another language and it has a track in yours (not a commentary or audio description), it starts with that track; a
  dual-audio release that defaults to Hindi starts in English. Choosing audio in the player still overrides it.

### 🐞 Bug fixes
- **"Loading…" stuck over a playing video**: it now goes as soon as the video is moving, even when the browser doesn't
  say it has recovered from a stall.
- **Two languages playing at once** after changing the audio track: the old stream could keep playing beside the new
  one, and a second change made quickly could be lost (the menu saying one language, the sound another).

## 0.19.0
### ✨ Features and improvements
- **Lists to and from a file**: Profile → My lists as a file exports your lists (Favorites too) as a spreadsheet (CSV)
  file, and imports one, adding its rows to the lists it names or making those lists what it says, in its order. Rows
  name things (Movie "Heat", 1995), so an edited file, or one from another server, still finds them; an import says
  what it will change and which rows found nothing before it does it. A list's page has Export for that list.
- **Categories to and from a file**: Admin → Categories exports the categories made from lists, and imports a file to
  add to them or update them, the same way. Lists, beside each user under Admin → Users, downloads that user's lists
  (a file of someone's lists imports as categories too).

### 🐞 Bug fixes

## 0.18.0
### ✨ Features and improvements

### 🐞 Bug fixes
- **Upgrades reach the browser**: the site's pages and scripts are checked for a newer version on each load. A browser
  could keep using its old scripts after an upgrade (after 0.17.0, the Shows and Movies tabs said "Page not found").
- **Movies filed as shows** in a library holding both: a movie's folder named with a bare number ("300", "007"), ending
  in s and a digit ("Cars2"), or its "Extras" counted as a season. Only a folder that says so does now ("Season 1",
  "S02", "Specials"); the next scan files them again as movies, keeping everyone's place.
- **Stutter in older shows**: H.264 in AVI with B-frames was copied, but AVI doesn't record the order frames are shown in,
  so the picture stepped back and forth. These are converted now, as DivX in AVI already was.

## 0.17.0
### ✨ Features and improvements
- **Controller buttons per system**: the game page's Buttons choice maps your controller by letter (Xbox A presses A)
  or by place (the bottom button presses the console's bottom one) for all of a system's games, and a remap made in
  the emulator's Controls menu can be kept for them all. Kept per user on the server, so it follows you to every device.
- **Customize** is in the top bar, beside Admin, rather than on a row of its own above a tab's sections.
- **Game saves on the server**: a game's own save (battery save, memory card) is kept per user on the server as well as
  in the browser, so you carry on from any device; written every 30 seconds and when you leave the game.
  `Games.SpacePerUserMB` can limit the space each user's saves take.
- **Save states on the server**, with a screenshot each: the emulator's Save State keeps them per user, Load State shows
  them to pick from, and a game's page lists them with Resume. `Games.StatesPerGame` can keep only the latest few.
- **Continue playing** on the Games tab: the games you played last, opening straight into the game.
- Admin → Games shows each user's game saves and states, and the space they take.
- **Scan one library**: each library under Admin → Libraries has its own Scan, beside Edit; its row says when it's
  waiting, scanning and done. Scan now still scans them all.
- **A library can hold several kinds**: tick Shows, Movies, Music and Games as the folder has them, when adding or
  editing it. A scan files each file once (with Shows and Movies both, a video named like an episode or in a season
  folder is an episode, the rest movies). Such a library is listed once under Admin and shows under each of its tabs;
  its page has a section per kind. Changing what a library holds files it again, keeping everyone's place.
- **Shows and Movies tabs** in place of Videos: each with its own lists, favorites, categories, libraries and
  Continue watching. A Customize order set for Videos carries over to both; old links to Videos open Shows.

### 🐞 Bug fixes
- **Games with several discs start**: a multi-disc PlayStation .pbp or .m3u failed to start in EmulatorJS 4.2.3 (its
  disc menu was made before its settings), and then stayed black. Discs are still changed from the emulator's menu.

## 0.16.0
### ✨ Features and improvements
- **A game's versions** (regions, revisions, bad dumps, hacks, translations) show as one tile, named without the tags
  and opening the best of them; its page has a Version list, each one's tags in words.

### 🐞 Bug fixes

## 0.15.0
### ✨ Features and improvements
- **Videos and Music tabs** take the place of Home: each has its own lists, favorites, categories and libraries, and
  its own Customize order. A list or category holding both shows only the tab's part, and Play all, Shuffle and Clear
  act on that part alone. The name in the top bar opens the tab you used last; on a phone the tabs get their own row.
  A tab shows only while an enabled library of its kind is there.
- **Games libraries** and a **Games tab**: point a library of the new Games kind at a ROM folder and its games are
  listed by system (NES to PSP, Nintendo DS, arcade and more), with box art found beside them, in lists, favorites and
  categories like everything else. The system comes from the extension, or from a folder named for it (the same rules
  as 360 Riffle). BIOS, emulator and program folders are skipped, a zip beside the same game unpacked is listed once,
  and a disc game's .cue or .m3u brings its tracks and discs with it.
- **Play games in the browser**: a game's page has Play, which runs it with EmulatorJS, with a controller (USB or
  Bluetooth, on Windows, Android and iOS) or touch. MediaRiffle doesn't include the emulator: Admin → Games downloads
  EmulatorJS 4.2.3 and the cores for your systems from npm (checked against the registry's hashes), or takes npm's
  .tgz files as uploads, and keeps the BIOS files some systems need. See [docs/games.md](docs/games.md).
- **Box art for games** without a picture beside them, from thumbnails.libretro.com: matched by name (GoodTools names
  find No-Intro ones, the game's region preferred), fetched once and kept on the server, so the art of your games stays
  if the service goes. Tiles fill in as they're shown, and the rest in the background after each scan.
  `Games.BoxArt: false` turns it off.

### 🐞 Bug fixes

## 0.14.1
### ✨ Features and improvements

### 🐞 Bug fixes
- **"Loading…" no longer sticks**: after a stall or a seek the text could stay over a playing video until you changed video
  or reloaded. It goes away as soon as there is enough to play.

## 0.14.0
### ✨ Features and improvements
- **Linked devices** can read your lists (`GET /api/lists`, `/api/lists/{tag}`), so a TV or console app can browse
  and shuffle them. Changing a list still needs a browser.
- **Linked devices** can hide and unhide things (`PUT /api/items/{kind}/{id}/hidden`) and see what's hidden
  (`GET /api/hidden`), so what you hide from the TV or console stays out of Play all and Shuffle everywhere.

### 🐞 Bug fixes

## 0.13.0
### ✨ Features and improvements
- **Linked devices**: a TV or console app can sign in with a code, as TV apps do. It shows a code, you enter it at
  `/link` (or Profile → Linked devices → Link a device), and it gets its own sign-in. A linked device can browse and
  play as you, but can't open Admin or change the account; Profile lists them to unlink, and a new password unlinks them
  all. Apps send the token as `Authorization: Bearer`, over HTTPS or on the local network; see
  [docs/devices.md](docs/devices.md).

### 🐞 Bug fixes

## 0.12.0
### ✨ Features and improvements

### 🐞 Bug fixes
- Give copied video timestamps so H.264 in AVI streams ([!35](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/35)) (@acalcutt)
- Home and subtitles ([!34](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/34)) (@acalcutt)
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.

## 0.11.0
### ✨ Features and improvements
- **Requests**: a Requests page (in the top bar) to ask for a movie, show or album: title, year, kind, and an optional
  link and notes to help find or buy it. Everyone sees their own requests; an admin sees everyone's with a box to tick
  off once it's in the library (done ones move to their own list), and can remove any.
- **Make a list a category**: on one of your lists, an admin gets a Make category button. It copies the list into a
  category everyone sees under Categories on the home page, next to the libraries' own tags (a category page can
  play or shuffle it too). The admin's list stays theirs; making it again adds what was put on it since.
- **Customize the home page**: a Customize button on the home page lets each person reorder its sections (drag a
  heading, or use ▲ ▼ on a phone) and hide the ones they do not use. The order is kept on the account, so it
  follows them to other devices. The default is now My lists, Favorites, Categories, Libraries, Continue watching.
- **Subtitles on by themselves**: Profile → Subtitles picks a language (English, Spanish, …). A video with a text or
  Blu-ray subtitle track in it starts with that one on (not a forced or commentary track, and never a picture track
  that would have to be burned into the video). Choosing subtitles in the player overrides it for that video.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Add a Requests page: ask for something, admins tick it off ([!32](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/32)) (@acalcutt)
- Videos start at the beginning, except from Continue watching ([!31](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/31)) (@acalcutt)
- Releases: write SHA256SUMS by absolute path, and fail if it isn't uploaded ([!30](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/30)) (@acalcutt)
- **Releases now carry their SHA256SUMS**: v0.9.0 and v0.10.0 were published without it, so Admin → Updates couldn't
  update to them (it refuses a download it can't check). The release job now stops if the file is missing.
- **Videos start at the beginning, except from Continue watching**: Play all, Shuffle, Next and picking a video from
  a list used to pick up wherever you last stopped it, which in a shuffle looked like a random start. They start at 0
  now, and when there's an old place, a button for a few seconds offers "Resume from 12:34". Continue watching
  still resumes at once.

## 0.10.0
### ✨ Features and improvements
- **A remux no longer runs far ahead of the player**: ffmpeg copied a whole film in minutes and kept every segment
  until the stream ended, so a long one needed tens of GB. It is now paused when 3 minutes ahead of the player and goes
  on when the player is within 1 minute of what it made, so a stream uses a few hundred MB, however long the film.
  (Adaptive streams already did this.)
- **A full disk no longer takes the server down**: a remux copies the whole file as fast as it reads it and keeps its
  segments until the stream ends, so a long, high-bitrate one filled a small disk (a container's 16 GB) and the
  database stopped working until a restart cleared the files. When free space where streams are written falls below
  `Transcoding:MinFreeGB` (3 GB), the stream using the most is stopped, and no new one starts. An error while checking
  the streams no longer stops the server either.
- **MediaRiffle no longer stays down after a background error**: the subtitle preparer hit a database error that
  stopped the whole server with exit code 0, which systemd's `Restart=on-failure` doesn't restart, so it stayed down
  behind a 503. The preparer now logs such an error and tries again later, and the unit is `Restart=always` (a
  `systemctl stop` still stops it).
- **A hung server restarts itself**: on Linux, systemd now restarts MediaRiffle when it stops answering (the unit has
  `WatchdogSec=120`; MediaRiffle sends its keep-alive only while it answers its own `/healthz`). Behind HAProxy this
  ends the 503 that only a restart cleared. `/healthz` (200 while the web server and database answer) is the better
  health check than `/api/auth/state`; docs/reverse-proxy.md uses it.
- **A stuck ffmpeg no longer holds a stream**: when the encoder for a stream made no segment in a minute, it is
  stopped, and the player's next request starts a new one, instead of waiting on the stuck one for as long as the
  stream is open.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Reliability ([!28](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/28)) (@acalcutt)

## 0.9.0
### ✨ Features and improvements
- **Updating from Admin**: Admin → Updates shows newer releases with their notes and updates to the newest with one
  button, on installs from the `.deb` (Ubuntu, Debian, the Proxmox template) and the Windows installer. An updater
  with the rights MediaRiffle hasn't got (root's `mediariffle-update`, the SYSTEM task "MediaRiffle Update") downloads
  the release from GitLab or GitHub, checks it against the release's new `SHA256SUMS`, saves the database, installs
  it, and goes back to the old version (and database) if the new one doesn't start. Never to an older version. The
  first release with it is installed by hand; see docs/updating.md. Settings: `Updates:Source`, `Prereleases`,
  `CheckHours`.
- **A reordered home page**: Libraries come first, then Categories, My lists and Continue watching (with ★ Favorites
  last). Continue watching is a single row that scrolls sideways, showing the 20 most recent.
- **More room at 1080p**: its peak is 10 Mbit/s (was 8), and `Transcoding:MaxVideoKbps` defaults to 10000 to match,
  for film grain and dark scenes (VA-API averages 7.5 Mbit/s, was 6). A settings file that sets `MaxVideoKbps`
  keeps its own; an upgrade no longer carries the old program folder's 8000, which was only its default.
- **Auto follows the player's size**: it doesn't stream more than the picture is shown at (a small window plays a
  smaller level), and going full screen steps up within seconds when the connection allows, instead of after what
  was already buffered plays out. High still always aims for the best.
- **1080p High**: a second 1080p level at 14 Mbit/s, for a fast connection such as a home network, when
  `Transcoding:MaxVideoKbps` is 14000 or more. Auto steps up to it when the connection carries it; a slower one
  stays on 1080p. 1440p is now 16 Mbit/s (was 14), so each level has more bits than the one below it.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Player fixes ([!26](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/26)) (@acalcutt)
- **Clicking Next quickly no longer leaves an old video playing**: moving on while a video was still starting could
  leave its sound playing under the next one until the page was reloaded (the old player started its stream after
  it had been closed, on a video no longer on the page).

## 0.8.0
### ✨ Features and improvements
- **Full screen on a phone**: a ⌄ button hides the controls without pausing; with them hidden, a tap brings them
  back instead of also pausing the film; and they fade by themselves again after a tap (the last control tapped stayed
  "hovered" on a touch screen, which kept them up). The 🚫 button that hides a video is just its icon now, as
  "Hide" written out was taken for hiding the controls.
- **Blu-ray (PGS) subtitles without converting the video**: they're drawn by the browser over the picture (libpgs),
  so turning them on or off never restarts the stream and a 4K file keeps playing as it is. Subtitle tracks are
  extracted ahead of time in the background (all of a file's in one read, newest files first, only while nothing is
  streaming) and kept, up to `SubtitleCacheGB`, so turning one on is instant; text subtitles of a big file no longer
  take minutes the first time either. DVD subtitles, and any picture subtitles on a TV, are still burned in.
  `PrepareSubtitles` turns the preparing off.
- **A 1440p level**, between 1080p and 4K: `"MaxHeight": 1440` (with `"MaxVideoKbps": 16000`) offers it, `2160` both.
  For a GPU that can't convert 4K in real time but can to 1440p (an Intel Arc A380: 1.2x from a 60 Mbit/s 4K HDR
  disc rip, against 0.6x to 4K); Auto only steps up to it while the encoder keeps ahead.
- **Changing stream without stopping**: picking a quality, an audio track or an image subtitle, and Auto moving
  between the file as it is and the converted stream, used to stop playback and show Loading… while a new stream
  started. Now the new stream starts in the background, a few seconds ahead, while the old one keeps playing, and
  takes over once it has the next few seconds ready: no pause. (Paused, casting, AirPlay and the last seconds of a
  file change the plain way.)
- **Bring back lists, favorites and watch history after a move**: `deploy/export-user-data.sql` (run on the old
  database, in DB Browser for SQLite or sqlite3) makes an import script for the new one; `deploy/carry-user-data.sql`
  does it in one step with both databases at hand. They carry them from an
  old database into one whose libraries were scanned afresh (moved to a new server, or a library's folder changed in
  Admin), matching shows, movies, music and files by what they are rather than by id. See docs/proxmox.md.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Carry user data ([!24](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/24)) (@acalcutt)
- docs/proxmox.md: moving an install in, upgrading, HAProxy, as tippr's ([!23](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/23)) (@acalcutt)
- **The end of a film is the end**: a stream that fails in the last 20 s (or last 1% of a long film), as a file's
  stated length can run past what there is to play, now counts as finished (saved as watched, on to the next
  episode) instead of a playback error, or a new stream started at the very end. It finishes once, too, so a play
  queue never skips one.
- **Quick Sync streams kept their segments and clock in step**: Intel's encoder ignored the forced keyframes every 4 s
  without `-forced_idr`, keeping its own 256-frame GOP, so segments came out 10 or 21 s long against a playlist of 4 s
  ones. The stream's clock drifted from the file's, and near the end a film could run on past its length or stop with
  a playback error.
- **Play works after a long pause**: a video paused overnight (the computer asleep, so the player's "still here" never
  reached the server, which stopped the stream as idle) couldn't be started again without reloading the page. Play
  after a pause of over a minute now checks the stream is still there and, if not, starts a new one from the same
  place. A stream that fails while paused is replaced at the next Play rather than at once (where it would go idle
  too), recovery re-arms instead of giving up after one try, and the file played as it is recovers too.
- **Auto stops returning to a 4K original that stalls**: once the file as it is stalls on a device (a 60 Mbit/s
  disc rip, say), Auto remembers it there for 30 days, starting on the adaptive stream and not stepping back up to
  the original every two minutes, which made playback stall and switch quality over and over. Original from the
  menu still plays it.
- **4K HDR on an Intel Arc (VA-API) converts at 1.7x real time**: the GPU now decodes and scales it, and only the
  1080p frames are copied back for libplacebo and encoded on the GPU again. Handing VA-API's 10-bit frames straight to
  Vulkan crashed on Arc with Ubuntu 24.04's Mesa, so HDR fell back to the CPU and couldn't keep up. The startup
  libplacebo check waits long enough for a first run's shader compile (it gave up after 30 s), and with VA-API, HDR
  decoded on the CPU is tone-mapped with libplacebo too rather than zscale.

## 0.7.0
### ✨ Features and improvements
- **Proxmox LXC template**: each release has `MediaRiffle-v<version>-proxmox-amd64.tar.zst`, Proxmox's Ubuntu 24.04
  template with MediaRiffle, ffmpeg and the Intel/AMD GPU drivers installed, listening on port 5080; a container made
  from it sets itself up at first boot (port and trusted proxies from `/etc/mediariffle/firstboot.env`). Built and
  boot-tested by the release pipelines (GitLab's on the Linux runner). See docs/proxmox.md, which also covers passing in
  a media share and the host's GPU.
- **Decoding on the GPU**: with a GPU encoder (`Qsv`, `Vaapi`, `Nvenc`), video is decoded and scaled on that GPU too,
  so the picture never leaves it: a 4K file converted about 3.5 times faster on an Intel laptop's GPU. With `Vaapi`
  (Linux), HDR and Dolby Vision are tone-mapped there with libplacebo, through Vulkan. What the GPU decodes is found
  out at start and logged; anything else, a stream the GPU fails on, and burned-in subtitles are decoded on the CPU as
  before. `Transcoding:HardwareDecoding` turns it off. See docs/configuration.md.
- **Play in VLC**: under the player, Play in VLC… opens the file as it is in VLC, from where you are (on Android and
  an iPhone or iPad the VLC app opens; on a computer a small .m3u playlist is saved, or copy the link into VLC's Open
  Network Stream). VLC decodes everything itself (4K HEVC, HDR, Dolby Vision, TrueHD), so the server only reads the
  file. The link carries its own key, works for 24 hours, and isn't offered to an account with a quality cap.
- **Smoother 4K played as it is**: the browser keeps less of what's already played of a high-bitrate stream, so its
  limited room goes to what's ahead.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Av sync ([!20](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/20)) (@acalcutt)
- **The Cast button shows again**: Google's own button hid itself until Chrome had found a Chromecast. The player
  and the music bar now have a Cast button of their own, always there in Chrome and Edge (on HTTPS), which opens
  Chrome's Cast dialog and reads "Casting" while casting. "Watching on a TV…" moved out of the controls, under the
  player with Play in VLC….
- **Sound out of sync after a seek, resume or subtitle change**: a file played as it is (copied video, as 4K HEVC
  is) and started part-way through had its sound a second or more early, and text subtitles late. Copied video
  starts at a keyframe before the time; the sound now starts there with it, and the player's clock knows where.
  (Seeking to that keyframe itself had made ffmpeg land on the one before it.)

## 0.6.2
### ✨ Features and improvements
- **Dolby Vision, and better HDR tone mapping with libplacebo**: when the server's ffmpeg has libplacebo and a Vulkan
  GPU works (checked at start), converted HDR is tone-mapped with it on the GPU, applying Dolby Vision's metadata, and
  HDR10 looks more natural than with zscale. Dolby Vision profile 5 (streaming services, web rips), which has no
  ordinary picture underneath and showed dark and green or purple, is never sent as it is any more: it's converted.
  Profiles 7 and 8 still play as the HDR10 they carry. `Transcoding:UseLibplacebo` turns it off. See docs/configuration.md.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Dolby vision ([!18](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/18)) (@acalcutt)
- **Auto quality settles down**: it kept switching levels on files the server converts at only a little faster than
  they play (4K HDR, often). Waiting for ffmpeg to make a segment no longer counts as a slow connection, Auto no longer
  steps up to a level ffmpeg can't keep up with (it tries again after 10 minutes), steps up only with plenty of room,
  and stays on a level 20 s before stepping up from it. Safari's own player and a Chromecast pick levels as before.

## 0.6.1
### ✨ Features and improvements
- **Change your password** under Profile → Password (the current one first, and with two-step verification set up, a
  passkey or code too; your other devices are signed out, this one stays signed in).
- **Password reset links**: Admin → Users → Reset password makes a one-time link (good for 24 hours) for someone who
  forgot theirs; they open it and choose a new password, so the admin never knows it. It signs them out everywhere
  else and lifts a lockout.
- **Profile pictures**: everyone starts with a built-in cartoon picture (a llama, a sloth, a taco, …) their account
  picks, and can choose another or use their own photo (cropped and shrunk in the browser; iPhone photos work) under
  Profile. It shows beside your name, under Switch user, and in Admin → Users.
- **Delete or rename a list**: on a list's page, Delete list takes everything off it at once (it all stays in the
  library), and Rename gives it a new name (an existing list's name puts the two together). Favorites can be cleared.
- **Take something off Continue watching**: an × on each one there. It isn't hidden: the place is kept, and watching
  it again puts it back.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Passwords ([!16](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/16)) (@acalcutt)
- **Stopping at the credits counts as watched**: the last 8%, or the last 3 minutes of anything over 10 minutes (a
  long movie's credits ran past the old 7%), so those don't linger in Continue watching; ones saved before drop off too.

## 0.6.0
### ✨ Features and improvements
- **Full screen stays full screen from one video to the next**: Next, the play queue moving on, a media key or a voice
  assistant's "next track" (e.g. through Home Assistant) no longer drops out of full screen. Each new one shows its
  title (and its place in the queue) over the picture for a few seconds, and a queue's countdown to the next one shows
  there too.
- **Hide from the player**: a Hide button in the player's controls (full screen or not) hides the episode (or movie)
  for you and goes on to the next one. Coming from a play queue, the title and its place in the queue show over the
  picture for a few seconds, full screen or not.
- **The player fits the screen, from a phone to 4K**: on a large screen the picture grows to fill its height (the
  player's page isn't held to 1400px wide any more), and the controls' text grows a little to stay readable. On a phone
  the picture runs edge to edge, the controls wrap in tidy groups (quality, audio and subtitles on a row of their own),
  and the height is right in iPhone Safari (its toolbars are no longer counted). iPhone and iPad, which only take the
  volume from their buttons, show just Mute.
- **Preferred video quality**: each user picks how Auto plays under Profile → Video quality: Auto (by the
  connection), High (the best first), Medium (up to 720p) or Low (up to 480p, to save data). An admin can set it as a
  user's default under Admin → Users → Default quality, beside the Best quality cap, which still wins.
- **A Back button** in the top bar, beside the name (phones and the home-screen app have no browser back to tap): back
  to the page before, or home when MediaRiffle was opened straight onto this one.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Player: Hide outside full screen too; fits the screen from a phone to 4K ([!14](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/14)) (@acalcutt)
- Player: full screen across videos, Hide, preferred quality; a Back button ([!13](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/13)) (@acalcutt)
- Two-step: adding a method asks for one you already have ([!12](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/12)) (@acalcutt)
- Upgrades keep settings left in the program folder ([!11](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/11)) (@acalcutt)
- Scroll top ([!10](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/10)) (@acalcutt)
- **Skip back and forward are both 10 seconds** (forward was 30), on the buttons and on media keys.
- **The volume slider reaches 100%**: sliders were styled like text boxes, so the track ended short and full volume
  looked like about 90%.
- **Pages open at the top**: going to a show (or any page) after scrolling another one opened it as far down as the
  last one was scrolled.
- **Upgrades keep settings left in the program folder**: settings put in the program folder's `appsettings.json`
  (rather than `%ProgramData%\MediaRiffle\appsettings.json` or `/etc/mediariffle/appsettings.json`) were lost when an
  upgrade replaced it. The Windows installer, the `.deb` and `install.sh` now save it first, and the new version
  carries whatever wasn't a default (Google sign-in, trusted proxies, …) into the settings file, which wins where it
  set something itself (backed up first). That file no longer lists the defaults, and the log warns at start about
  settings left there.
- **Adding a two-step method asks for one you have**: with a passkey or authenticator set up, adding another (or
  removing one, or new recovery codes) wants a check with an existing one in the last 10 minutes; the hours-old check
  that keeps Admin open was enough before, so a session left open could add its own passkey.

## 0.5.1
### ✨ Features and improvements
- **Switch user**: everyone signed in on a device (with "Keep me signed in") is listed under your name → Switch user
  and on the sign-in page, to switch between without a password, like Google accounts or Netflix profiles. Add another
  account from there; sign out one or all. An account can ask for a PIN before others switch into it (Profile → Switch
  user PIN). Admin still asks for its own two-step check after a switch. See docs/configuration.md.
- **Two-step verification for Admin**: Admin asks for a passkey (Face ID, Touch ID, Windows Hello, a phone or a
  security key) or an authenticator app's code (Apple Passwords, Google or Microsoft Authenticator, 1Password, …), once
  every 12 hours. An admin without one is walked through setting it up the first time they open Admin, ending with ten
  one-time recovery codes. Manage passkeys, the authenticator and recovery codes under Profile; another admin can reset
  someone's under Admin → Users. Signing in itself is unchanged. See docs/configuration.md.
- **4K transcodes**: a 2160p level (H.264 at about 25 Mbit/s) for Auto and the quality menu, when the server allows it
  (`Transcoding:MaxHeight` 2160, `MaxVideoKbps` about 30000; best with a hardware encoder). For browsers that can't
  play a 4K file's HEVC as it is, and 4K Chromecasts. The quality menu now lists only the levels a file can have.
- **HDR tone mapping**: HDR video (HDR10, HLG) converted to H.264 is tone-mapped to ordinary colours instead of
  looking washed out. Needs ffmpeg's zscale filter, which most builds have (the log says if not);
  `Transcoding:ToneMapHdr` turns it off. See docs/configuration.md.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- 4K transcodes and HDR tone mapping ([!8](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/8)) (@acalcutt)
- Switch user: accounts signed in on a device, with an optional PIN ([!7](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/7)) (@acalcutt)
- Admin two-step verification (passkeys / authenticator app), and shows with several series ([!5](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/5)) (@acalcutt)
- **A show's other series are told apart**: season folders named for another series of the show (`UK - Season 01`,
  `All Stars - Season 02`, `Down Under - S01`, `Global All Stars Season 01`) used to be merged into the show's own
  seasons by the episode numbers in the file names. Each is its own series now, and files loose in the show's folder
  named for another series (`drag.race.espana.s01e01.mkv`) are too. A show with several picks the series first, then
  its seasons; Play all and the next episode go series by series, the show's own first. Episodes already in the
  library are filed again at the next scan, without reading the files again.
- **Episode thumbnails stay in their place**: a frame was shown at its full size and covered the episode's title.

## 0.5.0
### ✨ Features and improvements
- **License**: MediaRiffle is released under the BSD 3-Clause License, copyright TechIdiots LLC. `LICENSE` ships
  with every package (in the program folder, and as `/usr/share/doc/mediariffle/copyright` in the `.deb`).
- **Sign in with Google**: link your Google account under your name → Profile, then sign in with it instead of your
  password. Google only signs in accounts that linked it; people still join with invites. Off until an admin sets
  `MediaRiffle:Google:ClientId` and `ClientSecret` (see docs/configuration.md).
- **A menu under your name** in the top bar, with Profile and Sign out.
- **Music libraries**: a new library kind, browsed by artist, album and track. Songs are filed by their tags (album
  artist, album, disc and track number, year), or by `Artist/Album/01 - Title` folders and names; tracks with
  different artists and no album artist make a "Various Artists" compilation. Play all and Shuffle work on a library,
  an artist, an album or a category, and picking a track plays the album from there. MP3, AAC and WAV (and FLAC and
  Ogg where the browser plays them) are sent as they are; anything else is converted to AAC once and kept. Cover art
  from `cover.jpg` / `folder.jpg`, else the picture inside the files. See docs/configuration.md.
- **Music keeps playing while you browse**, in a player bar at the bottom of every page (cover, title, previous /
  play / next, seek, close), on the lock screen and media keys too. **Now playing** shows it bigger, with the queue to
  jump around in. The playing track is marked on its album page; after a reload the music is back, paused where it
  was. Starting a video closes it.
- **Music on a Chromecast**: the player bar's Cast button sends the queue to the TV, which plays through it itself
  (on with the phone asleep); the bar and Now playing follow and control it, and stopping casting brings the music
  back, paused where the TV was. The TV fetches songs and covers from 24-hour links that carry their own key, as it
  can't sign in. FLAC and Ogg go to it as they are.
- **Favorites, lists and hiding for music**: artists, albums and single songs go in Favorites and your lists (a
  song's ☆ on its album page, or its lists on Now playing); a list of songs is a playlist, played in the order they
  were added, and a song can be taken out with ×. Artists, albums and songs can be hidden like shows and episodes.
- **Hide what you don't want to see**: a Hide button on a show's or movie's page, on each episode, and while playing.
  Hidden things stay listed, greyed out (Unhide brings them back), but are left out of Play all, Shuffle (categories,
  lists, libraries and shows), Continue watching and the next episode. Only you see what you hid. Profile → Hidden
  lists everything you hid, to open or unhide in one place.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- Music ([!3](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/3)) (@acalcutt)
- Google auth ([!2](https://gitlab.techidiots.net/techidiots-llc/mediariffle/-/merge_requests/2)) (@acalcutt)

## 0.4.0
### ✨ Features and improvements
- **Favorites and your own lists**: a ☆ Favorite button and an "Add to a list…" box on a show's or movie's page (and
  while playing one). Everything you tag the same way is one of your lists, to browse, play through or shuffle like
  the admins' categories; only you see them. The home page shows your Favorites and your lists. They go with the show
  or movie when it leaves the library, and with the account.
- **Auto quality is adaptive streaming**, as on streaming sites: the player (hls.js, or Safari, a Chromecast or an
  AirPlay receiver itself) times each segment's download and moves between 1080p, 720p, 480p and 360p segment by
  segment, down as soon as the connection can't keep up and back up when it can, without restarting. The server makes
  only the level being watched, from where it's watched, one ffmpeg per viewer, replaced when the player switches or
  seeks. When the connection clearly has room for the file as it is, Auto still plays that (no transcode), and moves
  to the adaptive stream when it stops keeping up (seen from the buffer running down, before it runs out).
- **Seeking a transcode is instant** within what's been made, and anywhere else no longer restarts the stream: picked
  levels are adaptive streams of one level.
- **Admin → Users: change a user's role**, viewer to admin or back, from the Role column. Your own role can only be
  changed by another admin. The change reaches the user's open sessions within a minute, without signing in again.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- **A paused player keeps its stream**: it used to be stopped as idle after 90 seconds, so playing again failed. A
  stream that goes away anyway (e.g. the server restarted) is started again where it was.
- **Cast** no longer throws an error when the browser says it can cast but Google's Cast framework didn't load.

## 0.3.1
### ✨ Features and improvements

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- **The Cast button** is the size of the other buttons and drawn in their colour, instead of a huge black icon that
  filled the space it was given.

## 0.3.0
### ✨ Features and improvements
- **AirPlay** (Safari on Mac, iPhone and iPad): an AirPlay button appears when Safari finds a receiver, such as an
  Apple TV or a TV or Roku with AirPlay 2, which then fetches the stream itself as a Chromecast does. Safari now plays
  HLS with its own player instead of hls.js, which AirPlay needs. An x265 stream sent as it is switches to H.264 when
  AirPlay starts, since not every receiver decodes HEVC.
- **On a TV…** in the player: the ways to get the picture onto a TV from this device, Cast, AirPlay, screen mirroring
  (Win+K on Windows, Screen cast on Android, a Roku's screen mirroring) or HDMI, with the ones that fit it first.
- **Full screen** uses the whole screen for the video: the controls lie over its bottom and fade out, with the mouse
  pointer, after 3 seconds without moving the mouse (unless paused or the mouse is over them). Moving the mouse,
  tapping or a key brings them back.
- **Player buttons** in the order play/pause, previous, next, back 10 s, forward 30 s, stop.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.

## 0.2.0
### ✨ Features and improvements
- **Standard player controls**: previous, back 10 s, play/pause, forward 30 s, stop and next, plus volume and mute
  (remembered). Previous and next follow the play queue when one is playing, otherwise the show's episode order or a
  movie's parts; previous goes back to the start first when more than a few seconds in. Stop ends the stream (freeing
  the server) and Play picks up where it stopped. Clicking the video plays or pauses, double-clicking goes full screen.
- **Keyboard and media keys**: space or K play/pause, ← → seek 10 s, ↑ ↓ volume, M mute, F full screen, N / P next and
  previous; the keyboard's media keys and the system's media panel work too.
- **Admin → Libraries updates by itself**: file counts, each library's scan status (done, files it couldn't read,
  folder not available) and the scan's progress ("Movies: 340 of 1601 files read") refresh every few seconds while the
  page is open. Scan now sits beside the libraries.
- **Install-Ffmpeg.ps1** (in the program folder and the Windows zip): downloads ffmpeg from gyan.dev, checks it
  against the published SHA-256, installs it to C:\Tools\ffmpeg, points the settings at it and restarts the service.

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- **Full screen** takes the controls along and centres the video, letterboxed, both ways: the video used to sit at the
  top of the screen, so a TV that overscans cut off the top, and there were no controls.
- **Pictures** are taken from a few minutes in, through ffmpeg's thumbnail filter, instead of an early frame that was
  often black (or the very first frame, for files whose length wasn't known). Pictures made before are replaced.
- **A file that couldn't be read** at the last scan (e.g. because ffmpeg wasn't installed yet) is read again when it's
  opened, instead of waiting for the next scan, and "ffprobe isn't installed" is said as such.

## 0.1.1
### ✨ Features and improvements

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.
- **The installed Windows service works over plain HTTP**: cookies were HTTPS-only outside development, so
  http://localhost:5080 couldn't start a session. They're now secure whenever the request is HTTPS, including behind a
  trusted proxy that says so.
- **Windows event log**: the installer registers the MediaRiffle event source, which the service's own account can't.

## 0.1.0
### ✨ Features and improvements
- **First release.** Streams a video library to browsers and Chromecasts, the successor of the 2014 Tongue project.
- **Libraries** of TV shows (Show / Season NN / SxxEyy) and movies (including cd1/cd2 parts), on local folders, mounts or
  file shares, managed by admins in the browser with a folder check before saving.
- **Playback** the cheapest way each device allows: the file as it is, H.264 copied into HLS, or a transcode to H.264
  (CPU, NVENC, Quick Sync or VA-API). x265 is sent as it is to devices that decode HEVC. Seeking anywhere, resume,
  continue watching, next episode.
- **Quality**: Auto (follows the connection), Original, 1080p, 720p, 480p, 360p, switched at the same spot; per-user
  caps.
- **Audio tracks and subtitles**: subtitles from the file or side-car .srt/.vtt/.ass as WebVTT, image subtitles burned
  in.
- **Categories**: tags per library, as in Media Library Manager, to browse, play through or shuffle.
- **Chromecast** (Default Media Receiver).
- **Accounts by invitation only**, lockout and rate-limited sign-in, strict cookies, antiforgery and Content Security
  Policy.
- **Installers**: a Windows service installer (x64, arm64) and a portable zip (IIS); a .deb for Ubuntu/Debian and a
  .tar.gz with install.sh for other distributions (x64, arm64).

### 🐞 Bug fixes
- **H.264 in AVI no longer sits on Loading**: ffmpeg could not copy the video of such files (no timestamps) and the stream
  never started. They get timestamps made first.

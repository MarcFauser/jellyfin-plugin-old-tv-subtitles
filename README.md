# Old TV Subtitles

A plugin for Jellyfin 12 that shows styled subtitles (ASS/SSA) on TVs that are too old to draw them.

Jellyfin's web interface draws these subtitles in the browser. On TVs whose browser has no
WebAssembly (Chrome before version 57) that takes several hundred MB, more with every jump in the
video, until the app stops. With this plugin the server draws them once, and the TV only shows small
pictures.

Installed means on. There is no settings page, and nothing has to be changed on the TV.

## What a device gets

| Device | Styled subtitles |
|---|---|
| **LG** with webOS 1 to 4 (until 2019) | pictures drawn by the server, with fonts, colors and positions as they should be |
| Other TVs and browsers with Chrome before 57, for example Samsung from 2017 and 2018 (Tizen 3 and 4) | plain text without fonts, colors and positions |
| Everything else | nothing changes |

Other subtitles (SRT, PGS, VobSub) are never touched.

The difference between LG and the others is not the brand itself. On LG, Jellyfin writes subtitles
into the page, where a picture can be shown. On the other old TVs it hands them to the browser's own
subtitle display, which knows only text.

## What to know

- **The first time takes a few seconds.** An episode is drawn when a TV asks for its subtitles: in 1
  to 2 seconds when they only translate signs, in 3 to 7 seconds when they contain everything that is
  said. The video plays meanwhile. After that the pictures are there at once.
- **Moving signs move in steps**, four times a second. Fades are left out. Everything that stands
  still is exact.
- **When drawing fails**, or takes longer than 30 seconds, the TV gets plain text. The reason is in
  the server's log.
- **With the setting "Native"** for the styling of subtitles, an LG shows plain text too.
- **Switching it off for one device:** in the web interface on that device, under subtitles, set
  "Burn subtitles" to "All complex formats". The server then burns them into the video, as it does
  without the plugin.
- **Space:** 3 to 8 MB per episode, in `old-tv-subtitles` in Jellyfin's cache folder. What nobody has
  watched for 30 days is deleted by Jellyfin's own daily cleanup. The folder can be deleted at any
  time.

## How it works

1. A TV asks how to play a video (`/Items/{id}/PlaybackInfo`). When it sends the name of an old
   browser, the plugin puts another address into the answer for each ASS or SSA track.
2. The TV gets its list of subtitles from that address. If they are not drawn yet, the plugin works
   out when something changes on the screen, has ffmpeg draw exactly these moments, cuts out what is
   visible and stores it.
3. Each entry of the list holds the pictures for its time, and names the next ones so that the TV
   loads them ahead.

HISTORY.md has the reasons and the measurements.

| Address | Login | Content |
|---|---|---|
| `GET /OldTVSubtitles/{itemId}/{mediaSourceId}/{index}/pictures.js` | yes | when to show which pictures |
| `GET /OldTVSubtitles/{itemId}/{mediaSourceId}/{index}/text.js` | yes | the same as plain text |
| `GET /OldTVSubtitles/Pictures/{key}/{number}.webp` | no | one picture. A browser sends no login for pictures; the key is a checksum of the subtitles and the path of the video, so nobody can guess it |

## Requirements

Jellyfin 12.0 or later. Built against 12.0.0, tested with 12.4 on Windows and Debian 13, and on an LG
TV with webOS 4.

Drawing needs the ffmpeg that every Jellyfin server has. If Jellyfin is set to another one, for
example a stand-in that sends the work to another machine, the plugin still uses the packaged one
when it finds it.

## Installing

1. In the dashboard, open **Plugins > Manage Repositories** and add this URL:

   ```
   https://raw.githubusercontent.com/MarcFauser/jellyfin-plugin-old-tv-subtitles/main/manifest.json
   ```

2. Install "Old TV Subtitles" from the plugin list.
3. Restart Jellyfin. On the TV, start the video again.

### Checking it

| Request | Expected |
|---|---|
| `GET /Plugins` (administrator) | "Old TV Subtitles", status `Active` |
| The server's log after an old LG has started a video with ASS subtitles | `1 styled subtitle(s) are sent as Pictures to "Mozilla/5.0 (Web0S; ...` and then `Drew the subtitles of ...` |

### Updating

The server does not update the plugin by itself (`autoUpdate` is off). A new version appears in the
plugin list and is installed there by hand, followed by a restart.

### Removing

Uninstall it in the dashboard and restart. The cache folder may stay, Jellyfin empties it within 30
days.

## Building

```powershell
.\build.ps1
```

or double-click `build.cmd`. It runs the tests and writes
`dist\Jellyfin.Plugin.OldTVSubtitles_<version>.zip`. Needs PowerShell 7 and the .NET SDK, at least
version 10; built with 11.0.101.

The tests draw with the real ffmpeg. It has to be in the PATH or in `tmp\ffmpeg`, which is not part
of the repository.

Only the tests:

```powershell
dotnet test --solution Jellyfin.Plugin.OldTVSubtitles.slnx
```

After cloning, run `.\install-git-hooks.ps1` once.

`.\build.ps1 -Changelog '...' -Publish` creates the GitHub release, downloads it again to compare
it, and then adds the version to `manifest.json`, the file behind the repository URL.

## License

[AGPL-3.0](LICENSE)

# History

What this plugin does and how it was built. The versioned list of changes lives in CHANGELOG.md.

## 2026-12-29 - First version

### The problem

On an LG TV with webOS 4, the Jellyfin app stops while it plays a video with styled subtitles
(ASS/SSA), mostly after seeking. The renderer of the web interface (`@jellyfin/libass-wasm`) needs
WebAssembly, which came with Chrome 57. The TV has Chrome 53, so the renderer runs as plain
JavaScript and takes several hundred MB, on TVs with 1.5 GB in all.

[ThePumilio/jellyfin-webos](https://github.com/ThePumilio/jellyfin-webos), an app for LG TVs, turns
the subtitles into plain text on the TV. A plugin does it on the server and works with the official
app too. None of that app's code is used here.

### Decisions

- **The version of the browser decides, not the brand.** Everything before Chrome 57 has the problem.
  The brand only decides the form, see below.
- **Pictures instead of text.** The web client writes the text of a subtitle into the page as HTML,
  cleaned by DOMPurify. An `img` with a style survives that. So the server can draw, and the TV needs
  no script and no change.
- **Text for everything that is not LG.** On other old TVs the client uses the browser's text track,
  where an `img` disappears without a trace.
- **Only the answer is changed.** A device that does not claim to draw ASS gets the subtitles burned
  into the video, because the server refuses to convert ASS for playback
  (`MediaStream.SupportsSubtitleConversionTo`, v12.4). So the TV has to keep claiming it, and the
  plugin puts another address into the answer. That is also why the server's own setting for burning
  in still works as a way to opt out.
- **A result filter instead of middleware.** It gets the answer as an object, before it is written
  and compressed. The sibling plugin *Missing Episodes Counter* had to use middleware, because the
  page it changes is a file.
- **No settings.** There is nothing a user could decide better than the version number.

### Drawing

Measured with three real episodes (160, 389 and 207 lines) and one made for it, with 3,510 lines in
two songs where every letter is a blurred line of its own.

- **Only moments in which something changes.** The first try let ffmpeg go through the whole episode
  at a fixed rate and write full pictures: 41 s. Now the plugin reads the times from the file and sets
  one empty picture to each: 2.4 to 4.4 s, on four cores 3.5 to 6.5 s, for the made one 20 s. So the
  answer can wait for the drawing, and every place is known when the list is written. The other plan,
  drawing when a picture is asked for, was not needed.
- **Small pictures instead of full ones.** A TV would have to unpack a whole screen for every line.
  Now a picture covers 3 to 9 percent of the screen. Parts with empty rows between them are pictures
  of their own, and the same text is stored once, even while something else moves.
- **Four changes a second at most.** The client looks for a new entry on `timeupdate`, which Chrome
  reports every 250 ms. More pictures would never be seen. Fades are removed, because a picture taken
  halfway through one would stay half transparent.
- **One ZIP file per track in the cache.** Jellyfin's cleanup deletes files one by one after 30 days
  and could take half of a track.

Three things that are easy to miss:

- **Drawing on a transparent background gives the wrong opacity.** Something half transparent comes
  out with a quarter. Everything is therefore drawn twice, on black and on white, and the difference
  is the opacity. That costs less than a second per episode.
- **Drawing on RGB pictures gives the wrong colors.** ffmpeg 8 and 9 then use the range of a video, so
  white becomes 235 instead of 255. Drawing in YUV and converting afterwards is right in 8.0, 8.1 and
  9.0.
- **Reading whole pictures from its pipe is slow on Windows:** 52 ms for a picture of 16 MB in one
  piece, 12 ms in pieces of 32 KB. This one is not ffmpeg's doing.

### On the page

- **Several lines at once** have to be one entry, because the client shows only the first that fits.
- **The place** is relative to an element with the shape of the video, fitted into the screen the way
  the browser fits the video. So black bars need no calculation, and it works in 4:3 and in 2.4:1.
- **The pictures of the next four moments** are named without being shown, so the browser has them
  when they are due. The time between two lines has an entry of its own for that. With only the next
  four pictures one was missing now and then for a sixtieth of a second, because the client had
  skipped a moment.
- **The plain text is in every entry as well,** hidden. With the setting "Native" the browser's text
  track ignores all HTML and shows it.

Time offsets, playback with conversion and a second subtitle track need nothing special: the entries
have the times of the video, and the client shifts them itself (read in `htmlVideoPlayer/plugin.js`,
v12.4, not tried).

### Tested

With the official package of Jellyfin 12.4.0, its web interface and the packed plugin, in Chromium
53.0.2785, the version LG names for webOS 4. It has no WebAssembly either.

| | without the plugin | with it |
|---|---|---|
| Memory of the page while jumping 8 times | from 218 up to 656 MB | 152 to 171 MB, also with 16 jumps |
| Picture missing while playing, 66 s, every frame checked | | never. After a jump for 2 frames |

Pictures of eight moments in four episodes look the same side by side as those of Jellyfin's own
renderer, and so do marks in the corners in 4:3, in 2.4:1 and with a subtitle file next to the video.

All tests also ran on Debian 13 with jellyfin-ffmpeg 8.1.4. 18 safeguards were broken on purpose, one
at a time, and each time a test failed. One test had been useless until then: it looked at a fade in
the one moment in which it was complete.

### On a real TV

The same evening on an LG TV with webOS 4 (Chrome 53.0.2785.34), over the internet, for 23 minutes: 28
videos started, 24 of them with styled subtitles, with jumps in between. Read in the logs of the
servers:

- The app did not restart. In the 27 hours before, it had started 44 times, 15 times out of a
  running video. Some of these may have been work on an app for the TV. The log does not tell.
- 256 pictures were sent, none failed. They had 8.5 KB on average and 39 KB at most, and took the
  server 1 ms each.
- Drawing took 0.4 to 2.0 s for tracks that only translate signs, and 3.6 to 6.6 s for full ones.
- The TV asks for the list 4 to 8 s after it asked for the video, also when nothing has to be drawn.
  So the drawing of a track with signs is hardly noticed.
- Signs, frames and colors looked right in photos of the screen.

One episode started without subtitles several times. That was not the plugin: Jellyfin remembers for
every user and video that the subtitles were switched off, and tells the TV so.

### Is there already something like it?

Looked at on 2026-12-29: about 200 repositories, Jellyfin's catalog and the issues. Nothing draws
subtitles on the server. The nearest:

- `ZombieEvil/jellyfin-plugin-ass-to-srt` writes a text file for every ASS track, for all devices.
- `DMNerd/jellyfin-light-subtitles` sends simplified ASS to Samsung TVs. The renderer still runs.

Jellyfin 13 may convert ASS for devices that do not claim it (jellyfin/jellyfin, pull request 16787).
That would give old TVs plain text without a plugin, but no pictures.

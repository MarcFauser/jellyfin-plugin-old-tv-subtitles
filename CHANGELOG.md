# Changelog

All notable changes to this project are documented in this file. HISTORY.md describes what the
plugin does and how it was built.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). The major version
is the Jellyfin line the plugin is for: **12.x** for Jellyfin 12. Every commit gets a version of
its own, except the one that adds a finished release to `manifest.json`.

## [12.0.2.0] - 2026-12-29

### Changed
- README.md and HISTORY.md say how the plugin did on a real LG TV with webOS 4. The plugin does the
  same as before.

## [12.0.1.0] - 2026-12-29

First published version.

### Added
- The license (AGPL-3.0), a logo for the plugin list, and how to install and update in README.md.

### Changed
- Two explanations in the source and in HISTORY.md say what was measured, not why. The plugin does
  the same as before.

## [12.0.0.0] - 2026-12-29

### Added
- LG TVs with webOS 1 to 4 get styled subtitles (ASS/SSA) as small pictures drawn by the server, with
  their fonts, colors and positions. Their browser has no WebAssembly, and Jellyfin's own renderer
  uses up the memory there.
- Other browsers before Chrome 57 get the same subtitles as plain text. Drawings are left out, and
  lines at the same time are shown together.
- Drawn subtitles are kept in Jellyfin's cache folder until nobody has watched them for 30 days.
- Plain text instead of pictures when drawing fails or takes longer than 30 seconds.
- Tests for recognizing the devices, reading the subtitle files, drawing with the real ffmpeg, the
  cache and the whole way from the first request to the picture.
- `build.ps1` runs the tests and packs one installable ZIP. With `-Publish` it also creates the
  GitHub release and updates `manifest.json`, the plugin repository.

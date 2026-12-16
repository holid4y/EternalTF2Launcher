# Changelog

All notable changes to Eternal TF2 Launcher are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [2.6.2] - 2026-12-16

### Fixed
- Eternal Sync gives up on a compressed download that stops halfway and tries again. It used to stay stuck until the system closed the connection.
- "Join the server when it's done" works when you start the installation from the server's details.
- Files are no longer removed while the game is running, and progress made so far is kept when a temporary file can't be deleted.
- The progress of a check no longer goes past 100%.
- Near me finds your region in games with few servers online.
- `eternal-sync`: the plugin and `--check` refuse what the launcher can't use: an IP, a port or a redirect.

## [2.6.1] - 2026-12-15

### Fixed
- Joining a server from the launcher with mods applied no longer drops you back to the main menu while the mods finish loading.

## [2.6.0] - 2026-12-15

### Added
- Eternal Sync: join a server with the orange Eternal Sync badge and the launcher offers to install everything it needs before the game opens, with the size, the space it takes and the address it comes from. Every file is checked against its SHA-256. You can stop and pick it up later, keep using the launcher while it downloads, or use the game's own downloads and have that choice remembered.
- The details of a compatible server show what you already have, and let you install without joining, verify every file or remove them.
- Compatible servers stay at the top of the list and have a filter of their own.
- `eternal-sync`: a kit for server owners, with the SourceMod plugin, the script that lists the files and a guide in English and Portuguese. Releases include it as `eternal-sync-kit.zip`.
- A public directory (`docs/sync/servers.json`) for compatible servers that don't show up in the usual lists.

### Changed
- The website link opens www.redeeternal.com.br.

### Fixed
- Near me no longer mistakes the region when many servers answer through a relay. It checks your time zone too.
- The release check in CI reads the version from the launcher pages of the site. It was still looking at the old front page.

## [2.5.0] - 2026-12-12

### Added
- Modpacks: install a GameBanana collection in one go, or make your own pack from your library and share it as a code or a file. A pack can be removed as a whole.
- Mod updates: the Mods tab checks GameBanana every few hours (or when you press Check updates) and offers newer files for mods you installed from there.
- Select several mods in the library to turn them on, off or delete them together. The game folder is rebuilt once.
- Sound previews have a player with pause and a seek bar, and downloaded previews are kept in a cache.
- Crosshair page in Config with the game's own crosshairs, size and color, a preview over light and dark backgrounds, and a note when your HUD draws a crosshair of its own.
- "Only changed" filter in Config.
- Quickplay in Servers: pick game modes and join the busiest nearby server that still has room, or roll another.
- Maintenance in the Launcher tab: a health check of the game folder and the preloader, and a cleaner that sends downloaded server files, sound caches, old logs and image caches to the trash.
- Your own palette, fonts, corner size and panel opacity, shareable as a theme code.
- QuickPrecache reuses its last build when the list of models hasn't changed, which saves several Wine compiles per build on Linux.
- Releases include a `SHA256SUMS.txt`.

### Changed
- Avalonia 12 and SkiaSharp 3.
- The license is plain MIT, without the extra clause about launcher patchers.
- Shorter texts in a few places, and American spelling throughout.

## [2.4.5] - 2026-12-08

### Changed
- Packaging script (`scripts/package.py`) now reads the `SoundFlow.Codecs.FFMpeg` version directly from `Eternal.Core.csproj` instead of hardcoding it.
- Release CI checks `docs/index.html` against the release tag alongside `Directory.Build.props`, `installer.iss` and `engine/eternal_engine/__init__.py`.
- Updated `xunit.v3` to `4.0.4` and `pyinstaller-hooks-contrib` to `2026.11`.

### Fixed
- Unpacked Windows release archives (`EternalLauncher-*-win-x64.zip`) with the frozen mod engine (`engine/eternal-engine.exe`) were detected as unmanaged instead of `WindowsLoose`, preventing self-updates. They are now recognized and update normally.
- Pending update folders and install results are now ordered by parsed version rather than lexicographical folder name (preventing `2.9.x` from sorting ahead of `2.10.x`).
- A failed cleanup of temporary `.part` files during update or GameBanana downloads no longer hides the underlying download error.
- `UpdateInstaller.Detect` now ignores relative `XDG_DATA_HOME` values, matching `AppPaths.Detect`.

## [2.4.4] - 2026-11-29

### Added
- Rubikon physics option in Config → Startup (`-rubikon`, shown with Show advanced) for Team Fortress 2.

### Fixed
- Hidden 18+ mods no longer appear in the Fresh on GameBanana row on the home page.
- Updated `SharpCompress` to `0.50.12` to reject malformed or crafted ZIP, TAR, RAR, 7z and BZip2 archives safely.

### Changed
- Updated Avalonia (`11.3.23`), `xunit.v3` (`4.0.3`), Python engine/build packages (`packaging 26.4`, `platformdirs 4.14.9`) and GitHub Actions (Node 24).

## [2.4.3] - 2026-11-20

### Fixed
- GameBanana image browsing no longer keeps off-screen pictures in memory indefinitely; cached images on disk are trimmed to 64 MB on exit or game switch.
- On Linux with Hyprland, tooltips open inside the launcher window instead of flickering.

## [2.4.2] - 2026-11-16

### Fixed
- Preserved user lines in `autoexec.cfg` when one of the launcher's block markers is missing.
- Prevented overwriting unreadable hit/kill sound lists and pending Steam-change lists when another program holds the file.
- Stopped a failed mod build from running twice in a row.
- Fixed update version parsing for tags without a patch number (e.g., `2.5`).

## [2.4.1] - 2026-11-13

### Fixed
- Preserved non-UTF-8 characters in `autoexec.cfg` and kept an exact backup in `autoexec.cfg.eternal-backup`.
- Prevented startup crashes or data loss when mod lists, server lists or pending Steam writes are damaged or locked.
- Stopped the server list from hanging indefinitely when offline.
- Improved error reporting when update downloads lose connection and logged engine failure causes in `launcher.log`.

## [2.4.0] - 2026-11-12

### Added
- Multi-game support for Team Fortress 2 Classified and Team Fortress 2: Gold Rush with isolated mods, settings, profiles, servers, screenshots and themes.
- Game picker in the bottom bar with game icons and transition animation.

### Changed
- Reduced idle CPU/GPU redraws when the launcher sits in the background.
- Removed the forced 240 FPS cap from the Balanced, Competitive and Max Performance presets.

### Fixed
- GameBanana downloads and previews now fail over across file servers and retry broken connections.
- Custom hit and kill sounds are loudness-matched to TF2's built-in sounds.
- First-start folder review no longer flags stock game config files as user configs.
- HUD mods install properly for games other than TF2.

For releases before `2.4.0`, see the [GitHub Releases](https://github.com/holid4y/EternalTF2Launcher/releases) page.

[2.6.2]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.6.1...v2.6.2
[2.6.1]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.6.0...v2.6.1
[2.6.0]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.5.0...v2.6.0
[2.5.0]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.4.5...v2.5.0
[2.4.5]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.4.4...v2.4.5
[2.4.4]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.4.3...v2.4.4
[2.4.3]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.4.2...v2.4.3
[2.4.2]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.4.1...v2.4.2
[2.4.1]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.4.0...v2.4.1
[2.4.0]: https://github.com/holid4y/EternalTF2Launcher/compare/v2.3.6...v2.4.0

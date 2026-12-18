# Changelog

All notable changes to Eternal TF2 Launcher are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [2.6.2] - 2026-12-16

### Fixed
- Eternal Sync now times out and retries stalled compressed downloads instead of hanging until the OS drops the socket.
- "Join the server when it's done" now triggers properly when starting an installation from the server details panel.
- Blocked server file removal while the game is running and preserved download progress when cleaning up a locked temporary file fails.
- Clamped verification progress reporting so it no longer exceeds 100%.
- Improved Near me region detection for games with low server counts.
- `eternal-sync`: plugin and `--check` now reject raw IP addresses, explicit ports, and redirects unsupported by the launcher.

## [2.6.1] - 2026-12-15

### Fixed
- Joining a server from the launcher with active mods no longer kicks back to the main menu while mods finish loading.

## [2.6.0] - 2026-12-15

### Added
- Eternal Sync pre-join downloader for servers tagged with `esync:<host>`: shows download size, disk usage, and FastDL host, verifies SHA-256 per file, supports pause/resume and background downloads, and remembers per-server fallback to standard TF2 downloads.
- Server details panel controls for Eternal Sync servers: inspect installed files, pre-install without joining, verify integrity, or remove synced files.
- Pinned Eternal Sync servers to the top of the server browser and added a dedicated filter toggle.
- `eternal-sync` server kit (`eternal-sync-kit.zip` release asset) containing the SourceMod plugin, manifest generator script, and EN/PT-BR setup docs.
- Public server directory (`docs/sync/servers.json`) for Eternal Sync servers absent from standard master lists.

### Changed
- Updated website links to point to `www.redeeternal.com.br`.

### Fixed
- Near me region detection now factors in local timezone to avoid misidentifying regions when servers report via relays.
- Updated CI release version validation to read from the launcher site pages instead of the old landing page.

## [2.5.0] - 2026-12-12

### Added
- Modpacks: bulk-install GameBanana collections, create packs from local mods, share as a code or file, and uninstall a pack as a unit.
- Mod update checks in the Mods tab (periodic and manual via Check updates) for GameBanana-installed mods.
- Multi-select actions in the mod library (enable, disable, delete) batched into a single game-folder rebuild.
- Audio preview player with pause, seek bar, and local preview caching.
- Crosshair section in Config with stock TF2 crosshairs, scale/color controls, light/dark preview backgrounds, and custom HUD crosshair conflict detection.
- "Only changed" filter in Config.
- Quickplay in Servers to filter by game mode and join or reroll the busiest nearby server with open slots.
- Maintenance tools in the Launcher tab: game-folder/preloader health check and trash cleanup for downloaded server files, sound caches, old logs, and image caches.
- Custom theme editor (palette, fonts, corner radius, panel opacity) with shareable theme codes.
- QuickPrecache build caching when the model list is unchanged, skipping redundant Wine compiles on Linux.
- `SHA256SUMS.txt` checksum file in GitHub releases.

### Changed
- Upgraded to Avalonia 12 and SkiaSharp 3.
- Switched license to standard MIT (removed the extra launcher-patcher clause).
- Standardized UI strings and American English spelling.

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

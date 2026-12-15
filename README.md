![Banner](https://i.postimg.cc/pXCpTvmx/banner2.png)

# Eternal TF2 Launcher

Manage settings, mods, servers and screenshots for Team Fortress 2, TF2 Classified and TF2: Gold Rush in one place. Each game keeps its own setup. Browse GameBanana, tune your settings or find a server, then press Play. Free for Windows and Linux.

[Download](../../releases/latest) · [Website](https://www.redeeternal.com.br/launcher/) · [Discord](https://discord.gg/D6sHkCYk5q)

For TF2 Casual, mod support is powered by [casual-pre-loader](https://github.com/cueki/casual-pre-loader), made by cueki and its contributors and bundled here unchanged.

## What you can do

- Switch between TF2, TF2 Classified and TF2: Gold Rush. Each game has its own mods, settings, profiles, servers and theme.
- Add mods as a VPK, a folder or a ZIP, RAR or 7z download. When two mods change the same file, the one higher in your list wins.
- Search GameBanana for mods and sounds, and listen to sound previews before you install them.
- Install a whole GameBanana collection at once, or pack your own mods into a code a friend can paste.
- Get told when a mod you installed from GameBanana has a newer file. Nothing is replaced until you say so.
- Use your own audio files as hit and kill sounds in Casual. Eternal brings them to TF2's volume, and each one has its own slider.
- Change settings with plain descriptions next to them, bind keys, pick a crosshair and share your whole setup.
- Browse community servers by map, players and ping, or press Quickplay and let Eternal pick one for the modes you like.
- Join servers with the Eternal Sync badge with every map, model and sound already installed. Own a server? [Make it compatible](eternal-sync/README.md).
- Look through your backpack with community and Steam Market prices.
- Crop, blur, draw on and upload your Steam screenshots.
- Pick one of eight themes, or make your own with an accent, a palette, fonts and rounder or sharper corners, and send it to someone as a theme code. Your screenshots can be the background.
- Check the game folder for problems and send old downloads, caches and logs to the trash.
- Updates download in the background and install when you quit.

## Supported games

Choose a game from the lower-left menu. Its settings, mods, profiles, servers, screenshots and news stay with it; the games' files are kept separate.

| Feature | Team Fortress 2 | TF2 Classified | TF2: Gold Rush |
|---|---|---|---|
| Mods and GameBanana | Yes | Yes | Yes |
| Settings | Full TF2 catalog | Options supported by the game | Options supported by the game |
| Servers, screenshots and news | Yes | Yes | Yes |
| Backpack prices | Yes | No | No |
| Hit and kill sounds | Yes | Not available | Not available |
| See-through weapons | Yes | No | No |

Many visual mods can load in Casual, but Valve's whitelist still applies. Hit and kill sounds, backpack prices and see-through weapons are currently TF2-only. A supported game that isn't installed yet appears in the menu with a link to its Steam page.

## Install

Download the latest release from the [releases page](../../releases/latest). The release builds include .NET and the mod engine, so you don't need to install either one separately. No admin rights are needed.

**Windows:** run `EternalLauncher-<version>-win-x64-setup.exe`, or extract the portable ZIP and open `EternalLauncher.exe`.

**Linux:**

```sh
tar xf EternalLauncher-*-linux-x64.tar.gz
cd EternalLauncher && ./install.sh
```

To uninstall, run `./install.sh --remove`. Your settings and mods stay on your computer. Install Wine on Linux if you want to use custom props, robots, pickups or flags.

## How it works

Your mod library stays in Eternal's data folder. Before the game starts, Eternal packs enabled mods into VPK files in that game's `custom` folder and prepares them with the preloader. The game starts through Steam; its executable isn't patched. Eternal won't change game files while that game is running. If a build is interrupted, Eternal restores the original files the next time it starts.

Valve's Casual whitelist still applies. Many visual mods can appear in Casual, including particles, skins, war paints, lightwarps, map textures, props and HUDs. Full player-model replacements may be reset by the server.

A mod that includes particles alongside models, sounds or scripts can appear as two entries. The preloader handles particle files separately, so you can enable those parts independently.

You can also start a game from Steam. Copy the launch line shown in Config → Launch Options into that game's Steam launch options. **Restore vanilla** removes Eternal's changes from the game and keeps your library ready for next time.

### What it changes in the game folder

- `tf/custom/`: the VPKs built from your enabled mods.
- `tf/tf2_misc_dir.vpk` and `tf/gameinfo.txt`: patched by the preloader so Casual loads those mods. **Restore vanilla** puts the originals back.
- `tf/cfg/autoexec.cfg`: one marked block at the end, only after you change a setting in Config.
- Steam's `screenshots.vdf` and `serverbrowser_hist.vdf`: when you edit or delete a screenshot, or add a favorite server.

## Your files and settings

The first time you open a game, Eternal checks its `custom` and `cfg` folders and shows you the files it found. Choose what to keep, import into your library or move to a backup. Nothing changes until you decide.

Settings you change go into one marked block at the end of `autoexec.cfg`; the rest of the file stays as it is. Eternal saves a backup as `autoexec.cfg.eternal-backup`. If mastercomfig is installed, the block goes in `cfg/overrides/autoexec.cfg`.

Before you import a shared setup, Eternal shows its launch options, binds and autoexec lines. Those lines replace yours only if you agree. When sharing your own setup, you choose whether your autoexec lines are included.

| | Windows | Linux |
|---|---|---|
| Settings and profiles | `%APPDATA%\Eternal TF2 Launcher` | `~/.config/eternal-launcher` |
| Mod library and logs | `%LOCALAPPDATA%\Eternal TF2 Launcher` | `~/.local/share/eternal-launcher` |
| Caches | `%LOCALAPPDATA%\Eternal TF2 Launcher\cache` | `~/.cache/eternal-launcher` |

The portable build keeps its files in a `userdata` folder beside the executable.

## Support

Ask for help on [Discord](https://discord.gg/D6sHkCYk5q). If something breaks, [open a GitHub issue](../../issues) and attach `logs/launcher.log`.

## Build from source

You'll need the .NET 10 SDK and Python 3.12 or newer for the engine.

```sh
dotnet run --project src/Eternal.App
dotnet test --project tests/Eternal.Core.Tests
python -m pip install -r engine/requirements.txt
python -m unittest discover -s engine/tests
```

To build release packages:

```sh
python -m pip install -r scripts/requirements-build.txt
python scripts/package.py --rid linux-x64 --freeze-engine
python scripts/package.py --rid win-x64 --freeze-engine --portable   # on Windows
iscc installer/installer.iss                                         # Windows installer
```

Pushing a `v*` tag builds the packages and Windows installer.

```
src/Eternal.Core            settings, autoexec, profiles, Steam, mods, inventory, pricing
src/Eternal.App             Avalonia UI
engine/eternal_engine       Eternal's adapter for the preloader
engine/vendor               casual-pre-loader, unmodified (UPSTREAM has the commit)
packaging, installer        Linux archive and Windows installer
```

Never edit `engine/vendor` by hand. To update it, run `python scripts/sync-preloader.py`, then run the engine tests.

## Credits

- [cueki](https://github.com/cueki) and the [casual-pre-loader](https://github.com/cueki/casual-pre-loader) contributors for the preloader.
- [backpack.tf](https://backpack.tf) and [pricedb.io](https://pricedb.io) for community prices.
- [GameBanana](https://gamebanana.com) and its creators for mods, sounds and downloads.
- Valve for TF2 and the Steam APIs used for news, inventories and Market prices.
- [Deadlock Mod Manager](https://github.com/deadlock-mod-manager/deadlock-mod-manager) for ideas on recovery and file conflicts.
- Jeremy Tribby and the Barlow Project Authors for the [Barlow](https://github.com/jpt/barlow) typeface.
- Built with [Avalonia](https://avaloniaui.net), [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), [SharpCompress](https://github.com/adamhathcock/sharpcompress), [SoundFlow](https://github.com/LSXPrime/SoundFlow), [FFmpeg](https://ffmpeg.org), [valve-parsers](https://pypi.org/project/valve-parsers/) and [PyInstaller](https://pyinstaller.org).

## License

Eternal is MIT licensed (see `LICENSE`). The bundled casual-pre-loader is GPL-3.0 and includes its own license. Barlow is under the SIL Open Font License. Eternal is not affiliated with Valve.

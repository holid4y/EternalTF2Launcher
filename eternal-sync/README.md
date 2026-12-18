# Eternal Sync

[Português](README.pt-BR.md)

Let players install every map, model, and sound of your server **before** they join. Your server gets an orange **Eternal Sync** badge in the Eternal launcher, goes to the top of the server list, and nobody sits through a download screen on every map change.

It works on top of the FastDL you already have. Players without the launcher keep downloading from the game, just like today.

| | Game download | Eternal Sync |
|---|---|---|
| When | One map at a time, while the game waits | Everything once, before the game opens |
| Files at a time | One | Up to 36 |
| Format | bz2 | zstd, with bz2 as a fallback |
| Check | None | Size and SHA-256 of every file |

On our server, 3,845 files (3.0 GB, 4.1 GB installed) took 4 min 53 s on a 100 Mbps connection, which is about as much as that connection can do.

## What you need

- A TF2 server with SourceMod 1.12. On an older one, compile `eternal_sync.sp` again. The kit should work for TF2 Classified and Gold Rush too, but we only run it on TF2.
- A FastDL on **https**. Any host works: nginx, Cloudflare R2, regular web hosting.
- Python 3.9 on the machine that has the FastDL files. `zstd` is optional, but installs get smaller and faster with it.

## Install

1. Download `eternal-sync-kit.zip` from the [latest release](https://github.com/holid4y/EternalTF2Launcher/releases/latest) and copy `addons` into your server's `tf` folder.

2. List your FastDL folder, the one with `maps/` and `materials/` inside:

   ```bash
   python3 eternal-sync.py /path/to/fastdl --name "My server"
   ```

   This writes `eternal-sync.json` and a `.zst` copy of the bigger files. Your `.bz2` files aren't touched. Run it again whenever you add or change files: only what changed is read. If your files live somewhere else (R2, S3, web hosting), upload the folder again, with `eternal-sync.json` last.

3. Check that everything is online:

   ```bash
   python3 eternal-sync.py --check https://fastdl.example.com/
   ```

4. Load the plugin with `sm plugins load eternal_sync` and type `sm_sync_status`. It shows the address the launcher will read, or what is missing.

That's it. The plugin reads `sv_downloadurl` and adds one tag to your `sv_tags`, like `esync:fastdl.example.com`. It puts the tag back when a map or a config changes `sv_tags`.

## Settings

`cfg/sourcemod/eternal_sync.cfg`:

| Cvar | Default | |
|---|---|---|
| `eternal_sync_url` | empty | Address of the folder with `eternal-sync.json`, if it isn't `sv_downloadurl` |
| `eternal_sync_advert` | `45` | Seconds after joining to tell the player about Eternal Sync. `0` turns it off |
| `eternal_sync_site` | launcher page | Page shown by `!sync` |

Players can type `!sync`. The texts are in `translations/eternal_sync.phrases.txt`, in English and Portuguese.

## Server behind a tunnel, or not in the list?

The launcher finds servers through public lists. If yours is behind playit.gg or another tunnel, or is usually empty, it may not be in them. Add it to [`docs/sync/servers.json`](../docs/sync/servers.json) with a pull request, or ask on [Discord](https://discord.gg/D6sHkCYk5q), and the launcher will always ask your server directly.

## What the launcher accepts

- Files in `maps`, `materials`, `models`, `particles`, and `sound`, with the file types the game uses in each one. No configs, no executables, no plugins.
- https addresses with a host name. No IP addresses, no ports.
- Up to 50,000 files.

Players see your domain and the size before anything downloads. Files go to the game's own `download` folder, anything that doesn't match its SHA-256 is thrown away, and the player can remove everything from the launcher later.

## Something isn't right

| | |
|---|---|
| No badge | Run `sm_sync_status`. `sv_downloadurl` has to start with `https://` |
| `sv_tags` is too long | Steam keeps 127 characters. Take some tags out |
| `--check` reports missing files | Upload the folder again, with `eternal-sync.json` last |
| Players get an old file | Run `eternal-sync.py` again: the list has the old SHA-256 |
| Your CDN caches everything | Don't cache `eternal-sync.json`. The other files can be cached forever, their address changes with the content |

MIT license, like the launcher.

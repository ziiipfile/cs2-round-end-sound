> [!CAUTION]
> This plugin **ships without music**. You put your songs into your own Workshop addon and attach it to the server. The step-by-step guide is below. Without an addon and a track list the plugin stays silent.

# CounterStrikeSharp - Round End Sound

[![GitHub release](https://img.shields.io/github/release/ziiipfile/cs2-round-end-sound?include_prereleases=&sort=semver&color=blue)](https://github.com/ziiipfile/cs2-round-end-sound/releases/)
[![License](https://img.shields.io/badge/License-GPLv3-blue)](#license--authors)
[![issues](https://img.shields.io/github/issues/ziiipfile/cs2-round-end-sound)](https://github.com/ziiipfile/cs2-round-end-sound/issues)

Round-end music for CS2 servers running [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp). Every player can turn the music on or off and pick their own volume in a keyboard-driven menu (W/S/A/D). Settings are kept between visits.

## Features

- 🎵 **Music after every round**: separate lists for T wins, CT wins and the end of the map.
- 🔊 **Per-player volume** (1-10). It changes instantly, even for the track that is already playing.
- 🎧 **"Music player" sound**: no position in the world, no echo, no distance fade (when the sound events are made with the script from this repository).
- 🎮 **Keyboard menu**: `!res` → W/S selects a row, A/D changes the value (it wraps around), E confirms.
- 💾 **Saved settings** per player (SteamID64).
- 🔀 **Smart shuffle**: every track plays once per cycle, recent tracks are not repeated.
- 🛡️ **Admin track order** for the next round end: `!resnext 5`.
- 🌍 **Translations**: English and Russian included, more can be added as JSON files.
- 🧰 **Addon script**: turns a folder of mp3/wav files into sound events, compiles them and writes the track list.

## Contents

- [How it works](#how-it-works)
- [Requirements](#requirements)
- [Installation](#installation)
- [Adding songs (Workshop addon)](#adding-songs-workshop-addon)
- [Track list `res_list.cfg`](#track-list-res_listcfg)
- [Configuration](#configuration)
- [Commands](#commands)
- [Menu](#menu)
- [Languages](#languages)
- [Admin permissions](#admin-permissions)
- [Plugin files on the server](#plugin-files-on-the-server)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)
- [Technical details](#technical-details)
- [Security](#security)
- [License & authors](#license--authors)

## How it works

```
Your mp3/wav ──► Workshop addon (sound events) ──► MultiAddonManager ──► players download the addon
                                                                           │
res_list.cfg (which events to play) ──► Round End Sound ──► round end ──► the track for every player
                                                                          at that player's volume
```

1. The songs live in a **Workshop addon** as *sound events*, e.g. `sound1`, `sound2`.
2. **MultiAddonManager** mounts the addon on the server, and players download it when they join.
3. **`res_list.cfg`** lists which events to play and when (T / CT / end of map).
4. At round end the plugin picks a track and starts it **for each player separately**, at that player's volume.

## Requirements

| What | Version | Why |
|---|---|---|
| CS2 dedicated server | current | Linux or Windows |
| [Metamod:Source](https://www.sourcemm.net/downloads.php?branch=dev) | 2.x (dev builds for CS2) | Plugin loader |
| [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp/releases) | **v1.0.381 or newer** (.NET 10 builds) | Runs the plugin. For a first install, take the **with-runtime** archive |
| [MultiAddonManager](https://github.com/Source2ZE/MultiAddonManager/releases) | current | Mounts your Workshop addon so that players download it |
| Your Workshop addon with songs | - | The music itself, see the [guide below](#adding-songs-workshop-addon) |

To **make the addon** (on your own PC):

| What | Why |
|---|---|
| Windows 10/11 + CS2 on Steam | Workshop Tools only run on Windows |
| **Counter-Strike 2 Workshop Tools** | Free CS2 DLC: compiles the sounds and publishes the addon |
| PowerShell 5.1+ (built into Windows) | Runs `tools/build_addon_events.ps1` |

To **build from source** (optional): [.NET 10 SDK](https://dotnet.microsoft.com/download).

## Installation

1. **Install Metamod:Source and CounterStrikeSharp** if you don't have them yet (follow their own guides). Check in the server console: `meta list` shows CounterStrikeSharp, and `css_plugins list` answers without errors.
2. **Install MultiAddonManager**: extract the archive into the server's `game/csgo/` and restart the server. Check: `meta list` shows MultiAddonManager.
3. **Download the plugin** from [Releases](https://github.com/ziiipfile/cs2-round-end-sound/releases/): `RoundEndSound-<version>.zip`.
4. **Extract** the `RoundEndSound` folder into `game/csgo/addons/counterstrikesharp/plugins/`. You get:
   ```
   addons/counterstrikesharp/plugins/RoundEndSound/RoundEndSound.dll
   addons/counterstrikesharp/plugins/RoundEndSound/lang/en.json
   addons/counterstrikesharp/plugins/RoundEndSound/lang/ru.json
   addons/counterstrikesharp/plugins/RoundEndSound/res_list.example.cfg
   ```
5. **Make the addon with your songs and attach it**: see the [guide below](#adding-songs-workshop-addon).
6. **Put the track list** `res_list.cfg` into `addons/counterstrikesharp/plugins/RoundEndSound/` (next to the DLL). If the file is missing, the plugin creates an empty template with hints on first start.
7. **Restart the server**, or run `css_plugins load RoundEndSound` in the server console.
8. **Check** the server console for a line like:
   ```
   [RES] tracks loaded: 25 (common 25, T 25, CT 25, map end 0) from .../res_list.cfg, volume 1.00
   ```
9. **Adjust the config** (optional): `addons/counterstrikesharp/configs/plugins/RoundEndSound/RoundEndSound.json`. It is created on first start. After editing: `css_plugins reload RoundEndSound` or change the map.

> [!TIP]
> To **update** the plugin, replace `RoundEndSound.dll` and the `lang` folder. Your `res_list.cfg`, config and saved player settings (`data/res_cookies.txt`) are not touched.

## Adding songs (Workshop addon)

CS2 lets a server change the volume of a sound for one player only for **sound events** from an addon. That is why the songs go into a Workshop addon. You set it up once; after that you just add files and publish an update.

### Step 1. Install CS2 Workshop Tools

Steam → Library → Counter-Strike 2 → ⚙ Properties → **DLC** → tick **Counter-Strike 2 Workshop Tools** and wait for the download.
To launch: start CS2 and choose **Launch Counter-Strike 2 Workshop Tools**.

### Step 2. Create the addon

In the Workshop Tools launcher, click **Create New Addon** and type a name, e.g. `example_addon`. Two folders appear (the paths are an example; yours depend on your Steam library):

```
D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\content\csgo_addons\example_addon   ← sources (your mp3 go here)
D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\csgo_addons\example_addon      ← compiled files (this is what gets published)
```

### Step 3. Prepare and add the songs

Put the files into the `sounds\music` folder of the addon **sources**:

```
content\csgo_addons\example_addon\
└── sounds\
    └── music\
        ├── 1.mp3      → event sound1
        ├── 2.mp3      → event sound2
        ├── 3.mp3      → event sound3
        └── final.mp3  → event music.final
```

Rules and tips:

- **Format**: `.mp3` or `.wav`, 44.1 or 48 kHz, stereo.
- **File names**: Latin letters, digits, `_` and `-` only, **no spaces**. The script skips other names with a warning.
- **Numbered files are the easiest**: `1.mp3`, `2.mp3`… → events `sound1`, `sound2`… An admin can then order a track by number: `!resnext 2`.
- **Length**: 15-40 second clips work better than whole songs. Every player downloads the addon, and 300 full songs add up to hundreds of megabytes.
- **Loudness**: normalize the tracks (for example to -14 LUFS in Audacity or foobar2000), otherwise some tracks will be much louder than others.

### Step 4. Create the sound events with the script

Download this repository (**Code → Download ZIP**) and extract it. Open PowerShell in the extracted folder and run, with your own game path and addon name:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\build_addon_events.ps1 `
    -Game "D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive" `
    -Addon example_addon
```

The script:

1. Writes `content\csgo_addons\example_addon\soundevents\soundevents_addon.vsndevts` with one event per file. The previous file is kept next to it as `soundevents_addon.vsndevts.bak_<date>`.
2. Compiles all mp3/wav files and the events with `resourcecompiler.exe` from Workshop Tools. The compiled files go to `game\csgo_addons\example_addon\`.
3. Creates or extends `res_list.cfg` in the current folder: new songs are appended as `= BOTH`, and your own lines, tags and comments are kept.

Script parameters:

| Parameter | Default | Description |
|---|---|---|
| `-Game` | - (required) | CS2 folder: `...\steamapps\common\Counter-Strike Global Offensive` |
| `-Addon` | - (required) | Addon name (folder in `content\csgo_addons`) |
| `-MusicFolder` | `music` | The `sounds\<name>` subfolder with the songs |
| `-ResList` | `.\res_list.cfg` | Where to write the track list |
| `-MusicOnly` | off | Don't create events for the other folders in `sounds\` |

> [!NOTE]
> For the other folders in `sounds\` (e.g. `sounds\quake\headshot.wav`) the script also creates events named like `quake.headshot`. They are handy for other plugins and are not added to `res_list.cfg`. Use `-MusicOnly` if you don't want them.

> [!WARNING]
> The script **rewrites** `soundevents_addon.vsndevts` completely. Events you wrote by hand survive only in the `.bak` copy. If you maintain the file by hand, use step 4b instead.

<details>
<summary><b>Step 4b. By hand, without the script</b></summary>

Create `content\csgo_addons\example_addon\soundevents\soundevents_addon.vsndevts`. The file name must be **exactly this**: the game loads it from the addon automatically. A full example is in [`examples/soundevents_addon.vsndevts`](examples/soundevents_addon.vsndevts). One event looks like this:

```
"sound1" =
{
    type = "csgo_mega"
    volume = 1.0
    pitch = 1.0
    mixgroup = "UI"
    use_world_position = false
    use_distance_volume_mapping_curve = true
    distance_volume_mapping_curve =
    [
        [ 0.0, 1.0, 0.0, 0.0, 2.0, 3.0, ],
        [ 100000.0, 1.0, 0.0, 0.0, 2.0, 3.0, ],
    ]
    use_distance_unfiltered_stereo_mapping_curve = true
    distance_unfiltered_stereo_mapping_curve =
    [
        [ 0.0, 1.0, 0.0, 0.0, 2.0, 3.0, ],
        [ 100000.0, 1.0, 0.0, 0.0, 2.0, 3.0, ],
    ]
    distance_effect_mix = 0.0
    occlusion_frequency_scale = 0.0
    reverb_wet = 0.0
    reverb_source_wet = 0.0
    ducking_bypass = 1.0
    vsnd_pause_with_game = false
    vsnd_files_track_01 = "sounds/music/1.vsnd"
}
```

- `vsnd_files_track_01` is the file path **with the `.vsnd` extension**, even if the source is `.mp3`.
- `use_world_position = false`, flat distance curves and zero `reverb`/`occlusion` make it sound like a music player, with no position in the world.

Compile the sounds and the events (use your own game path):

```bat
cd /d "D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive"
game\bin\win64\resourcecompiler.exe -r -i "content\csgo_addons\example_addon\sounds\*.mp3" -nop4
game\bin\win64\resourcecompiler.exe -i "content\csgo_addons\example_addon\soundevents\soundevents_addon.vsndevts" -nop4
```

</details>

### Step 5. Publish the addon to the Steam Workshop

1. Launch **Counter-Strike 2 Workshop Tools** and pick your addon.
2. Open the **Workshop Manager** (the publishing tool in Workshop Tools), select the addon, and fill in the title, description and preview image.
3. Visibility: **Public** or **Unlisted**. **Private does not work**: the server and the players can't download it.
4. Click **Publish** and wait for the upload.
5. Open the addon page in Steam and copy its **ID** from the address: `https://steamcommunity.com/sharedfiles/filedetails/?id=1234567890` → `1234567890`.

> [!IMPORTANT]
> - Only the **compiled** content of `game\csgo_addons\<addon>` is published. If the Workshop Manager says there are no changes, the new files were not compiled: run the script again.
> - Workshop Tools pack only the folders listed in `game\csgo\gameinfo.gi` → `AddonConfig` → `VpkDirectories`. `sounds` and `soundevents` are there by default.

Valve's documentation: [Counter-Strike 2 Workshop Tools](https://developer.valvesoftware.com/wiki/Counter-Strike_2_Workshop_Tools).

### Step 6. Attach the addon to the server

Open `game/csgo/cfg/multiaddonmanager/multiaddonmanager.cfg` on the server (create it if it doesn't exist) and add the addon ID:

```
mm_extra_addons "1234567890"
```

Several addons are separated by commas: `mm_extra_addons "1234567890,1234567891"`. Restart the server. Players download the addon when they join.

### Step 7. Upload the track list

The script from step 4 created `res_list.cfg`. Upload it to `addons/counterstrikesharp/plugins/RoundEndSound/res_list.cfg` on the server and run `res_reload` in the server console (or change the map).

### Adding more songs later

1. Put the new files into `content\csgo_addons\example_addon\sounds\music\` (e.g. `26.mp3`, `27.mp3`).
2. Run the script from step 4 again. It appends the new tracks to your `res_list.cfg` and leaves the existing lines alone.
3. Publish the addon update (step 5). The ID stays the same.
4. Upload the updated `res_list.cfg` to the server and run `res_reload`.
5. Restart the server or change the map so that the server and the players get the new addon version.

## Track list `res_list.cfg`

It lives next to the plugin: `addons/counterstrikesharp/plugins/RoundEndSound/res_list.cfg`. One line, one sound event:

```
// comment
sound1 = BOTH
sound2 = BOTH
sound3 = T          // terrorist wins only
sound4 = CT         // counter-terrorist wins only
music.intro = ALL
music.final = MAPEND
```

| Tag | When it plays |
|---|---|
| `BOTH` (or no tag) | After any round |
| `T` | Only when the terrorists win the round |
| `CT` | Only when the counter-terrorists win the round |
| `MAPEND` | Only at the end of the map (match results screen) |
| `ALL` | After rounds and at the end of the map |

- Comments start with `//`, `#` or `;`.
- The event name is the quoted name in `soundevents_addon.vsndevts`. Write it exactly as in the events file.
- If there are no tracks for T or CT, the common (`BOTH`) list plays.
- If there are no `MAPEND` tracks, the usual round-end track plays at the end of the map.
- Duplicates are skipped with a warning in the console.
- After editing, run `res_reload`; no restart needed.

Ready-made example: [`examples/res_list.cfg`](examples/res_list.cfg).

## Configuration

File: `addons/counterstrikesharp/configs/plugins/RoundEndSound/RoundEndSound.json`. It is created on the plugin's first start. Example with all defaults:

```json
{
  "Enable": true,
  "Volume": 1,
  "DefaultEnabled": true,
  "DefaultLevel": 10,
  "Random": true,
  "History": 80,
  "CommonSounds": false,
  "MapEndSound": true,
  "StopPrevious": true,
  "StopOnRoundStart": false,
  "AnnounceConnect": true,
  "AnnounceDelay": 20,
  "ChatCommands": [
    "res"
  ],
  "MenuTimeout": 30,
  "SoundsList": "res_list.cfg",
  "VolumeParam": "volume",
  "AdminFlag": "@css/root",
  "AdminSteamIds": [
    "76561198000000000"
  ],
  "Debug": false,
  "ConfigVersion": 1
}
```

| Option | Default | Description |
|---|---|---|
| `Enable` | `true` | Turn the whole plugin on or off |
| `Volume` | `1` | Global volume multiplier, `0.0` to `3.0`. A player's volume = `Volume × level / 10`. If all music is too quiet, try `1.5` or `2` |
| `DefaultEnabled` | `true` | Whether music is on for a new player until they change it |
| `DefaultLevel` | `10` | Volume of a new player, `1` to `10` |
| `Random` | `true` | `true`: shuffled, every track once per cycle, no back-to-back repeats. `false`: list order |
| `History` | `80` | How many recent tracks not to repeat (0-1000). Limited to half of the list |
| `CommonSounds` | `false` | `true`: one common list for every win, the `T`/`CT` tags are ignored |
| `MapEndSound` | `true` | At the end of the map, play a track from the `MAPEND` list (if it isn't empty) |
| `StopPrevious` | `true` | Stop the previous track before starting a new one |
| `StopOnRoundStart` | `false` | Stop the music when a new round starts |
| `AnnounceConnect` | `true` | Chat hint for a joining player: "type !res" |
| `AnnounceDelay` | `20` | Seconds after joining before the hint is shown |
| `ChatCommands` | `["res"]` | Chat commands that open the menu (without `!`). Add your own: `["res", "music"]` |
| `MenuTimeout` | `30` | Seconds without a key press before the menu closes without saving. `0` = never |
| `SoundsList` | `res_list.cfg` | Track list file. A relative path is relative to the plugin folder |
| `VolumeParam` | `volume` | Name of the volume parameter in the sound event. **Don't change it** |
| `AdminFlag` | `@css/root` | CounterStrikeSharp permissions for admin commands, comma separated: `"@css/root,@css/generic"` |
| `AdminSteamIds` | `[]` | SteamID64s of players who get admin commands without CSS permissions |
| `Debug` | `false` | Verbose log in the server console (`[RES][debug] ...`) |
| `ConfigVersion` | `1` | CounterStrikeSharp service field, leave it alone |

> [!WARNING]
> The config is JSON: every value except the last one in a block needs a **comma** after it. An error like `'"' is invalid after a value. Expected either ',', '}', or ']'` in the console means a comma is missing (the line number is in the error). Any JSON validator can check the file.

## Commands

### Players (chat)

| Command | Description |
|---|---|
| `!res` | Open the settings menu (or close it if it is open). `/res` does the same without showing the message in chat |

### Admins (chat)

| Command | Description |
|---|---|
| `!resnext <number>` | Order a track for the next round end (or map end). `!resnext 5` = event `sound5` |
| `!resnext <name>` | Same, by event name: `!resnext music.final` |
| `!resnext cancel` | Cancel the order |
| `!resnext` | Show which track is ordered |

### Console (server, RCON or an admin's `~` console)

| Command | Description |
|---|---|
| `res_play [number or name]` | Play a track to everyone right now. Random without an argument |
| `res_next <number or name> \| cancel` | Same as `!resnext` |
| `res_status` | Status: tracks, players, saved settings, ordered track, last 10 tracks |
| `res_reload` | Reload `res_list.cfg` without a restart |

From the server console (or RCON) these always work. In a player's `~` console only with admin permissions (see [below](#admin-permissions)).

## Menu

`!res` opens the menu in the middle of the screen. While it is open the player stands still, so the keys don't move the character. A player in the air is held only after landing, so the menu can't be used to hang in the air.

```
Round End Sound
► Round-end music: ◄ ON ►
Volume: ■■■■■■■□□□ 7
[ Confirm ]
W/S - select   A/D - change   E - confirm   R - exit
```

| Key | Action |
|---|---|
| **W / S** | Row up / down |
| **A / D** | Change the value, wrapping around: ON ↔ OFF, volume 1…10 (after 10 comes 1) |
| **E** | On "Confirm": save and close. On other rows it works like D |
| **R** | Close without saving |

- If music is already playing, the volume changes **instantly** with A/D, so you can set it by ear.
- Changes are saved only with **Confirm**. Closing with R, typing `!res` again or the timeout (`MenuTimeout`) brings the previous settings back.
- Turning the music off and confirming stops the current track at once.

## Languages

Player-facing texts (menu, chat) come from `lang/<language>.json` next to the DLL. English (`en.json`) and Russian (`ru.json`) are included.

- The server language is set in `addons/counterstrikesharp/configs/core.json` → `"ServerLanguage"`, e.g. `"ru"`.
- A player can pick their own language with the CounterStrikeSharp command `!lang <code>`, e.g. `!lang ru`.
- To add a language, copy `en.json` to `<code>.json` (e.g. `de.json`) and translate the values. Keep `{0}`, `{1}` and `&nbsp;` as they are.
- If the `lang` folder is missing, the plugin falls back to built-in English.

Server console messages are always in English.

## Admin permissions

Admin commands (`!resnext`, and the `res_*` commands in a player's console) are allowed if **any** of these is true:

1. The player has a CounterStrikeSharp permission from `AdminFlag` (default `@css/root`). Permissions are given in `addons/counterstrikesharp/configs/admins.json`:
   ```json
   {
     "example_admin": {
       "identity": "76561198000000000",
       "flags": ["@css/root"]
     }
   }
   ```
2. Or the player's SteamID64 is in `AdminSteamIds` in the plugin config (only once Steam has confirmed the player's ID, a few seconds after joining):
   ```json
   "AdminSteamIds": [ "76561198000000000" ]
   ```

A SteamID64 is a 17-digit number starting with `7656119…`. You can see it with `status` in the server console, or look it up from a profile link on sites like steamid.io.

## Plugin files on the server

```
game/csgo/
├── addons/counterstrikesharp/
│   ├── plugins/RoundEndSound/
│   │   ├── RoundEndSound.dll          ← the plugin
│   │   ├── lang/en.json, lang/ru.json ← translations
│   │   ├── res_list.cfg               ← your track list
│   │   ├── res_list.example.cfg       ← example from the release
│   │   └── data/res_cookies.txt       ← player settings (created automatically)
│   └── configs/plugins/RoundEndSound/
│       └── RoundEndSound.json         ← config (created automatically)
└── cfg/multiaddonmanager/
    └── multiaddonmanager.cfg          ← mm_extra_addons "your addon ID"
```

`data/res_cookies.txt` holds one line per player: `SteamID64 enabled(0/1) volume(1-10)`. To reset everyone's settings, delete the file while the server is stopped: a running plugin keeps the settings in memory and writes them back.

## Troubleshooting

<details>
<summary><b>No music at all</b></summary>

1. `css_plugins list`: is `Round End Sound` loaded?
2. On map change, does the server console show `[RES] tracks loaded: N` with N above zero? `0` means the list is empty or every line is commented out.
3. Do the names in `res_list.cfg` match the event names in the addon's `soundevents_addon.vsndevts`?
4. Does `meta list` show MultiAddonManager? Is the right ID in `mm_extra_addons` in `multiaddonmanager.cfg`?
5. Does a player download the addon when joining? Is the addon Public or Unlisted, not Private?
6. Has the player turned the music off in `!res`?
7. Set `"Debug": true` and run `res_play 1`: the console shows who got what.

</details>

<details>
<summary><b>The menu volume doesn't change the loudness</b></summary>

- `VolumeParam` must be `volume`.
- `res_list.cfg` must contain **event names** (`sound1`), not file paths (`sounds/music/1.vsnd`). Paths work as a fallback but always play at full volume.
- The events must be of type `csgo_mega`, like in the example above.

</details>

<details>
<summary><b>The sound comes from a point instead of "like a music player"</b></summary>

The events were made without `use_world_position = false` and flat distance curves. Recreate them with the script (step 4), publish the addon update and change the map.

</details>

<details>
<summary><b>The plugin doesn't load: JSON error</b></summary>

`RoundEndSound.json` is missing a comma or a quote. The line number is in the error (`LineNumber`). Fix it, or delete the file and the plugin creates a new one with defaults.

</details>

<details>
<summary><b>The menu shows keys like <code>menu.title</code> instead of text</b></summary>

The `lang` folder is incomplete, or a key is missing in your own translation file. Copy the `lang` folder from the release next to the DLL.

</details>

<details>
<summary><b>The Workshop Manager says there are no changes</b></summary>

Only compiled files from `game\csgo_addons\<addon>` are published. Run the script again (it recompiles everything) and restart Workshop Tools.

</details>

<details>
<summary><b>The track stops when the next round starts</b></summary>

Check `"StopOnRoundStart": false`. A new track also stops the previous one when `"StopPrevious": true`, which is expected.

</details>

## Building from source

```bash
git clone https://github.com/ziiipfile/cs2-round-end-sound.git
cd cs2-round-end-sound
dotnet build src/RoundEndSound.csproj -c Release
```

Output: `src/bin/Release/net10.0/` (`RoundEndSound.dll` and the `lang` folder).

**Releases** are built by GitHub Actions ([`.github/workflows/release.yml`](.github/workflows/release.yml)): change the version in [`src/Version.cs`](src/Version.cs) and push to `main`. `RoundEndSound-<version>.zip` and its `.sha256` checksum appear on the Releases page.

Repository layout:

```
src/                    plugin source (C#, CounterStrikeSharp)
src/lang/               translations
tools/                  build_addon_events.ps1: sound events, compiling and the track list for the addon
examples/               example res_list.cfg, RoundEndSound.json and soundevents_addon.vsndevts
.github/workflows/      automatic release builds
```

## Technical details

<details>
<summary>How per-player volume works</summary>

- The track is started for each player separately: `EmitSound` with a recipient filter of one player.
- While it starts, the plugin hooks the `CMsgSosStartSoundEvent` network message (id 208) and remembers the `soundevent_guid` of the new sound.
- Right after that the player gets `CMsgSosSetSoundEventParams` (id 210) with the `volume` parameter in `packed_params`. Entry layout: `[u32 name hash][u8 type = 4 (float)][u16 length = 4][f32 value]`. The hash is MurmurHash2 of the lowercase name with seed `0xB5D9F700`.
- A volume change in the menu sends the same message for the track that is playing, so the volume changes on the fly.
- Stopping a track: `CMsgSosStopSoundEvent`.
- Final volume: `Volume × level / 10`, at most 3.0.

</details>

## Security

- The plugin makes **no network requests** and sends nothing anywhere. The only data it stores is `data/res_cookies.txt` on your server: `SteamID64 enabled volume` for players who saved settings.
- Track names are checked before use: anything that could chain another console command (`;`, quotes, control characters) is rejected.
- `AdminSteamIds` only matches SteamIDs confirmed by Steam, not the ID a client claims.
- Every release has a `.sha256` checksum next to the zip; see [SECURITY.md](SECURITY.md) for how to check it and how to report a vulnerability privately.

## License & authors

Released under the [GNU General Public License v3.0](LICENSE).

**Author:** [@ziiipfile](https://github.com/ziiipfile)

**Co-author:** Claude (Anthropic), the AI assistant that helped write the code, the script and the documentation.

**Thanks to:**
- [Kandru/cs2-quake-sounds](https://github.com/Kandru/cs2-quake-sounds) (GPLv3) for the idea of sending a sound event's volume to a single player, and for the README layout.
- [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp) and [MultiAddonManager](https://github.com/Source2ZE/MultiAddonManager).

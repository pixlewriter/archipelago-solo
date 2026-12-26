# Archipelago Solo on Windows

The same screens and games as the Mac app, for 64-bit Windows 10 and 11.

**This is an early version.** See [what has been tested](#what-has-been-tested) before you rely on it, and
back up your saves first.

## Setting it up

The folder names are fixed. `%USERPROFILE%` is your own user folder, such as `C:\Users\You`.
You only need the parts for the games you play. The app says what is missing.

### 1. Archipelago, from source

The installed version won't do, because the app runs Archipelago's own Python files. You need
[Python 3.13](https://www.python.org/downloads/) and [Git](https://git-scm.com/download/win). In PowerShell:

    git clone --branch 0.6.8 https://github.com/ArchipelagoMW/Archipelago.git $HOME\Archipelago
    cd $HOME\Archipelago
    py -3.13 -m venv venv
    venv\Scripts\python ModuleUpdate.py --yes

### 2. The app

Download `Archipelago-Solo-Windows.zip` and extract it into your user folder. You should then have
`%USERPROFILE%\Archipelago Solo\App\Archipelago Solo.exe`. Open it from there: any other copy of the app
uses separate test runs.

The app isn't signed, so Windows may say it protected your PC. If you trust this download, choose
**More info > Run anyway**. To start it from Steam, use **Games > Add a Non-Steam Game to My Library**.

### 3. The games you want

Install each game through Steam, then add its Archipelago mod. "Mods" below is
`%USERPROFILE%\Archipelago Solo\Mods`, which you may have to make.

| Game | What to add |
|---|---|
| **Balatro** | [Lovely](https://github.com/ethangreen-dev/lovely-injector) (`version.dll`) in the game's folder. [Steamodded](https://github.com/Steamodded/smods) and [BalatroAP](https://github.com/BurndiL/BalatroAP) in `Mods\Balatro`, in folders named `Steamodded` and `BalatroAP`. `balatro.apworld` in `%USERPROFILE%\Archipelago\custom_worlds`. |
| **Stardew Valley** | [SMAPI](https://smapi.io). [StardewArchipelago](https://github.com/agilbert1412/StardewArchipelago) in `Mods\Stardew Valley`. |
| **Terraria** | tModLoader, and [the Archipelago mod](https://steamcommunity.com/sharedfiles/filedetails/?id=2922217554) from the Steam Workshop. Recipe Browser, Boss Checklist, Magic Storage and Ore Excavator are optional. |
| **shapez** | [shapezipelago](https://mod.io/g/shapez/m/shapezipelago) in shapez's normal mods folder, `%APPDATA%\shapez.io\mods`. |
| **HITMAN** | See below. |

Lovely also loads in your normal Balatro, where it uses `%APPDATA%\Balatro\Mods` as usual.

### HITMAN

1. Extract [Peacock](https://github.com/thepeacockproject/Peacock/releases) for Windows so that
   `%USERPROFILE%\Peacock-AP\chunk0.js` exists. Use a copy just for Archipelago, because the plugin replaces
   the normal unlocks.
2. From the [HITMAN world's releases](https://github.com/BenDipp/Archipelago/releases), put
   `hitman_woa.apworld` in `%USERPROFILE%\Archipelago\custom_worlds`, and `archipelago.plugin.js` in
   `%USERPROFILE%\Peacock-AP\plugins`.
3. For the list of items left on a mission, copy `solo-mission.plugin.js` from the app's folder to the same
   plugins folder.
4. Set HITMAN to a window or borderless. Exclusive full screen hides the popups and the list.
   **Ctrl+Alt+L** hides or shows the list.

Playing modded HITMAN is at your own risk.

## Where things are

| Folder | What |
|---|---|
| `%USERPROFILE%\Archipelago Solo\Runs` | your runs, each with its own `Saves` |
| `%USERPROFILE%\Archipelago Solo\Save backups` | copies of your own Terraria cloud saves |
| `%LOCALAPPDATA%\Archipelago Solo\Logs` | logs, for when something goes wrong |

## Building it

You need the .NET 10 SDK. It builds on Windows or on a Mac.

    dotnet test windows       every test; the ones that need Windows are skipped elsewhere
    windows/publish.sh        builds the zip into windows/build/

- `windows/Core`: runs, settings, the start and stop order, and the programs it runs
- `windows/App`: the screens, popups and corner list
- `windows/StardewSaveFolder`: keeps Stardew Valley's normal farms apart from a run's

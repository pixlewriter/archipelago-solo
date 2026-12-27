# Archipelago Solo

A Mac app for playing [Archipelago](https://archipelago.gg) randomizers, on your own or with friends. Pick a game,
choose settings, press **Play**. The app creates the run, starts everything it needs, and opens the
game with saves kept apart from your normal ones.

Works with **HITMAN World of Assassination, Balatro, Stardew Valley, Terraria and shapez**.

![The list of runs](docs/images/continue.png)

| Choosing settings | While you play |
|---|---|
| ![Settings](docs/images/settings.png) | ![Playing](docs/images/playing.png) |

| Hints | The spoiler log |
|---|---|
| ![Hints](docs/images/hints.png) | ![The spoiler log](docs/images/spoiler.png) |

- Keep as many runs as you like, each with its own progress.
- Conflicting settings are caught before the run is created.
- See the connection and every item you receive.
- Read the spoiler log in the app: search it, see what's left, or follow a walkthrough.
- Ask for a hint when you're stuck, and see where to look.
- Look up what any item does, including each step of the progressive ones.
- Share a game with friends in an online room, whatever games they play.
- Each run of Balatro, Stardew Valley, Terraria and shapez has its own save folder.

This is a personal, unofficial project. It isn't connected to Archipelago or to any of the games'
makers. You need your own copy of each game. **Back up your saves first.**

There is also an early [Windows test version](docs/WINDOWS.md). Nobody has played a game with it yet.

## Setting it up

You can download the app, but it needs the parts below, and their folder names are fixed. The app checks each game and says what is
missing, so you only need the parts for the games you play. It was made and tested on one Apple silicon
Mac, with the Steam versions of the games.

### 1. Archipelago, from source

The app runs Archipelago's own Python files, so the packaged download won't do. It must be in
`~/Archipelago`. Version 0.6.8 is what this was tested with.

    git clone --branch 0.6.8 https://github.com/ArchipelagoMW/Archipelago.git ~/Archipelago
    cd ~/Archipelago
    python3.13 -m venv venv
    venv/bin/python ModuleUpdate.py --yes

### 2. The games you want

Install each game through Steam, then add its Archipelago mod.

| Game | What to add |
|---|---|
| **Balatro** | [Lovely](https://github.com/ethangreen-dev/lovely-injector) (`liblovely.dylib`) in the game's folder. [Steamodded](https://github.com/Steamodded/smods) and [BalatroAP](https://github.com/BurndiL/BalatroAP) in `~/HITMAN-Archipelago/Mods/Balatro`, in folders named `Steamodded` and `BalatroAP`. `balatro.apworld` in `~/Archipelago/custom_worlds`. |
| **Stardew Valley** | [SMAPI](https://smapi.io) in the game's folder. [StardewArchipelago](https://github.com/agilbert1412/StardewArchipelago) in `~/HITMAN-Archipelago/Mods/Stardew Valley`. |
| **Terraria** | tModLoader, and [the Archipelago mod](https://steamcommunity.com/sharedfiles/filedetails/?id=2922217554) from the Steam Workshop. Recipe Browser, Boss Checklist, Magic Storage and Ore Excavator are optional. |
| **shapez** | [shapezipelago](https://mod.io/g/shapez/m/shapezipelago) in shapez's normal mods folder. |
| **HITMAN** | More work: see [hitman/README.md](hitman/README.md). |

### 3. The app

Download `Archipelago-Solo-Mac.zip` from the
[latest Mac release](https://github.com/pixlewriter/archipelago-solo/releases/latest), open it, and move
**Archipelago** to your Applications folder. It needs an Apple silicon Mac with macOS 15 or later.

The app isn't signed by a registered Apple developer, so macOS blocks it the first time. If you trust this
download, try to open it once, then go to **System Settings > Privacy & Security** and choose **Open Anyway**.

Your runs are kept in `~/HITMAN-Archipelago/Archipelago Games`, so replacing the app with a newer one doesn't
touch them. To start it from Steam, use **Games > Add a Non-Steam Game to My Library**.

To build it yourself instead, you need Xcode with Swift 6. A copy still in `build/` uses separate test runs,
so move it out before playing.

    git clone https://github.com/pixlewriter/archipelago-solo.git
    cd archipelago-solo
    scripts/build.sh

## Playing

1. Press **New game**, choose a game and its settings, then **Play**. Later, use **Continue**.
2. Follow the steps the app shows. Some games need a click or two to connect.
3. When you're done, quit the game, then press **Save and stop**.
4. To see what every place gives, open the **…** menu beside a run and choose **Show Spoiler Log**.

**Terraria:** your own Steam Cloud characters and worlds can also appear in its list. Only open the ones
you made for the run.

**HITMAN:** all runs share one Peacock profile, so quit HITMAN before switching runs.

## Hints

While you play, open **Hints** beside the items you've received. Press **Ask for a hint**, choose something you
still need, and the app shows which check gives it.

- **Hints cost points.** Every check earns a point, and a hint usually costs a tenth of the checks in your run.
  Archipelago keeps the count, in solo runs too.
- **You can choose the price.** Set **Hint price** when you make a run. In a solo run you can change it at any time,
  with **Change price** in the Hints tab or **Hint Price** in the run's menu. Hints you already have are then counted at
  the new price. In a shared run, whoever creates the room decides for everyone, and the app can't change it afterward.
- **Asking for something that isn't left in the run costs nothing.** If you joined someone else's room, the list
  shows everything in your game, because only the creator's app knows what the run contains.
- **In shared runs** you also see whose game an item is in, and which of your checks a friend is waiting for.
  Whoever is in the room may see that you asked.
- **If the connection drops while you ask,** the app doesn't ask again by itself, so you never pay twice. Check your
  hints first.

## What items do

![The item guide](docs/images/guide.png)

The **item guide** explains every item in all five games. Open it from **New game**, from a run's **…** menu, or while you
play. For a run it also shows how many you have and what the next copy of a progressive item gives. You can also click an
item under **Received** or **Hints**.

The same descriptions are here: [Balatro](docs/items/balatro.md), [HITMAN](docs/items/hitman.md),
[shapez](docs/items/shapez.md), [Stardew Valley](docs/items/stardew.md) and [Terraria](docs/items/terraria.md).
Balatro's own wording is only in the app, which reads it from your copy of the game.

## Playing with friends

Everyone plays their own game, and things you find can unlock items for someone else. The game is kept in a
room at [archipelago.gg](https://archipelago.gg), so you can play at different times.

**To start one:** choose your game and settings, open **Players**, and choose **With friends**. Add each
friend's settings file, then press **Create room** and send everyone the link.

**To join one:** if a friend is creating the room, send them your settings file first, using **Save settings
file** in **Players**. When you get the link, press **Join a room**, paste it, and pick your name.

Friends don't need this app. They can use any Archipelago setup and any of its games. Whoever creates the room
needs each game's Archipelago add-on installed.

- **What is uploaded:** the finished game, with everyone's player names and settings. The spoiler log stays on
  the computer that made it.
- **Anyone with the link can join as any player,** so only send it to your group. Rooms with a password
  aren't supported yet.
- **If the connection drops,** keep playing. Your checks are kept on your computer and sent once the room answers.
- **When someone reaches their goal,** their remaining items go to everyone else.
- **If archipelago.gg changes how uploading works,** the app keeps the game and shows how to upload it yourself.

## Working on it

- [Adding a game](docs/ADDING_A_GAME.md)
- `Sources/SoloCore`: runs, settings, the start and stop order, and the programs it runs
- `Sources/SoloApp`: the screens
- `helper`: Python that reads settings from Archipelago, creates runs and reads progress
- `hitman`: extra parts for HITMAN on the Mac

Commands:

    scripts/all-tests.sh         every test suite
    scripts/demo-pictures.sh     a picture of every screen, using sample data
    scripts/saves.py             checks that trying a game leaves the normal saves alone
    scripts/item-pages.py        writes docs/items again after a description changes
    scripts/build.sh             builds the app and its zip into build/
    scripts/local-website.sh     Archipelago's own website, on this computer only

To check shared games against that website, start it with `ROOM_TIMEOUT=25`, then run
`~/Archipelago/venv/bin/python Tests/real_website.py`. No test uses archipelago.gg.

The tests need Archipelago and the mods above, and one suite also needs Peacock. `scripts/install.sh`
replaced an earlier HITMAN-only app on the author's Mac; you don't need it.

Rules that protect progress:

1. The client must connect before HITMAN opens. Peacock keeps finished checks in one profile for all
   runs and swaps them only when HITMAN logs in.
2. Never start the server on a save that can't be read: it would replace it with an empty one.
   `GameStore.prepare` checks this and keeps `Progress backup.apsave` in the run's folder.
3. Never request Peacock's `/_wf/archipelago/checks`. Reading it empties it.
4. A new game must keep its saves in the run's own `Saves` folder. Prove it with `scripts/saves.py`
   before anyone plays it.

5. In a shared run, `helper/relay.py` stands between the game and the room. It writes each check to `unsent.json`
   before anything else, and removes it only when the room confirms it. It sends nothing until it knows the room
   holds this run's game.

## Credits

Everything here rests on other people's work: [Archipelago](https://github.com/ArchipelagoMW/Archipelago),
[Peacock](https://github.com/thepeacockproject/Peacock), the
[HITMAN world](https://github.com/BenDipp/Archipelago), and the mods linked above. None of them are included.

- The app icon is the Archipelago logo, © 2022 Krista Corkos and Christopher Wilson,
  [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/).
- `hitman/peacock` is based on Peacock and is under the [AGPL-3.0](hitman/peacock/LICENSE).
- Game pictures come from the Steam library on your own Mac. Those in the screenshots belong to the
  games' publishers.

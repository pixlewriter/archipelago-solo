# Adding a game

The example adds a made-up game called **Widgets**. The two parts to understand first:

- The **helper** (Python) asks Archipelago which settings a game has, creates runs and reads progress.
- The **app** shows those settings, then prepares, opens and recognizes the game. There are two: one in Swift
  for the Mac, and one in C# for Windows. Do the Mac one first, then [Windows](#7-windows).

## Before you write anything

Check these three things by hand. If one fails, the game doesn't fit the app as it is.

1. **Archipelago can create a run.** The game is in `~/Archipelago/worlds`, or its `.apworld` is in
   `~/Archipelago/custom_worlds`. Note its exact name, the `game = "..."` line in the world's code.
2. **The game and its Archipelago mod run on the Mac.** Many mods are Windows only.
3. **The game can keep its saves in a folder you choose.** Look for a launch option or an environment
   variable. The games here use:

   | Game | How |
   |---|---|
   | Balatro | `HOME` |
   | shapez | `APPDATA` |
   | Stardew Valley | `XDG_CONFIG_HOME`, and `--mods-path` for its mods |
   | Terraria | `-tmlsavedirectory` |

   This matters most. Opening someone's normal save while connected can damage it or mix up two runs.

**Back up the normal saves before the first try.** Add their folders to `places()` in `scripts/saves.py`, then:

    python3 scripts/saves.py backup widgets
    python3 scripts/saves.py snapshot widgets
    # open the game with an empty save folder, look around, and quit
    python3 scripts/saves.py compare widgets

It must print `No changes`. Quit Steam or turn off the game's Steam Cloud first, so a mistake isn't uploaded.

## 1. The helper

Create `helper/games/widgets.py`:

```python
from generic import World


def enough_parts(s):
    if s["goal_parts"] > s["total_parts"]:
        yield "Goal", f"You need {s['goal_parts']} parts to win, but only {s['total_parts']} are in the run."


game = World("Widgets", "W", rules=(enough_parts,), hidden={"some_option"})
```

- `"Widgets"` is Archipelago's exact name. `"W"` starts the player's name.
- `rules` catch settings that can't work together. Each gives a section name and a message. The section must
  match one from step 3.
- `hidden` leaves settings out; they keep Archipelago's defaults. Use it for multiplayer-only settings.
- `hidden_choices` leaves out single choices, `pick_one` turns a list into one choice, and `switches` adds
  on/off settings only the app uses.
- `hint_group` sorts items in the list of hints. It gets an item's name and the groups Archipelago puts it in, and
  returns a heading such as `"Weapons"`, or `None` to leave the item out, as for traps. Without it, everything is
  under "Other".

Then:

- Add it to `GAMES` in `helper/games/__init__.py`.
- Add its letter to `[BSTZ]` in `failure_reason` in `helper/creating.py`, so the player's name is left
  out of error messages.

**For the item guide,** create `helper/guides/widgets.py` and add it to `GUIDES` in `helper/guides/__init__.py`. Its
`describe(name, groups, slot)` returns what an item does, and a list saying what each copy gives, which is empty for most
items. `shapez.py` is the simplest example. Check each description against the mod or the game, and say so when you can't tell.
`left_out(world)` names items the app's settings can never give. A test fails if any other item has no description. Then add
the game to `scripts/item-pages.py` and run it to make its page.

**For shared runs:**

- `shared_deaths` is filled in by itself when the game uses Archipelago's usual death link option.
- `blocked(slot_data)` returns a sentence when the app can't set up another person's run of this game, such as one
  that needs extra mods. Terraria and Stardew Valley have examples.
- Progress in a room comes from the website. If your game counts something other than checks, its module also
  has to work from a `Seen`, as `hitman.py` does.

Progress is counted in checks. A game that needs something else can have its own module, like `hitman.py`.

## 2. How the game opens

Create `Sources/SoloCore/Setups/WidgetsSetup.swift`:

```swift
import Foundation

public struct WidgetsSetup: GameSetup {
    let app: URL
    private var program: URL { app.appending(path: "Contents/MacOS/widgets") }

    /// One line saying what isn't installed, or nil when everything is.
    public func missing() -> String? {
        FileManager.default.fileExists(atPath: program.path) ? nil : "Widgets isn't installed."
    }

    /// Runs before the game opens. Fill in the connection here if the mod reads it from a file.
    public func prepare(_ r: Run, port: Int) throws {
        try FileManager.default.createDirectory(at: r.saves, withIntermediateDirectories: true)
        let connection: [String: Any] = ["server": "localhost:\(port)", "player": r.player]
        try JSONSerialization.data(withJSONObject: connection)
            .write(to: r.saves.appending(path: "connection.json"), options: .atomic)
    }

    public func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: program.path, environment: ["WIDGETS_SAVES": r.saves.path],
                    folder: app.deletingLastPathComponent())
    }

    /// Whether a running program is this game, however it was opened.
    public func matches(path: String, command: String) -> Bool { path.hasSuffix("Widgets.app/Contents/MacOS/widgets") }
}
```

`matches` must also recognize the player's normal copy, opened from Steam. The app uses it to avoid mixing
that up with a run. Only write inside `r.saves`.

Add it to `setups` in `MacConfig.live`, in `Sources/SoloCore/MacServices.swift`:

```swift
.widgets: WidgetsSetup(app: steam.appending(path: "Widgets/Widgets.app")),
```

## 3. The settings screen

Create `Sources/SoloCore/Layouts/WidgetsLayout.swift`:

```swift
import Foundation

enum WidgetsLayout {
    static let layout = GameLayout(sections: [
        Section(SectionID("Goal"), [
            Row(id: "name", label: "Name"),
            Row(id: "goal_parts", label: "Parts to win"),
        ]),
    ], hasMore: true, summary: { s, _ in "Find \(s["goal_parts"]?.int ?? 0) parts to win" })
}
```

- Each `id` is the option's name in Archipelago. `name` is the run's name and is always first. **Players** is added to every game by itself.
- `hasMore: true` puts every setting you didn't list under **More settings**, so nothing is lost.
- `labels` gives choices friendlier names. `visible` on a row shows it only when it matters.

## 4. The app's list of games

| File | What to add |
|---|---|
| `Sources/SoloCore/GameKind.swift` | `widgets` in `GameKind`, and a `GameDefinition` in `all` (below) |
| `Sources/SoloCore/GameArt.swift` | its Steam app number, from its store page's address. Its picture comes from Steam |
| `Sources/SoloApp/Demo.swift` | `.widgets` in the list in `takePictures`, to get pictures of its settings |

```swift
GameDefinition(kind: .widgets, title: "Widgets", tagline: "Parts and machines", parts: [.server, .game],
               layout: WidgetsLayout.layout, steps: { _ in [Step("Press Connect, then start a new game.")] }),
```

`GameKind`'s name and the key in the helper's `GAMES` must be the same. **Don't leave out the definition:** the
Swift compiler reports a missing Steam number, but a missing definition makes the app crash when it opens.

`steps` are what the player still has to do in the game. If they differ the first time, use `r.isFirstTime`,
and pass an `isFirstTime` that looks for a real save.

## 5. Tests

- `helper/test_generic.py`: a class like `Shapez`. The shared tests then create a real run and send every
  setting through Archipelago. Add one test for each rule.
- `Tests/SoloCoreTests/OtherSetupTests.swift`: that the connection is filled in, the normal saves aren't
  touched, and each missing part is reported.

Then run `scripts/all-tests.sh`, and look at the screens with `scripts/demo-pictures.sh`.

## 6. Try it for real

Build with `scripts/build.sh` and open `build/Archipelago.app`. That copy uses test runs only.

1. Snapshot the normal saves again.
2. Start a run, connect, earn one check, and see that **Progress** goes up.
3. Quit, **Save and stop**, then **Continue**. The save and progress must still be there.
4. Start a second run and check that it doesn't show the first one's save.
5. `python3 scripts/saves.py compare widgets` must print `No changes`.

## 7. Windows

The Windows app reuses the helper and the wording of the settings screens. The rest needs its own version.

**Check the save folder again.** What works on the Mac may not work on Windows:

| Game | How on Windows |
|---|---|
| Balatro, shapez | `APPDATA` |
| Terraria | `-tmlsavedirectory` |
| Stardew Valley | nothing built in, so `windows/StardewSaveFolder` changes the answer Windows gives the game |

`scripts/saves_windows.py` has the same three commands as `saves.py`. Add the normal folders to its `places()`,
and the game's name to the list in `main()`.

**Export the settings screen.** This writes the sections, labels and help from step 3 to `shared/layouts.json`:

    UPDATE_LAYOUTS=1 scripts/swift-tests.sh

Run it whenever a Mac settings screen changes. A test fails if you forget.

**Then add the game to each of these:**

| File | What to add |
|---|---|
| `windows/Core/Setups/WidgetsSetup.cs` | how it opens (below) |
| `windows/Core/Windows/Live.cs` | `new FreshSetup(() => new WidgetsSetup(steam().Game("Widgets", "Widgets.exe")))` |
| `windows/Core/GameKind.cs` | `Widgets` in `GameKind`, and its `Steps` |
| `windows/Core/LayoutRules.cs` | its line in `Summary`, and in `Visible` any row that only shows sometimes |
| `windows/Core/SteamFolders.cs` | its Steam app number |

```csharp
namespace ArchipelagoSolo;

public sealed class WidgetsSetup(string? game) : IGameSetup
{
    public string? Missing() => game is not null && File.Exists(Path.Combine(game, "Widgets.exe")) ? null : "Widgets isn't installed.";

    public void Prepare(Run r, int port)
    {
        Directory.CreateDirectory(r.Saves);
        SafeFile.Replace(Path.Combine(r.Saves, "connection.json"),
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { server = $"localhost:{port}", player = r.Player }));
    }

    public OpenCommand Open(Run r) => new(Path.Combine(game!, "Widgets.exe"), [],
        new Dictionary<string, string> { ["WIDGETS_SAVES"] = r.Saves }, game!);

    public bool Matches(ProgramInfo p) => p.Name.Equals("Widgets.exe", StringComparison.OrdinalIgnoreCase);
}
```

Add tests to `windows/Core.Tests/SetupTests.cs`, then run `dotnet test windows`. It works on a Mac too, except
for a few tests that need Windows. `windows/publish.sh` builds the zip. Repeat step 6 on a Windows PC.

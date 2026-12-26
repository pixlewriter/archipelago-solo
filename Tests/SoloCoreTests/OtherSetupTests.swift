import Foundation
import Testing
@testable import SoloCore

private func json(_ url: URL) throws -> [String: AnyHashable] {
    try #require(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: AnyHashable])
}

@MainActor class SetupStage {
    let dir: URL
    init() throws { dir = try temporaryFolder() }
    func run(_ kind: GameKind, _ settings: Settings = [:]) async throws -> Run {
        let store = GameStore(root: dir.appending(path: "Games"), support: dir.appending(path: "S"), helper: FakeHelper())
        return store.run(for: try await store.create(name: "Ünï 1", kind: kind, settings: settings))
    }
    func put(_ path: String, _ text: String = "") throws {
        let url = dir.appending(path: path)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: url, atomically: true, encoding: .utf8)
    }
    func read(_ path: String) throws -> String { try String(contentsOf: dir.appending(path: path), encoding: .utf8) }
}

@MainActor final class ShapezSetupTests: SetupStage {
    private var setup: ShapezSetup { ShapezSetup(app: dir.appending(path: "shapez.app"), normal: dir.appending(path: "normal/shapez.io")) }
    private let old = #"{"player":"Old","address":"archipelago.gg","port":55555,"password":"x"}"#

    private func install(_ version: String = "0.6.3") throws {
        try put("shapez.app/Contents/MacOS/shapezio")
        try put("normal/shapez.io/mods/shapezipelago@\(version).js", "mod \(version)")
        try put("normal/shapez.io/saves/modsettings_shapezipelago__\(version).json", old)
        try put("normal/shapez.io/saves/savegame-1.bin")
    }

    @Test func connectionIsFilledIn() async throws {
        try install()
        let r = try await run(.shapez), file = r.saves.appending(path: "shapez.io/saves/modsettings_shapezipelago__0.6.3.json")
        try setup.prepare(r, port: 38281)
        #expect(try json(file) == ["player": r.player, "address": "localhost", "port": 38281, "password": ""])
        try #"{"player":"p","debugGeneratorLogDepth":2}"#.write(to: file, atomically: true, encoding: .utf8)
        try setup.prepare(r, port: 38281)
        #expect(try json(file)["debugGeneratorLogDepth"] as? Int == 2)
        #expect(try json(file)["player"] as? String == r.player)
    }

    /// The backup copy the game keeps would otherwise bring back older details.
    @Test func aDamagedSettingsFileIsReplaced() async throws {
        try install()
        let r = try await run(.shapez), file = r.saves.appending(path: "shapez.io/saves/modsettings_shapezipelago__0.6.3.json")
        try setup.prepare(r, port: 1)
        try "{".write(to: file, atomically: true, encoding: .utf8)
        try setup.prepare(r, port: 2)
        #expect(try json(file)["port"] as? Int == 2)
    }

    @Test func earlierOnlineGameDetailsAreUntouched() async throws {
        try install()
        try setup.prepare(try await run(.shapez), port: 38281)
        #expect(try read("normal/shapez.io/saves/modsettings_shapezipelago__0.6.3.json") == old)
        #expect(contents(dir.appending(path: "normal/shapez.io/saves")) == ["modsettings_shapezipelago__0.6.3.json", "savegame-1.bin"])
    }

    @Test func modVersionFollowsTheInstalledFile() async throws {
        try install("0.6.3")
        let r = try await run(.shapez)
        try setup.prepare(r, port: 38281)
        try FileManager.default.removeItem(at: dir.appending(path: "normal/shapez.io/mods/shapezipelago@0.6.3.js"))
        try install("0.7.0")
        try setup.prepare(r, port: 38281)
        #expect(contents(r.saves.appending(path: "shapez.io/mods")) == ["shapezipelago@0.7.0.js"])
        #expect(try json(r.saves.appending(path: "shapez.io/saves/modsettings_shapezipelago__0.7.0.json"))["player"] as? String == r.player)
    }

    @Test func missingPartsAreExplained() throws {
        #expect(setup.missing() == "shapez isn't installed.")
        try put("shapez.app/Contents/MacOS/shapezio")
        #expect(setup.missing() == "shapez's Archipelago mod isn't installed.")
        try install()
        #expect(setup.missing() == nil)
    }

    @Test func isFirstTimeUntilASaveExists() async throws {
        try install()
        let r = try await run(.shapez), d = GameDefinition.of(.shapez)
        try setup.prepare(r, port: 38281)
        #expect(d.isFirstTime(r.saves))
        #expect(d.steps(r) == [Step("Press Connect, then start a new game.")])
        try put("Games/\(r.game.folder.lastPathComponent)/Saves/shapez.io/saves/savegame-1.bin")
        #expect(!d.isFirstTime(r.saves))
        let later = Run(game: r.game, settings: [:], saves: r.saves, isFirstTime: false)
        #expect(d.steps(later) == [Step("Open your save. Don't press Connect first.")])
    }

    @Test func opensWithItsOwnFolder() async throws {
        let r = try await run(.shapez), c = setup.open(r)
        #expect(c.program == dir.path + "/shapez.app/Contents/MacOS/shapezio")
        #expect(c.environment == ["APPDATA": r.saves.path])
        #expect(setup.matches(path: c.program, command: ""))
    }
}

@MainActor final class TerrariaSetupTests: SetupStage {
    private var setup: TerrariaSetup { TerrariaSetup(game: dir.appending(path: "tModLoader"), workshop: dir.appending(path: "workshop"), cloud: dir.appending(path: "cloud"), backups: dir.appending(path: "backups")) }
    private let all = ["SeldomArchipelago", "RecipeBrowser", "BossChecklist", "OreExcavator", "MagicStorage", "SerousCommonLib"]
    private func install(_ mods: [String]) throws {
        try put("tModLoader/start-tModLoader.sh")
        for (i, m) in mods.enumerated() { try put("workshop/\(i)/2026.5/\(m).tmod") }
    }
    private func on(_ r: Run) throws -> [String] {
        try #require(try JSONSerialization.jsonObject(with: Data(contentsOf: r.saves.appending(path: "Mods/enabled.json"))) as? [String]).sorted()
    }

    @Test func onlyChosenModsAreOn() async throws {
        try install(all)
        let r = try await run(.terraria, ["mod_recipe_browser": .bool(true), "mod_boss_checklist": .bool(false),
                                          "mod_magic_storage": .bool(false), "mod_ore_excavator": .bool(true)])
        try setup.prepare(r, port: 38281)
        #expect(try on(r) == ["OreExcavator", "RecipeBrowser", "SeldomArchipelago"])
        #expect(try json(r.saves.appending(path: "ModConfigs/SeldomArchipelago_Config.json"))
                == ["name": r.player, "port": 38281, "address": "localhost"])
    }

    @Test func magicStorageBringsItsLibrary() async throws {
        try install(all)
        let r = try await run(.terraria, ["mod_magic_storage": .bool(true)])
        try setup.prepare(r, port: 38281)
        #expect(try on(r) == ["MagicStorage", "SeldomArchipelago", "SerousCommonLib"])
    }

    @Test func usualModListIsUntouched() async throws {
        try install(all)
        try put("Terraria/tModLoader/Mods/enabled.json", #"["CalamityMod"]"#)
        let r = try await run(.terraria)
        try setup.prepare(r, port: 38281)
        #expect(try read("Terraria/tModLoader/Mods/enabled.json") == #"["CalamityMod"]"#)
        #expect(setup.open(r).arguments == ["-tmlsavedirectory", r.saves.path])
    }

    @Test func missingWorkshopModIsExplained() async throws {
        #expect(setup.missing() == "tModLoader isn't installed.")
        try install(["RecipeBrowser"])
        #expect(setup.missing() == "Terraria's Archipelago mod isn't installed. Subscribe to it in the Steam Workshop.")
        try install(["SeldomArchipelago"])
        #expect(setup.missing() == nil)
        let r = try await run(.terraria, ["mod_boss_checklist": .bool(true)])
        #expect(throws: SoloError("BossChecklist isn't installed. Subscribe to it in the Steam Workshop.")) { try setup.prepare(r, port: 1) }
    }

    @Test func modsForAnOlderGameDontCount() throws {
        try put("tModLoader/start-tModLoader.sh")
        try put("workshop/1/2022.9/SeldomArchipelago.tmod")
        #expect(setup.missing() == "Terraria's Archipelago mod isn't installed. Subscribe to it in the Steam Workshop.")
    }

    @Test func isFirstTimeUntilAWorldExists() async throws {
        let r = try await run(.terraria), d = GameDefinition.of(.terraria)
        #expect(d.isFirstTime(r.saves))
        #expect(d.steps(r) == [Step("Make a new character and world, then open those. Any already listed are your own, so leave them alone.")])
        try put("Games/\(r.game.folder.lastPathComponent)/Saves/Worlds/My world.wld")
        #expect(!d.isFirstTime(r.saves))
        #expect(d.steps(Run(game: r.game, settings: [:], saves: r.saves, isFirstTime: false)) == [Step("Open this run's character and world. Any others listed are your own, so leave them alone.")])
    }

    /// The start of a real Terraria file, with only the name in it.
    private func character(_ name: String) throws -> Data {
        var d = Data([0x17, 1, 0, 0]) + Data("relogic".utf8) + Data([3]) + Data(count: 12)
        d += Data([UInt8(name.utf8.count)]) + Data(name.utf8)
        d += Data(count: 64 - d.count % 16)
        return try #require(TerrariaSave.crypt(d, encrypt: true))
    }
    private func world(_ name: String) -> Data {
        var d = Data([0x17, 1, 0, 0]) + Data("relogic".utf8) + Data([2]) + Data(count: 12)
        d += Data([1, 0, 34, 0, 0, 0, 0, 0, 0, 0] as [UInt8])  // one section, starting at byte 34
        return d + Data([UInt8(name.utf8.count)]) + Data(name.utf8) + Data(count: 8)
    }
    private func save(_ d: Data, _ f: URL, age: Double = 0) throws {
        try FileManager.default.createDirectory(at: f.deletingLastPathComponent(), withIntermediateDirectories: true)
        try d.write(to: f)
        try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -age)], ofItemAtPath: f.path)
    }

    @Test func theLastPlayedSaveOpensByItself() async throws {
        let r = try await run(.terraria), cloud = dir.appending(path: "userdata")
        let setup = TerrariaSetup(game: dir, workshop: dir, cloud: cloud, backups: dir)
        #expect(setup.open(r).arguments == ["-tmlsavedirectory", r.saves.path])
        try save(character("Old one"), r.saves.appending(path: "Players/a.plr"), age: 100)
        try save(character("Zoë B"), r.saves.appending(path: "Players/b.plr"))
        #expect(setup.open(r).arguments.count == 2)
        try save(world("The Deep: Two"), r.saves.appending(path: "Worlds/w.wld"))
        #expect(setup.open(r).arguments == ["-tmlsavedirectory", r.saves.path, "-skipselect", "Zoë B:The Deep: Two"])
        #expect(TerrariaSave.last(in: r.saves) == TerrariaSave(character: "Zoë B", world: "The Deep: Two"))
        let again = Run(game: r.game, settings: [:], saves: r.saves, isFirstTime: false)
        #expect(GameDefinition.of(.terraria).steps(again).first?.text.contains("Zoë B") == true)
        #expect(GameDefinition.of(.terraria).steps(again).last?.text.contains("Continue Anyway") == true)
        #expect(GameDefinition.of(.terraria).saveName(r.saves) == "Zoë B in The Deep: Two")
        #expect(GameDefinition.of(.balatro).saveName(r.saves) == nil)
        // A cloud save with the same name could be opened by mistake.
        try save(world("The Deep: Two"), cloud.appending(path: "1/105600/remote/tModLoader/worlds/x.wld"))
        #expect(setup.open(r).arguments.count == 2)
    }

    @Test func stepsOnlyPromiseWhatHappens() async throws {
        let r = try await run(.terraria), cloud = dir.appending(path: "userdata")
        try save(character("A"), r.saves.appending(path: "Players/a.plr"))
        try save(world("W"), r.saves.appending(path: "Worlds/w.wld"))
        let again = Run(game: r.game, settings: [:], saves: r.saves, isFirstTime: false)
        #expect(TerrariaSetup.steps(again, cloud: cloud)[0].text.contains("open by themselves"))
        try save(character("A"), cloud.appending(path: "1/105600/remote/tModLoader/players/A.plr"))
        #expect(TerrariaSetup.steps(again, cloud: cloud)[0].text.contains("isn't in the cloud"))
    }

    @Test func cloudSavesAreBackedUpBeforeEachSession() async throws {
        try install(all)
        let r = try await run(.terraria), mine = "cloud/7/105600/remote/tModLoader/players/Mine.plr"
        try setup.prepare(r, port: 1)  // no cloud saves: nothing to do
        try put(mine, "one")
        try setup.prepare(r, port: 1)
        try setup.prepare(r, port: 1)  // unchanged, so no second copy
        #expect(contents(dir.appending(path: "backups")).count == 1)
        try put(mine, "two")
        try setup.prepare(r, port: 1)
        let made = contents(dir.appending(path: "backups"))
        #expect(made.count == 2)
        #expect(try made.map { try read("backups/\($0)/7/tModLoader/players/Mine.plr") } == ["one", "two"])
        try put("blocked")
        let stuck = TerrariaSetup(game: dir.appending(path: "tModLoader"), workshop: dir.appending(path: "workshop"),
                                  cloud: dir.appending(path: "cloud"), backups: dir.appending(path: "blocked"))
        #expect(throws: SoloError("Your own Terraria saves in Steam Cloud couldn't be backed up, so Terraria wasn't opened.")) {
            try stuck.prepare(r, port: 1)
        }
    }

    @Test func namesTheGameWouldMisreadAreLeftToThePerson() async throws {
        let r = try await run(.terraria)
        let setup = TerrariaSetup(game: dir, workshop: dir, cloud: dir, backups: dir)
        try save(world("W"), r.saves.appending(path: "Worlds/w.wld"))
        for name in ["a:b", "-x", "+x"] {
            try save(character(name), r.saves.appending(path: "Players/a.plr"))
            #expect(setup.open(r).arguments.count == 2)
        }
        try save(Data("broken".utf8), r.saves.appending(path: "Players/a.plr"))
        #expect(TerrariaSave.last(in: r.saves) == nil)
        #expect(setup.open(r).arguments.count == 2)
    }

    @Test func dedicatedServersAreNotTheGame() {
        #expect(setup.matches(path: "/x/dotnet/dotnet", command: "/x/dotnet/dotnet tModLoader.dll -tmlsavedirectory /y"))
        #expect(!setup.matches(path: "/x/dotnet/dotnet", command: "/x/dotnet/dotnet tModLoader.dll -server"))
    }
}

@MainActor final class StardewSetupTests: SetupStage {
    private var setup: StardewSetup { StardewSetup(game: dir.appending(path: "Stardew"), mods: dir.appending(path: "Mods/Stardew Valley")) }

    @Test func stardewUsesItsOwnModsAndSaves() async throws {
        let r = try await run(.stardew), c = setup.open(r)
        #expect(c.program == dir.path + "/Stardew/StardewModdingAPI")
        #expect(c.arguments == ["--no-terminal", "--mods-path", dir.path + "/Mods/Stardew Valley"])
        #expect(c.environment == ["XDG_CONFIG_HOME": r.saves.path])
        #expect(c.folder.path == dir.path + "/Stardew")
        try setup.prepare(r, port: 38281)
        #expect(FileManager.default.fileExists(atPath: r.saves.path))
    }

    @Test func missingSmapiIsExplained() throws {
        #expect(setup.missing() == "Stardew Valley isn't installed.")
        try put("Stardew/Stardew Valley.dll")
        #expect(setup.missing() == "Stardew Valley's mod loader, SMAPI, isn't installed.")
        try put("Stardew/StardewModdingAPI")
        #expect(setup.missing() == "Stardew Valley's Archipelago mod isn't installed.")
        try put("Mods/Stardew Valley/StardewArchipelago/manifest.json")
        #expect(setup.missing() == nil)
    }

    @Test func isFirstTimeUntilAFarmExists() async throws {
        let r = try await run(.stardew), d = GameDefinition.of(.stardew)
        try put("Games/\(r.game.folder.lastPathComponent)/Saves/StardewValley/startup_preferences")
        #expect(d.isFirstTime(r.saves))
        try put("Games/\(r.game.folder.lastPathComponent)/Saves/StardewValley/Saves/Farm_1/Farm_1")
        #expect(!d.isFirstTime(r.saves))
        #expect(d.steps(Run(game: r.game, settings: [:], saves: r.saves, isFirstTime: false)) == [Step("Load this run's farm.")])
    }

    @Test func firstTimeStepsHaveServerAndNameToCopy() async throws {
        let r = try await run(.stardew)
        #expect(GameDefinition.of(.stardew).steps(r).compactMap(\.copy) == ["localhost:38281", r.player])
    }

    @Test func theNormalGameCountsAsOpen() {
        #expect(setup.matches(path: "./Stardew Valley", command: ""))
        #expect(setup.matches(path: "/x/StardewModdingAPI", command: ""))
        #expect(!setup.matches(path: "/x/StardewValleyWiki", command: ""))
    }
}

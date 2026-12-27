using System.Text;
using System.Text.Json.Nodes;
namespace ArchipelagoSolo.Tests;

public abstract class SetupStage : IDisposable
{
    protected readonly TempFolder Dir = new();
    public void Dispose() => Dir.Dispose();
    protected Task<Run> NewRun(GameKind k, Settings? s = null) => Make(k, s ?? []);
    private async Task<Run> Make(GameKind k, Settings s)
    {
        var store = new GameStore(Dir["Runs"], Dir["S"], new FakeHelper(), _ => { });
        return store.RunFor(await store.Create("Ünï 1", k, s));
    }
    protected static ProgramInfo Program(string path, string command = "") => new(1, 0, path, () => command);
    protected static string In(Run r, string path) => Path.Combine(r.Saves, path.Replace('/', Path.DirectorySeparatorChar));
    protected static void Same(string expected, string file) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(File.ReadAllText(file))), File.ReadAllText(file));
    protected static void Write(string file, string text) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); }
    protected static Run Again(Run r) => r with { IsFirstTime = false, Settings = [] };
}

public sealed class BalatroSetupTests : SetupStage
{
    private BalatroSetup Setup => new(Dir["Lib/Balatro"], Dir["Mods/Balatro"], Dir["balatro.apworld"]);

    [Fact] public async Task ConnectionFileIsWritten()
    {
        var r = await NewRun(GameKind.Balatro);
        ((IGameSetup)Setup).Prepare(r, 38281);
        Same($$"""{"APAddress":"localhost","APPort":38281,"APSlot":"{{r.Player}}","APPassword":""}""", In(r, "Balatro/APSettings.json"));
        // Continuing a run keeps everything else in its folder.
        Write(In(r, "Balatro/settings.jkr"), "the game's own");
        Setup.Prepare(r, 38281);
        Assert.Equal(["APSettings.json", "settings.jkr"], T.Contents(In(r, "Balatro")));
        Assert.Equal("the game's own", File.ReadAllText(In(r, "Balatro/settings.jkr")));
    }

    /// While the tutorial is unfinished, Balatro starts over instead of offering to continue a round.
    [Fact] public async Task TutorialIsAlreadyDoneInANewRun()
    {
        var r = await NewRun(GameKind.Balatro);
        Setup.Prepare(r, 1);
        Assert.Equal("""return {["tutorial_complete"]=true,}""", File.ReadAllText(In(r, "Balatro/settings.jkr")));
    }

    [Fact] public async Task OpensWithItsOwnModsAndSaves()
    {
        var r = await NewRun(GameKind.Balatro);
        var c = Setup.Open(r);
        Assert.Equal((Dir["Lib/Balatro/Balatro.exe"], Dir["Lib/Balatro"], false), (c.Program, c.Folder, c.HandsOver));
        Assert.Equal(new Dictionary<string, string> { ["APPDATA"] = r.Saves, ["LOVELY_MOD_DIR"] = Dir["Mods/Balatro"] }, c.Environment);
    }

    [Theory, InlineData("winmm.dll"), InlineData("version.dll")] public void MissingPartsAreExplained(string loader)
    {
        Assert.Equal("Balatro isn't installed.", Setup.Missing());
        Dir.Put("Lib/Balatro/Balatro.exe");
        Dir.Put("Mods/Balatro/Steamodded/version.lua");
        Assert.Equal($"Lovely isn't installed. Put its version.dll in {Dir["Lib/Balatro"]}", Setup.Missing());
        Dir.Put("Lib/Balatro/" + loader);
        Assert.Equal($"BalatroAP isn't installed. Put its folder in {Dir["Mods/Balatro"]}", Setup.Missing());
        Dir.Put("Mods/Balatro/BalatroAP/randomizer.lua");
        Assert.Equal($"balatro.apworld is missing. Put it in {Path.GetDirectoryName(Dir["balatro.apworld"])}", Setup.Missing());
        Dir.Put("balatro.apworld");
        Assert.Null(Setup.Missing());
        Assert.Equal("Balatro isn't installed.", new BalatroSetup(null, Dir["Mods/Balatro"], Dir["balatro.apworld"]).Missing());
    }

    /// The downloads unpack into folders with longer names, and Windows may put those inside another folder.
    [Fact] public void ModsAreFoundWhateverTheirFoldersAreCalled()
    {
        foreach (var f in new[] { "Lib/Balatro/Balatro.exe", "Lib/Balatro/version.dll", "balatro.apworld" }) Dir.Put(f);
        Assert.Equal($"Steamodded isn't installed. Put its folder in {Dir["Mods/Balatro"]}", Setup.Missing());
        Dir.Put("Mods/Balatro/smods-main/Steamodded-smods-a1b2c3/version.lua");
        Assert.Equal($"Steamodded is one folder too deep. Move Steamodded-smods-a1b2c3 out of smods-main, into {Dir["Mods/Balatro"]}", Setup.Missing());
        Dir.Put("Mods/Balatro/Steamodded-smods-a1b2c3/version.lua");
        Dir.Put("Mods/Balatro/BalatroAP-main/randomizer.lua");
        Assert.Null(Setup.Missing());
    }

    /// Any open Balatro counts, also one started from Steam.
    [Fact] public void AnyOpenBalatroIsFound()
    {
        Assert.True(Setup.Matches(Program(@"D:\S\Balatro\balatro.exe")));
        Assert.True(Setup.Matches(Program("Balatro.exe")));
        Assert.False(Setup.Matches(Program(@"C:\Balatro.exe\other.exe")));
    }
}

public sealed class ShapezSetupTests : SetupStage
{
    private ShapezSetup Setup => new(Dir["Lib/shapez.io"], Dir["normal/shapez.io"]);
    private const string Old = """{"player":"Old","address":"archipelago.gg","port":55555,"password":"x"}""";
    private static string Settings(string v) => $"shapez.io/saves/modsettings_shapezipelago__{v}.json";

    private void Install(string version = "0.6.3")
    {
        Dir.Put("Lib/shapez.io/shapezio.exe");
        Dir.Put($"normal/shapez.io/mods/shapezipelago@{version}.js", $"mod {version}");
        Dir.Put($"normal/{Settings(version)}", Old);
        Dir.Put("normal/shapez.io/saves/savegame-1.bin");
    }

    [Fact] public async Task ConnectionIsFilledIn()
    {
        Install();
        var r = await NewRun(GameKind.Shapez);
        Setup.Prepare(r, 38281);
        Same($$"""{"player":"{{r.Player}}","address":"localhost","port":38281,"password":""}""", In(r, Settings("0.6.3")));
        Write(In(r, Settings("0.6.3")), """{"player":"p","debugGeneratorLogDepth":2}""");
        Setup.Prepare(r, 38281);
        Same($$"""{"player":"{{r.Player}}","debugGeneratorLogDepth":2,"address":"localhost","port":38281,"password":""}""", In(r, Settings("0.6.3")));
    }

    [Theory, InlineData("{"), InlineData("[1]"), InlineData("")] public async Task ADamagedSettingsFileIsReplaced(string damaged)
    {
        Install();
        var r = await NewRun(GameKind.Shapez);
        Write(In(r, Settings("0.6.3")), damaged);
        Setup.Prepare(r, 2);
        Same($$"""{"player":"{{r.Player}}","address":"localhost","port":2,"password":""}""", In(r, Settings("0.6.3")));
    }

    [Fact] public async Task TheNormalFolderIsUntouched()
    {
        Install();
        Setup.Prepare(await NewRun(GameKind.Shapez), 38281);
        Assert.Equal(Old, File.ReadAllText(Dir["normal/" + Settings("0.6.3")]));
        Assert.Equal(["modsettings_shapezipelago__0.6.3.json", "savegame-1.bin"], T.Contents(Dir["normal/shapez.io/saves"]));
    }

    [Fact] public async Task ABrieflyLockedSettingsFileKeepsWhatItHad()
    {
        Install();
        var r = await NewRun(GameKind.Shapez);
        Setup.Prepare(r, 1);
        var file = In(r, Settings("0.6.3"));
        File.WriteAllText(file, """{"mine":1}""");
        Hold.For(file, 500);
        Setup.Prepare(r, 1);
        Assert.Contains("\"mine\":1", File.ReadAllText(file));
    }

    [Fact] public async Task ModVersionFollowsTheNewestInstalled()
    {
        Install("0.6.3");
        var r = await NewRun(GameKind.Shapez);
        Setup.Prepare(r, 1);
        Install("0.6.10");
        Setup.Prepare(r, 1);
        Assert.Equal(["shapezipelago@0.6.10.js"], T.Contents(In(r, "shapez.io/mods")));
        Assert.True(File.Exists(In(r, Settings("0.6.10"))));
    }

    [Fact] public void MissingPartsAreExplained()
    {
        Assert.Equal("shapez isn't installed.", Setup.Missing());
        Dir.Put("Lib/shapez.io/shapezio.exe");
        Assert.Equal("shapez's Archipelago mod isn't installed.", Setup.Missing());
        Install();
        Assert.Null(Setup.Missing());
    }

    [Fact] public async Task IsFirstTimeUntilASaveExists()
    {
        Install();
        var r = await NewRun(GameKind.Shapez);
        var d = GameDefinition.Of(GameKind.Shapez);
        Setup.Prepare(r, 1);
        Assert.True(d.IsFirstTime(r.Saves));
        Assert.Equal([new Step("Press Connect, then start a new game.")], d.Steps(r));
        Write(In(r, "shapez.io/saves/savegame-1.bin"), "");
        Assert.False(d.IsFirstTime(r.Saves));
        Assert.Equal([new Step("Open your save. Don't press Connect first.")], d.Steps(Again(r)));
    }

    [Fact] public async Task OpensWithItsOwnFolder()
    {
        var r = await NewRun(GameKind.Shapez);
        var c = Setup.Open(r);
        Assert.Equal(Dir["Lib/shapez.io/shapezio.exe"], c.Program);
        Assert.Equal(new Dictionary<string, string> { ["APPDATA"] = r.Saves }, c.Environment);
        Assert.True(Setup.Matches(Program(c.Program)));
    }
}

public sealed class FreshSetupTests
{
    [Fact] public void AGameInstalledWhileTheAppIsOpenIsFound()
    {
        using var dir = new TempFolder();
        dir.Put("steam/steamapps/libraryfolders.vdf", "");
        var all = Windows.Live.Config(dir["home"], dir["logs"], () => new(Directory.Exists(dir["steam"]) ? dir["steam"] : null)).Setups;
        Assert.Equal("Balatro isn't installed.", all[GameKind.Balatro].Missing());
        dir.Put("steam/steamapps/common/Balatro/Balatro.exe");
        Assert.StartsWith("Lovely isn't installed.", all[GameKind.Balatro].Missing());
    }

    [Fact] public void SteamInstalledWhileTheAppIsOpenIsFound()
    {
        using var dir = new TempFolder();
        string? steam = null;
        var c = Windows.Live.Config(dir["home"], dir["logs"], () => new(steam));
        Assert.Equal("Steam isn't installed.", c.Setups[GameKind.Hitman].Missing());
        steam = dir["steam"];
        Assert.Equal("Peacock isn't installed.", c.Setups[GameKind.Hitman].Missing());
        Assert.Equal([Path.Combine(steam, "steam.exe")], c.OpenSteam());
    }
}

public sealed class TerrariaSetupTests : SetupStage
{
    private TerrariaSetup Setup => new(Dir["tModLoader"], Dir["workshop"], Dir["userdata"], Dir["backups"]);
    private static readonly string[] All = ["SeldomArchipelago", "RecipeBrowser", "BossChecklist", "OreExcavator", "MagicStorage", "SerousCommonLib"];
    private void Install(params string[] mods)
    {
        Dir.Put("tModLoader/start-tModLoader.bat");
        Dir.Put("tModLoader/LaunchUtils/busybox64.exe");
        Dir.Put("tModLoader/dotnet/dotnet.exe");
        foreach (var m in mods) Dir.Put($"workshop/{m.Length}{m[0]}/2026.5/{m}.tmod");
    }
    private static string[] Start(Run r) => ["tModLoader.dll", "-tmlsavedirectory", r.Saves];  // these folders have a letter outside plain English

    [Fact] public async Task OnlyChosenModsAreOn()
    {
        Install(All);
        var r = await NewRun(GameKind.Terraria, new() { ["mod_recipe_browser"] = true, ["mod_boss_checklist"] = false, ["mod_magic_storage"] = false, ["mod_ore_excavator"] = true });
        Setup.Prepare(r, 38281);
        Same("""["SeldomArchipelago","OreExcavator","RecipeBrowser"]""", In(r, "Mods/enabled.json"));
        Same($$"""{"name":"{{r.Player}}","address":"localhost","port":38281}""", In(r, "ModConfigs/SeldomArchipelago_Config.json"));
    }

    [Fact] public async Task UnreadableSettingsStopTerraria()
    {
        Install(All);
        var r = await NewRun(GameKind.Terraria) with { Settings = null };
        Assert.Equal("This run's settings can't be read, so Terraria wasn't opened. Without them, mods your world needs could be left out.",
            Assert.Throws<SoloException>(() => Setup.Prepare(r, 1)).Message);
        Assert.False(File.Exists(In(r, "Mods/enabled.json")));
    }

    /// The starter loses letters that this PC's own language doesn't have, so .NET is started directly, as the starter would.
    [Fact] public async Task FoldersInAnyAlphabetReachTheGame()
    {
        Install(All);
        var r = await NewRun(GameKind.Terraria);
        r = r with { Saves = Dir["Łukasz/Saves"] };
        File.Delete(Dir["tModLoader/dotnet/dotnet.exe"]);
        Assert.Equal("Open tModLoader from Steam once and close it again, then try again. It has to finish setting itself up.",
            Assert.Throws<SoloException>(() => Setup.Prepare(r, 1)).Message);
        Dir.Put("tModLoader/dotnet/dotnet.exe");
        Setup.Prepare(r, 1);
        var c = Setup.Open(r);
        Assert.Equal(Dir["tModLoader/dotnet/dotnet.exe"], c.Program);
        Assert.Equal(["tModLoader.dll", "-tmlsavedirectory", r.Saves], c.Arguments);
        Assert.Equal("Disable", c.Environment["DOTNET_ROLL_FORWARD"]);
        Assert.StartsWith(Dir["tModLoader/Libraries/Native/Windows"] + ";", c.Environment["PATH"]);
        Assert.Equal(Dir["tModLoader"], c.Folder);
        Assert.True(Setup.Matches(Program(c.Program, $"\"{c.Program}\" tModLoader.dll -tmlsavedirectory")));
    }

    [Fact] public async Task PlainFoldersUseTheGamesOwnStarter()
    {
        var game = Path.GetFullPath("/Steam/tModLoader");
        var c = new TerrariaSetup(game, null, null, "/b").Open(await NewRun(GameKind.Terraria) with { Saves = "/Runs/Saves" });
        Assert.Equal(Path.Combine(game, "LaunchUtils", "busybox64.exe"), c.Program);
        Assert.Equal(["bash", "./LaunchUtils/ScriptCaller.sh", "-tmlsavedirectory", "/Runs/Saves"], c.Arguments);
        Assert.Equal("10", c.Environment["WINDOWS_MAJOR"]);
    }

    [Fact] public async Task ABrieflyLockedCloudSaveIsStillBackedUp()
    {
        Install(All);
        var r = await NewRun(GameKind.Terraria);
        Dir.Put("userdata/7/105600/remote/a.plr", "one");
        Hold.For(Dir["userdata/7/105600/remote/a.plr"], 500);
        Setup.Prepare(r, 1);
        Assert.Single(T.Contents(Dir["backups"]));
    }

    [Fact] public async Task MagicStorageBringsItsLibrary()
    {
        Install(All);
        var r = await NewRun(GameKind.Terraria, new() { ["mod_magic_storage"] = true });
        Setup.Prepare(r, 1);
        Same("""["SeldomArchipelago","MagicStorage","SerousCommonLib"]""", In(r, "Mods/enabled.json"));
    }

    [Fact] public async Task MissingModsAreExplained()
    {
        Assert.Equal("tModLoader isn't installed.", Setup.Missing());
        Install("RecipeBrowser");
        Dir.Put("workshop/1/2022.9/SeldomArchipelago.tmod");  // for an older Terraria
        const string mod = "Terraria's Archipelago mod isn't installed. Subscribe to it in the Steam Workshop.";
        Assert.Equal(mod, Setup.Missing());
        Assert.Equal(mod, new TerrariaSetup(Dir["tModLoader"], null, null, Dir["b"]).Missing());
        Install("SeldomArchipelago");
        Assert.Null(Setup.Missing());
        var r = await NewRun(GameKind.Terraria, new() { ["mod_boss_checklist"] = true });
        Assert.Equal("BossChecklist isn't installed. Subscribe to it in the Steam Workshop.", Assert.Throws<SoloException>(() => Setup.Prepare(r, 1)).Message);
    }

    [Fact] public async Task IsFirstTimeUntilAWorldExists()
    {
        var r = await NewRun(GameKind.Terraria);
        var d = GameDefinition.Of(GameKind.Terraria);
        Assert.True(d.IsFirstTime(r.Saves));
        Assert.Equal([new Step("Make a new character and world, then open those. Any already listed are your own, so leave them alone.")], d.Steps(r));
        Write(In(r, "Worlds/My world.wld"), "");
        Assert.False(d.IsFirstTime(r.Saves));
        Assert.Equal([new Step("Open this run's character and world. Any others listed are your own, so leave them alone.")], d.Steps(Again(r)));
    }

    /// The start of a real Terraria file, with only the name in it.
    private static byte[] Character(string name)
    {
        var n = Encoding.UTF8.GetBytes(name);
        byte[] d = [0x17, 1, 0, 0, .. "relogic"u8, 3, .. new byte[12], (byte)n.Length, .. n];
        return TerrariaSave.Crypt([.. d, .. new byte[64 - d.Length % 16]], encrypt: true);
    }
    private static byte[] World(string name)
    {
        var n = Encoding.UTF8.GetBytes(name);
        return [0x17, 1, 0, 0, .. "relogic"u8, 2, .. new byte[12], 1, 0, 34, 0, 0, 0, 0, 0, 0, 0, (byte)n.Length, .. n, .. new byte[8]];
    }
    private static void Save(byte[] d, string f, double age = 0)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllBytes(f, d);
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-age));
    }

    [Fact] public async Task TheLastPlayedSaveOpensByItself()
    {
        var r = await NewRun(GameKind.Terraria);
        Assert.Equal(Start(r), Setup.Open(r).Arguments);
        Save(Character("Old one"), In(r, "Players/a.plr"), age: 100);
        Save(Character("Zoë B"), In(r, "Players/b.plr"));
        Assert.Equal(Start(r), Setup.Open(r).Arguments);
        Save(World("The Deep: Two"), In(r, "Worlds/w.wld"));
        Assert.Equal([.. Start(r), "-skipselect", "Zoë B:The Deep: Two"], Setup.Open(r).Arguments);
        Assert.Equal(new TerrariaSave("Zoë B", "The Deep: Two"), TerrariaSave.Last(r.Saves));
        var d = GameDefinition.Of(GameKind.Terraria);
        Assert.Contains("Zoë B", d.Steps(Again(r))[0].Text);
        Assert.Contains("Continue Anyway", d.Steps(Again(r))[^1].Text);
        Assert.Equal("Zoë B in The Deep: Two", d.SaveName(r.Saves));
        Assert.Null(GameDefinition.Of(GameKind.Balatro).SaveName(r.Saves));
        // A cloud save with the same name could be opened by mistake.
        Save(World("The Deep: Two"), Dir["userdata/1/105600/remote/tModLoader/worlds/x.wld"]);
        Assert.Equal(Start(r), Setup.Open(r).Arguments);
    }

    [Fact] public async Task StepsOnlyPromiseWhatHappens()
    {
        var r = await NewRun(GameKind.Terraria);
        Save(Character("A"), In(r, "Players/a.plr"));
        Save(World("W"), In(r, "Worlds/w.wld"));
        Assert.Equal("Your character A and world W should open by themselves. If they don't, choose them, and leave any others alone.", TerrariaSetup.Steps(Again(r), Dir["userdata"])[0].Text);
        Save(Character("A"), Dir["userdata/1/105600/remote/tModLoader/players/A.plr"]);
        Assert.Equal("Open your character A and world W yourself. If you see a name twice, choose the one that isn't in the cloud.", TerrariaSetup.Steps(Again(r), Dir["userdata"])[0].Text);
    }

    [Fact] public async Task CloudSavesAreBackedUpBeforeEachSession()
    {
        Install(All);
        var r = await NewRun(GameKind.Terraria);
        const string mine = "userdata/7/105600/remote/tModLoader/players/Mine.plr";
        Setup.Prepare(r, 1);  // no cloud saves: nothing to do
        Assert.Empty(T.Contents(Dir["backups"]));
        Dir.Put(mine, "one");
        Setup.Prepare(r, 1);
        Setup.Prepare(r, 1);  // unchanged, so no second copy
        Assert.Single(T.Contents(Dir["backups"]));
        Dir.Put(mine, "two");
        Setup.Prepare(r, 1);
        Assert.Equal(["one", "two"], T.Contents(Dir["backups"]).Select(b => File.ReadAllText(Dir[$"backups/{b}/7/tModLoader/players/Mine.plr"])));
        Dir.Put("blocked");
        var stuck = new TerrariaSetup(Dir["tModLoader"], Dir["workshop"], Dir["userdata"], Dir["blocked"]);
        Assert.Equal("Your own Terraria saves in Steam Cloud couldn't be backed up, so Terraria wasn't opened.", Assert.Throws<SoloException>(() => stuck.Prepare(r, 1)).Message);
    }

    [Fact] public async Task NamesTheGameWouldMisreadAreLeftToThePerson()
    {
        var r = await NewRun(GameKind.Terraria);
        Save(World("W"), In(r, "Worlds/w.wld"));
        foreach (var name in new[] { "a:b", "-x", "+x" })
        {
            Save(Character(name), In(r, "Players/a.plr"));
            Assert.Equal(Start(r), Setup.Open(r).Arguments);
        }
        Save("broken"u8.ToArray(), In(r, "Players/a.plr"));
        Assert.Null(TerrariaSave.Last(r.Saves));
    }

    [Fact] public void DedicatedServersAreNotTheGame()
    {
        Assert.True(Setup.Matches(Program(@"C:\x\dotnet\dotnet.exe", @"C:/x/dotnet/dotnet tModLoader.dll -tmlsavedirectory C:\y")));
        Assert.False(Setup.Matches(Program(@"C:\x\dotnet\dotnet.exe", "dotnet tModLoader.dll -server")));
        Assert.False(Setup.Matches(Program(@"C:\x\notepad.exe", "notepad tModLoader.dll")));
    }
}

public sealed class HitmanSetupTests : SetupStage
{
    [Fact] public async Task OpensThroughSteam()
    {
        var setup = new HitmanSetup(Dir["Steam/steam.exe"], [(Dir["Peacock/chunk0.js"], "Peacock isn't installed.")]);
        Assert.Equal("Peacock isn't installed.", setup.Missing());
        Dir.Put("Peacock/chunk0.js");
        Assert.Null(setup.Missing());
        var c = setup.Open(await NewRun(GameKind.Hitman));
        Assert.Equal((Dir["Steam/steam.exe"], true), (c.Program, c.HandsOver));
        Assert.Equal(["steam://rungameid/1659040"], c.Arguments);
        Assert.True(setup.Matches(Program(@"D:\HITMAN 3\Retail\HITMAN3.exe")));
        Assert.False(setup.Matches(Program(@"D:\HITMAN 3\Launcher.exe")));
    }
}

public sealed class StardewSetupTests : SetupStage
{
    private StardewSetup Setup => new(Dir["Stardew"], Dir["Mods/Stardew Valley"], Dir["App/StardewSaveFolder.dll"]);

    [Fact] public async Task StardewUsesItsOwnModsAndSaves()
    {
        var r = await NewRun(GameKind.Stardew);
        var c = Setup.Open(r);
        Assert.Equal((Dir["Stardew/StardewModdingAPI.exe"], Dir["Stardew"], false), (c.Program, c.Folder, c.HandsOver));
        Assert.Equal(["--no-terminal", "--mods-path", Dir["Mods/Stardew Valley"]], c.Arguments);
        Assert.Equal(new Dictionary<string, string> { ["DOTNET_STARTUP_HOOKS"] = Dir["App/StardewSaveFolder.dll"], ["DOTNET_TieredCompilation"] = "0", ["SOLO_STARDEW_SAVES"] = r.Saves }, c.Environment);
        Setup.Prepare(r, 38281);
        Assert.True(Directory.Exists(r.Saves));
    }

    [Fact] public void MissingPartsAreExplained()
    {
        Assert.Equal("Stardew Valley isn't installed.", Setup.Missing());
        Dir.Put("Stardew/Stardew Valley.dll");
        Assert.Equal("Stardew Valley's mod loader, SMAPI, isn't installed.", Setup.Missing());
        Dir.Put("Stardew/StardewModdingAPI.exe");
        Assert.Equal("Stardew Valley's Archipelago mod isn't installed.", Setup.Missing());
        Dir.Put("Mods/Stardew Valley/StardewArchipelago/manifest.json");
        Assert.Equal("This copy of the app is missing a file that keeps Stardew Valley's saves apart. Download the app again.", Setup.Missing());
        Dir.Put("App/StardewSaveFolder.dll");
        Assert.Null(Setup.Missing());
    }

    [Fact] public async Task IsFirstTimeUntilAFarmExists()
    {
        var r = await NewRun(GameKind.Stardew);
        var d = GameDefinition.Of(GameKind.Stardew);
        Assert.Equal(["localhost:38281", r.Player], d.Steps(r).Select(s => s.Copy));
        Write(In(r, "StardewValley/startup_preferences"), "");
        Directory.CreateDirectory(In(r, "StardewValley/Saves"));
        Assert.True(d.IsFirstTime(r.Saves));
        Write(In(r, "StardewValley/Saves/Farm_1/Farm_1"), "");
        Assert.False(d.IsFirstTime(r.Saves));
        Assert.Equal([new Step("Load this run's farm.")], d.Steps(Again(r)));
    }

    [Fact] public void TheNormalGameCountsAsOpen()
    {
        Assert.True(Setup.Matches(Program(@"C:\x\Stardew Valley.exe")));
        Assert.True(Setup.Matches(Program(@"C:\x\StardewModdingAPI.exe")));
        Assert.False(Setup.Matches(Program(@"C:\x\StardewValleyWiki.exe")));
    }
}

/// Runs a real program with the add-on, as Stardew Valley is.
public sealed class StardewSaveFolderTests
{
    private static readonly string BuiltTo = Path.GetFileName(Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('/', '\\')))!;
    private static string Built(string net) => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FolderCheck", "bin", BuiltTo, net));
    private static readonly string StandIn = Built("net10.0");

    private static (int Code, string[] Lines) Ask(string? saves, string folder, bool compileOnce = true)
    {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet", [Path.Combine(folder, "FolderCheck.dll")]) { RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(folder, "StardewSaveFolder.dll");
        if (compileOnce) info.Environment["DOTNET_TieredCompilation"] = "0";
        if (saves is not null) info.Environment["SOLO_STARDEW_SAVES"] = saves;
        using var p = System.Diagnostics.Process.Start(info)!;
        var said = p.StandardOutput.ReadToEndAsync();
        var problem = p.StandardError.ReadToEndAsync();
        Assert.True(p.WaitForExit(30_000));
        return (p.ExitCode, said.Result.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    private static void SeesOnlyTheRunsFolder(string folder)
    {
        using var dir = new TempFolder();
        var saves = dir["Saves of Zoë"];
        var (code, lines) = Ask(saves, folder);
        Assert.Equal(0, code);
        Assert.Equal([saves, saves, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "0 wrong"], lines);
    }

    [Fact] public void TheGameSeesOnlyTheRunsFolder() => SeesOnlyTheRunsFolder(StandIn);

    /// SOLO_SMAPI is a folder with the real SMAPI for this system. GitHub's Windows run downloads it.
    [Fact] public void TheRealSmapiFilesWork()
    {
        if (Environment.GetEnvironmentVariable("SOLO_SMAPI") is not { Length: > 0 } smapi) return;
        using var dir = new TempFolder();
        foreach (var f in Directory.GetFiles(Built("net6.0"))) File.Copy(f, dir[Path.GetFileName(f)]);
        Directory.CreateDirectory(dir["smapi-internal"]);
        foreach (var f in Directory.GetFiles(Path.Combine(smapi, "smapi-internal"), "*.dll")) File.Copy(f, dir["smapi-internal/" + Path.GetFileName(f)]);
        SeesOnlyTheRunsFolder(dir.Path);
    }

    [Fact] public void WithoutAFolderTheGameDoesNotOpen()
    {
        var (code, lines) = Ask(null, StandIn);
        Assert.NotEqual(0, code);
        Assert.Empty(lines);
    }

    /// .NET would otherwise recompile the changed code after a while, and the normal farms would be back.
    [Fact] public void IfNetMayUndoTheChangeTheGameDoesNotOpen()
    {
        using var dir = new TempFolder();
        var (code, lines) = Ask(dir["Saves"], StandIn, compileOnce: false);
        Assert.NotEqual(0, code);
        Assert.Empty(lines);
    }
}

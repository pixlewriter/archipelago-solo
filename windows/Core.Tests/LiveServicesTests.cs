using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
namespace ArchipelagoSolo.Tests;

public sealed class LiveServicesTests : IDisposable
{
    private readonly Stage stage = new();
    public void Dispose() => stage.Dispose();
    private const string Sleep = "import time; time.sleep(60)";
    private static async Task Says(string message, Func<Task> act) => Assert.Equal(message, (await Assert.ThrowsAnyAsync<SoloException>(act)).Message);
    private bool Runs(int pid) => stage.Programs.All()!.Any(p => p.Pid == pid);

    [Fact] public async Task ServerStopsWithExitCommand()
    {
        stage.Config = stage.Config with { ServerCommand = stage.Server() };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        Assert.True(await s.IsAlive(Part.Server));
        await s.StopPart(Part.Server);
        Assert.False(await s.IsAlive(Part.Server));
        Assert.Equal($"args --port {stage.Port} {stage.Dir["AP_1.zip"]}\n/exit\n", stage.Events);
    }

    [Fact] public async Task ServerThatIgnoresExitIsAskedAgain()
    {
        stage.Config = stage.Config with { ServerCommand = stage.Server(ignoresExit: true), ExitLimit = 1 };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        await s.StopPart(Part.Server);
        Assert.EndsWith("/exit\nSAVED\n", stage.Events);
        Assert.False(await s.IsAlive(Part.Server));
    }

    [Fact] public async Task BusyConnectionExplains()
    {
        stage.Config = stage.Config with { ServerCommand = stage.Server() };
        var first = stage.Services();
        await first.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        await Says("Something else is using the game's connection.", () => stage.Services().StartServer(T.Solo(stage.Dir["AP_2.zip"])));
        await first.StopPart(Part.Server);
    }

    [Fact] public async Task ServerThatQuitsIsReported()
    {
        stage.Config = stage.Config with { ServerCommand = stage.Py("quits.py", "") };
        await Says("The game server stopped while starting. Try again, or open its log.", () => stage.Services().StartServer(T.Solo("x")));
    }

    [Fact] public async Task ProgramThatIsGoneIsReported()
    {
        var gone = stage.Dir["gone.exe"];
        stage.Config = stage.Config with { ServerCommand = [gone] };
        await Says($"{gone} couldn't be opened. Is it still installed?", () => stage.Services().StartServer(T.Solo("x")));
    }

    [Fact] public async Task LeftoverServerIsFoundAndSaves()
    {
        stage.Config = stage.Config with { ServerCommand = stage.Server() };
        LiveServices before = stage.Services(), after = stage.Services();
        await before.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        Assert.DoesNotContain(await before.Leftovers(), l => l.Part == Part.Server && Mine(l.Pid));
        // Only ever stop this test's own server, whatever else is running.
        var found = (await after.Leftovers()).Where(l => l.Part == Part.Server && Mine(l.Pid)).ToList();
        Assert.NotEmpty(found);
        Assert.All(found, l => Assert.True(l.CanStop));
        await after.Stop(found);
        Assert.EndsWith("SAVED\n", stage.Events);
        Assert.False(await before.IsAlive(Part.Server));

        bool Mine(int pid) => stage.Programs.All()!.FirstOrDefault(p => p.Pid == pid)?.Command.Contains($"--port {stage.Port}") == true;
    }

    [Fact] public async Task AReusedProgramNumberIsLeftAlone()
    {
        var p = stage.Programs.Start(new(T.Python, ["-c", Sleep], stage.Dir.Path, stage.Dir["x.log"], CleanEnvironment.Now()));
        await stage.Services().Stop([new(Part.Server, p.Pid, true)]);
        Assert.True(p.IsRunning);
    }

    [Theory]
    [InlineData(@"""C:\Users\Zoë Q\Archipelago\venv\Scripts\python.exe"" MultiServer.py --host localhost --port 38281 ""C:\a b\AP_1.zip""", Part.Server)]
    [InlineData(@"C:\ap\venv\Scripts\python.exe MultiServer.py C:\a\AP_1.zip", Part.Server)]
    [InlineData(@"python MultiServer.py --port 40000 C:\a\AP_1.zip", null)]
    [InlineData(@"C:\P\nodedist\node.exe --enable-source-maps --harmony chunk0.js --hmr", Part.Peacock)]
    [InlineData(@"""C:\Zoë Q\Peacock-AP\nodedist\node.exe"" --harmony chunk0.js", Part.Peacock)]
    [InlineData(@"node other.js chunk0.js", null)]
    [InlineData(@"C:\v\python.exe Launcher.py ""HITMAN World of Assassination Client"" -- --connect localhost:38281", Part.Client)]
    [InlineData(@"C:\v\python.exe Launcher.py", Part.Client)]
    [InlineData(@"C:\v\python.exe Launcher.py ""Minecraft Client""", null)]
    [InlineData(@"""C:\v\python.exe"" ""-c"" ""from multiprocessing.spawn import spawn_main; spawn_main(parent_pid=5, pipe_handle=7)"" ""--multiprocessing-fork""", Part.Client)]
    [InlineData(@"""C:\v\python.exe"" -B ""C:\My Apps\helper\relay.py"" --port 38281 --run ""C:\a b\c""", Part.Server)]
    [InlineData(@"C:\v\python.exe -B C:\h\relay.py --port 38999 --run C:\a", null)]
    [InlineData(@"C:\v\python.exe C:\h\other_relay.py --port 38281 --run C:\a", null)]
    [InlineData(@"notepad C:\h\relay.py --port 38281", null)]
    [InlineData(@"notepad MultiServer.py", null)]
    [InlineData(@"cmd /c python MultiServer.py", null)]
    public void LeftoverMatchingIsCareful(string command, Part? expected) => Assert.Equal(expected, LiveServices.PartOf("python.exe", command, 38281));

    [Fact] public void ThePatcherIsKnownByItsName() => Assert.Equal(Part.Patcher, LiveServices.PartOf("PeacockPatcher.exe", "", 1));

    /// Archipelago's launcher opens each client window as another program.
    [Fact] public async Task ClientWindowsAreStoppedToo()
    {
        var command = stage.Py("Launcher.py", """
            import multiprocessing as m, time
            def window(): time.sleep(60)
            if __name__ == "__main__":
                m.set_start_method("spawn"); m.Process(target=window).start(); time.sleep(60)
            """);
        stage.Programs.Start(new(command[0], command[1..], stage.Dir.Path, stage.Dir["x.log"], CleanEnvironment.Now()));
        var root = stage.Programs.Started[0].Pid;
        List<int> family = [];
        bool Grown()
        {
            var all = stage.Programs.All()!;
            family = [root];
            for (var i = 0; i < family.Count; i++) family.AddRange(all.Where(p => p.Parent == family[i]).Select(p => p.Pid));
            return all.Any(p => family.Contains(p.Pid) && p.Command.Contains("spawn_main"));
        }
        Assert.True(await T.Eventually(Grown, 15));
        var s = stage.Services();
        var found = (await s.Leftovers()).Where(l => l.Part == Part.Client && family.Contains(l.Pid)).ToList();
        Assert.True(found.Count >= 2);
        await s.Stop(found);
        Assert.True(await T.Eventually(() => !stage.Programs.All()!.Any(p => found.Any(f => f.Pid == p.Pid))));
    }

    /// Another program's Launcher.py, run by some other Python, isn't ours to stop.
    [WindowsFact] public async Task OtherLaunchersAreLeftAlone()
    {
        stage.Config = stage.Config with { Python = stage.Dir["another/python.exe"] };
        stage.Py("Launcher.py", Sleep);
        var p = stage.Programs.Start(new(T.Python, ["Launcher.py"], stage.Dir.Path, stage.Dir["x.log"], CleanEnvironment.Now()));
        Assert.DoesNotContain(await stage.Services().Leftovers(), l => l.Pid == p.Pid);
    }

    [Fact] public async Task AGameCountsAsOpenWhenThatCantBeChecked()
    {
        stage.Config = stage.Config with { Setups = new Dictionary<GameKind, IGameSetup> { [GameKind.Shapez] = new StandInGame("no such program") } };
        Assert.False(await stage.Services().GameIsRunning(GameKind.Shapez));
        stage.Programs.ListFails = true;
        Assert.True(await stage.Services().GameIsRunning(GameKind.Shapez));
    }

    [Fact] public async Task PeacockTimeoutExplains()
    {
        stage.Config = stage.Config with { PeacockCommand = stage.Py("p.py", Sleep), PeacockLimit = 1 };
        var s = stage.Services();
        await Says("Peacock didn't start. Try again, or open its log.", s.StartPeacock);
        Assert.False(await s.IsAlive(Part.Peacock));
    }

    [Fact] public async Task PeacockStartsAndStops()
    {
        stage.Config = stage.Config with { PeacockCommand = [T.Python, "-m", "http.server", $"{stage.Port}", "--bind", "127.0.0.1"] };
        var s = stage.Services();
        await s.StartPeacock();
        Assert.True(await s.IsAlive(Part.Peacock));
        await Says("Something else is using Peacock's connection.", stage.Services().StartPeacock);
        await s.StopPart(Part.Peacock);
        Assert.False(await s.IsAlive(Part.Peacock));
    }

    [Fact] public async Task ClientReadyNeedsAFreshLine()
    {
        stage.Dir.Put("logs/Launcher_old.txt", "[Client at now]: Goal information sent.\n");
        stage.Config = stage.Config with { ClientCommand = stage.Py("silent.py", Sleep), ClientLimit = 1.5 };
        var silent = stage.Services();
        await Says("The HITMAN client didn't connect. Try again, or open its log.", () => silent.StartClient("Agent47"));
        Assert.False(await silent.IsAlive(Part.Client));

        stage.Config = stage.Config with { ClientLimit = 15, ClientCommand = stage.Py("good.py", """
            import time
            f = open("logs/Launcher_new.txt", "w"); time.sleep(0.3); f.write("Goal information sent.\n"); f.flush(); time.sleep(60)
            """) };
        var good = stage.Services();
        await good.StartClient("Agent47");
        Assert.True(await good.IsAlive(Part.Client));
        await good.StopPart(Part.Client);
        Assert.False(await good.IsAlive(Part.Client));
    }

    [Fact] public async Task NamesThatLookLikeOptionsArePassedWhole()
    {
        stage.Config = stage.Config with { ClientLimit = 15, ClientCommand = stage.Py("named.py", """
            import sys, time
            f = open("logs/Launcher_new.txt", "w"); f.write(" ".join(sys.argv[1:]) + " Goal information sent.\n"); f.flush(); time.sleep(60)
            """) };
        var s = stage.Services();
        await s.StartClient("-Sam-");
        Assert.Equal("--name=-Sam- Goal information sent.", stage.Text("logs/Launcher_new.txt").Trim());
        await s.StopPart(Part.Client);
    }

    [Fact] public async Task ClientThatClosesAfterSendingIsNotReady()
    {
        stage.Config = stage.Config with { DataSettle = 1.5, ClientCommand = stage.Py("c.py", """
            import time
            open("logs/Launcher_new.txt", "w").write("Goal information sent.\n"); time.sleep(0.4)
            """) };
        await Says("The HITMAN client closed. Try again, or open its log.", () => stage.Services().StartClient("Agent47"));
    }

    [Fact] public async Task PatcherStartsAndStops()
    {
        stage.Config = stage.Config with { PatcherCommand = stage.Py("patcher.py", Sleep) };
        var s = stage.Services();
        Assert.Equal(PatcherResult.Started, await s.StartPatcher());
        Assert.True(await s.IsAlive(Part.Patcher));
        await s.StopPart(Part.Patcher);
        Assert.False(await s.IsAlive(Part.Patcher));
    }

    [Fact] public async Task PatcherThatQuitsIsReported()
    {
        stage.Config = stage.Config with { PatcherCommand = stage.Py("patcher.py", "") };
        await Says("The patcher stopped while starting. Try again, or open its log.", stage.Services().StartPatcher);
    }

    [Fact] public async Task RefusedPermissionIsNotAnError()
    {
        stage.Programs.NeedsPermission = stage.Programs.Refused = true;
        stage.Config = stage.Config with { PatcherCommand = stage.Py("patcher.py", Sleep) };
        Assert.Equal(PatcherResult.Cancelled, await stage.Services().StartPatcher());
    }

    [Fact] public async Task PatcherThatCantHandleTheGameIsReported()
    {
        stage.Config = stage.Config with { PatcherCommand = stage.Py("patcher.py", Sleep) };
        var s = stage.Services();
        await s.StartPatcher();
        var log = s.Log(Part.Patcher);
        void Fill(int n) { using var w = new StreamWriter(new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)); for (var i = 0; i < n; i++) w.WriteLine("Failed to identify game version for PID 9"); }
        Fill(20);
        Assert.Null(await s.Trouble(Part.Patcher));  // normal while HITMAN is still loading
        Fill(101);
        Assert.Equal("The patcher doesn't recognize this version of HITMAN. It may need an update.", await s.Trouble(Part.Patcher));
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddMinutes(-1));
        Assert.Null(await s.Trouble(Part.Patcher));  // it stopped complaining
        await s.StopPart(Part.Patcher);
    }

    [Fact] public void SteamsSettingsDontReachThePrograms()
    {
        var env = CleanEnvironment.From(new Dictionary<string, string> { ["USERPROFILE"] = "u", ["SteamAppId"] = "1", ["Path"] = "p", ["PYTHONHOME"] = "x" });
        Assert.Equal(["Path", "PYTHONUNBUFFERED", "PYTHONUTF8", "USERPROFILE"], env.Keys.Order(StringComparer.OrdinalIgnoreCase));
    }

    /// The real server, a real game and one finished check.
    [Fact] public async Task ExitIsSentSoTheServerSaves()
    {
        var made = await T.SettingsHelper.Generate((await T.SettingsHelper.Describe(GameKind.Shapez)).Defaults, GameKind.Shapez, stage.Dir.Path);
        stage.Config = stage.Config with
        {
            ArchipelagoFolder = Path.Combine(T.Home, "Archipelago"), ServerLimit = 60, ExitLimit = 20,
            ServerCommand = [T.Python, "MultiServer.py", "--host", "localhost", "--port", $"{stage.Port}"],
        };
        var s = stage.Services();
        await s.StartServer(T.Solo(made.File));
        await SendOneCheck(stage.Port, made.Player, "shapez");
        await s.StopPart(Part.Server);
        Assert.False(await s.IsAlive(Part.Server));
        Assert.True((await T.SettingsHelper.ProgressOf(made.File, GameKind.Shapez)).Checks >= 1);
        Assert.NotEmpty((await T.SettingsHelper.ReceivedIn(made.File, GameKind.Shapez)).Items);
    }

    /// Windows is shutting down: there are only a few seconds, and nothing else will run meanwhile.
    [Fact] public async Task ShuttingDownWindowsStillSaves()
    {
        var made = await T.SettingsHelper.Generate((await T.SettingsHelper.Describe(GameKind.Shapez)).Defaults, GameKind.Shapez, stage.Dir.Path);
        stage.Config = stage.Config with
        {
            ArchipelagoFolder = Path.Combine(T.Home, "Archipelago"), ServerLimit = 60,
            ServerCommand = [T.Python, "MultiServer.py", "--host", "localhost", "--port", $"{stage.Port}"],
        };
        var s = stage.Services();
        s.SaveBeforeShutdown(TimeSpan.FromSeconds(4));  // nothing runs yet: no harm
        await s.StartServer(T.Solo(made.File));
        await SendOneCheck(stage.Port, made.Player, "shapez");
        s.SaveBeforeShutdown(TimeSpan.FromSeconds(10));
        Assert.False(await s.IsAlive(Part.Server));
        Assert.True((await T.SettingsHelper.ProgressOf(made.File, GameKind.Shapez)).Checks >= 1);
    }

    internal static async Task SendOneCheck(int port, string player, string game)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new($"ws://localhost:{port}"), limit.Token);
        async Task<JsonElement> Next(string cmd)
        {
            while (true)
            {
                using var all = new MemoryStream();
                var part = new byte[65536];
                WebSocketReceiveResult r;
                do { r = await socket.ReceiveAsync(part, limit.Token); all.Write(part, 0, r.Count); } while (!r.EndOfMessage);
                foreach (var m in JsonDocument.Parse(all.ToArray()).RootElement.EnumerateArray())
                {
                    var name = m.GetProperty("cmd").GetString();
                    if (name == "ConnectionRefused") throw new InvalidOperationException(m.ToString());
                    if (name == cmd) return m;
                }
            }
        }
        Task Send(object m) => socket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] { m })), WebSocketMessageType.Text, true, limit.Token);
        await Next("RoomInfo");
        await Send(new { cmd = "Connect", game, name = player, uuid = "test", password = "", items_handling = 7, tags = Array.Empty<string>(),
                         version = new Dictionary<string, object> { ["major"] = 0, ["minor"] = 6, ["build"] = 8, ["class"] = "Version" } });
        var first = (await Next("Connected")).GetProperty("missing_locations")[0].GetInt64();
        await Send(new { cmd = "LocationChecks", locations = new[] { first } });
        await Next("RoomUpdate");
    }
}

/// A small program in place of a game. It writes down how it was started, then runs until told to stop.
internal sealed class StandInGame(string script, string? needs = null, bool broken = false) : IGameSetup
{
    public string? Missing() => needs;
    public void Prepare(Run r, int port)
    {
        if (broken) throw new SoloException("The settings couldn't be written.");
        Directory.CreateDirectory(r.Saves);
        File.WriteAllText(Path.Combine(r.Saves, "connection"), $"{r.Player} {port}");
    }
    public OpenCommand Open(Run r) => new(T.Python, [script, "--saves", r.Saves], new Dictionary<string, string> { ["SAVES"] = r.Saves }, r.Saves);
    public bool Matches(ProgramInfo p) => p.Name.StartsWith("python", StringComparison.OrdinalIgnoreCase) && p.Command.Contains(script);
}

public sealed class DirectGameTests : IDisposable
{
    private readonly Stage stage = new();
    private readonly GameStore store;
    private readonly string program;

    public DirectGameTests()
    {
        program = stage.Dir.Put($"stand-in {Guid.NewGuid()}.py", """
            import os, sys, time
            saves = os.environ["SAVES"]
            text = "\n".join([os.getcwd(), sys.argv[2], saves, open("connection").read()])
            open(os.path.join(saves, "started.new"), "w", encoding="utf-8").write(text)
            os.replace(os.path.join(saves, "started.new"), os.path.join(saves, "started"))
            while not os.path.exists(os.path.join(saves, "quit")): time.sleep(0.05)
            """);
        stage.Config = stage.Config with { ServerCommand = stage.Server() };
        Use(new StandInGame(program));
        store = new(stage.Dir["Games"], stage.Dir["S"], new FakeHelper(), _ => { });
    }
    public void Dispose() => stage.Dispose();
    private void Use(IGameSetup s) => stage.Config = stage.Config with { Setups = new Dictionary<GameKind, IGameSetup> { [GameKind.Shapez] = s } };
    private async Task<Run> NewRun() => store.RunFor(await store.Create("Ünï run 1", GameKind.Shapez, []));
    private async Task Quit(Run r, LiveServices s)
    {
        File.WriteAllText(Path.Combine(r.Saves, "quit"), "");
        Assert.True(await T.Eventually(async () => !await s.GameIsRunning(GameKind.Shapez)));
    }
    private async Task Says(string message, Func<Task> act)
    {
        Assert.Equal(message, (await Assert.ThrowsAnyAsync<SoloException>(act)).Message);
        Assert.False(await stage.Services().GameIsRunning(GameKind.Shapez));
    }

    [Fact] public async Task GameGetsItsOwnEnvironmentAndFolder()
    {
        var (s, r) = (stage.Services(), await NewRun());
        await s.OpenGame(r);
        Assert.True(await s.GameIsRunning(GameKind.Shapez));
        var started = Path.Combine(r.Saves, "started");
        Assert.True(await T.Eventually(() => File.Exists(started)));
        var lines = File.ReadAllText(started).ReplaceLineEndings("\n").Split('\n');
        Assert.Equal("Saves", Path.GetFileName(lines[0]));
        Assert.Equal([r.Saves, r.Saves, $"{r.Player} {stage.Port}"], lines[1..]);
        await Quit(r, s);
    }

    [Fact] public async Task OpenGameBlocksPlay()
    {
        var (s, r) = (stage.Services(), await NewRun());
        var seq = new LaunchSequence(s, store);
        await s.OpenGame(r);
        await seq.Play(r.Game);
        Assert.Equal(Phase.NeedsGameClosed(GameKind.Shapez), seq.Phase);
        Assert.Empty(stage.Events);
        await Quit(r, s);
    }

    [Fact] public async Task ServerStoppingDuringPlayIsShown()
    {
        var (s, r) = (stage.Services(), await NewRun());
        var seq = new LaunchSequence(s, store);
        await seq.Play(r.Game);
        await seq.Poll();
        Assert.All(seq.Parts.Values, p => Assert.Equal(PartState.Running, p));
        stage.Programs.End(s.ProcessId(Part.Server)!.Value);
        Assert.True(await T.Eventually(async () => !await s.IsAlive(Part.Server)));
        await seq.Poll();
        Assert.Equal((PartState.Stopped, PartState.Running), (seq.Parts[Part.Server], seq.Parts[Part.Game]));
        await Quit(r, s);
        Assert.Equal(StopResult.Stopped, await seq.SaveAndStop());
    }

    /// After a crash the server may still belong to the game that is open.
    [Fact] public async Task GameLeftFromACrashIsFound()
    {
        var (before, r) = (stage.Services(), await NewRun());
        await before.StartServer(r.Game);
        await before.OpenGame(r);
        var seq = new LaunchSequence(stage.Services(), store);
        await seq.Play(r.Game);
        Assert.Equal(Phase.NeedsGameClosed(GameKind.Shapez), seq.Phase);
        Assert.True(await before.IsAlive(Part.Server));
        await Quit(r, before);
        await before.StopPart(Part.Server);
    }

    private void SteamOpensSlowly(double settle = 0) => stage.Config = stage.Config with
    {
        OpenSteam = () => [T.Python, stage.Dir.Put("steam.py", "import os, sys; open(os.path.join(os.path.dirname(sys.argv[0]), 'steam open'), 'w')")], SteamIsOpen = _ => File.Exists(stage.Dir["steam open"]), SteamSettle = settle,
    };

    [Fact] public async Task ANormalCopyOpenedDuringStartupIsRefused()
    {
        var (other, r) = (stage.Services(), await NewRun());
        SteamOpensSlowly(settle: 4);
        var opening = stage.Services().OpenGame(r);
        Assert.True(await T.Eventually(() => File.Exists(stage.Dir["steam open"])));
        await other.OpenGame(r);
        Assert.Equal("Quit shapez first, then try again.", (await Assert.ThrowsAnyAsync<SoloException>(() => opening)).Message);
        await Quit(r, other);
    }

    [Fact] public async Task SteamIsOpenedFirst()
    {
        SteamOpensSlowly();
        var (s, r) = (stage.Services(), await NewRun());
        await s.OpenGame(r);
        Assert.True(File.Exists(stage.Dir["steam open"]));
        await Quit(r, s);
    }

    [Fact] public async Task SteamThatNeverOpensIsReported()
    {
        stage.Config = stage.Config with { SteamIsOpen = _ => false, SteamLimit = 0.3 };
        var r = await NewRun();
        await Says("Steam didn't open. Open Steam, then try again.", () => stage.Services().OpenGame(r));
    }

    [Fact] public async Task FailedPrepareNeverOpensTheGame()
    {
        Use(new StandInGame(program, broken: true));
        var r = await NewRun();
        await Says("The settings couldn't be written.", () => stage.Services().OpenGame(r));
    }

    [Fact] public async Task MissingPartsAreNamedBeforeOpening()
    {
        Use(new StandInGame(program, needs: "shapez isn't installed."));
        var r = await NewRun();
        await Says("shapez isn't installed.", () => stage.Services().OpenGame(r));
    }
}

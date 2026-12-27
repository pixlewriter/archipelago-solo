using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
namespace ArchipelagoSolo;

/// Every path, port and time limit, so tests can use stand-ins.
public sealed record ServicesConfig
{
    public required string Logs { get; init; }
    /// Archipelago's own Python. Programs run by it are recognised as ours.
    public required string Python { get; init; }
    public required string ArchipelagoFolder { get; init; }
    public required string[] ServerCommand { get; init; }
    /// Takes the server's place in a shared run.
    public required string[] RelayCommand { get; init; }
    /// Listens for hints beside a solo run's server. Shared runs do it through the relay.
    public required string[] HintCommand { get; init; }
    public required string[] ClientCommand { get; init; }
    public required string[] PeacockCommand { get; init; }
    public required string PeacockFolder { get; init; }
    public required Uri PeacockUrl { get; init; }
    public required string[] PatcherCommand { get; init; }
    public required int Port { get; init; }
    public required IReadOnlyDictionary<GameKind, IGameSetup> Setups { get; init; }
    public required Func<string[]> OpenSteam { get; init; }
    /// Whether Steam is ready to start games. The games check in with it as they open.
    public required Func<IReadOnlyList<ProgramInfo>, bool> SteamIsOpen { get; init; }

    public string LauncherLogs => Path.Combine(ArchipelagoFolder, "logs");
    /// Steam's window appears a little before it has signed in.
    public double SteamLimit { get; init; } = 60;
    public double SteamSettle { get; init; } = 5;
    public double PeacockLimit { get; init; } = 60;
    public double ClientLimit { get; init; } = 60;
    public double ServerLimit { get; init; } = 30;
    /// A sleeping room takes up to a minute to wake.
    public double RoomLimit { get; init; } = 80;
    /// After the goal is sent, the finished checks follow at once. This covers them.
    public double DataSettle { get; init; } = 2;
    /// The client collects new checks from Peacock every 3 seconds.
    public double CheckSettle { get; init; } = 4;
    public double ExitLimit { get; init; } = 15;
    public double StopLimit { get; init; } = 10;
}

/// Starts, watches and stops the real programs.
public sealed partial class LiveServices : IServices
{
    private readonly ServicesConfig config;
    private readonly IPrograms programs;
    private readonly Dictionary<Part, IProgram> running = [];
    private static readonly HttpClient Web = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(2) };

    public LiveServices(ServicesConfig config, IPrograms programs)
    {
        (this.config, this.programs) = (config, programs);
        Directory.CreateDirectory(config.Logs);
    }

    public string Log(Part p) => Path.Combine(config.Logs, $"{p.ToString().ToLowerInvariant()}.log");
    internal int? ProcessId(Part p) => running.GetValueOrDefault(p)?.Pid;

    // Starting

    public async Task StartPeacock()
    {
        if (await Answers()) throw new SoloException("Something else is using Peacock's connection.");
        var p = StartPart(Part.Peacock, config.PeacockCommand, config.PeacockFolder);
        if (await Wait(config.PeacockLimit, Answers, p)) return;
        await End(p);
        throw new SoloException("Peacock didn't start. Try again, or open its log.");
    }

    private async Task<bool> Answers()
    {
        try { using var r = await Web.GetAsync(config.PeacockUrl); return r.StatusCode == HttpStatusCode.OK; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
    }

    public async Task StartServer(Game g)
    {
        if (await PortAnswers()) throw new SoloException("Something else is using the game's connection.");
        var p = StartPart(Part.Server, g.IsShared ? [.. config.RelayCommand, "--run", g.Folder] : [.. config.ServerCommand, g.GameFile], config.ArchipelagoFolder, takesInput: true);
        if (!await Wait(config.ServerLimit, PortAnswers, p))
        {
            await End(p);
            throw new SoloException("The game server stopped while starting. Try again, or open its log.");
        }
        if (g.IsShared) await WaitForRoom(p);
        await EndHints();
        hintPlayer = g.IsShared ? null : g.Player;
        if (g.HintPrice is { } price) SetHintPrice(price);
        StartHints();
    }

    // Hints

    private IProgram? hints;
    private string? hintPlayer;

    /// The game can be played without hints, so a listener that can't start is no reason to stop.
    private void StartHints()
    {
        if (hintPlayer is not { } player) return;
        try { hints = Start([.. config.HintCommand, $"--name={player}"], config.ArchipelagoFolder, HintLog(false), takesInput: true); }
        catch (SoloException) { hints = null; }
    }

    private async Task EndHints()
    {
        if (hints is not { } h) return;
        hints = null;
        h.Send("/exit");
        if (!await Wait(2, () => !h.IsRunning)) await End(h);
    }

    /// The server would go on with the price it saved. A room has its own.
    public void SetHintPrice(int percent)
    {
        if (hintPlayer is not null && running.GetValueOrDefault(Part.Server) is { IsRunning: true } s) s.Send($"/option hint_cost {percent}");
    }

    public async Task RestartHints()
    {
        if (running.GetValueOrDefault(Part.Server) is not { IsRunning: true }) return;
        await EndHints();
        StartHints();
    }

    public bool HearsHints => running.GetValueOrDefault(Part.Server) is { IsRunning: true } && (hintPlayer is null || hints is { IsRunning: true });

    public Task<bool> AskHint(int item)
    {
        if (!HearsHints) return Task.FromResult(false);
        (hintPlayer is null ? running[Part.Server] : hints!).Send($"/hint {item}");
        return Task.FromResult(true);
    }

    public string HintLog(bool shared) => shared ? Log(Part.Server) : Path.Combine(config.Logs, "hints.log");

    /// The game only opens once its room is there.
    private async Task WaitForRoom(IProgram p)
    {
        string? problem = null;
        var answered = await Wait(config.RoomLimit, () =>
        {
            var l = new RelayLog(TextOf(Log(Part.Server)), "");
            problem = l.Room?.Problem() ?? l.Trouble;
            return l.Room == RoomStatus.Connected || problem is not null;
        }, p);
        if (answered && problem is null) return;
        await End(p);
        throw new SoloException(problem ?? "archipelago.gg can't be reached.");
    }

    private async Task<bool> PortAnswers()
    {
        using var s = new TcpClient();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try { await s.ConnectAsync(IPAddress.Loopback, config.Port, limit.Token); return true; }
        catch (Exception e) when (e is SocketException or OperationCanceledException) { return false; }
    }

    public async Task StartClient(string player)
    {
        var before = LauncherLogs().ToHashSet();
        var p = StartPart(Part.Client, [.. config.ClientCommand, $"--name={player}"], config.ArchipelagoFolder);
        var sent = await Wait(config.ClientLimit, () => LauncherLogs().Any(f => !before.Contains(f) && TextOf(f).Contains("Goal information sent.")), p);
        if (sent) await Task.Delay(TimeSpan.FromSeconds(config.DataSettle));
        if (!p.IsRunning) throw new SoloException("The HITMAN client closed. Try again, or open its log.");
        if (sent) return;
        await End(p);
        throw new SoloException("The HITMAN client didn't connect. Try again, or open its log.");
    }

    private string[] LauncherLogs() => Directory.Exists(config.LauncherLogs) ? Directory.GetFiles(config.LauncherLogs, "Launcher_*") : [];
    private static string TextOf(string file)
    {
        try { return System.Text.Encoding.UTF8.GetString(SafeFile.ReadOnce(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    public async Task<PatcherResult> StartPatcher()
    {
        await StopPart(Part.Patcher);
        try { StartPart(Part.Patcher, config.PatcherCommand, config.PeacockFolder); }
        catch (NeedsPermissionException)
        {
            running.Remove(Part.Patcher);
            if (!programs.StartAsAdministrator(LaunchOf(config.PatcherCommand, config.PeacockFolder, Log(Part.Patcher)))) return PatcherResult.Cancelled;
        }
        // One that can't work here quits within a moment.
        if (!await Wait(5, PatcherRuns) || await Wait(1, () => !PatcherRuns()))
            throw new SoloException("The patcher stopped while starting. Try again, or open its log.");
        return PatcherResult.Started;
    }

    public Task<string?> Missing(GameKind k) => Task.Run(() =>
        config.Setups.TryGetValue(k, out var s) ? s.Missing() : $"{GameDefinition.Of(k).Title} isn't set up yet.");

    public async Task OpenGame(Run r)
    {
        var k = r.Game.Kind;
        if (await Missing(k) is { } missing) throw new SoloException(missing);
        var setup = config.Setups[k];
        var c = setup.Open(r);
        if (c.HandsOver && await GameIsRunning(k)) return;
        await OpenSteam();
        // Opened from Steam in the meantime, it would be the person's own copy, not this run.
        if (!c.HandsOver && await GameIsRunning(k)) throw new SoloException($"Quit {GameDefinition.Of(k).Title} first, then try again.");
        await Task.Run(() => setup.Prepare(r, config.Port));
        Start([c.Program, .. c.Arguments], c.Folder, Log(Part.Game), extra: c.Environment);
    }

    private async Task OpenSteam()
    {
        bool Ready() => programs.All() is { } all && config.SteamIsOpen(all);
        if (Ready()) return;
        Start(config.OpenSteam(), config.Logs, Path.Combine(config.Logs, "steam.log"));
        if (!await Wait(config.SteamLimit, Ready)) throw new SoloException("Steam didn't open. Open Steam, then try again.");
        await Task.Delay(TimeSpan.FromSeconds(config.SteamSettle));
    }

    public Task AfterClose(Run r) => Task.Run(() => config.Setups.GetValueOrDefault(r.Game.Kind)?.AfterClose(r));

    // State

    /// If the list of programs can't be read, assume the game is open: that's the answer that protects progress.
    public Task<bool> GameIsRunning(GameKind k) => Task.Run(() =>
        config.Setups.TryGetValue(k, out var s) && (programs.All()?.Any(s.Matches) ?? true));

    private bool PatcherRuns() => running.GetValueOrDefault(Part.Patcher) is { IsRunning: true }
        || (programs.All() ?? []).Any(p => PartOf(p) == Part.Patcher);

    public Task<bool> IsAlive(Part p) => p == Part.Patcher ? Task.Run(PatcherRuns) : Task.FromResult(running.GetValueOrDefault(p) is { IsRunning: true });

    public Task<string?> Trouble(Part p)
    {
        if (p != Part.Patcher || running.GetValueOrDefault(p) is null) return Task.FromResult<string?>(null);
        // It fails a few times while HITMAN loads. Only a long, still growing list is a problem.
        var log = Log(p);
        var failing = File.GetLastWriteTimeUtc(log) > DateTime.UtcNow.AddSeconds(-30) && PatcherFailure().Count(TextOf(log)) > 100;
        return Task.FromResult(failing ? "The patcher doesn't recognize this version of HITMAN. It may need an update." : null);
    }

    [GeneratedRegex("Failed to identify game version|Failed to patch")] private static partial Regex PatcherFailure();

    // Stopping

    public async Task StopPart(Part p)
    {
        if (p == Part.Server) await EndHints();
        if (p == Part.Game || running.GetValueOrDefault(p) is not { IsRunning: true } x) return;  // the game is never closed by the app
        switch (p)
        {
            case Part.Server:
                x.Send("/exit");
                if (await Wait(config.ExitLimit, () => !x.IsRunning)) return;
                programs.Interrupt(x.Pid);  // this also saves
                if (!await Wait(config.StopLimit, () => !x.IsRunning)) throw StillClosing("The game server");
                return;
            case Part.Client: await Task.Delay(TimeSpan.FromSeconds(config.CheckSettle)); break;
        }
        await End(x);
        if (x.IsRunning) throw StillClosing(p switch { Part.Client => "The HITMAN client", Part.Patcher => "The patcher", _ => "Peacock" });
    }

    public void SaveBeforeShutdown(TimeSpan limit)
    {
        if (running.GetValueOrDefault(Part.Server) is not { IsRunning: true } server) return;
        server.Send("/exit");
        for (var end = DateTime.UtcNow + limit; server.IsRunning && DateTime.UtcNow < end;) Thread.Sleep(50);
    }

    private static SoloException StillClosing(string what) => new($"{what} is still closing. Try again in a moment.");

    private async Task End(IProgram p)
    {
        if (!p.IsRunning) return;
        programs.End(p.Pid);
        await Wait(config.StopLimit, () => !p.IsRunning);
    }

    // Leftovers

    public Task<IReadOnlyList<Leftover>> Leftovers() => Task.Run<IReadOnlyList<Leftover>>(() =>
    {
        var all = programs.All() ?? [];
        // Archipelago's Python starts another one to do the work, so what ours started counts as ours.
        var ours = running.Values.Where(r => r.IsRunning).Select(r => r.Pid).ToHashSet();
        for (var found = true; found;) { found = false; foreach (var p in all) found |= ours.Contains(p.Parent) && ours.Add(p.Pid); }
        return all.Where(p => !ours.Contains(p.Pid)).Select(p => PartOf(p) is { } part ? new Leftover(part, p.Pid, programs.CanEnd(p.Pid)) : null)
            .OfType<Leftover>().ToList();
    });

    public async Task Stop(IReadOnlyList<Leftover> l)
    {
        // Look again: some may have closed since, and their numbers may belong to other programs now.
        var now = (await Leftovers()).ToHashSet();
        // The client goes first, so its last checks reach the server.
        foreach (var x in l.Where(now.Contains).OrderBy(x => x.Part == Part.Client ? 0 : 1))
        {
            if (!(await Leftovers()).Contains(x)) continue;  // it closed along with another
            if (x.Part == Part.Server) programs.Interrupt(x.Pid); else programs.End(x.Pid);
            if (!await Wait(config.ExitLimit + config.StopLimit, async () => !(await Leftovers()).Contains(x)))
                throw new SoloException("Part of another game wouldn't stop. Restart Windows, then try again.");
        }
    }

    private Part? PartOf(ProgramInfo p)
    {
        // Reading a program's command takes longer than its name, so only likely ones are asked.
        if (!LikelyName().IsMatch(p.Name)) return null;
        var part = PartOf(p.Name, p.Command, config.Port);
        // Other programs also have a Launcher.py. Ours is always run by Archipelago's own Python.
        return part == Part.Client && !p.Command.Contains(config.Python, StringComparison.OrdinalIgnoreCase) ? null : part;
    }

    /// Which part of a run a program is, judging by its command.
    internal static Part? PartOf(string name, string command, int port)
    {
        if (name.StartsWith("PeacockPatcher", StringComparison.OrdinalIgnoreCase)) return Part.Patcher;
        if (ServerProgram().IsMatch(command))
            return !command.Contains("--port") || Regex.IsMatch(command, $"--port[ =]\"?{port}\"?( |$)") ? Part.Server : null;
        if (RelayProgram().Match(command) is { Success: true } relay && relay.Groups["port"].Value == $"{port}") return Part.Server;
        if (ClientProgram().IsMatch(command) || ClientWindow().IsMatch(command)) return Part.Client;
        return PeacockProgram().IsMatch(command) ? Part.Peacock : null;
    }

    private const string Switches = @"( ""?-[^\s""]+""?)*";  // Python quotes even these when it starts itself
    private const string PythonStart = @"^(""[^""]*[\\/]|\S*)python[\d.]*w?(\.exe)?""?" + Switches + @" ""?([^\s""]*[\\/])?";
    [GeneratedRegex(@"^(python[\d.]*w?|node|PeacockPatcher)(\.exe)?$", RegexOptions.IgnoreCase)] private static partial Regex LikelyName();
    [GeneratedRegex(PythonStart + @"MultiServer\.py""?( |$)", RegexOptions.IgnoreCase)] private static partial Regex ServerProgram();
    [GeneratedRegex(@"^(""[^""]*[\\/]|\S*)python[\d.]*w?(\.exe)?""?" + Switches + @" (""[^""]*[\\/]|/.*/|[^\s""]*[\\/])?""?relay\.py""? ""?--port""? ""?(?<port>\d+)""?( |$)", RegexOptions.IgnoreCase)] private static partial Regex RelayProgram();
    [GeneratedRegex(PythonStart + @"Launcher\.py""?( ""?HITMAN World of Assassination Client.*)?$", RegexOptions.IgnoreCase)] private static partial Regex ClientProgram();
    [GeneratedRegex(@"^(""[^""]*[\\/]|\S*)python[\d.]*w?(\.exe)?""?" + Switches + @" ""?from multiprocessing\.spawn import spawn_main", RegexOptions.IgnoreCase)] private static partial Regex ClientWindow();
    [GeneratedRegex(@"^(""[^""]*[\\/]|\S*)node(\.exe)?""?" + Switches + @" ""?([^\s""]*[\\/])?chunk0\.js""?( |$)", RegexOptions.IgnoreCase)] private static partial Regex PeacockProgram();

    // Running programs

    private IProgram StartPart(Part p, string[] command, string folder, bool takesInput = false) =>
        running[p] = Start(command, folder, Log(p), takesInput);

    private static Launch LaunchOf(string[] command, string folder, string log, bool takesInput = false, IReadOnlyDictionary<string, string>? extra = null)
    {
        var env = CleanEnvironment.Now();
        foreach (var (k, v) in extra ?? new Dictionary<string, string>()) env[k] = v;
        return new(command[0], command[1..], folder, log, env, takesInput);
    }

    private IProgram Start(string[] command, string folder, string log, bool takesInput = false, IReadOnlyDictionary<string, string>? extra = null)
    {
        try { return programs.Start(LaunchOf(command, folder, log, takesInput, extra)); }
        catch (Exception e) when (e is not SoloException) { throw new SoloException($"{command[0]} couldn't be opened. Is it still installed?"); }
    }

    /// Checks until the test passes, time runs out, or the program quits.
    private static async Task<bool> Wait(double seconds, Func<Task<bool>> test, IProgram? running = null)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); ;)
        {
            if (await test()) return true;
            if (DateTime.UtcNow >= end || running is { IsRunning: false }) return false;
            await Task.Delay(100);
        }
    }
    private static Task<bool> Wait(double seconds, Func<bool> test, IProgram? running = null) => Wait(seconds, () => Task.FromResult(test()), running);
}

namespace ArchipelagoSolo;

public enum PartStateKind { Stopped, Starting, Running, Problem }
public readonly record struct PartState(PartStateKind Kind, string? Message = null)
{
    public static readonly PartState Stopped = new(PartStateKind.Stopped), Starting = new(PartStateKind.Starting), Running = new(PartStateKind.Running);
    public static PartState Problem(string m) => new(PartStateKind.Problem, m);
}
public enum PatcherResult { Started, Cancelled }
public enum StopResult { Stopped, GameOpen, Failed }

/// A part of an earlier run that is still going.
public sealed record Leftover(Part Part, int Pid, bool CanStop);

public interface IServices
{
    /// What still has to be installed for this game, or null when it's ready.
    Task<string?> Missing(GameKind k);
    Task<bool> GameIsRunning(GameKind k);
    Task<IReadOnlyList<Leftover>> Leftovers();
    Task Stop(IReadOnlyList<Leftover> l);
    /// Returns once Peacock answers.
    Task StartPeacock();
    /// Returns once the server accepts connections, or for a shared run, once its room is connected.
    Task StartServer(Game g);
    /// Returns once this game's data has reached Peacock.
    Task StartClient(string player);
    Task<PatcherResult> StartPatcher();
    Task OpenGame(Run r);
    /// Asks the server to save and close, and waits for it. For when Windows is about to end everything.
    void SaveBeforeShutdown(TimeSpan limit);
    /// Tidies up once the game has closed and every other part has stopped.
    Task AfterClose(Run r);
    /// For every part except the game, which GameIsRunning covers.
    Task<bool> IsAlive(Part p);
    /// Does nothing if the part isn't running.
    Task StopPart(Part p);
    /// A problem in a part that is still running, or null.
    Task<string?> Trouble(Part p);
    string Log(Part p);
    /// Passes a request for a hint on. False when there is nowhere to send it.
    Task<bool> AskHint(int item);
    /// Whether something is listening for hints. A listener that stopped can't say so itself.
    bool HearsHints { get; }
    /// Changes what hints cost in the solo run being played.
    void SetHintPrice(int percent);
    /// Starts a solo run's listener for hints again.
    Task RestartHints();
    /// Where what is known about hints gets written.
    string HintLog(bool shared);
}

public enum PhaseKind { Idle, NeedsGameClosed, NeedsLeftoversStopped, Starting, Playing, Stopping }
/// Game is the one that must be closed first.
public readonly record struct Phase(PhaseKind Kind, GameKind? Game = null)
{
    public static readonly Phase Idle = new(PhaseKind.Idle), Starting = new(PhaseKind.Starting), Playing = new(PhaseKind.Playing),
        Stopping = new(PhaseKind.Stopping), NeedsLeftoversStopped = new(PhaseKind.NeedsLeftoversStopped);
    public static Phase NeedsGameClosed(GameKind k) => new(PhaseKind.NeedsGameClosed, k);
}

/// Starts and stops the parts of a run in the safe order. Use it from one thread, the screen's.
public sealed class LaunchSequence
{
    private readonly IServices services;
    private readonly GameStore store;
    private readonly Dictionary<Part, PartState> parts = [];
    private Phase phase = Phase.Idle;
    private List<Leftover> blocking = [];
    /// True once every part has started, so Try again only concerns the part itself.
    private bool chainFinished;
    private int gamePolls;
    private bool checking;

    public Phase Phase { get => phase; private set { phase = value; Changed?.Invoke(); } }
    public IReadOnlyDictionary<Part, PartState> Parts => parts;
    public Game? Game { get; private set; }
    /// Why the last Save and stop didn't finish.
    public string? StopProblem { get; private set; }
    /// What to do inside the game, decided when it started.
    public IReadOnlyList<Step> Steps { get; private set; } = [];
    /// The parts of an earlier run that must stop first.
    public IReadOnlyList<Part> Blocking => blocking.Select(l => l.Part).Distinct().Order().ToList();
    public event Action? Changed;

    public LaunchSequence(IServices services, GameStore store)
    {
        (this.services, this.store) = (services, store);
        ResetParts();
    }

    public string Log(Part p) => services.Log(p);
    public GameDefinition Definition => GameDefinition.Of(Game?.Kind ?? GameKind.Hitman);

    /// Shown while the game is open without its server.
    public string? ServerMessage =>
        Phase == Phase.Playing && parts[Part.Server] == PartState.Stopped && parts[Part.Game] == PartState.Running
            ? $"{(Game?.IsShared == true ? "The connection to the room stopped." : "The game server stopped.")} Press Try again. {Definition.AfterServerStops}".TrimEnd() : null;

    private void Set(Part p, PartState s) { parts[p] = s; Changed?.Invoke(); }
    private void ResetParts() { parts.Clear(); foreach (var p in Definition.Parts) parts[p] = PartState.Stopped; }

    private Task<bool> IsAlive(Part p) => p == Part.Game ? services.GameIsRunning(Definition.Kind) : services.IsAlive(p);

    public async Task Play(Game g)
    {
        if (Phase.Kind is PhaseKind.Starting or PhaseKind.Playing or PhaseKind.Stopping || checking) return;
        checking = true;
        try
        {
            Game = g;
            chainFinished = false;
            ResetParts();
            if (await services.GameIsRunning(g.Kind)) { Phase = Phase.NeedsGameClosed(g.Kind); return; }
            // Peacock and the patcher only concern HITMAN, but any game may have left a server or client.
            var found = (await services.Leftovers()).Where(l => Definition.Parts.Contains(l.Part) || l.Part == Part.Client).ToList();
            // Whichever game that server belongs to must close first, or its last checks are lost.
            if (found.Any(l => l.Part == Part.Server))
                foreach (var k in GameKinds.All)
                    if (await services.GameIsRunning(k)) { Phase = Phase.NeedsGameClosed(k); return; }
            // A patcher started as administrator can't be stopped, but works as it is.
            if (found.Any(l => l is { Part: Part.Patcher, CanStop: false })) parts[Part.Patcher] = PartState.Running;
            blocking = found.Where(l => l is not { Part: Part.Patcher, CanStop: false }).ToList();
            if (blocking.Count > 0) { Phase = Phase.NeedsLeftoversStopped; return; }
            Steps = Definition.Steps(store.RunFor(g));
            try { store.MarkPlayed(g); } catch (Exception) { }  // only the order of the list
            await StartMissingParts();
        }
        finally { checking = false; }
    }

    public async Task StopLeftoversAndPlay()
    {
        if (Phase != Phase.NeedsLeftoversStopped || Game is not { } g) return;
        Phase = Phase.Stopping;
        try { await services.Stop(blocking); }
        catch (Exception e) { foreach (var l in blocking) parts[l.Part] = PartState.Problem(e.Message); }
        Phase = Phase.Idle;
        await Play(g);
    }

    public void Cancel()
    {
        if (Phase.Kind is not (PhaseKind.NeedsGameClosed or PhaseKind.NeedsLeftoversStopped)) return;
        Game = null;
        Phase = Phase.Idle;
    }

    private async Task StartMissingParts()
    {
        Phase = Phase.Starting;
        foreach (var p in Definition.Parts.Where(p => parts[p] != PartState.Running))  // checked as it goes: starting Peacock stops the client
        {
            if (!await Start(p)) break;
            if (p == Part.Game) chainFinished = true;
        }
        Phase = Phase.Playing;
    }

    private async Task<bool> Start(Part p)
    {
        if (Game is not { } g) return false;
        Set(p, PartState.Starting);
        try
        {
            switch (p)
            {
                case Part.Peacock:
                    // A new Peacock knows nothing about this game until the client sends it again.
                    if (parts[Part.Client] != PartState.Stopped)
                    {
                        await services.StopPart(Part.Client);
                        Set(Part.Client, PartState.Stopped);
                    }
                    await services.StartPeacock();
                    break;
                case Part.Server:
                    await store.Prepare(g);
                    await services.StartServer(g);
                    break;
                case Part.Client: await services.StartClient(g.Player); break;
                case Part.Patcher:
                    if (await services.StartPatcher() == PatcherResult.Cancelled) { Set(p, PartState.Stopped); return false; }
                    break;
                case Part.Game:
                    // Something may have closed while Windows was asking for permission.
                    foreach (var q in Definition.Parts.Where(q => q != Part.Game))
                        if (!await IsAlive(q))
                        {
                            Set(q, PartState.Problem($"This stopped before {Definition.Title} could open. Try again."));
                            Set(Part.Game, PartState.Stopped);
                            return false;
                        }
                    gamePolls = 0;
                    await services.OpenGame(store.RunFor(g));
                    return true;  // Poll marks it as running once it is found
            }
            Set(p, PartState.Running);
            return true;
        }
        catch (Exception e) { Set(p, PartState.Problem(e.Message)); return false; }
    }

    /// The server is told now, and again whenever it starts.
    public void SetHintPrice(int percent)
    {
        if (Game is not { IsShared: false } g) return;
        Game = g with { HintPrice = percent };
        services.SetHintPrice(percent);
    }

    public async Task Retry(Part p)
    {
        if (Phase != Phase.Playing || parts[p] == PartState.Running || parts[p] == PartState.Starting) return;
        if (!chainFinished || p == Part.Game) { await StartMissingParts(); return; }
        Phase = Phase.Starting;
        if (await Start(p) && p == Part.Peacock) await Start(Part.Client);
        Phase = Phase.Playing;
    }

    public async Task<StopResult> SaveAndStop()
    {
        if (Phase != Phase.Playing || Game is not { } g) return StopResult.Failed;
        StopProblem = null;
        Phase = Phase.Stopping;
        var opening = parts[Part.Game] == PartState.Starting;
        if (await IsAlive(Part.Game) || opening) { Phase = Phase.Playing; return StopResult.GameOpen; }
        foreach (var p in Definition.StopOrder.ToList())
            try { await services.StopPart(p); Set(p, PartState.Stopped); }
            catch (Exception e)
            {
                StopProblem = e.Message;
                Set(p, PartState.Problem(e.Message));
                // The game is saved by then, so a stuck patcher needn't keep Peacock running.
                if (p != Part.Patcher) break;
            }
        if (StopProblem is null)
            try { await services.AfterClose(store.RunFor(g)); } catch (Exception e) { StopProblem = e.Message; }
        if (StopProblem is not null) { Phase = Phase.Playing; return StopResult.Failed; }
        Game = null;
        Steps = [];
        ResetParts();
        Phase = Phase.Idle;
        return StopResult.Stopped;
    }

    /// Called every 2 seconds while playing.
    public async Task Poll()
    {
        if (Phase != Phase.Playing) return;
        foreach (var p in Definition.Parts)
        {
            var alive = await IsAlive(p);
            var trouble = alive ? await services.Trouble(p) : null;
            if (Phase != Phase.Playing) return;
            var now = parts[p];
            var next = now.Kind switch
            {
                PartStateKind.Running when !alive => PartState.Stopped,
                PartStateKind.Running when trouble is not null => PartState.Problem(trouble),
                PartStateKind.Problem when p == Part.Patcher && alive && trouble is null => PartState.Running,
                PartStateKind.Starting when p == Part.Game && alive => PartState.Running,
                PartStateKind.Starting when p == Part.Game && ++gamePolls > 45 =>
                    PartState.Problem($"{Definition.Title} didn't open. Check Steam, then try again."),
                PartStateKind.Stopped or PartStateKind.Problem when p == Part.Game && alive => PartState.Running,
                _ => now,
            };
            if (next != now) Set(p, next);
        }
    }
}

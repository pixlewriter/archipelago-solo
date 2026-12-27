namespace ArchipelagoSolo.Tests;

public sealed class FakeServices : IServices
{
    public readonly List<string> Calls = [];
    public readonly HashSet<Part> Alive = [];
    public readonly HashSet<Part> Failing = [];
    public readonly HashSet<GameKind> Open = [];
    public readonly Dictionary<Part, string> Troubles = [];
    public List<Leftover> Found = [];
    public readonly List<Run> Opened = [];
    public PatcherResult PatcherResult = PatcherResult.Started;
    public TaskCompletionSource? HoldClient;
    public bool GameAppears = true, ClientWaits;
    public Part? DiesDuringPrompt;
    public string? Closing;

    public bool HitmanOpen { set { if (value) Open.Add(GameKind.Hitman); else Open.Remove(GameKind.Hitman); } }
    private static string N(Part p) => p.ToString().ToLowerInvariant();
    private void Start(Part p)
    {
        Calls.Add(N(p));
        if (Failing.Contains(p)) throw new SoloException($"{N(p)} failed");
        Alive.Add(p);
    }
    public Task<string?> Missing(GameKind k) => Task.FromResult<string?>(null);
    public Task<bool> GameIsRunning(GameKind k) => Task.FromResult(Open.Contains(k));
    public Task AfterClose(Run r)
    {
        if (r.Game.Kind != GameKind.Hitman) Calls.Add("after close");
        return Closing is { } c ? throw new SoloException(c) : Task.CompletedTask;
    }
    public Task<IReadOnlyList<Leftover>> Leftovers() => Task.FromResult<IReadOnlyList<Leftover>>([.. Found]);
    public Task Stop(IReadOnlyList<Leftover> l)
    {
        Calls.Add("stop leftovers " + string.Join(",", l.Select(x => N(x.Part))));
        Found.RemoveAll(x => l.Any(y => y.Pid == x.Pid));
        return Task.CompletedTask;
    }
    public async Task StartPeacock() { await Task.Yield(); Start(Part.Peacock); }
    public async Task StartServer(Game g) { await Task.Yield(); if (g.IsShared) Calls.Add("relay"); Start(Part.Server); Started.Add(g); }
    public readonly List<Game> Started = [];
    public readonly List<int> Prices = [];
    public void SetHintPrice(int percent) => Prices.Add(percent);
    public Task<bool> AskHint(int item) => Task.FromResult(true);
    public bool HearsHints => true;
    public Task RestartHints() => Task.CompletedTask;
    public string HintLog(bool shared) => "/nowhere";
    public readonly List<string> Players = [];
    public async Task StartClient(string player)
    {
        Players.Add(player);
        if (HoldClient is { } h) { ClientWaits = true; await h.Task; }
        Start(Part.Client);
    }
    public async Task<PatcherResult> StartPatcher()
    {
        await Task.Yield();
        if (PatcherResult == PatcherResult.Cancelled) { Calls.Add("patcher"); return PatcherResult.Cancelled; }
        Start(Part.Patcher);
        if (DiesDuringPrompt is { } p) Alive.Remove(p);
        return PatcherResult.Started;
    }
    public Task OpenGame(Run r)
    {
        Calls.Add("game");
        Opened.Add(r);
        if (GameAppears) Open.Add(r.Game.Kind);
        return Task.CompletedTask;
    }
    public Task<bool> IsAlive(Part p) => Task.FromResult(Alive.Contains(p));
    public Task StopPart(Part p)
    {
        Calls.Add("stop " + N(p));
        if (Failing.Contains(p)) throw new SoloException($"{N(p)} won't stop");
        Alive.Remove(p);
        return Task.CompletedTask;
    }
    public Task<string?> Trouble(Part p) => Task.FromResult(Troubles.GetValueOrDefault(p));
    public void SaveBeforeShutdown(TimeSpan limit) => Alive.Remove(Part.Server);
    public string Log(Part p) => "log";
}

public sealed class LaunchSequenceTests : IDisposable
{
    private readonly TempFolder dir = new();
    private readonly FakeServices services = new();
    private readonly FakeHelper helper = new();
    private readonly GameStore store;
    private readonly LaunchSequence seq;

    public LaunchSequenceTests()
    {
        store = new(dir["Games"], dir["S"], helper, _ => { });
        seq = new(services, store);
    }
    public void Dispose() => dir.Dispose();

    private Task<Game> Make(GameKind k = GameKind.Hitman, Settings? s = null) => store.Create("g", k, s ?? []);
    private async Task Play(GameKind k = GameKind.Hitman) => await seq.Play(await Make(k));
    private async Task Playing(GameKind k = GameKind.Hitman)
    {
        await Play(k);
        await seq.Poll();
        Assert.Equal(Phase.Playing, seq.Phase);
        services.Calls.Clear();
    }
    private void Calls(string expected) => Assert.Equal(expected, string.Join(" > ", services.Calls));
    private const string Chain = "peacock > server > client > patcher > game";

    [Fact] public async Task StartsInSafeOrder()
    {
        var g = await Make();
        await seq.Play(g);
        Calls(Chain);
        await seq.Poll();
        Assert.Equal(Phase.Playing, seq.Phase);
        Assert.Equal(g.Id, seq.Game!.Id);
        Assert.All(Enum.GetValues<Part>(), p => Assert.Equal(PartState.Running, seq.Parts[p]));
        Assert.NotNull(store.Games()[0].LastPlayed);
    }

    [Fact] public async Task HitmanWaitsForGameData()
    {
        services.HoldClient = new();
        var run = Play();
        Assert.True(await T.Eventually(() => services.ClientWaits));
        await Task.Delay(100);
        Calls("peacock > server");
        Assert.Equal(PartState.Starting, seq.Parts[Part.Client]);
        services.HoldClient.SetResult();
        await run;
        Calls(Chain);
    }

    [Fact] public async Task OpenHitmanBlocksPlay()
    {
        services.HitmanOpen = true;
        var g = await Make();
        var seen = new List<PhaseKind>();
        seq.Changed += () => seen.Add(seq.Phase.Kind);
        await seq.Play(g);
        Assert.Equal(Phase.NeedsGameClosed(GameKind.Hitman), seq.Phase);
        Assert.DoesNotContain(PhaseKind.Starting, seen);
        Calls("");
        services.HitmanOpen = false;
        await seq.Play(g);
        Assert.Equal(Phase.Playing, seq.Phase);
    }

    [Fact] public async Task CancelReturnsToTheStart()
    {
        services.HitmanOpen = true;
        await Play();
        seq.Cancel();
        Assert.Equal(Phase.Idle, seq.Phase);
        Assert.Null(seq.Game);
    }

    [Fact] public async Task LeftoversBlockPlay()
    {
        services.Found = [new(Part.Server, 7, true)];
        await Play();
        Assert.Equal(PhaseKind.NeedsLeftoversStopped, seq.Phase.Kind);
        Assert.Equal([Part.Server], seq.Blocking);
        Calls("");
        await seq.StopLeftoversAndPlay();
        Calls("stop leftovers server > " + Chain);
    }

    [Fact] public async Task PatcherThatCantBeStoppedIsReused()
    {
        services.Found = [new(Part.Patcher, 8, false)];
        services.Alive.Add(Part.Patcher);
        await Play();
        Calls("peacock > server > client > game");
        Assert.Equal(PartState.Running, seq.Parts[Part.Patcher]);
    }

    [Fact] public async Task RefusedPermissionHoldsHitman()
    {
        services.PatcherResult = PatcherResult.Cancelled;
        await Play();
        Assert.Equal(PartState.Stopped, seq.Parts[Part.Patcher]);
        Assert.DoesNotContain("game", services.Calls);
        services.PatcherResult = PatcherResult.Started;
        services.Calls.Clear();
        await seq.Retry(Part.Patcher);
        Calls("patcher > game");
    }

    [Fact] public async Task FailureStopsTheChain()
    {
        services.Failing.Add(Part.Server);
        await Play();
        Assert.Equal(PartState.Problem("server failed"), seq.Parts[Part.Server]);
        Assert.Equal(PartState.Stopped, seq.Parts[Part.Client]);
        Calls("peacock > server");
        services.Failing.Clear();
        services.Calls.Clear();
        await seq.Retry(Part.Server);
        Calls("server > client > patcher > game");
    }

    [Fact] public async Task ClosedClientCanRestart()
    {
        await Playing();
        services.Alive.Remove(Part.Client);
        await seq.Poll();
        Assert.Equal(PartState.Stopped, seq.Parts[Part.Client]);
        Assert.Equal(PartState.Running, seq.Parts[Part.Server]);
        await seq.Retry(Part.Client);
        Calls("client");
        Assert.Equal(PartState.Running, seq.Parts[Part.Client]);
    }

    [Fact] public async Task RestartingPeacockSendsTheGameAgain()
    {
        await Playing();
        services.Alive.Remove(Part.Peacock);
        await seq.Poll();
        await seq.Retry(Part.Peacock);
        Calls("stop client > peacock > client");
    }

    [Fact] public async Task PeacockDyingBehindThePromptSendsTheGameAgain()
    {
        services.PatcherResult = PatcherResult.Cancelled;
        await Play();
        services.Alive.Remove(Part.Peacock);
        services.PatcherResult = PatcherResult.Started;
        services.Calls.Clear();
        await seq.Poll();
        await seq.Retry(Part.Peacock);
        Calls("stop client > peacock > client > patcher > game");
    }

    [Fact] public async Task ReopeningHitmanAfterPeacockDiedSendsTheGameAgain()
    {
        services.GameAppears = false;
        await Play();
        for (var i = 0; i < 47; i++) await seq.Poll();
        services.Alive.Remove(Part.Peacock);
        services.Calls.Clear();
        await seq.Poll();
        await seq.Retry(Part.Game);
        Calls("stop client > peacock > client > game");
    }

    [Fact] public async Task HitmanStaysClosedIfAPartDiedDuringThePrompt()
    {
        services.DiesDuringPrompt = Part.Peacock;
        await Play();
        Assert.DoesNotContain("game", services.Calls);
        Assert.Equal(PartState.Problem("This stopped before HITMAN could open. Try again."), seq.Parts[Part.Peacock]);
        Assert.Equal(PartState.Stopped, seq.Parts[Part.Game]);
        services.DiesDuringPrompt = null;
        services.Calls.Clear();
        await seq.Retry(Part.Peacock);
        Calls("stop client > peacock > client > game");
    }

    [Fact] public async Task DamagedGameNeverReachesTheServer()
    {
        var g = await Make();
        helper.Damaged = true;
        await seq.Play(g);
        Calls("peacock");
        Assert.Equal(PartState.Problem(new DamagedGameException().Message), seq.Parts[Part.Server]);
    }

    [Fact] public async Task StartingKeepsABackupOfTheSave()
    {
        var g = await Make();
        foreach (var text in new[] { "one", "two" })
        {
            File.WriteAllText(Path.ChangeExtension(g.GameFile, "apsave"), text);
            await seq.Play(g);
            Assert.Equal(text, File.ReadAllText(Path.Combine(g.Folder, "Progress backup.apsave")));
            await seq.Poll();
            services.HitmanOpen = false;
            await seq.Poll();
            Assert.Equal(StopResult.Stopped, await seq.SaveAndStop());
        }
        Assert.Single(T.Contents(g.Folder), f => f.EndsWith(".zip"));
    }

    [Fact] public async Task PlayTwiceRunsOnce()
    {
        var g = await Make();
        await Task.WhenAll(seq.Play(g), seq.Play(g));
        Calls(Chain);
    }

    [Fact] public async Task QuittingHitmanKeepsTheRest()
    {
        await Playing();
        services.HitmanOpen = false;
        await seq.Poll();
        Assert.Equal(PartState.Stopped, seq.Parts[Part.Game]);
        Assert.Equal(4, seq.Parts.Values.Count(s => s == PartState.Running));
        await seq.Retry(Part.Game);
        Calls("game");
    }

    [Fact] public async Task ReopeningHitmanStartsAMissingClientFirst()
    {
        await Playing();
        services.HitmanOpen = false;
        services.Alive.Remove(Part.Client);
        await seq.Poll();
        await seq.Retry(Part.Game);
        Calls("client > game");
    }

    [Fact] public async Task GameThatNeverAppearsIsReported()
    {
        services.GameAppears = false;
        await Play();
        await seq.Poll();
        Assert.Equal(PartState.Starting, seq.Parts[Part.Game]);
        for (var i = 0; i < 45; i++) await seq.Poll();
        Assert.Equal(PartState.Problem("HITMAN didn't open. Check Steam, then try again."), seq.Parts[Part.Game]);
        services.HitmanOpen = true;
        await seq.Poll();
        Assert.Equal(PartState.Running, seq.Parts[Part.Game]);
    }

    [Fact] public async Task PatcherTroubleIsShown()
    {
        await Playing();
        services.Troubles[Part.Patcher] = "too new";
        await seq.Poll();
        Assert.Equal(PartState.Problem("too new"), seq.Parts[Part.Patcher]);
        Assert.Equal(PartState.Running, seq.Parts[Part.Client]);
        services.Troubles.Clear();
        await seq.Poll();
        Assert.Equal(PartState.Running, seq.Parts[Part.Patcher]);
    }

    [Fact] public async Task SaveAndStopOrder()
    {
        await Playing();
        Assert.Equal(StopResult.GameOpen, await seq.SaveAndStop());
        Calls("");
        Assert.Equal(Phase.Playing, seq.Phase);
        services.HitmanOpen = false;
        Assert.Equal(StopResult.Stopped, await seq.SaveAndStop());
        Calls("stop client > stop server > stop patcher > stop peacock");
        Assert.Equal(Phase.Idle, seq.Phase);
        Assert.Null(seq.Game);
    }

    [Fact] public async Task GameStillOpeningCantBeStopped()
    {
        services.GameAppears = false;
        await Play();
        Assert.Equal(StopResult.GameOpen, await seq.SaveAndStop());
    }

    [Fact] public async Task PartThatWontStopIsShown()
    {
        await Playing();
        services.HitmanOpen = false;
        services.Failing.Add(Part.Server);
        Assert.Equal(StopResult.Failed, await seq.SaveAndStop());
        Assert.Equal(PartState.Problem("server won't stop"), seq.Parts[Part.Server]);
        Assert.Equal(Phase.Playing, seq.Phase);
        Calls("stop client > stop server");
    }

    [Fact] public async Task StuckPatcherDoesNotKeepPeacockRunning()
    {
        await Playing();
        services.HitmanOpen = false;
        services.Failing.Add(Part.Patcher);
        Assert.Equal(StopResult.Failed, await seq.SaveAndStop());
        Calls("stop client > stop server > stop patcher > stop peacock");
        Assert.Equal(PartState.Stopped, seq.Parts[Part.Peacock]);
        Assert.Equal("patcher won't stop", seq.StopProblem);
        services.Failing.Clear();
        Assert.Equal(StopResult.Stopped, await seq.SaveAndStop());
        Assert.Null(seq.StopProblem);
    }

    [Fact] public async Task ServerOnlyGameStartsServerThenGame()
    {
        var g = await Make(GameKind.Balatro, new() { ["goal"] = "beat_decks" });
        await seq.Play(g);
        await seq.Poll();
        Calls("server > game");
        Assert.Equal([Part.Server, Part.Game], seq.Parts.Keys.Order());
        var run = services.Opened.Single();
        Assert.Equal(("balatro-1", "beat_decks", Path.Combine(g.Folder, "Saves")), (run.Player, run.Settings!.Text("goal"), run.Saves));
        Assert.Single(seq.Steps);
    }

    [Fact] public async Task StoppedServerSaysWhatToDo()
    {
        await Playing(GameKind.Terraria);
        Assert.Null(seq.ServerMessage);
        services.Alive.Clear();
        await seq.Poll();
        Assert.Equal("The game server stopped. Press Try again. Then reload your world.", seq.ServerMessage);
        await seq.Retry(Part.Server);
        Assert.Null(seq.ServerMessage);
        Calls("server");
    }

    [Fact] public async Task ServerOnlyGameStopsAfterItCloses()
    {
        await Playing(GameKind.Balatro);
        Assert.Equal(StopResult.GameOpen, await seq.SaveAndStop());
        services.Open.Clear();
        Assert.Equal(StopResult.Stopped, await seq.SaveAndStop());
        Calls("stop server > after close");
    }

    [Fact] public async Task FailedTidyingUpIsReportedAndTriedAgain()
    {
        await Playing(GameKind.Balatro);
        services.Open.Clear();
        services.Closing = "Your saves couldn't be put back.";
        Assert.Equal(StopResult.Failed, await seq.SaveAndStop());
        Assert.Equal("Your saves couldn't be put back.", seq.StopProblem);
        Assert.Equal(Phase.Playing, seq.Phase);
        services.Closing = null;
        Assert.Equal(StopResult.Stopped, await seq.SaveAndStop());
    }

    [Fact] public async Task LeftoverServerWaitsForItsGameToClose()
    {
        services.Found = [new(Part.Server, 7, true)];
        services.Open.Add(GameKind.Balatro);
        await Play(GameKind.Shapez);
        Assert.Equal(Phase.NeedsGameClosed(GameKind.Balatro), seq.Phase);
        Calls("");
    }

    [Fact] public async Task PeacockIsLeftAloneByOtherGames()
    {
        services.Found = [new(Part.Peacock, 7, true), new(Part.Patcher, 8, true)];
        await Play(GameKind.Shapez);
        Calls("server > game");
    }

    /// Anything unexpected is shown on the part, never thrown at the screen.
    [Fact] public async Task UnexpectedErrorsAreShownOnThePart()
    {
        var g = await Make();
        Directory.Delete(g.Folder, true);
        await seq.Play(g);
        Assert.Equal(PhaseKind.Playing, seq.Phase.Kind);
    }
}

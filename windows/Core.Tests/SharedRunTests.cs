using System.Text.Json;
namespace ArchipelagoSolo.Tests;

public sealed class SharedRunTests : IDisposable
{
    internal static readonly RoomInfo Robins = new("abc", "t", null, 2, "Robin", false, [new("Sam", "Minecraft"), new("Robin", "Balatro")]);
    private readonly TempFolder dir = new();
    private readonly FakeHelper helper = new();
    private readonly GameStore store;
    public SharedRunTests() => store = Store();
    private GameStore Store(IHelper? web = null) => new(dir["Games"], dir["S"], helper, f => Directory.Delete(f, true), web);
    public void Dispose() => dir.Dispose();

    private sealed class SlowWeb : IHelper
    {
        private static Exception No => new NotSupportedException();
        public Task<Description> Describe(GameKind k) => throw No;
        public Task<List<Problem>> Validate(Settings s, GameKind k) => throw No;
        public Task<MadeGame> Generate(Settings s, GameKind k, string into) => throw No;
        public Task<Progress> ProgressOf(string f, GameKind k) => throw No;
        public Task<SpoilerLog> SpoilerIn(string f, GameKind k) => throw No;
        public Task<Received> ReceivedIn(string f, GameKind k) => throw No;
        public Task<MissingChecks> MissingIn(string f, GameKind k) => throw No;
        public async Task<SharedState> SharedIn(string run, GameKind k) { await Task.Delay(5000); throw No; }
    }

    [Fact] public async Task AJoinedRunIsListedWithoutAGameFile()
    {
        var g = await store.Join(Robins, GameKind.Balatro);
        Assert.Equal([g], store.Games());
        Assert.True(g is { IsReadable: true, IsShared: true, NeedsRoom: false, Player: "Robin", Name: "With Sam", Kind: GameKind.Balatro });
        Assert.Equal(Robins, g.Room);
        Assert.Equal(["game.json", "room.json"], T.Contents(g.Folder));
    }

    [Fact] public async Task JoiningTwiceOpensTheSameRun()
    {
        var g = await store.Join(Robins, GameKind.Balatro);
        Assert.Equal(g.Id, (await store.Join(Robins, GameKind.Balatro)).Id);
        Assert.NotEqual(g.Id, (await store.Join(Robins with { Slot = 1, Player = "Sam" }, GameKind.Shapez)).Id);
        Assert.Equal(2, store.Games().Count);
    }

    [Fact] public async Task AJoinedTerrariaRunHasTheUsualExtraMods()
    {
        var g = await store.Join(Robins, GameKind.Terraria);
        Assert.True(store.RunFor(g).Settings!.SameAs(new Settings
            { ["mod_recipe_browser"] = true, ["mod_boss_checklist"] = true, ["mod_magic_storage"] = true, ["mod_ore_excavator"] = true }));
    }

    /// Without its room, a shared run with a game file must never be played as a solo run.
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"room":"abc","tracker":"t","slot":3,"player":"Robin","mine":false,"players":[{"name":"Robin","game":"Balatro"}]}""")]
    public async Task ASharedRunWithADamagedRoomIsUnreadable(string room)
    {
        var g = await store.Join(Robins, GameKind.Balatro);
        File.WriteAllText(Path.Combine(g.Folder, "AP_1.zip"), "game");
        File.WriteAllText(Path.Combine(g.Folder, "room.json"), room);
        Assert.Equal([false], store.Games().Select(x => x.IsReadable));
    }

    [Fact] public async Task ARoomHeldByAnotherProgramIsNoSoloRun()
    {
        var g = await store.Join(Robins, GameKind.Balatro);
        File.WriteAllText(Path.Combine(g.Folder, "AP_1.zip"), "game");
        Assert.True(store.Games().Single().IsReadable);
        using var hold = new Hold(Path.Combine(g.Folder, "room.json"));
        Assert.Equal((true, Robins), (store.Games().Single().IsReadable, store.Games().Single().Room));
        Assert.False(Store().Games().Single().IsReadable);  // never read before
    }

    [Fact] public async Task ASharedRunStartsTheRelayInstead()
    {
        var services = new FakeServices();
        var seq = new LaunchSequence(services, store);
        helper.Damaged = true;  // the check of the save doesn't concern a shared run
        await seq.Play(await store.Join(Robins, GameKind.Hitman));
        Assert.Equal("peacock relay server client patcher game", string.Join(' ', services.Calls));
        Assert.Equal(["Robin"], services.Players);
        await seq.Poll();
        services.Alive.Remove(Part.Server);
        await seq.Poll();
        Assert.StartsWith("The connection to the room stopped. Press Try again.", seq.ServerMessage);
    }

    [Fact] public async Task ADamagedOrMissingSaveCheckIsSkippedForSharedRuns()
    {
        helper.Damaged = true;
        await store.Prepare(await store.Join(Robins, GameKind.Balatro));
        var solo = await store.Create("x", GameKind.Balatro, []);
        await Assert.ThrowsAsync<DamagedGameException>(() => store.Prepare(solo));
    }

    [Fact] public async Task ASlowWebsiteDoesNotHoldUpSoloProgress()
    {
        var s = Store(new SlowWeb());
        Game solo = await s.Create("x", GameKind.Balatro, []), shared = await s.Join(Robins, GameKind.Balatro);
        var slow = s.SharedOf(shared);
        await s.ProgressOf(solo).WaitAsync(TimeSpan.FromSeconds(1));
        Assert.False(slow.IsCompleted);
        _ = slow.ContinueWith(t => t.Exception);
    }

    [Fact] public void TheHelpersAnswerIsUnderstood()
    {
        var s = JsonSerializer.Deserialize<SharedState>("""
            {"progress": {"goal_mode": "checks", "done": 1, "needed": 4, "complete": false, "difficulty": "", "detail": "", "checks": 1, "total": 4},
             "players": [{"name": "Robin", "game": "Meadow", "done": 3, "total": 3, "complete": true}], "found": [1],
             "received": {"items": [{"item": "A", "source": "From Robin: B", "kind": "key"}], "kinds": {"A": "key"}}, "old": true, "gone": false, "warning": null}
            """, Json.Options)!;
        Assert.Equal(1, s.Progress.Done);
        Assert.Equal([new PlayerProgress("Robin", "Meadow", 3, 3, true)], s.Players);
        Assert.True(s is { Old: true, Gone: false, Warning: null } && s.Received.Items.Count == 1);
    }

    [Fact] public void ALookedUpRoomSaysWhatCanBePlayed()
    {
        var room = JsonSerializer.Deserialize<RoomLookup>("""{"room": "abc", "tracker": "t", "players": [{"name": "Robin", "game": "Balatro", "kind": "balatro", "blocked": null}, {"name": "Sam", "game": "Minecraft", "kind": null, "blocked": null}]}""", Json.Options)!;
        Assert.Equal([GameKind.Balatro, null], room.Players.Select(p => p.Kind));
        Assert.Equal(new RoomInfo("abc", "t", null, 1, "Robin", false, [new("Robin", "Balatro"), new("Sam", "Minecraft")]), room.Info(0));
    }

    [Fact] public async Task WaitingChecksAreCounted()
    {
        var g = await store.Join(Robins, GameKind.Balatro);
        var file = Path.Combine(g.Folder, "unsent.json");
        Assert.Equal(0, GameStore.UnsentOf(g));
        File.WriteAllText(file, """{"waiting": [5, 6], "sent": [1], "finished": false}""");
        Assert.Equal(2, GameStore.UnsentOf(g));
        File.WriteAllText(file, "{");
        Assert.Equal(0, GameStore.UnsentOf(g));
    }

    [Fact] public void RelayLinesSetTheStatus()
    {
        var feed = new RunFeed();
        void Read(params string[] lines) => feed.Read(dir.Put("server.log", string.Join("\r\n", lines)), "Robin", true, true);
        Read("""{"room": "connecting"}""", "");
        Assert.Equal((RoomStatus.Connecting, false, 0), (feed.Room, feed.Connected, feed.Unsent));
        Read("""{"room": "connected"}""", """{"game": true}""", """{"unsent": 2}""", """{"item": "Joker", "place": "Ante 1", "from": "Robin", "kind": "key"}""",
            """{"item": "Tarot", "place": "Dig", "from": "Sam", "kind": ""}""", """{"item": "Odd", "place": "Starting item", "from": "", "kind": ""}""", """{"room": "reco""");
        Assert.Equal((RoomStatus.Connected, true, 2), (feed.Room, feed.Connected, feed.Unsent));
        LogItem[] all = [new("Joker", "Ante 1", "key"), new("Tarot", "From Sam: Dig"), new("Odd", "Starting item")];
        Assert.Equal(all, feed.Items);
        feed.SetSaved(new([all[0]], []));
        Assert.Equal(all, feed.Items);  // the relay lists everything, so nothing is added to it
        foreach (var (word, status) in new[] { ("wrong room", RoomStatus.WrongRoom), ("gone", RoomStatus.Gone), ("password", RoomStatus.Password), ("reconnecting", RoomStatus.Reconnecting) })
        {
            Read($$"""{"room": "{{word}}"}""", "");
            Assert.Equal(status, feed.Room);
        }
        Read("""{"unsaved": true}""", """{"unsaved": false}""", "");
        Assert.False(feed.IsUnsaved);
        Read("""{"unsaved": true}""", "");
        Assert.True(feed.IsUnsaved);
        feed.Clear();
        Assert.Equal((null, 0, false), (feed.Room, feed.Unsent, feed.IsUnsaved));
    }

    [Fact] public void HitmansPlacesReadNaturallyFromOthersToo() =>
        Assert.Equal("From Sam: Picked up: Crowbar", new LogItem("x", "From Sam: Itempickup - Crowbar").Origin(GameKind.Hitman));

    // The relay itself

    private async Task<Game> Relay(Stage stage, params string[] says)
    {
        string[] relay = stage.Py("relay.py", $$"""
            import socket, sys, time
            s = socket.create_server(("127.0.0.1", {{stage.Port}}))
            open("relay events", "w", encoding="utf-8").write(" ".join(sys.argv[1:]))
            for l in {{JsonSerializer.Serialize(says)}}: print(l, flush=True); time.sleep(0.2)
            for line in sys.stdin:
                if line.strip() == "/exit": sys.exit()
            """);
        stage.Config = stage.Config with { RelayCommand = [.. relay, "--port", $"{stage.Port}"] };
        return await store.Join(Robins, GameKind.Balatro);
    }

    [Fact] public async Task TheGameWaitsUntilTheRoomIsConnected()
    {
        using var stage = new Stage();
        var g = await Relay(stage, """{"room": "connecting"}""", """{"room": "connected"}""");
        var s = stage.Services();
        await s.StartServer(g);
        Assert.Contains("connected", File.ReadAllText(s.Log(Part.Server)));
        Assert.Equal($"--port {stage.Port} --run {g.Folder}", stage.Text("relay events"));
        Assert.Contains(await stage.Services().Leftovers(), l => l.Part == Part.Server && l.Pid == s.ProcessId(Part.Server));
        await s.StopPart(Part.Server);
        Assert.False(await s.IsAlive(Part.Server));
    }

    [Theory]
    [InlineData("""{"room": "gone"}""", "This room no longer exists.")]
    [InlineData("""{"room": "password"}""", "Rooms with a password aren't supported yet.")]
    [InlineData("""{"trouble": "archipelago.gg can't be reached."}""", "archipelago.gg can't be reached.")]
    [InlineData("""{"room": "wrong room"}""", "The room at this link doesn't match this run, so nothing was sent to it.")]
    [InlineData("""{"room": "connecting"}""", "archipelago.gg can't be reached.")]
    public async Task ARoomThatCantBeReachedStopsTheStart(string line, string message)
    {
        using var stage = new Stage();
        var g = await Relay(stage, """{"room": "connecting"}""", line);
        stage.Config = stage.Config with { RoomLimit = 3 };
        var s = stage.Services();
        Assert.Equal(message, (await Assert.ThrowsAnyAsync<SoloException>(() => s.StartServer(g))).Message);
        Assert.False(await s.IsAlive(Part.Server));
    }

    /// Everything but the screens and the game: look a room up, join it, connect, see progress, stop.
    [Fact] public async Task ARoomIsJoinedAndConnected()
    {
        using var site = new StandInSite();
        using var stage = new Stage();
        using var web = site.Helper();
        stage.Config = stage.Config with { RelayCommand = site.Relay(stage.Port) };
        var s = Store(web);
        var room = await s.RoomAt(site.Room);
        Assert.Equal([GameKind.Balatro, null], room.Players.Select(p => p.Kind));
        await Assert.ThrowsAsync<SoloException>(() => s.RoomAt("https://example.com/room/abc"));
        var g = await s.Join(room.Info(0), GameKind.Balatro);
        var (services, feed) = (stage.Services(), new RunFeed());
        await services.StartServer(g);
        Assert.True(await T.Eventually(() =>
        {
            feed.Read(services.Log(Part.Server), g.Player, true, true);
            return feed.Room == RoomStatus.Connected && feed.Items.Select(i => i.Source).SequenceEqual(["Starting item"]);
        }));
        Assert.Equal("12345", s.Games().Single().Room!.Seed);
        Assert.Equal(5, (await web.MissingInRoom(g.Folder, g.Kind)).Names.Count());
        var state = await s.SharedOf(g);
        Assert.Equal((0, 5), (state.Progress.Done, state.Progress.Needed));
        Assert.Equal(["Robin", "Sam"], state.Players.Select(p => p.Name));
        Assert.Equal(["Starting item"], state.Received.Items.Select(i => i.Source));
        await services.StopPart(Part.Server);
        Assert.False(await services.IsAlive(Part.Server));
    }
}

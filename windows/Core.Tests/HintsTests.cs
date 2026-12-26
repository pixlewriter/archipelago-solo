using System.Text.Json;
namespace ArchipelagoSolo.Tests;

public class HintsTests
{
    private static Hint H(int id, string item = "Lockpick", string at = "Barn", string from = "Robin", bool mine = true, bool found = false) =>
        new(id, item, at, from, mine ? "Robin" : "Sam", mine, found, "key");
    private static HintState S(int points = 64, int cost = 20, int each = 1, Dictionary<string, int>? have = null, params Hint[] list) => new(points, cost, each, have ?? [], [.. list]);
    private static Dictionary<string, int> Have(params (int, int)[] all) => all.ToDictionary(x => $"{x.Item1}", x => x.Item2);
    private static string Line(HintState s) => $"{{\"hints\": {JsonSerializer.Serialize(s, Json.Options)}}}\n";
    private static readonly HintItem Lockpick = new(5, "Tool - Lockpick", "Gear", 1);
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly HintList All = new([new(1, "Level - Berlin", "Missions", 1), Lockpick, new(6, "Tool - Café key", "Gear", 2), new(7, "Suit - Red", "Outfits", 1), new(8, "Contract Piece", "Other", 1)], true);

    [Theory, InlineData(64, 20, 1, 3, 0), InlineData(19, 20, 1, 0, 1), InlineData(0, 37, 1, 0, 37), InlineData(5, 20, 4, 0, 4), InlineData(20, 20, 1, 1, 0), InlineData(0, 0, 1, 1, 0), InlineData(0, 10, 0, 0, 0)]
    public void ReadyAndLeft(int points, int cost, int each, int ready, int left)
    {
        var s = S(points, cost, each);
        Assert.Equal((ready, left), (s.Ready, s.ChecksLeft));
    }

    [Fact] public void TheBarStaysWithinItsEnds() =>
        Assert.Equal([0.5, 1, 1, 0], new[] { S(10), S(90), S(0, 0), S(-3) }.Select(s => s.Fraction));

    [Fact] public void HintsAreSorted()
    {
        var s = S(list: [H(1), H(2, found: true), H(3, mine: false), H(4, mine: false, found: true)]);
        Assert.Equal([1], s.ToFind.Select(h => h.Id));
        Assert.Equal([3], s.Friends.Select(h => h.Id));
        Assert.Equal([2, 4], s.Found.Select(h => h.Id));
    }

    [Fact] public void WordsReadNaturally()
    {
        Assert.Equal("New mission: Berlin", H(1, "Level - Berlin").Title(GameKind.Hitman));
        Assert.Equal("Level - Berlin", H(1, "Level - Berlin", mine: false).Title(GameKind.Hitman));
        Assert.Equal("Pick up: Crowbar", H(1, at: "Itempickup - Crowbar").Whereabouts("Robin"));
        Assert.Equal("Sam's game: Pick up: Crowbar", H(1, at: "Itempickup - Crowbar", from: "Sam").Whereabouts("Robin"));
        Assert.Equal("Wear disguise: Chef", H(1, at: "Disguise - Chef").Whereabouts("Robin"));
    }

    private static int[] Shown(string search = "", string? group = null, HintState? s = null) => All.Shown(search, group, s ?? S(), GameKind.Hitman).Select(i => i.Id).ToArray();

    [Fact] public void ReceivedItemsAreHidden()
    {
        Assert.Equal([6, 8, 1, 7], Shown(s: S(have: Have((5, 1), (6, 1)))));
        Assert.Equal([8, 5, 1, 7], Shown(s: S(have: Have((6, 2)))));
    }

    [Fact] public void Searching()
    {
        Assert.Equal([6], Shown("cafe"));
        Assert.Equal([1], Shown("BERLIN"));
        Assert.Equal([1], Shown("new mission"));
        Assert.Equal([5], Shown(" lock "));
        Assert.Empty(Shown("zzz"));
        Assert.Equal([6, 5], Shown("", "Gear"));
        Assert.Empty(Shown("berlin", "Gear"));
    }

    [Fact] public void GroupsWithNothingLeftAreHidden() => Assert.Equal(["Gear", "Missions", "Other"], All.Groups(S(have: Have((7, 1)))));

    [Fact] public void AHintedItemWaitsUnlessMoreCopiesAreLeft()
    {
        var two = All.Items[2];
        Assert.True(S(list: H(5)).IsWaiting(Lockpick));
        Assert.False(S(list: H(5, found: true)).IsWaiting(Lockpick));
        Assert.False(S(list: H(5, mine: false)).IsWaiting(Lockpick));
        Assert.False(S(list: H(6)).IsWaiting(two));
        Assert.True(S(list: [H(6), H(6, at: "Well")]).IsWaiting(two));
        Assert.True(S(have: Have((6, 1)), list: H(6)).IsWaiting(two));
    }

    [Fact] public void AnUnknownNumberOfCopiesStaysListed()
    {
        var some = new HintItem(5, "Mime", "Jokers", null);
        var s = S(have: Have((5, 3)), list: H(5));
        Assert.Equal([some], new HintList([some], false).Shown("", null, s, GameKind.Balatro));
        Assert.False(s.IsWaiting(some));
        Assert.Equal(1, s.OpenHints(some));
    }

    // The board

    private readonly HintBoard board = new();
    private static Task<bool> Yes() => Task.FromResult(true);

    [Fact] public void TheLastStateWins()
    {
        board.Read(Line(S(1)) + "Traceback nonsense\r\n" + Line(S(2)).Replace("\n", "\r\n") + "{\"hints\": {\"poi", Start);
        Assert.Equal(2, board.State?.Points);
        var changes = 0;
        board.Changed += () => changes++;
        board.Read(Line(S(2)), Start);
        Assert.Equal(0, changes);
        board.Read(Line(S(2)) + "{\"hints\": null}\n", Start);
        Assert.Null(board.State);
        Assert.Equal(1, changes);
    }

    [Fact] public async Task ANewHintIsShown()
    {
        var before = Line(S(list: H(5)));
        board.Read(before, Start);
        await board.Ask(Lockpick, Start, Yes);
        board.Read(before, Start);
        Assert.Equal(Lockpick, board.Asking);
        board.Read(before + Line(S(44, list: [H(5), H(5, at: "Well")])) + "{\"asked\": 5, \"answer\": \"new\"}\n", Start);
        Assert.Equal((null, null, 1), (board.Asking, board.Notice, board.Successes));
        Assert.Equal(["Well"], board.State!.ToFind.Where(board.IsNew).Select(h => h.Place));
    }

    [Theory, InlineData("already", "You already have a hint for this, and there are no more to find. No points were used."), InlineData("busy", "Still waiting for the answer to your last request. Try again in a moment."),
     InlineData("nothing", "That item isn't left to find in this run. No points were used."), InlineData("poor", "You need 1 more point."),
     InlineData("away", "Not connected right now. No points were used."), InlineData("dropped", "The connection dropped. Check your hints before asking again.")]
    public async Task OtherAnswersAreExplained(string answer, string words)
    {
        board.Read(Line(S(19)), Start);
        await board.Ask(Lockpick, Start, Yes);
        board.Read(Line(S(19)) + $"{{\"asked\": 5, \"answer\": \"{answer}\"}}\n", Start);
        Assert.Equal((null, words, 0), (board.Asking, board.Notice, board.Successes));
    }

    [Fact] public async Task AnOldAnswerIsNotThisOne()
    {
        var old = Line(S()) + "{\"asked\": 5, \"answer\": \"nothing\"}\n";
        board.Read(old, Start);
        Assert.Null(board.Notice);
        await board.Ask(Lockpick, Start, Yes);
        board.Read(old, Start);
        Assert.Equal((Lockpick, null), (board.Asking, board.Notice));
    }

    [Fact] public async Task ALateAnswerToAnEarlierRequestIsNotThisOne()
    {
        var before = Line(S());
        const string late = "{\"asked\": 1, \"answer\": \"new\"}\n";
        board.Read(before, Start);
        await board.Ask(All.Items[0], Start, Yes);
        board.Read(before, Start.AddSeconds(16));
        await board.Ask(Lockpick, Start.AddSeconds(17), Yes);
        board.Read(before + late, Start.AddSeconds(18));
        Assert.Equal((Lockpick, 0), (board.Asking, board.Successes));
        board.Read(before + late + "{\"asked\": 5, \"answer\": \"nothing\"}\n", Start.AddSeconds(19));
        Assert.Null(board.Asking);
        Assert.Contains("isn't left", board.Notice);
    }

    [Fact] public void AListThatCannotBeLoadedIsSaid()
    {
        board.SetList(null);
        Assert.True(board.ListFailed);
        board.SetList(All);
        board.SetList(null);
        Assert.Equal((false, All), (board.ListFailed, board.List));
    }

    [Fact] public async Task NowhereToSendIt()
    {
        await board.Ask(Lockpick, Start, () => Task.FromResult(false));
        Assert.Equal((null, "Not connected right now. No points were used."), (board.Asking, board.Notice));
    }

    [Fact] public async Task OnlyOneAtATime()
    {
        await board.Ask(Lockpick, Start, Yes);
        await board.Ask(All.Items[0], Start, () => throw new InvalidOperationException());
        Assert.Equal(Lockpick, board.Asking);
    }

    [Fact] public async Task AMissingAnswerEndsTheWait()
    {
        board.Read(Line(S()), Start);
        await board.Ask(Lockpick, Start, Yes);
        board.Read(Line(S()), Start.AddSeconds(14));
        Assert.NotNull(board.Asking);
        board.Read(Line(S()), Start.AddSeconds(16));
        Assert.Equal((null, "The connection dropped. Check your hints before asking again."), (board.Asking, board.Notice));
    }

    [Fact] public async Task ALogThatStartedOverEndsTheWait()
    {
        board.Read("{\"asked\": 1, \"answer\": \"new\"}\n" + Line(S()), Start);
        await board.Ask(Lockpick, Start, Yes);
        board.Read("", Start);
        Assert.Equal((null, "The connection dropped. Check your hints before asking again."), (board.Asking, board.Notice));
    }

    [Fact] public async Task Clearing()
    {
        board.Read(Line(S()), Start);
        board.SetList(All);
        await board.Ask(Lockpick, Start, Yes);
        board.Clear();
        Assert.True(board is { State: null, List: null, Asking: null, Notice: null });
    }

    [Fact] public async Task AFileHeldForAMomentChangesNothing()
    {
        using var d = new TempFolder();
        var f = d.Put("hints.log", Line(S(3)));
        board.ReadFile(f);
        using (new Hold(f)) board.ReadFile(f);
        Assert.Equal(3, board.State?.Points);
        board.ReadFile(d["none"]);
        Assert.Null(board.State);
        await Task.CompletedTask;
    }

    [Fact] public async Task AJoinedRunListsTheWholeGame()
    {
        var l = await T.SettingsHelper.HintItems(null, GameKind.Terraria, 1);
        Assert.False(l.Known);
        Assert.Contains(l.Items, i => i is { Name: "Post-Skeletron", Group: "Bosses", Count: null });
    }
}

/// Starting, asking and stopping. What the listener says is tested in Python.
public class HintServiceTests
{
    private static string[] Listener(Stage s) => s.Py("hints.py", """
        import sys
        out = open("hint events", "a", buffering=1, encoding="utf-8")
        out.write("start " + " ".join(sys.argv[1:]) + "\n")
        print('{"hints": null}', flush=True)
        for line in sys.stdin:
            out.write(line)
            if line.strip() == "/exit": sys.exit()
        """);

    [Fact] public async Task ASoloRunHasAListenerThatStopsFirst()
    {
        using var stage = new Stage();
        stage.Config = stage.Config with { ServerCommand = stage.Server(), HintCommand = Listener(stage) };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        Assert.True(await T.Eventually(() => stage.Text("hint events") == "start --name=x\n"));
        Assert.True(await s.AskHint(5));
        Assert.True(await T.Eventually(() => stage.Text("hint events").EndsWith("/hint 5\n")));
        Assert.True(await T.Eventually(() => File.ReadAllText(s.HintLog(false)).Contains("hints")));
        await s.StopPart(Part.Server);
        Assert.Equal("start --name=x\n/hint 5\n/exit\n", stage.Text("hint events"));
        Assert.False(await s.AskHint(5));
    }

    [Fact] public async Task ASharedRunAsksThroughItsRoom()
    {
        using var stage = new Stage();
        var relay = stage.Py("relay.py", $$"""
            import socket, sys
            s = socket.create_server(("127.0.0.1", {{stage.Port}}))
            print('{"room": "connected"}', flush=True)
            for line in sys.stdin:
                open("relay events", "a").write(line)
                if line.strip() == "/exit": sys.exit()
            """);
        stage.Config = stage.Config with { RelayCommand = relay, HintCommand = Listener(stage) };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]) with { Room = new("r", "t", null, 1, "x", false, [new("x", "shapez")]) });
        Assert.True(await s.AskHint(7));
        Assert.True(await T.Eventually(() => stage.Text("relay events") == "/hint 7\n"));
        Assert.Equal("", stage.Text("hint events"));
        Assert.Equal(s.Log(Part.Server), s.HintLog(true));
        await s.StopPart(Part.Server);
    }

    [Fact] public async Task AListenerThatStoppedIsNoticed()
    {
        using var stage = new Stage();
        stage.Config = stage.Config with { ServerCommand = stage.Server(), HintCommand = stage.Py("hints.py", "import sys\nfor line in sys.stdin: sys.exit(1)\n") };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        Assert.True(s.HearsHints);
        await s.AskHint(5);  // it breaks
        Assert.True(await T.Eventually(() => !s.HearsHints));
        Assert.True(await s.IsAlive(Part.Server));
        await s.RestartHints();
        Assert.True(s.HearsHints);
        await s.StopPart(Part.Server);
        Assert.False(s.HearsHints);
    }

    [Fact] public async Task ABrokenListenerDoesntStopTheGame()
    {
        using var stage = new Stage();
        stage.Config = stage.Config with { ServerCommand = stage.Server(), HintCommand = [stage.Dir["nowhere"]] };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        Assert.False(await s.AskHint(5));
        await s.RestartHints();
        Assert.True(await s.IsAlive(Part.Server));
        await s.StopPart(Part.Server);
    }

    [Fact] public async Task AStoppedListenerCanBeStartedAgain()
    {
        using var stage = new Stage();
        stage.Config = stage.Config with { ServerCommand = stage.Server(), HintCommand = Listener(stage) };
        var s = stage.Services();
        await s.StartServer(T.Solo(stage.Dir["AP_1.zip"]));
        Assert.True(await T.Eventually(() => stage.Text("hint events") == "start --name=x\n"));
        await s.RestartHints();
        Assert.True(await T.Eventually(() => stage.Text("hint events") == "start --name=x\n/exit\nstart --name=x\n"));
        Assert.True(await s.AskHint(5));
        await s.StopPart(Part.Server);
    }
}

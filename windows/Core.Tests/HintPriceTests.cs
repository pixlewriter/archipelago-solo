namespace ArchipelagoSolo.Tests;

public class HintPriceTests
{
    /// The same sums the game server does.
    [Theory, InlineData(10, 207, 20), InlineData(5, 207, 10), InlineData(2, 207, 4), InlineData(20, 207, 41), InlineData(10, 370, 37), InlineData(2, 20, 1), InlineData(0, 207, 0)]
    public void ChecksPerHint(int percent, int total, int cost) => Assert.Equal(cost, HintPrice.Cost(percent, total));

    [Fact] public void WordsSayWhatAHintCosts()
    {
        Assert.Equal(["Free", "5% · 10 checks", "2% · 1 check", "10% of checks (usual)", "5% of checks"],
            new[] { HintPrice.Label(0, 207), HintPrice.Label(5, 207), HintPrice.Label(2, 20), HintPrice.Label(10, null), HintPrice.Label(5, null) });
        Assert.Equal([0, 2, 5, 10, 20], HintPrice.Offered(10));
        Assert.Equal([0, 2, 5, 10, 15, 20], HintPrice.Offered(15));
    }

    [Fact] public void TheServersPriceIsRead()
    {
        var s = new HintLog("{\"hints\": {\"points\":3,\"cost\":1,\"each\":1,\"percent\":5,\"total\":20,\"have\":{},\"list\":[]}}\n").State!;
        Assert.Equal((5, 20), (s.Percent, s.Total));
    }

    private static GameStore Store(TempFolder dir) => new(dir["Games"], dir["Support"], new FakeHelper(), _ => { });
    private static async Task<SettingsForm> Form(int price = 10)
    {
        var f = new SettingsForm(GameKind.Shapez, await new FakeHelper().Describe(GameKind.Shapez), null, new FakeHelper(), hintPrice: price);
        while (f.IsChecking) await Task.Delay(20);
        return f;
    }

    [Fact] public async Task ANewRunKeepsItsPriceAndTheNextOneStartsWithIt()
    {
        using var dir = new TempFolder();
        var store = Store(dir);
        Assert.Equal(10, store.LastHintPrice);
        var f = await Form();
        f.HintPrice = 5;
        var g = await f.Create(store);
        Assert.Equal([5, 5, 5], new[] { g!.HintPrice, store.Games()[0].HintPrice, store.LastHintPrice });
        var next = await Form(store.LastHintPrice);
        Assert.Equal(5, next.HintPrice);
        next.Reset();
        Assert.Equal(10, next.HintPrice);
        Assert.Equal(10, next.OwnPlayer.HintPrice);
    }

    [Fact] public async Task ARunFromBeforeCanGetOne()
    {
        using var dir = new TempFolder();
        var store = Store(dir);
        var g = await store.Create("Old", GameKind.Hitman, []);
        Assert.Null(g.HintPrice);
        store.SetHintPrice(g, 2);
        store.Rename(g, "Newer");
        Assert.Equal((2, "Newer", 10), (store.Games()[0].HintPrice, store.Games()[0].Name, store.LastHintPrice));
    }

    [Fact] public async Task ARoomsPriceStaysAsItIs()
    {
        using var dir = new TempFolder();
        var store = Store(dir);
        var g = await store.Join(new("abc", "t", null, 1, "Robin", false, [new("Robin", "Balatro"), new("Sam", "shapez")]), GameKind.Balatro);
        Assert.Throws<SoloException>(() => store.SetHintPrice(g, 0));
        Assert.Null(store.Games()[0].HintPrice);
    }

    [Fact] public async Task APriceChangedWhilePlayingLastsWhenTheServerStartsAgain()
    {
        using var dir = new TempFolder();
        var store = Store(dir);
        var services = new FakeServices();
        var sequence = new LaunchSequence(services, store);
        await sequence.Play(await store.Create("x", GameKind.Hitman, [], 10));
        sequence.SetHintPrice(5);
        Assert.Equal([5], services.Prices);
        services.Alive.Remove(Part.Server);
        await sequence.Poll();
        await sequence.Retry(Part.Server);
        Assert.Equal([10, 5], services.Started.Select(g => g.HintPrice));
    }

    [Fact] public async Task TheServerIsToldThePrice()
    {
        using var stage = new Stage();
        stage.Config = stage.Config with { ServerCommand = stage.Server() };
        var s = stage.Services();
        s.SetHintPrice(9);  // nothing runs yet
        var file = Path.Combine(stage.Dir.Path, "AP_1.zip");
        Game Run(int? price) => new(Guid.NewGuid(), GameKind.Hitman, "Agent47", "x", DateTime.UtcNow, null, stage.Dir.Path, file, true, null, price);
        await s.StartServer(Run(null));
        await s.StopPart(Part.Server);
        Assert.DoesNotContain("/option", stage.Events);
        await s.StartServer(Run(5));
        s.SetHintPrice(0);
        await s.StopPart(Part.Server);
        Assert.Contains("/option hint_cost 5\n/option hint_cost 0\n/exit\n", stage.Events.Replace("\r", ""));
    }
}

namespace ArchipelagoSolo.Tests;

public class RunFeedTests
{
    private const string Joined = "Notice (all): B-1 (Team #1) playing Balatro has joined. Client(0.6.1), ['AP'].\n";
    private const string Left = "Notice (all): B-1 (Team #1) has left the game. Client(0.6.1), ['AP'].\n";
    private static bool Connected(string log) => new ServerLog(log, "B-1").Connected;

    [Fact] public void ConnectionFollowsTheGameOnly()
    {
        Assert.False(Connected("connection open\n"));
        Assert.True(Connected(Joined));
        Assert.True(Connected(Joined.Replace("\n", "\r\n")));
        Assert.False(Connected(Joined + Left));
        Assert.True(Connected(Joined + Joined + Left));  // reconnected before the old link closed
        var viewer = Joined.Replace("playing", "viewing");
        Assert.False(Connected(viewer));
        Assert.True(Connected(Joined + viewer + "Notice (all): B-1 (Team #1) has stopped viewing the game. Client(0.6.1), [].\n"));
    }

    [Fact] public void ItemsAreReadWithTheirSource() =>
        Assert.Equal([new LogItem("Gift (to share)", "Shop (Ante 1) #2")],
            new ServerLog("(Team #1) B-1 sent Gift (to share) to B-1 (Shop (Ante 1) #2)\r\n(Team #1) B-1 sent Half", "B-1").Items);

    [Fact] public void NewItemsJoinTheSavedOnesOnce()
    {
        using var dir = new TempFolder();
        var feed = new RunFeed();
        feed.SetSaved(new([new("Joker", "Ante 1")], new() { ["Tarot"] = "useful" }));
        var file = dir.Put("server.log", Joined + "(Team #1) B-1 sent Joker to B-1 (Ante 1)\n(Team #1) B-1 sent Tarot to B-1 (Ante 2)\n");
        // The server still has its log open.
        using var held = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        feed.Read(file, "B-1", serverIsRunning: true);
        Assert.True(feed.Connected);
        Assert.Equal([new("Joker", "Ante 1"), new("Tarot", "Ante 2", "useful")], feed.Items);
        feed.Read(file, "B-1", serverIsRunning: false);
        Assert.False(feed.Connected);
        feed.Clear();
        Assert.Empty(feed.Items);
    }

    [Fact] public void HitmanNamesReadNaturally()
    {
        Assert.Equal("New mission: Paris", new LogItem("Level - Paris", "").Title(GameKind.Hitman));
        Assert.Equal("Claw Hammer", new LogItem("Melee - Claw Hammer", "").Title(GameKind.Hitman));
        Assert.Equal("Picked up: Crowbar", new LogItem("", "Itempickup - Crowbar").Origin(GameKind.Hitman));
        Assert.Equal("Wore disguise: Chef", new LogItem("", "Disguise - Chef").Origin(GameKind.Hitman));
        Assert.Equal("Level - Paris", new LogItem("Level - Paris", "x").Title(GameKind.Shapez));
    }
}

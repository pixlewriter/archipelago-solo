namespace ArchipelagoSolo.Tests;

public class SpoilerLogTests
{
    private static readonly SpoilerLog Log = new(["Level - Paris"],
        [new("Itempickup - Crowbar", "Level - Miami", "key", true), new("Disguise - Chef (Paris)", "Melee - Claw Hammer", ""), new("Paris Completed", "Contract Piece", "key")],
        [], [], []);
    private static string[] Places(string search = "", bool left = false, bool key = false) => Log.PlacesMatching(search, left, key, GameKind.Hitman).Select(p => p.Place).ToArray();

    [Fact] public void ShowsEverythingUntilNarrowed()
    {
        Assert.Equal(3, Places().Length);
        Assert.Equal(3, Places("  ").Length);
        Assert.Equal(["Disguise - Chef (Paris)", "Paris Completed"], Places(left: true));
        Assert.Equal(["Itempickup - Crowbar", "Paris Completed"], Places(key: true));
        Assert.Equal(["Paris Completed"], Places(left: true, key: true));
    }

    [Fact] public void SearchFindsPlacesAndItemsAsShown()
    {
        Assert.Equal(["Itempickup - Crowbar"], Places("CROWBAR"));
        Assert.Equal(["Itempickup - Crowbar"], Places("new mission"));
        Assert.Equal(["Disguise - Chef (Paris)", "Paris Completed"], Places("paris"));
        Assert.Equal(["Paris Completed"], Places("paris piece"));
        Assert.Empty(Places("nothing like it"));
    }

    [Fact] public async Task ComesFromARealRun()
    {
        using var t = new TempFolder();
        using var helper = T.RealHelper();
        var store = new GameStore(t["Runs"], t["Support"], helper, f => Directory.Delete(f, true));
        var g = await store.Create("Real", GameKind.Hitman, (await helper.Describe(GameKind.Hitman)).Defaults);
        var log = await helper.SpoilerIn(g.GameFile, GameKind.Hitman);
        Assert.True(log.Places.Count > 100);
        Assert.NotEmpty(log.Steps);
        Assert.Contains(new("Goal Amount", "10"), log.Settings);
    }
}

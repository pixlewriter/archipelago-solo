namespace ArchipelagoSolo.Tests;

public class MissionItemsTests
{
    internal const string Js = """

        var contractMap = {
          "Paris": { contractId: "00000000-0000-0000-0000-000000000200", contractCreationId: "x", locationParent: "P" },
          "Isle of Sgail": { contractId: "1d241b00-f585-4e3d-bc61-b62a373801d3", contractCreationId: "x", locationParent: "S" }
        };
        var itemPickupMap = {
          "a": { apId: 1, name: "Crowbar", otherIds: [], locations: ["Paris", "Isle of Sgail"], locationsNonMaster: [], locationSpecificApIds: {} },
          "c": { apId: 3, name: '"Rude Ruby" it\'s', otherIds: ["x"], locations: ["Paris"], locationsNonMaster: [], locationSpecificApIds: {} },
          "b": { apId: 2, name: "Brick", otherIds: [], locations: ["Isle of Sgail"], locationsNonMaster: ["Paris"], locationSpecificApIds: {} }
        };
        """;
    private readonly MissionItems book = new(Js);

    [Fact] public void FindsMissionFromTheSeededContractId()
    {
        Assert.Equal("Isle of Sgail", book.Mission("82659506-0000-0000-0000-b62a373801d3"));
        Assert.Null(book.Mission("82659506-0000-0000-0000-123456789abc"));
        Assert.Null(book.Mission(null));
    }

    [Fact] public void ListsOnlyMissingItemsOnThisMissionSorted()
    {
        HashSet<string> missing = ["Itempickup - Crowbar", "Itempickup - Brick", "Disguise - Paris - Chef"];
        Assert.Equal(["Brick", "Crowbar"], book.Left("Isle of Sgail", missing, "normal"));
        missing.Remove("Itempickup - Brick");
        Assert.Equal(["Crowbar"], book.Left("Isle of Sgail", missing, "normal"));
        Assert.Equal(["\"Rude Ruby\" it's"], book.Left("Paris", new HashSet<string> { "Itempickup - \"Rude Ruby\" it's" }, "normal"));
    }

    [Fact] public void MasterLeavesOutItemsThatAreNotThere()
    {
        HashSet<string> missing = ["Itempickup - Crowbar", "Itempickup - Brick"];
        Assert.Equal(["Brick", "Crowbar"], book.Left("Paris", missing, "normal"));
        Assert.Equal(["Crowbar"], book.Left("Paris", missing, "hard"));
    }

    [Fact] public void ChecksSplitByMission()
    {
        HashSet<string> missing = ["Itempickup - Paris - Crowbar"];
        Assert.Equal(["Crowbar"], book.Left("Paris", missing, "normal"));
        Assert.Empty(book.Left("Isle of Sgail", missing, "normal"));
    }

    [Fact] public void ReadsTheRealMod()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Peacock-AP", "plugins", "archipelago.plugin.js");
        if (!File.Exists(file)) return;
        var text = File.ReadAllText(file);
        var real = new MissionItems(text);
        Assert.Equal(22, real.Missions);
        Assert.Equal(text.Split("locationsNonMaster: ").Length - 1, real.Items);
    }
}

public sealed class HitmanExtrasTests : IDisposable
{
    private sealed class Seen : IOverlays
    {
        public readonly List<string> Popups = [], Lists = [];
        public void Popup(string title, string detail) => Popups.Add($"{title} | {detail}");
        public void List(string title, IReadOnlyList<string> items) => Lists.Add($"{title}: {string.Join(", ", items)}");
    }
    private readonly TempFolder dir = new();
    private readonly Seen seen = new();
    private readonly FakeHelper helper = new() { Missing = new(["Itempickup - Crowbar", "Itempickup - Brick"], "normal") };
    private string? contract;
    public void Dispose() => dir.Dispose();
    private HitmanExtras Extras() { dir.Put("plugin.js", MissionItemsTests.Js); return new(dir["plugin.js"], () => Task.FromResult(contract), helper, seen); }
    private static readonly Game Game = new(Guid.NewGuid(), GameKind.Hitman, "Agent47", "x", DateTime.UtcNow, null, "f", "f/AP_1.zip", true);
    private static readonly LogItem Old = new("Level - Mendoza", "Starting item", "key"), New = new("Melee - Claw Hammer", "Itempickup - Brick");

    [Fact] public async Task PopupsShowOnlyNewItems()
    {
        var x = Extras();
        await x.Start(Game, [Old]);
        x.Update([Old]);
        Assert.Equal(["Item popups are on | You'll see new items here"], seen.Popups);
        x.Update([Old, New]);
        x.Update([Old, New with { Kind = "useful" }]);  // the same item, now with its kind
        Assert.Equal(["Item popups are on | You'll see new items here", "Claw Hammer (Melee) | Picked up: Brick"], seen.Popups);
        x.Stop();
        x.Update([]);
        x.Update([Old, New]);
        Assert.Equal(2, seen.Popups.Count);
    }

    [Fact] public async Task TheListFollowsTheMissionAndWhatWasPickedUp()
    {
        var x = Extras();
        await x.Start(Game, [Old]);
        await x.Poll();
        Assert.Empty(seen.Lists);  // nothing until a mission starts
        contract = "x-b62a373801d3";
        await x.Poll();
        await x.Poll();
        x.Update([Old, New]);
        contract = null;
        await x.Poll();
        Assert.Equal(["Isle of Sgail: Brick, Crowbar", "Isle of Sgail: Crowbar", ": "], seen.Lists);
        contract = "x-b62a373801d3";
        await x.Poll();
        x.Stop();
        Assert.Equal(": ", seen.Lists[^1]);
    }

    /// What is picked up can go to a friend, so no item arrives here to say so.
    [Fact] public async Task TheListFollowsSharedRunsToo()
    {
        helper.Missing = null;
        helper.MissingShared = new(["Itempickup - Crowbar", "Itempickup - Brick"], "normal");
        var x = Extras();
        await x.Start(Game with { Room = SharedRunTests.Robins }, []);
        contract = "x-b62a373801d3";
        await x.Poll();
        x.Update([New with { Source = "From Sam: Itempickup - Crowbar" }]);  // a friend's own crowbar
        helper.MissingShared = new(["Itempickup - Crowbar"], "normal");
        await x.Poll();
        helper.MissingShared = null;
        await x.Poll();
        Assert.Equal(["Isle of Sgail: Brick, Crowbar", "Isle of Sgail: Crowbar"], seen.Lists);
        Assert.Equal("Claw Hammer (Melee) | From Sam: Picked up: Crowbar", seen.Popups[^1]);
    }

    /// The list is an extra. Whatever goes wrong with it, the game and popups carry on.
    [Fact] public async Task AProblemWithTheListLeavesThePopups()
    {
        var x = Extras();
        File.Delete(dir["plugin.js"]);
        helper.Missing = null;
        contract = "x-b62a373801d3";
        await x.Start(Game, []);
        await x.Poll();
        x.Update([New]);
        Assert.Empty(seen.Lists);
        Assert.Equal(2, seen.Popups.Count);
    }

    [Theory, InlineData("Level - Paris", "New mission: Paris"), InlineData("Contract Piece", "Contract Piece collected"), InlineData("Pistol - ICA Pistol", "ICA Pistol"), InlineData("Plain", "Plain")]
    public async Task NamesReadLikeTheMacs(string item, string shown)
    {
        var x = Extras();
        await x.Start(Game, []);
        x.Update([new(item, "Disguise - Chef")]);
        Assert.Equal($"{shown} | Wore disguise: Chef", seen.Popups[^1]);
    }
}

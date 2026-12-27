namespace ArchipelagoSolo.Tests;

public class ItemGuideTests
{
    private static readonly GuideItem House = new(1, "Progressive House", "Other", "Upgrades your farmhouse.", ["Kitchen", "Nursery", "Cellar"], 3),
        Lockpick = new(2, "Tool - Lockpick", "Gear", "Opens locked doors.", [], 1), Trap = new(3, "Bomb Trap", "Traps", "A bomb goes off.", [], 0);

    [Theory, InlineData(0, "You don't have any yet. Next: Kitchen."), InlineData(1, "You have 1 of 3. Next: Nursery."), InlineData(3, "You have all 3.")]
    public void SaysHowFarAlongAProgressiveItemIs(int have, string words) => Assert.Equal(words, House.Standing(have));

    [Fact] public void SaysWhetherASingleItemIsThere() =>
        Assert.Equal(["You don't have this yet.", "You have this.", "This isn't in your run."], new[] { Lockpick.Standing(0), Lockpick.Standing(1), Trap.Standing(0) });

    [Fact] public void PromisesNoNextStepWhenTheRunsSettingsAreUnknown()
    {
        var unknown = House with { Total = null };
        Assert.Equal(["You have 1.", "You don't have this yet."], new[] { unknown.Standing(1), unknown.Standing(0) });
    }

    [Fact] public void SearchesNamesAsTheyAreShown()
    {
        var g = new ItemGuide([House, Trap, Lockpick]);
        Assert.Equal([2], g.Shown("lock", null, GameKind.Hitman).Select(i => i.Id));
        Assert.Empty(g.Shown("tool", null, GameKind.Hitman));
        Assert.Equal([3], g.Shown("", "Traps", GameKind.Stardew).Select(i => i.Id));
        Assert.Equal([3, 1, 2], g.Shown(" ", null, GameKind.Stardew).Select(i => i.Id));
    }

    [Fact] public void TrapsAndOtherComeLast() => Assert.Equal(["Gear", "Other", "Traps"], new ItemGuide([House, Trap, Lockpick]).Groups());

    [Fact] public async Task TheHelperExplainsARealGame()
    {
        var g = await T.SettingsHelper.Guide(GameKind.Shapez, null, 1);
        Assert.Equal("Cuts a shape into a left half and a right half.", g.Find("Cutter")?.Text);
        Assert.Null(g.Find("Cutter")?.Total);
    }
}

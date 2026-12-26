namespace ArchipelagoSolo.Tests;

public class LayoutTests
{
    public static TheoryData<GameKind> Games => new(Enum.GetValues<GameKind>());

    [Theory, MemberData(nameof(Games))] public void EveryGameHasADefinition(GameKind k)
    {
        var d = GameDefinition.Of(k);
        Assert.Equal(k, d.Kind);
        Assert.NotEmpty(d.Layout.Sections);
        Assert.Equal(Part.Game, d.Parts[^1]);
    }

    [Fact] public void WordingComesFromTheMacApp()
    {
        var d = GameDefinition.Of(GameKind.Hitman);
        Assert.Equal([Part.Peacock, Part.Server, Part.Client, Part.Patcher, Part.Game], d.Parts);
        Assert.Equal("Turn on only the packs you own.", d.Layout.Sections.Single(s => s.Id == "DLC packs").Note);
        Assert.Equal("Master allows one save per mission.", d.Layout.Sections[0].Rows.Single(r => r.Id == "game_difficulty").Help);
        Assert.Equal("Silent Assassin, Suit Only", d.Layout.Label("saso"));
        Assert.Equal("Some new thing", d.Layout.Label("some_new_thing"));
        Assert.Equal("Then reload your world.", GameDefinition.Of(GameKind.Terraria).AfterServerStops);
        Assert.Equal("Finish level 26", GameDefinition.Of(GameKind.Shapez).Layout.OptionLabels["goal"]["vanilla"]);
    }

    /// A misspelled name would quietly leave a setting always on screen.
    [Theory, MemberData(nameof(Games))] public void HidingRulesNameRealRows(GameKind k)
    {
        var rows = GameDefinition.Of(k).Layout.Sections.SelectMany(s => s.Rows).Select(r => r.Id);
        Assert.Empty(LayoutRules.Visible(k).Keys.Except(rows));
    }

    [Theory]
    [InlineData(GameKind.Balatro, "goal", "beat_ante", "ante_win_goal", "decks_win_goal")]
    [InlineData(GameKind.Balatro, "goal", "win_with_jokers_on_stake", "required_stake_for_goal", "ante_win_goal")]
    [InlineData(GameKind.Balatro, "goal", "beat_unique_decks", "unique_deck_win_goal", "required_stake_for_goal")]
    [InlineData(GameKind.Balatro, "include_decksMode", "choose", "include_deckChoice", "include_deckNumber")]
    [InlineData(GameKind.Balatro, "include_stakesMode", "number", "include_stakesNumber", "include_stakesList")]
    [InlineData(GameKind.Shapez, "goal", "even_fasterer", "goal_amount", "randomize_level_logic")]
    public void OtherGamesHideWhatDoesNotApply(GameKind k, string setting, string value, string shown, string hidden)
    {
        var rules = LayoutRules.Visible(k);
        var s = new Settings { [setting] = value };
        Assert.True(rules[shown](s));
        Assert.False(rules[hidden](s));
    }
}

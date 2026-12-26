namespace ArchipelagoSolo.Tests;

public class SettingsFormTests
{
    public static TheoryData<GameKind> Others => new(GameKind.Balatro, GameKind.Shapez, GameKind.Terraria, GameKind.Stardew);

    /// Answers each check only when told to, so replies can arrive out of order.
    private sealed class SlowHelper : IHelper
    {
        public readonly List<(Settings S, TaskCompletionSource<List<Problem>> Done)> Checks = [];
        public Task<List<Problem>> Validate(Settings s, GameKind k)
        {
            var t = new TaskCompletionSource<List<Problem>>();
            lock (Checks) Checks.Add((s, t));
            return t.Task;
        }
        public Task WaitFor(int n) => T.Eventually(() => { lock (Checks) return Checks.Count >= n; });
        public void Answer(int i, string m) => Checks[i].Done.SetResult([new("Goal", m)]);
        public Task<Description> Describe(GameKind k) => throw new NotSupportedException();
        public Task<MadeGame> Generate(Settings s, GameKind k, string into) => throw new NotSupportedException();
        public Task<Progress> ProgressOf(string f, GameKind k) => throw new NotSupportedException();
        public Task<SpoilerLog> SpoilerIn(string f, GameKind k) => throw new NotSupportedException();
        public Task<Received> ReceivedIn(string f, GameKind k) => throw new NotSupportedException();
        public Task<MissingChecks> MissingIn(string f, GameKind k) => throw new NotSupportedException();
    }

    private static async Task<Description> Fresh(GameKind k = GameKind.Hitman)
    {
        var d = await T.SettingsHelper.Describe(k);
        return d;
    }
    private static async Task<SettingsForm> Form(Settings? last = null, IHelper? helper = null, Action<Description>? change = null, GameKind k = GameKind.Hitman)
    {
        var d = await Fresh(k);
        change?.Invoke(d);
        return new SettingsForm(k, d, last, helper ?? new FakeHelper());
    }
    private static async Task Settle(SettingsForm f) => Assert.True(await T.Eventually(() => !f.IsChecking, 10));
    private static IEnumerable<Field> All(SettingsForm f) => f.Sections.SelectMany(f.AllFields);
    private static string[] Ids(SettingsForm f, string section) => f.Fields(section).Select(x => x.Id).ToArray();
    private static IEnumerable<string> Labels(Field f) => new[] { f.Label }.Concat(f.Control switch
    {
        Control.Picker c => c.Choices, Control.Set c => c.Choices, Control.NamedNumber c => c.Choices,
        Control.Frequency c => c.Choices, Control.Switches c => c.Choices, _ => (IReadOnlyList<Choice>)[],
    } is var choices ? choices.Select(c => c.Label) : []);

    [Fact] public async Task EveryDescribedOptionIsPlacedOnce()
    {
        var f = await Form();
        Assert.Empty(f.UnknownOptions);
        var placed = All(f).Select(x => x.Id).Where(i => i != "name").ToList();
        Assert.Equal(placed.Count, placed.Distinct().Count());
        Assert.Equal((await Fresh()).Options.Keys.Order(), placed.Order());
    }

    [Fact] public async Task UnknownOptionIsLeftAlone()
    {
        var f = await Form(change: d => d.Options["brand_new"] = new("toggle", true));
        Assert.Equal(["brand_new"], f.UnknownOptions);
        Assert.False(f.Settings.ContainsKey("brand_new"));
    }

    [Fact] public async Task OptionTheModRemovedIsHidden()
    {
        var f = await Form(change: d => d.Options.Remove("include_eminem_items"));
        Assert.DoesNotContain("include_eminem_items", Ids(f, "DLC packs"));
        Assert.False(f.Settings.ContainsKey("include_eminem_items"));
    }

    [Theory]
    [InlineData("level_completion", "goal_mode goal_level goal_rating remove_goal_level_locations")]
    [InlineData("contract_collection", "goal_mode goal_required_contract_pieces goal_additional_contract_pieces")]
    [InlineData("contract_collection_level_completion", "goal_mode goal_required_contract_pieces goal_additional_contract_pieces goal_level goal_rating remove_goal_level_locations")]
    [InlineData("number_of_completions", "goal_mode goal_amount goal_rating")]
    public async Task GoalFieldsFollowGoalMode(string mode, string expected)
    {
        var f = await Form();
        f.Set("goal_mode", mode);
        Assert.Equal(expected.Split(' '), Ids(f, "Goal"));
    }

    [Fact] public async Task DependentFieldsHide()
    {
        var f = await Form();
        Assert.Contains("max_number_of_targets", Ids(f, "Missions"));
        f.Set("random_targets", false);
        f.Set("random_complications", false);
        Assert.DoesNotContain("max_number_of_targets", Ids(f, "Missions"));
        Assert.Equal(["random_complications"], Ids(f, "Complications"));
    }

    [Fact] public async Task StartingChoicesAreTheIncludedMissions()
    {
        var f = await Form();
        f.Set("missions", new[] { "paris", "miami" });
        var c = Assert.IsType<Control.Picker>(f.Fields("Missions").Single(x => x.Id == "starting_location").Control);
        Assert.Equal(["Surprise me", "Paris", "Miami"], c.Choices.Select(x => x.Label));
        // A mission that was taken out again still shows, so the picker is never blank.
        f.Set("starting_location", "berlin");
        c = Assert.IsType<Control.Picker>(f.Fields("Missions").Single(x => x.Id == "starting_location").Control);
        Assert.Contains("berlin", c.Choices.Select(x => x.Value));
    }

    [Fact] public async Task ItemPickersNeverOfferMissionsOrContractPieces()
    {
        var f = await Form();
        Assert.DoesNotContain(f.PickableItems, i => i.StartsWith("Level - ") || i == "Contract Piece");
        Assert.True(f.PickableItems.Count > 500);
    }

    [Fact] public async Task StartsWithLastSettingsAndResets()
    {
        var defaults = (await Fresh()).Defaults;
        var last = new Settings(defaults) { ["game_difficulty"] = "casual", ["missions"] = new[] { "paris", "berlin" } };
        var f = await Form(last);
        Assert.True(f.Settings.SameAs(last));
        f.Name = "Mine";
        f.Reset();
        Assert.True(f.Settings.SameAs(defaults));
        Assert.Equal("Mine", f.Name);
    }

    [Fact] public async Task StaleLastSettingsAreCleaned()
    {
        var defaults = (await Fresh()).Defaults;
        var f = await Form(new Settings(defaults)
        {
            ["gone"] = true, ["game_difficulty"] = "impossible", ["goal_amount"] = 99, ["random_targets"] = "yes",
            ["missions"] = new[] { "paris", "atlantis" }, ["excluded_items"] = new[] { "Not an item" },
        });
        var expected = new Settings(defaults) { ["missions"] = new[] { "paris" } };
        Assert.True(f.Settings.SameAs(expected));
    }

    [Fact] public async Task SavedWeightsKeepWhatTheModStillHas()
    {
        var d = await Fresh();
        var key = d.Options.First(o => o.Value.Kind == "counter").Key;
        var known = d.Options[key].Choices[0];
        var f = await Form(new Settings(d.Defaults) { [key] = new Dictionary<string, int> { [known] = 7, ["gone"] = 3 } });
        Assert.Equal(7, f.Settings[key].Weights[known]);
        Assert.False(f.Settings[key].Weights.ContainsKey("gone"));
        Assert.Equal(d.Defaults[key].Weights.Count, f.Settings[key].Weights.Count);
    }

    [Fact] public async Task ProblemsDisablePlay()
    {
        var f = await Form(helper: T.SettingsHelper);
        await Settle(f);
        Assert.True(f.CanPlay);
        f.Set("goal_amount", 21);
        Assert.False(f.CanPlay);
        await Settle(f);
        Assert.Equal([new Problem("Goal", "You need 21 missions to win, but only 20 are included.")], f.ProblemsIn("Goal"));
        Assert.False(f.CanPlay);
        f.Set("goal_amount", 10);
        await Settle(f);
        Assert.True(f.CanPlay);
    }

    [Fact] public async Task NewestCheckWins()
    {
        var slow = new SlowHelper();
        var f = await Form(helper: slow);
        await slow.WaitFor(1);
        f.Set("goal_amount", 21);
        await slow.WaitFor(2);
        slow.Answer(1, "newest");
        await Settle(f);
        slow.Answer(0, "oldest");
        await Task.Delay(50);
        Assert.Equal(["newest"], f.Problems.Select(p => p.Message));
    }

    [Theory, MemberData(nameof(Others))] public async Task OtherGamesPlaceEveryOptionOnce(GameKind k)
    {
        var d = await Fresh(k);
        var f = await Form(k: k);
        var placed = All(f).Select(x => x.Id).Where(i => i != "name").ToList();
        Assert.Equal(d.Options.Keys.Order(), placed.Order());
        Assert.Empty(f.UnknownOptions);
        Assert.True(f.Settings.SameAs(d.Defaults));
        Assert.All(f.Sections.Where(s => s is not (SettingsForm.More or SettingsForm.Players)), s => Assert.NotEmpty(f.AllFields(s)));
        Assert.Equal("name", f.Fields(f.Sections[0])[0].Id);
        Assert.NotEmpty(f.Summary);
        var named = GameDefinition.Of(k).Layout.Sections.SelectMany(s => s.Rows.Select(r => r.Id));
        Assert.Equal(["name"], named.Except(d.Options.Keys));
    }

    [Theory, MemberData(nameof(Others))] public async Task OtherGamesDropStaleSettings(GameKind k)
    {
        var d = await Fresh(k);
        var f = await Form(new Settings(d.Defaults) { ["gone"] = true, ["goal"] = "impossible" }, k: k);
        Assert.True(f.Settings.SameAs(d.Defaults));
    }

    [Theory, InlineData(GameKind.Hitman), MemberData(nameof(Others))] public async Task EveryChoiceHasAPlainLabel(GameKind k)
    {
        var f = await Form(k: k);
        Assert.All(All(f).SelectMany(Labels), l => { Assert.NotEmpty(l); Assert.DoesNotContain("_", l); });
    }

    [Fact] public async Task NamedNumbersMayLieOutsideTheRange()
    {
        var d = await Fresh(GameKind.Stardew);
        var f = await Form(new Settings(d.Defaults) { ["starting_money"] = -1 }, k: GameKind.Stardew);
        Assert.Equal<SettingValue>(-1, f.Settings["starting_money"]);
        var c = Assert.IsType<Control.NamedNumber>(f.Fields("Speed and money").Single(x => x.Id == "starting_money").Control);
        Assert.Equal((0, 50000), (c.Min, c.Max));
        Assert.Contains(new Choice("-1", "Unlimited"), c.Choices);
    }

    [Fact] public async Task Summaries()
    {
        var f = await Form();
        Assert.Equal("Professional · 20 missions · complete 10 to win", f.Summary);
        f.Set("goal_level", "paris");
        f.Set("goal_mode", "level_completion");
        Assert.Equal("Professional · 20 missions · finish Paris to win", f.Summary);
        f.Set("goal_mode", "contract_collection");
        Assert.Equal("Professional · 20 missions · collect 5 Contract Pieces to win", f.Summary);
        f.Set("goal_mode", "contract_collection_level_completion");
        Assert.Equal("Professional · 20 missions · collect 5 Contract Pieces, then finish Paris to win", f.Summary);
    }

    [Fact] public async Task ChangesAreAnnounced()
    {
        var f = await Form();
        await Settle(f);
        var n = 0;
        f.Changed += () => n++;
        f.Set("goal_amount", 9);
        Assert.True(n >= 1);
        var before = n;
        f.Set("goal_amount", 9);  // the same value again is no change
        Assert.Equal(before, n);
        await Settle(f);
        Assert.True(await T.Eventually(() => n > before));
    }

    [Fact] public async Task PressingPlayTwiceCreatesOneGame()
    {
        using var dir = new TempFolder();
        var helper = new FakeHelper();
        var store = new GameStore(dir["G"], dir["S"], helper, _ => { });
        var f = new SettingsForm(GameKind.Hitman, await helper.Describe(GameKind.Hitman), null, helper);
        await Settle(f);
        var made = await Task.WhenAll(f.Create(store), f.Create(store));
        Assert.Single(made, g => g is not null);
        Assert.Single(store.Games());
    }

    [Fact] public async Task FailedCreationKeepsTheSettings()
    {
        using var dir = new TempFolder();
        var helper = new FakeHelper { Fails = true };
        var f = await Form(helper: helper);
        await Settle(f);
        var before = new Settings(f.Settings);
        Assert.Null(await f.Create(new GameStore(dir["G"], dir["S"], helper, _ => { })));
        Assert.Equal("Not enough levels", f.CreationError);
        Assert.True(f.Settings.SameAs(before));
        Assert.False(f.IsCreating);
        f.Set("goal_amount", 9);
        Assert.Null(f.CreationError);
    }
}

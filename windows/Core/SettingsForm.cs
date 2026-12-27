using System.Globalization;
namespace ArchipelagoSolo;

/// The settings of a game that is being set up. Use it from one thread, the screen's.
public sealed class SettingsForm
{
    public const string More = "More settings", Players = "Players";

    private readonly Description description;
    private readonly IHelper helper;
    private readonly List<Row> more;
    private readonly HashSet<string> known;
    private int revision;

    public GameKind Game { get; }
    public GameLayout Layout => GameDefinition.Of(Game).Layout;
    public IReadOnlyList<string> Sections { get; }
    public IReadOnlyList<string> UnknownOptions { get; }
    public IReadOnlyList<string> PickableItems { get; }
    public IReadOnlyList<Description.Level> Levels => description.Levels;

    public SharedSetup Setup { get; }
    public string Name { get; set; } = "My new run";
    private int hintPrice;
    /// What a hint costs, in percent of the run's checks. Archipelago's setting, not the game's.
    public int HintPrice { get => hintPrice; set { if (hintPrice == value) return; hintPrice = value; Changed?.Invoke(); } }
    internal OwnPlayer OwnPlayer => Setup.Player with { HintPrice = hintPrice };
    /// Change values with Set. A new copy is made each time.
    public Settings Settings { get; private set; }
    public IReadOnlyList<Problem> Problems { get; private set; } = [];
    public bool IsChecking { get; private set; }
    public bool IsCreating { get; private set; }
    public string? CreationError { get; private set; }

    /// Raised after anything above changes.
    public event Action? Changed;

    public SettingsForm(GameKind game, Description description, Settings? last, IHelper helper, string playerName = "", int hintPrice = ArchipelagoSolo.HintPrice.Usual)
    {
        this.hintPrice = hintPrice;
        Setup = new(playerName, description.SharedDeaths == true, helper);
        Setup.Changed += () => { CreationError = null; Changed?.Invoke(); };
        (Game, this.description, this.helper) = (game, description, helper);
        PickableItems = Layout.PickableItems(description.Items).ToList();
        var named = Layout.Sections.SelectMany(s => s.Rows).Select(r => r.Id).ToHashSet();
        var byName = CultureInfo.CurrentCulture.CompareInfo.GetStringComparer(CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
        more = !Layout.HasMore ? [] : description.Options.Where(o => !named.Contains(o.Key))
            .Select(o => new Row(o.Key, o.Value.Label ?? Layout.Label(o.Key), string.IsNullOrEmpty(o.Value.Help) ? null : o.Value.Help))
            .OrderBy(r => r.Label, byName).ToList();
        known = [.. named, .. more.Select(r => r.Id)];
        Sections = [.. Layout.Sections.Select(s => s.Id), .. more.Count == 0 ? (string[])[] : [More], Players];
        UnknownOptions = description.Options.Keys.Where(k => !known.Contains(k)).Order(StringComparer.Ordinal).ToList();
        Settings = Cleaned(last ?? []);
        _ = Check();
    }

    public bool CanPlay => Problems.Count == 0 && !IsChecking && SetupProblem is null;
    private Problem? SetupProblem => Setup is { WithFriends: true, Problem: { } p } ? new(Players, p) : null;
    public string Summary => Layout.Summary(Settings, description);
    public IEnumerable<Problem> ProblemsIn(string section) =>
        (SetupProblem is { } mine ? Problems.Append(mine) : Problems).Where(p => p.Section == section);

    public void Set(string key, SettingValue value) => Use(new Settings(Settings) { [key] = value });
    public void Reset() { HintPrice = ArchipelagoSolo.HintPrice.Usual; Use(Cleaned([])); }

    private void Use(Settings s)
    {
        if (s.SameAs(Settings)) return;
        Settings = s;
        CreationError = null;
        _ = Check();
    }

    /// Creates the game, or returns null and sets CreationError. A second press while creating does nothing.
    public async Task<Game?> Create(GameStore store)
    {
        if (!CanPlay || IsCreating) return null;
        IsCreating = true;
        CreationError = null;
        Changed?.Invoke();
        try
        {
            return Setup.WithFriends ? await store.CreateShared(Name, Game, Settings, OwnPlayer, [.. Setup.Friends.Select(f => f.File)])
                : await store.Create(Name, Game, Settings, HintPrice);
        }
        catch (Exception e) { CreationError = e.Message; return null; }
        finally { IsCreating = false; Changed?.Invoke(); }
    }

    // Checking

    private async Task Check()
    {
        var mine = ++revision;
        var asked = Settings;
        IsChecking = true;
        Changed?.Invoke();
        await Task.Delay(250);
        if (mine != revision) return;
        IReadOnlyList<Problem> found;
        try { found = await helper.Validate(asked, Game); }
        catch (Exception e) { found = [new("", $"The settings couldn't be checked. {e.Message}")]; }
        if (mine != revision) return;
        Problems = found;
        IsChecking = false;
        Changed?.Invoke();
    }

    /// Keeps saved values the installed mod still accepts, and uses the default for the rest.
    private Settings Cleaned(Settings saved)
    {
        var clean = new Settings();
        var items = description.Items.ToHashSet();
        foreach (var (key, o) in description.Options)
        {
            if (!known.Contains(key)) continue;
            var usual = description.Defaults.GetValueOrDefault(key) ?? o.Default;
            saved.TryGetValue(key, out var v);
            clean[key] = (o.Kind, v) switch
            {
                ("toggle", { IsBool: true }) => v,
                ("choice", { IsText: true }) when o.Choices.Contains(v.Text) => v,
                ("range", { IsInt: true }) when v.Int >= o.Min && v.Int <= o.Max || o.Named?.ContainsValue(v.Int) == true => v,
                ("set", { IsList: true }) => v.List.Where(o.Choices.Contains).ToArray(),
                ("items", { IsList: true }) => v.List.Where(items.Contains).ToArray(),
                ("counter", { IsWeights: true }) => Merged(usual, v, o),
                _ => usual,
            };
        }
        return clean;
    }

    private static Dictionary<string, int> Merged(SettingValue usual, SettingValue saved, Description.Option o)
    {
        var all = new Dictionary<string, int>(usual.Weights);
        foreach (var (k, n) in saved.Weights) if (o.Choices.Contains(k)) all[k] = n;
        return all;
    }

    // Fields

    public IReadOnlyList<Field> Fields(string section) => AllFields(section).Where(f => f.Visible(Settings)).ToList();
    public string? Note(string section) => Layout.Sections.FirstOrDefault(s => s.Id == section)?.Note;

    internal IEnumerable<Field> AllFields(string section)
    {
        foreach (var row in section == More ? more : Layout.Sections.FirstOrDefault(s => s.Id == section)?.Rows ?? [])
        {
            var visible = row.Visible ?? (_ => true);
            if (row.Id == "name") yield return new("name", row.Label, null, new Control.Text(), visible);
            else if (description.Options.TryGetValue(row.Id, out var o))
                yield return new(row.Id, row.Label, row.Help, ControlFor(row.Id, o), visible);
        }
    }

    private Control ControlFor(string id, Description.Option o)
    {
        if (Layout.Control(id, o, Settings, description) is { } special) return special;
        var words = Layout.OptionLabels.GetValueOrDefault(id);
        var choices = o.Choices.Select(c => new Choice(c, words?.GetValueOrDefault(c) ?? Layout.Label(c))).ToList();
        return o.Kind switch
        {
            "toggle" => new Control.Toggle(),
            "range" when o.Named is { Count: > 0 } named => new Control.NamedNumber(o.Min, o.Max,
                named.OrderBy(n => n.Value).ThenBy(n => n.Key, StringComparer.Ordinal).Select(n => new Choice($"{n.Value}", Layout.Label(n.Key))).ToList()),
            "range" => new Control.Number(o.Min, o.Max),
            "items" => new Control.Items(),
            "set" => new Control.Set(choices),
            "counter" => new Control.Switches(choices),
            _ => new Control.Picker(choices),
        };
    }
}

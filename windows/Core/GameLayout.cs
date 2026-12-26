using System.Text.Json;
namespace ArchipelagoSolo;

public sealed record Choice(string Value, string Label);

public abstract record Control
{
    public sealed record Text : Control;
    public sealed record Toggle : Control;
    public sealed record Missions : Control;
    public sealed record Items : Control;
    public sealed record Picker(IReadOnlyList<Choice> Choices) : Control;
    public sealed record Number(int Min, int Max) : Control;
    /// A number with named amounts to pick from. Some of those may lie outside the range.
    public sealed record NamedNumber(int Min, int Max, IReadOnlyList<Choice> Choices) : Control;
    /// Never / Normal / Often for each choice.
    public sealed record Frequency(IReadOnlyList<Choice> Choices) : Control;
    /// On/off for each choice, stored as weights 1 and 0.
    public sealed record Switches(IReadOnlyList<Choice> Choices) : Control;
    /// Any of the choices, stored as a list.
    public sealed record Set(IReadOnlyList<Choice> Choices) : Control;
}

public sealed record Field(string Id, string Label, string? Help, Control Control, Func<Settings, bool> Visible);

/// One setting's place on the screen.
public sealed record Row(string Id, string Label, string? Help = null, Func<Settings, bool>? Visible = null);
public sealed record Section(string Id, string? Note, IReadOnlyList<Row> Rows);

/// How one game's settings are arranged and worded. The wording and order come from the Mac app,
/// through shared/layouts.json. What depends on other settings is in LayoutRules.
public sealed class GameLayout
{
    public required IReadOnlyList<Section> Sections { get; init; }
    /// Lists every setting the sections don't name under More settings.
    public required bool HasMore { get; init; }
    public required Dictionary<string, string> Labels { get; init; }
    /// Wording for one setting's choices, used before Labels.
    public required Dictionary<string, Dictionary<string, string>> OptionLabels { get; init; }
    public required string ResetHelp { get; init; }
    /// A special control for a setting, or null for the usual one.
    public required Func<string, Description.Option, Settings, Description, Control?> Control { get; init; }
    public required Func<Settings, Description, string> Summary { get; init; }
    public required Func<IEnumerable<string>, IEnumerable<string>> PickableItems { get; init; }

    public string Label(string value)
    {
        if (Labels.TryGetValue(value, out var known)) return known;
        var words = value.Replace('_', ' ');
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }

    internal static GameLayout Make(GameKind k, SharedLayout s)
    {
        var visible = LayoutRules.Visible(k);
        return new GameLayout
        {
            Sections = s.Sections.Select(x => new Section(x.Id, x.Note,
                x.Rows.Select(r => new Row(r.Id, r.Label, r.Help, visible.GetValueOrDefault(r.Id))).ToList())).ToList(),
            HasMore = s.HasMore, Labels = s.Labels, OptionLabels = s.OptionLabels, ResetHelp = s.ResetHelp,
            Control = LayoutRules.Control(k), Summary = LayoutRules.Summary(k), PickableItems = LayoutRules.PickableItems(k),
        };
    }
}

/// shared/layouts.json, which the Mac app's tests write.
internal sealed record SharedLayout(string Title, string Letter, string Tagline, string AfterServerStops, string ResetHelp,
    string[] Parts, bool HasMore, SharedLayout.Block[] Sections, Dictionary<string, string> Labels,
    Dictionary<string, Dictionary<string, string>> OptionLabels)
{
    internal sealed record Block(string Id, string? Note, Line[] Rows);
    internal sealed record Line(string Id, string Label, string? Help);

    internal static readonly Dictionary<string, SharedLayout> All = Load();
    private static Dictionary<string, SharedLayout> Load()
    {
        using var s = typeof(SharedLayout).Assembly.GetManifestResourceStream("layouts.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, SharedLayout>>(s, Json.Options)!;
    }
}

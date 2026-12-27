using System.Globalization;
namespace ArchipelagoSolo;

/// What one item does. Steps say what each copy gives, in order. Total is how many copies are in the run,
/// or null when there is no run to look at, or only its creator knows.
public sealed record GuideItem(int Id, string Name, string Group, string Text, List<string> Steps, int? Total)
{
    public string Title(GameKind k) => new LogItem(Name, "").Title(k);

    /// How many the player has, and what the next one gives.
    public string Standing(int have)
    {
        if (Total is not { } total) return have == 0 ? "You don't have this yet." : Steps.Count == 0 && have == 1 ? "You have this." : $"You have {have}.";
        if (have == 0 && total == 0) return "This isn't in your run.";
        if (have >= total) return total <= 1 ? "You have this." : $"You have all {total}.";
        var now = total == 1 ? "You don't have this yet." : have == 0 ? "You don't have any yet." : $"You have {have} of {total}.";
        return have < Steps.Count ? $"{now} Next: {Steps[have]}." : now;
    }
}

public sealed record ItemGuide(List<GuideItem> Items)
{
    public GuideItem? Find(string name) => Items.Find(i => i.Name == name);

    public List<string> Groups()
    {
        var all = Items.Select(i => i.Group).Distinct().Order(StringComparer.Ordinal).ToList();
        foreach (var last in new[] { "Other", "Traps" }) if (all.Remove(last)) all.Add(last);
        return all;
    }

    public List<GuideItem> Shown(string search, string? group, GameKind k)
    {
        var words = search.Trim();
        return Items.Where(i => group is null || i.Group == group).Select(i => (Item: i, Title: i.Title(k)))
            .Where(x => words == "" || CultureInfo.CurrentCulture.CompareInfo.IndexOf(x.Title, words, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).Select(x => x.Item).ToList();
    }
}

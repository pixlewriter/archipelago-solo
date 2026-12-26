namespace ArchipelagoSolo;

/// Everything in a run: what each place gives, and an order that finishes it.
public sealed record SpoilerLog(List<string> Starting, List<SpoilerLog.Entry> Places, List<List<SpoilerLog.Entry>> Steps,
    List<SpoilerLog.Setting> Settings, List<SpoilerLog.Part> More)
{
    /// Place is empty for items the run starts with. Found is only known for places.
    public sealed record Entry(string Place, string Item, string Kind, bool Found = false) { public LogItem Log => new(Item, Place, Kind); }
    public sealed record Setting(string Name, string Value);
    /// A part only some games have, such as Stardew Valley's bundles.
    public sealed record Part(string Title, List<string> Lines);

    /// Every word has to appear in the place or the item, as they are shown.
    public IReadOnlyList<Entry> PlacesMatching(string search, bool onlyLeft, bool onlyKey, GameKind k)
    {
        var words = search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return Places.Where(p => !(onlyLeft && p.Found) && !(onlyKey && p.Kind != "key")
            && $"{p.Log.Title(k)} {p.Log.Origin(k)}" is var text && words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();
    }
}

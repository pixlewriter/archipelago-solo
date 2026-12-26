namespace ArchipelagoSolo;

/// One item the player received, and what earned it. Kind is "key", "useful", "trap" or empty.
public sealed record LogItem(string Item, string Source, string Kind = "");

/// What the run's files say was received, oldest first, and the kind of every item in the run, by name.
public sealed record Received(List<LogItem> Items, Dictionary<string, string> Kinds);

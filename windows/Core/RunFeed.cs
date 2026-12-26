using System.Text;
namespace ArchipelagoSolo;

/// One item the player received, and what earned it. Kind is "key", "useful", "trap" or empty.
public sealed record LogItem(string Item, string Source, string Kind = "")
{
    /// HITMAN's names start with a category. The other games' read well as they are.
    public string Title(GameKind k)
    {
        var dash = Item.IndexOf(" - ", StringComparison.Ordinal);
        if (k != GameKind.Hitman || dash < 0) return Item;
        var name = Item[(dash + 3)..];
        return Item.StartsWith("Level - ", StringComparison.Ordinal) ? $"New mission: {name}" : name;
    }

    public string Origin(GameKind k)
    {
        if (k == GameKind.Hitman && Source.StartsWith("From ", StringComparison.Ordinal) && Source.IndexOf(": ", StringComparison.Ordinal) is > 0 and var colon)
            return Source[..(colon + 2)] + (this with { Source = Source[(colon + 2)..] }).Origin(k);
        if (k == GameKind.Hitman)
            foreach (var (start, words) in new[] { ("Itempickup - ", "Picked up: "), ("Disguise - ", "Wore disguise: ") })
                if (Source.StartsWith(start, StringComparison.Ordinal)) return words + Source[start.Length..];
        return Source;
    }
}

/// What the run's files say was received, oldest first, and the kind of every item in the run, by name.
public sealed record Received(List<LogItem> Items, Dictionary<string, string> Kinds);

/// Reads the game server's own log. It starts empty each time the server does.
internal sealed class ServerLog
{
    internal bool Connected { get; }
    internal List<LogItem> Items { get; } = [];

    internal ServerLog(string text, string player)
    {
        const StringComparison exact = StringComparison.Ordinal;
        var links = 0;
        string sent = $"(Team #1) {player} sent ", to = $" to {player} (", notice = $"Notice (all): {player} (Team #1) ";
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.StartsWith(sent, exact))
            {
                var middle = line.IndexOf(to, sent.Length, exact);
                // The last line may still be half written.
                if (middle < 0 || !line.EndsWith(')')) continue;
                Items.Add(new(line[sent.Length..middle], line[(middle + to.Length)..^1]));
            }
            else if (line.StartsWith(notice, exact))
            {
                // Trackers listen too, but as "viewing".
                if (line.Contains(" (Team #1) playing ", exact) && line.Contains(" has joined.", exact)) links++;
                if (line.Contains(" (Team #1) has left the game.", exact)) links = Math.Max(0, links - 1);
            }
        }
        Connected = links > 0;
    }
}

/// Whether the game being played is connected, and everything it has received.
public sealed class RunFeed
{
    private Received saved = new([], []);
    private List<LogItem> live = [];

    public bool Connected { get; private set; }
    public IReadOnlyList<LogItem> Items { get; private set; } = [];
    /// How the connection to a shared run's room is doing. Null in solo runs.
    public RoomStatus? Room { get; private set; }
    /// Checks the room hasn't confirmed yet.
    public int Unsent { get; private set; }
    /// Checks can't be written to disk, so they are only kept while the relay runs.
    public bool IsUnsaved { get; private set; }
    public event Action? Changed;

    public void Clear()
    {
        (Connected, Items, live, saved, Room, Unsent, IsUnsaved) = (false, [], [], new([], []), null, 0, false);
        Changed?.Invoke();
    }

    public void SetSaved(Received r) { saved = r; if (Join()) Changed?.Invoke(); }

    public void Read(string log, string player, bool serverIsRunning, bool shared = false)
    {
        var was = (Connected, Room, Unsent, IsUnsaved);
        var changed = false;
        try
        {
            if (serverIsRunning && shared)
            {
                var now = new RelayLog(Encoding.UTF8.GetString(SafeFile.ReadOnce(log)), player);
                (Connected, Room, Unsent, IsUnsaved) = (now.Playing, now.Room, now.Unsent, now.Unsaved);
                if (!live.SequenceEqual(now.Items)) { live = now.Items; changed = Join(); }
            }
            else if (serverIsRunning)
            {
                var now = new ServerLog(Encoding.UTF8.GetString(SafeFile.ReadOnce(log)), player);
                Connected = now.Connected;
                if (!live.SequenceEqual(now.Items)) { live = now.Items; changed = Join(); }
            }
            else Connected = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Connected = false; }
        if (changed || was != (Connected, Room, Unsent, IsUnsaved)) Changed?.Invoke();
    }

    /// The server saves about once a minute, so its log is ahead of the run's files.
    /// Each source gives its item only once.
    private bool Join()
    {
        var known = saved.Items.Select(i => i.Source).ToHashSet();
        // The relay lists every item each time, in the room's order.
        List<LogItem> all = Room is not null ? live.Count >= saved.Items.Count ? live : saved.Items : [.. saved.Items, .. live.Where(i => !known.Contains(i.Source))
            .Select(i => i with { Kind = saved.Kinds.GetValueOrDefault(i.Item) ?? "" })];
        if (all.SequenceEqual(Items)) return false;
        Items = all;
        return true;
    }
}

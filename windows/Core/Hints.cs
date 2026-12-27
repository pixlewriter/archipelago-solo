using System.Globalization;
using System.Text;
using System.Text.Json;
namespace ArchipelagoSolo;

/// Something the player can ask a hint for. Count is null when only the run's creator knows how many there are.
public sealed record HintItem(int Id, string Name, string Group, int? Count)
{
    public string Title(GameKind k) => new LogItem(Name, "").Title(k);
}

/// Where one item is. Mine means the item is this player's. Several hints can have the same item number.
public sealed record Hint(int Id, string Item, string Place, string From, string To, bool Mine, bool Found, string Kind)
{
    public string Title(GameKind k) => Mine ? new LogItem(Item, "").Title(k) : Item;

    /// What to do there, in words.
    public string Task
    {
        get
        {
            foreach (var (start, words) in new[] { ("Itempickup - ", "Pick up: "), ("Disguise - ", "Wear disguise: ") })
                if (Place.StartsWith(start, StringComparison.Ordinal)) return words + Place[start.Length..];
            return Place;
        }
    }
    public string Whereabouts(string me) => From == me ? Task : $"{From}'s game: {Task}";
    internal (string, string, int) Spot => (From, Place, Id);
}

/// What a hint costs, as a share of the run's checks. Archipelago counts in whole percents.
public static class HintPrice
{
    public const int Usual = 10;

    /// The choices, and the run's own price if that is another one.
    public static List<int> Offered(int now) => [.. new[] { 0, 2, 5, 10, 20, now }.Distinct().Order()];
    /// The same sum as the game server's.
    internal static int Cost(int percent, int total) => percent == 0 ? 0 : Math.Max(1, (int)(percent * 0.01 * total));

    /// Before a run is created nobody knows how many checks it has.
    public static string Label(int percent, int? total)
    {
        if (percent == 0) return "Free";
        if (total is not > 0) return $"{percent}% of checks{(percent == Usual ? " (usual)" : "")}";
        var cost = Cost(percent, total.Value);
        return $"{percent}% · {cost} check{(cost == 1 ? "" : "s")}";
    }
}

/// What the player has and what the next hint costs. The server decides all of it. Percent is the price as a share of the
/// run's checks, and Total how many of those there are. Have counts copies received, by item number.
public sealed record HintState(int Points, int Cost, int Each, Dictionary<string, int> Have, List<Hint> List, int? Percent = null, int? Total = null)
{
    /// Hints the player can pay for now.
    public int Ready => Cost == 0 ? 1 : Math.Max(0, Points / Cost);
    public int ChecksLeft => Ready > 0 || Each <= 0 ? 0 : (Cost - Points + Each - 1) / Each;
    public double Fraction => Cost == 0 ? 1 : Math.Clamp((double)Points / Cost, 0, 1);

    public IEnumerable<Hint> ToFind => List.Where(h => h is { Mine: true, Found: false });
    public IEnumerable<Hint> Friends => List.Where(h => h is { Mine: false, Found: false });
    public IEnumerable<Hint> Found => List.Where(h => h.Found);

    public int OpenHints(HintItem i) => ToFind.Count(h => h.Id == i.Id);
    private int? Left(HintItem i) => i.Count - Have.GetValueOrDefault($"{i.Id}");
    public bool Needs(HintItem i) => Left(i) is not { } n || n > 0;
    /// Every copy that is left has a hint already.
    public bool IsWaiting(HintItem i) => Left(i) is { } n && OpenHints(i) >= Math.Max(1, n);
}

/// Known says whether the items are the run's own, or simply all of the game's.
public sealed record HintList(List<HintItem> Items, bool Known)
{
    public List<string> Groups(HintState s)
    {
        var all = Items.Where(s.Needs).Select(i => i.Group).Distinct().Order(StringComparer.Ordinal).ToList();
        if (all.Remove("Other")) all.Add("Other");
        return all;
    }

    public List<HintItem> Shown(string search, string? group, HintState s, GameKind k)
    {
        var words = search.Trim();
        return Items.Where(i => s.Needs(i) && (group is null || i.Group == group)).Select(i => (Item: i, Title: i.Title(k)))
            .Where(x => words == "" || CultureInfo.CurrentCulture.CompareInfo.IndexOf(x.Title, words, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).Select(x => x.Item).ToList();
    }
}

/// The lines about hints in the log of whatever listens for them.
internal sealed class HintLog
{
    internal sealed record Answer(int Asked, string How);
    /// The last line about hints. The ones before it are out of date, and a long run has many, so they aren't decoded.
    internal string? Line { get; }
    internal HintState? State => Line is null ? null : Decode(Line)?.Hints;
    internal List<Answer> Answers { get; } = [];

    private sealed record Words(HintState? Hints, int? Asked, string? Answer);
    private static Words? Decode(string line) { try { return JsonSerializer.Deserialize<Words>(line, Json.Options); } catch (JsonException) { return null; } }

    internal HintLog(string text)
    {
        // The last line may still be half written.
        foreach (var line in text[..(text.LastIndexOf('\n') + 1)].Split('\n'))
        {
            if (line.StartsWith("{\"hints\"", StringComparison.Ordinal)) Line = line.TrimEnd('\r');
            else if (line.StartsWith("{\"asked\"", StringComparison.Ordinal) && Decode(line) is { Asked: { } id, Answer: { } how }) Answers.Add(new(id, how));
        }
    }
}

/// Hints for the run being played: what is known, and the one request that may be waiting.
public sealed class HintBoard
{
    private const string Away = "Not connected right now. No points were used.", Dropped = "The connection dropped. Check your hints before asking again.";
    private string? line;
    private int answers;
    private DateTime asked;
    private HashSet<(string, string, int)> before = [], fresh = [];

    public HintState? State { get; private set; }
    public HintList? List { get; private set; }
    /// The items couldn't be read, so there is nothing to choose from.
    public bool ListFailed { get; private set; }
    public HintItem? Asking { get; private set; }
    /// Why the last request gave no hint.
    public string? Notice { get; private set; }
    /// Counts up with each new hint, so the screen can close the list.
    public int Successes { get; private set; }
    public event Action? Changed;

    public void Clear()
    {
        (line, State, List, ListFailed, Asking, Notice, answers, before, fresh) = (null, null, null, false, null, null, 0, [], []);
        Changed?.Invoke();
    }
    public void SetList(HintList? l) { List = l ?? List; ListFailed = List is null; Changed?.Invoke(); }
    public void DismissNotice() { if (Notice is null) return; Notice = null; Changed?.Invoke(); }
    public bool IsNew(Hint h) => fresh.Contains(h.Spot);

    /// Reads the listener's log, or nothing while it isn't running.
    public void ReadFile(string? file)
    {
        var text = "";
        try { if (file is not null) text = Encoding.UTF8.GetString(SafeFile.ReadOnce(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (File.Exists(file)) return; }  // held for a moment
        Read(text, DateTime.UtcNow);
    }

    internal void Read(string text, DateTime now)
    {
        var log = new HintLog(text);
        var was = (line, Asking, Notice);
        (line, State) = log.Line == line ? (line, State) : (log.Line, log.State);
        if (Asking is { } item)
        {
            // An answer to an earlier request can still come in.
            if (log.Answers.Skip(answers).LastOrDefault(a => a.Asked == item.Id) is { } a) Finish(item, a.How);
            else if (log.Answers.Count < answers || now - asked > TimeSpan.FromSeconds(15)) (Asking, Notice) = (null, Dropped);
        }
        answers = log.Answers.Count;
        if (was != (line, Asking, Notice)) Changed?.Invoke();
    }

    /// Send passes the request on, and says whether there was anywhere to send it.
    public Task Ask(HintItem item, Func<Task<bool>> send) => Ask(item, DateTime.UtcNow, send);
    internal async Task Ask(HintItem item, DateTime now, Func<Task<bool>> send)
    {
        if (Asking is not null) return;
        (Asking, asked, Notice) = (item, now, null);
        before = (State?.ToFind ?? []).Select(h => h.Spot).ToHashSet();
        Changed?.Invoke();
        if (await send() || Asking != item) return;
        (Asking, Notice) = (null, Away);
        Changed?.Invoke();
    }

    private void Finish(HintItem item, string answer)
    {
        Asking = null;
        switch (answer)
        {
            case "new":
                fresh = (State?.ToFind ?? []).Where(h => h.Id == item.Id).Select(h => h.Spot).Except(before).ToHashSet();
                Successes++;
                break;
            case "nothing": Notice = "That item isn't left to find in this run. No points were used."; break;
            case "already": Notice = "You already have a hint for this, and there are no more to find. No points were used."; break;
            case "busy": Notice = "Still waiting for the answer to your last request. Try again in a moment."; break;
            case "poor":
                var more = Math.Max(1, (State?.Cost ?? 0) - (State?.Points ?? 0));
                Notice = $"You need {more} more point{(more == 1 ? "" : "s")}.";
                break;
            case "away": Notice = Away; break;
            default: Notice = Dropped; break;
        }
    }
}

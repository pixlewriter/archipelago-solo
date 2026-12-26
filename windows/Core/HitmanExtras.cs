using System.Text.Json;
using System.Text.RegularExpressions;
namespace ArchipelagoSolo;

/// What is drawn over the game. No items hides the list.
public interface IOverlays
{
    void Popup(string title, string detail);
    void List(string title, IReadOnlyList<string> items);
}

/// Which item pickups each mission has, read from the HITMAN mod's own Peacock plugin.
internal sealed partial class MissionItems
{
    private sealed record Item(string Name, string[] Always, string[] NotOnMaster);
    /// Every game gives missions new IDs, but the last part stays the same.
    private readonly Dictionary<string, string> missions;
    private readonly List<Item> items;
    internal int Missions => missions.Count;
    internal int Items => items.Count;

    internal MissionItems(string plugin)
    {
        missions = MissionLine().Matches(plugin).DistinctBy(m => m.Groups[2].Value).ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
        items = ItemLine().Matches(plugin).Select(m => new Item(Plain(m.Groups[1].Value), List(m.Groups[2].Value), List(m.Groups[3].Value))).ToList();
    }

    private static string[] List(string json) => JsonSerializer.Deserialize<string[]>(json)!;
    /// JavaScript text, in either kind of quotes.
    private static string Plain(string quoted)
    {
        var inside = quoted[1..^1];
        if (quoted[0] == '\'') inside = inside.Replace("\\'", "'").Replace("\"", "\\\"");
        return JsonSerializer.Deserialize<string>($"\"{inside}\"")!;
    }

    internal string? Mission(string? contract) => contract is null ? null : missions.GetValueOrDefault(contract[(contract.LastIndexOf('-') + 1)..]);

    internal List<string> Left(string mission, ISet<string> missing, string difficulty) => items
        .Where(i => i.Always.Contains(mission) || difficulty != "hard" && i.NotOnMaster.Contains(mission))
        .Where(i => missing.Contains($"Itempickup - {i.Name}") || missing.Contains($"Itempickup - {mission} - {i.Name}"))
        .Select(i => i.Name).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();

    [GeneratedRegex("^\\s*\"?([^\":\\n]+)\"?: \\{ contractId: \"[^\"]*-([^\"-]+)\"", RegexOptions.Multiline)] private static partial Regex MissionLine();
    [GeneratedRegex("""\{ apId: \d+, name: ("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'), otherIds: \[.*?\], locations: (\[.*?\]), locationsNonMaster: (\[.*?\])""")] private static partial Regex ItemLine();
}

/// Item popups, and the list of item pickups left on the mission being played.
public sealed class HitmanExtras(string plugin, Func<Task<string?>> contract, IHelper helper, IOverlays overlays)
{
    private readonly HashSet<(string, string)> seen = [];
    private MissionItems? book;
    private HashSet<string> missing = [];
    private string difficulty = "", mission = "";
    private (string Title, IReadOnlyList<string> Items) shown = ("", []);
    private bool on;
    private Game? game;

    /// Items the run already has get no popup.
    public async Task Start(Game g, IReadOnlyList<LogItem> already)
    {
        Stop();
        (on, game) = (true, g);
        seen.UnionWith(already.Select(i => (i.Item, i.Source)));
        overlays.Popup("Item popups are on", "You'll see new items here");
        try
        {
            book = new(await File.ReadAllTextAsync(plugin));
            await LookUpMissing(g);
        }
        catch (Exception) { book = null; }  // the list must never stop the popups
    }

    private async Task LookUpMissing(Game g)
    {
        var left = g.IsShared ? await helper.MissingInRoom(g.Folder, g.Kind) : await helper.MissingIn(g.GameFile, g.Kind);
        (missing, difficulty) = ([.. left.Names], left.Difficulty);
        missing.ExceptWith(seen.Select(s => s.Item2));
    }

    public void Stop()
    {
        (on, book, mission, game) = (false, null, "", null);
        seen.Clear();
        Show();
    }

    public void Update(IReadOnlyList<LogItem> items)
    {
        if (!on) return;
        foreach (var i in items)
        {
            if (!seen.Add((i.Item, i.Source))) continue;
            overlays.Popup(Title(i.Item), i.Origin(GameKind.Hitman));
            missing.Remove(i.Source);
        }
        Show();
    }

    /// Looks up which mission is being played. Call it every couple of seconds.
    public async Task Poll()
    {
        if (!on || book is null) return;
        string? now = null;
        try { now = await contract(); } catch (Exception) { }
        mission = book?.Mission(now) ?? "";
        // What is picked up can go to a friend, so nothing arrives here to say that it was.
        if (mission != "" && game is { IsShared: true } g)
            try { await LookUpMissing(g); } catch (Exception) { }
        Show();
    }

    private void Show()
    {
        var left = book is null || mission == "" ? [] : book.Left(mission, missing, difficulty);
        var next = left.Count == 0 ? ("", []) : (mission, (IReadOnlyList<string>)left);
        if (next.Item1 == shown.Title && next.Item2.SequenceEqual(shown.Items)) return;
        shown = next;
        overlays.List(shown.Title, shown.Items);
    }

    private static string Title(string item)
    {
        if (item == "Contract Piece") return "Contract Piece collected";
        var name = new LogItem(item, "").Title(GameKind.Hitman);
        var dash = item.IndexOf(" - ", StringComparison.Ordinal);
        return dash < 0 || item.StartsWith("Level - ", StringComparison.Ordinal) || name.Contains(item[..dash], StringComparison.OrdinalIgnoreCase) ? name : $"{name} ({item[..dash]})";
    }

    private static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(2) };
    /// Asks our Peacock add-on, which answers null in the menus.
    public static async Task<string?> CurrentContract()
    {
        using var answer = JsonDocument.Parse(await Web.GetStringAsync("http://127.0.0.1/_wf/solo/mission"));
        return answer.RootElement.GetProperty("contractId").GetString();
    }
}

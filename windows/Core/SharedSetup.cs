namespace ArchipelagoSolo;

/// Who plays, in a run that is about to be created. Use it from one thread, the screen's.
public sealed class SharedSetup(string name, bool canShareDeaths, IHelper helper)
{
    /// One friend's settings file. It can hold more than one player.
    public sealed record Friend(string File, RoomLookup.Player[] Players);

    private readonly List<Friend> friends = [];
    private bool withFriends, sharedDeaths;
    private string name = name;

    public bool WithFriends { get => withFriends; set { withFriends = value; Refusal = null; Changed?.Invoke(); } }
    /// Never filled in from the computer's account.
    public string Name { get => name; set { name = value; Changed?.Invoke(); } }
    public bool SharedDeaths { get => sharedDeaths; set { sharedDeaths = value; Changed?.Invoke(); } }
    public IReadOnlyList<Friend> Friends => friends;
    /// Why the last file wasn't added.
    public string? Refusal { get; private set; }
    public bool CanShareDeaths => canShareDeaths;
    public event Action? Changed;

    private string OwnName => name.Trim();
    public OwnPlayer Player => new(OwnName, canShareDeaths && sharedDeaths);
    public int Count => 1 + friends.Sum(f => f.Players.Length);
    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public string? NameProblem
    {
        get
        {
            if (OwnName == "") return "Type your player name.";
            if (OwnName.AsSpan().IndexOfAny("{}%") >= 0) return "Names can't have { } or % in them.";
            if (OwnName.EnumerateRunes().Count() > 16) return "Names can have up to 16 characters.";
            return friends.SelectMany(f => f.Players).FirstOrDefault(p => Same(p.Name, OwnName)) is { } same ? $"Two players are called {same.Name}." : null;
        }
    }

    /// Why the room can't be created yet.
    public string? Problem => NameProblem ?? (friends.Count == 0 ? "Add at least one friend's settings file." : null);

    public async Task Add(string file)
    {
        try
        {
            var players = await helper.PlayersIn(file);
            var here = friends.SelectMany(f => f.Players).Select(p => p.Name).Concat(OwnName == "" ? [] : [OwnName]).ToList();
            Refusal = null;
            foreach (var p in players)
            {
                if (here.Any(n => Same(n, p.Name))) { Refusal = $"Someone called {p.Name} is already in this game."; break; }
                here.Add(p.Name);
            }
            if (Refusal is null) friends.Add(new(file, players));
        }
        catch (Exception e) { Refusal = e.Message; }
        Changed?.Invoke();
    }

    public void Remove(Friend f) { friends.Remove(f); Refusal = null; Changed?.Invoke(); }
}

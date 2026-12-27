using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace ArchipelagoSolo;

public sealed record SharedPlayer(string Name, string Game);

/// This app's own player in a game that is about to be created.
public sealed record OwnPlayer(string Name, bool SharedDeaths, int? HintPrice = null);
public sealed record MadeSharedGame(string File, string Seed, int Slot, SharedPlayer[] Players);
public sealed record MadeRoom(string Room, string Tracker);

/// The room a shared run belongs to, and who this app plays there. Kept in the run's folder.
/// Room and Tracker are empty until the room is made. Slot is counted from 1. Mine is true when this app made the game.
/// Seed is null in a joined run until it has been connected once. The relay fills it in.
public sealed record RoomInfo(string Room, string Tracker, string? Seed, int Slot, string Player, bool Mine, SharedPlayer[] Players)
{
    [JsonIgnore] public string Link => $"https://archipelago.gg/room/{Room}";
    [JsonIgnore] public IReadOnlyList<SharedPlayer> Others => Players.Where((_, n) => n != Slot - 1).ToList();

    internal bool IsComplete => Room is not null && Tracker is not null && Player is not null && Slot >= 1 && Slot <= (Players?.Length ?? 0)
        && Players!.All(p => p is { Name: not null, Game: not null });

    // Lists are only equal to themselves otherwise.
    public bool Equals(RoomInfo? o) => o is not null && (Room, Tracker, Seed, Slot, Player, Mine) == (o.Room, o.Tracker, o.Seed, o.Slot, o.Player, o.Mine)
        && Players.SequenceEqual(o.Players);
    public override int GetHashCode() => HashCode.Combine(Room, Slot, Player);

    /// "With Sam", or "With Sam and 3 others".
    internal string RunName => Others switch
    {
        [] => "Shared run", [var a] => $"With {a.Name}", [var a, var b] => $"With {a.Name} and {b.Name}",
        [var a, ..] => $"With {a.Name} and {Others.Count - 1} others",
    };
}

/// What the website says about a room before joining it.
public sealed record RoomLookup(string Room, string Tracker, RoomLookup.Player[] Players)
{
    /// Kind is null when the game isn't one of the app's. Blocked says why the app can't set this player's game up.
    public sealed record Player(string Name, string Game, GameKind? Kind, string? Blocked = null);

    public RoomInfo Info(int playing) => new(Room, Tracker, null, playing + 1, Players[playing].Name, false,
        [.. Players.Select(p => new SharedPlayer(p.Name, p.Game))]);
}

public sealed record PlayerProgress(string Name, string Game, int Done, int Total, bool Complete);

/// How everyone in a room is doing. Warning is something to know before playing, such as another version of an add-on.
/// Old means the website couldn't be asked, so this is its last answer.
public sealed record SharedState(Progress Progress, List<PlayerProgress> Players, Received Received, string? Warning = null, bool Old = false, bool Gone = false);

public enum RoomStatus { Connecting, Connected, Reconnecting, WrongRoom, Gone, Password }

public static class RoomStatuses
{
    /// Why a room can't be used, when it can't.
    public static string? Problem(this RoomStatus s) => s switch
    {
        RoomStatus.WrongRoom => "The room at this link doesn't match this run, so nothing was sent to it.",
        RoomStatus.Gone => "This room no longer exists.",
        RoomStatus.Password => "Rooms with a password aren't supported yet.",
        _ => null,
    };
    internal static RoomStatus? Of(string? word) => word switch
    {
        "connecting" => RoomStatus.Connecting, "connected" => RoomStatus.Connected, "reconnecting" => RoomStatus.Reconnecting,
        "wrong room" => RoomStatus.WrongRoom, "gone" => RoomStatus.Gone, "password" => RoomStatus.Password, _ => null,
    };
}

/// Reads what the relay wrote. It starts empty each time the relay does.
internal sealed class RelayLog
{
    internal RoomStatus? Room { get; }
    internal bool Playing { get; }
    internal int Unsent { get; }
    internal bool Unsaved { get; }
    internal List<LogItem> Items { get; } = [];
    /// Why the room couldn't be reached on the last try.
    internal string? Trouble { get; }

    private sealed record Line(string? Room, bool? Game, int? Unsent, bool? Unsaved, string? Trouble, string? Item, string? Place, string? From, string? Kind);

    internal RelayLog(string text, string player)
    {
        // The last line may still be half written.
        foreach (var line in text[..(text.LastIndexOf('\n') + 1)].Split('\n'))
        {
            // Lines about hints are long, and aren't for this.
            if (!line.StartsWith('{') || line.StartsWith("{\"hints\"", StringComparison.Ordinal)) continue;
            Line? l;
            try { l = JsonSerializer.Deserialize<Line>(line, Json.Options); } catch (JsonException) { continue; }
            if (l is null) continue;
            Room = RoomStatuses.Of(l.Room) ?? Room;
            Playing = l.Game ?? Playing;
            Unsent = l.Unsent ?? Unsent;
            Unsaved = l.Unsaved ?? Unsaved;
            Trouble = l.Trouble ?? Trouble;
            if (l is { Item: { } item, Place: { } place })
                Items.Add(new(item, string.IsNullOrEmpty(l.From) || l.From == player ? place : $"From {l.From}: {place}", l.Kind ?? ""));
        }
    }
}

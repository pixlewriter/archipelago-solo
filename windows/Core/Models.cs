using System.Text.Json;
using System.Text.Json.Serialization;
namespace ArchipelagoSolo;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

/// One setting's value, in the same shape the mod uses. Never changed once made.
[JsonConverter(typeof(SettingValueConverter))]
public sealed class SettingValue : IEquatable<SettingValue>
{
    /// A bool, int, string, string[] or Dictionary of string to int.
    internal object Raw { get; }
    private SettingValue(object raw) => Raw = raw;

    public static implicit operator SettingValue(bool v) => new(v);
    public static implicit operator SettingValue(int v) => new(v);
    public static implicit operator SettingValue(string v) => new(v);
    public static implicit operator SettingValue(string[] v) => new(v);
    public static implicit operator SettingValue(Dictionary<string, int> v) => new(v);

    public bool IsBool => Raw is bool;
    public bool IsInt => Raw is int;
    public bool IsText => Raw is string;
    public bool IsList => Raw is string[];
    public bool IsWeights => Raw is Dictionary<string, int>;

    public bool Bool => Raw is true;
    public int Int => Raw is int v ? v : 0;
    public string Text => Raw as string ?? "";
    public IReadOnlyList<string> List => Raw as string[] ?? [];
    public IReadOnlyDictionary<string, int> Weights => Raw as Dictionary<string, int> ?? [];

    public bool Equals(SettingValue? o) => o is not null && (Raw, o.Raw) switch
    {
        (string[] a, string[] b) => a.SequenceEqual(b),
        (Dictionary<string, int> a, Dictionary<string, int> b) =>
            a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value),
        _ => Raw.Equals(o.Raw),
    };
    public override bool Equals(object? o) => Equals(o as SettingValue);
    public override int GetHashCode() => Raw switch
    {
        string[] a => a.Length,
        Dictionary<string, int> d => d.Count,
        _ => Raw.GetHashCode(),
    };
    public override string ToString() => JsonSerializer.Serialize(this);
}

internal sealed class SettingValueConverter : JsonConverter<SettingValue>
{
    public override SettingValue Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        JsonTokenType.Number => r.GetInt32(),
        JsonTokenType.String => r.GetString()!,
        JsonTokenType.StartArray => JsonSerializer.Deserialize<string[]>(ref r)!,
        JsonTokenType.StartObject => JsonSerializer.Deserialize<Dictionary<string, int>>(ref r)!,
        _ => throw new JsonException("Not a setting."),
    };
    public override void Write(Utf8JsonWriter w, SettingValue v, JsonSerializerOptions o) =>
        JsonSerializer.Serialize(w, v.Raw, v.Raw.GetType());
}

public sealed class Settings : Dictionary<string, SettingValue>
{
    public Settings() { }
    public Settings(IDictionary<string, SettingValue> from) : base(from) { }

    public bool SameAs(Settings? o) =>
        o is not null && Count == o.Count && this.All(x => o.TryGetValue(x.Key, out var v) && x.Value.Equals(v));

    /// The value's parts, or nothing when the setting isn't there.
    public string Text(string key) => TryGetValue(key, out var v) ? v.Text : "";
    public int Int(string key) => TryGetValue(key, out var v) ? v.Int : 0;
    public bool Bool(string key) => TryGetValue(key, out var v) && v.Bool;
    public IReadOnlyList<string> List(string key) => TryGetValue(key, out var v) ? v.List : [];
}

public sealed record Problem(string Section, string Message);

/// Detail is a short extra fact about the run, such as its difficulty.
public sealed record Progress([property: JsonPropertyName("goal_mode")] string GoalMode, int Done, int Needed,
                              bool Complete, string Detail, int Checks, int Total = 0)
{
    [JsonIgnore] public string Text
    {
        get
        {
            string S(string noun) => $"{Done} of {Needed} {noun}{(Needed == 1 ? "" : "s")}";
            if (Complete) return "Complete";
            if (GoalMode == "checks") return S("check");
            if (GoalMode == "level_completion" || GoalMode == "contract_collection_level_completion" && Done >= Needed)
                return "Final mission not finished";
            return S(GoalMode == "number_of_completions" ? "mission" : "Contract Piece");
        }
    }
    [JsonIgnore] public double Fraction => Complete ? 1 : Needed > 0 ? (double)Done / Needed : 0;
}

/// What the installed mod offers.
public sealed record Description(Dictionary<string, Description.Option> Options, List<Description.Level> Levels,
                                 List<string> Items, Settings Defaults)
{
    /// Whether the game can share deaths between players.
    [JsonPropertyName("shared_deaths")] public bool? SharedDeaths { get; init; }

    /// Label and Help are the game's own wording, for settings the app has none for.
    /// Named holds special amounts that have a name. Some lie outside the range.
    public sealed record Option(string Kind, SettingValue Default, string[]? Choices = null, int Min = 0, int Max = 0,
                                string? Label = null, string? Help = null, Dictionary<string, int>? Named = null)
    {
        public string[] Choices { get; init; } = Choices ?? [];
    }
    public sealed record Level(string Key, string Name, string Group);
}

/// One run. IsReadable is false when its files are damaged. It is still listed, never removed.
/// HintPrice is what a hint costs, in percent of the checks. Null in runs from before this could be chosen, and in other people's rooms.
public sealed record Game(Guid Id, GameKind Kind, string Player, string Name, DateTime Created, DateTime? LastPlayed,
                          string Folder, string GameFile, bool IsReadable, RoomInfo? Room = null, int? HintPrice = null)
{
    /// A run with a room is shared with others.
    public bool IsShared => Room is not null;
    /// A shared run whose game is created, but not its room.
    public bool NeedsRoom => Room is { Room: "" };
    internal DateTime LastUsed => LastPlayed ?? Created;
}

/// An error whose text is written for the person using the app.
public class SoloException(string message) : Exception(message);

/// The game's own files can't be read. Starting it would replace its progress with an empty game.
public sealed class DamagedGameException()
    : SoloException("This game's files can't be read, so it wasn't started. They haven't been changed.");

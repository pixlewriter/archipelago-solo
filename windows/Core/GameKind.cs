using System.Text.Json;
using System.Text.Json.Serialization;
namespace ArchipelagoSolo;

[JsonConverter(typeof(GameKindConverter))]
public enum GameKind { Hitman, Balatro, Stardew, Terraria, Shapez }

internal sealed class GameKindConverter() : JsonStringEnumConverter<GameKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

public static class GameKinds
{
    public static readonly GameKind[] All = Enum.GetValues<GameKind>();
    /// The name used in files and by the helper.
    public static string Id(this GameKind k) => k.ToString().ToLowerInvariant();
}

/// The parts of a running game, in the order HITMAN's must start. Other games use fewer.
/// The client comes before HITMAN on purpose: Peacock keeps finished checks in one
/// profile for all games and only swaps in the right ones when HITMAN logs in.
public enum Part { Peacock, Server, Client, Patcher, Game }

/// Something the person still has to do inside the game.
public sealed record Step(string Text, string? Copy = null);

/// Everything needed to open one game. Saves is this run's own farm, world, save or profile.
/// Settings is null when they are there but can't be read.
public sealed record Run(Game Game, Settings? Settings, string Saves, bool IsFirstTime)
{
    public string Player => Game.Player;
}

/// What the app needs to know about a game to list, set up, start and stop it.
public sealed class GameDefinition
{
    public required GameKind Kind { get; init; }
    public required string Title { get; init; }
    public required string Letter { get; init; }
    public required string Tagline { get; init; }
    /// In the order they must start.
    public required Part[] Parts { get; init; }
    public required GameLayout Layout { get; init; }
    /// What to do in the game once a stopped server is back.
    public required string AfterServerStops { get; init; }
    public required Func<Run, Step[]> Steps { get; init; }
    public Func<string, bool> IsFirstTime { get; init; } = saves => !Directory.Exists(saves);
    /// What this run's save is called inside the game, when it can be told.
    public Func<string, string?> SaveName { get; init; } = _ => null;

    /// Nobody has seen this one working on Windows yet.
    public bool IsUntested { get; init; }
    public bool HasPopups => Kind == GameKind.Hitman;

    /// The client goes first, so its last checks reach the server. Peacock goes last.
    public IEnumerable<Part> StopOrder =>
        new[] { Part.Client, Part.Server, Part.Patcher, Part.Peacock }.Where(Parts.Contains);

    public static GameDefinition Of(GameKind k) => All.Value[k];

    // Filled on first use, because the setups it names use this class too.
    private static readonly Lazy<Dictionary<GameKind, GameDefinition>> All = new(() => GameKinds.All.ToDictionary(k => k, Make));

    private static GameDefinition Make(GameKind k)
    {
        var shared = SharedLayout.All[k.Id()];
        return new GameDefinition
        {
            IsUntested = true,  // turn off for each game once someone has played it on Windows
            Kind = k, Title = shared.Title, Letter = shared.Letter, Tagline = shared.Tagline,
            Parts = shared.Parts.Select(p => Enum.Parse<Part>(p, ignoreCase: true)).ToArray(),
            Layout = GameLayout.Make(k, shared), AfterServerStops = shared.AfterServerStops,
            Steps = k switch
            {
                GameKind.Hitman => _ => [new("Go to Campaigns, then Archipelago.")],
                GameKind.Balatro => _ => [new("Open the profile menu at the bottom left, choose Archipelago, then press Connect.")],
                GameKind.Stardew => r => r.IsFirstTime
                    ? [new("Start a new farm. On the form, enter this server:", "localhost:38281"),
                       new("Enter this name for Archipelago:", r.Player)]
                    : [new("Load this run's farm.")],
                GameKind.Shapez => r => [new(r.IsFirstTime ? "Press Connect, then start a new game." : "Open your save. Don't press Connect first.")],
                GameKind.Terraria => r => TerrariaSetup.Steps(r, Windows.Live.Steam.UserData),
                _ => throw new ArgumentOutOfRangeException(nameof(k), "This game has no steps."),
            },
            IsFirstTime = k switch
            {
                GameKind.Shapez => ShapezSetup.IsFirstTime,
                GameKind.Terraria => TerrariaSetup.IsFirstTime,
                GameKind.Stardew => StardewSetup.IsFirstTime,
                _ => saves => !Directory.Exists(saves),
            },
            SaveName = k == GameKind.Terraria ? TerrariaSetup.SaveName : _ => null,
        };
    }
}

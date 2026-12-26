namespace ArchipelagoSolo;

/// Where runs, logs and remembered settings are kept.
/// IsReal is false for any copy of the app that isn't the installed one. Those use separate test runs.
public sealed record AppStorage(string Runs, string Support, bool IsReal)
{
    public const string Folder = "Archipelago Solo";

    public static AppStorage Of(string app, string home, string localData)
    {
        app = Path.TrimEndingDirectorySeparator(Path.GetFullPath(app));
        var solo = Path.Combine(home, Folder);
        if (string.Equals(app, Path.GetFullPath(Path.Combine(solo, "App")), StringComparison.OrdinalIgnoreCase))
            return new(Path.Combine(solo, "Runs"), Path.Combine(localData, Folder), true);
        var test = Path.Combine(app, "test-runs");
        return new(Path.Combine(test, "Runs"), Path.Combine(test, "Support"), false);
    }
}

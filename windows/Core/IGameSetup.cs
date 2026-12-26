namespace ArchipelagoSolo;

/// A program to run, with its own settings. HandsOver is true when it only asks Steam to open the game, then ends.
public sealed record OpenCommand(string Program, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment,
                                 string Folder, bool HandsOver = false);

/// How one game is found, prepared and opened on this PC.
public interface IGameSetup
{
    /// What still has to be installed, in one line, or null when the game is ready.
    string? Missing();
    /// Called with the server running, before the game opens.
    void Prepare(Run r, int port) { }
    OpenCommand Open(Run r);
    /// Whether a running program is this game.
    bool Matches(ProgramInfo p);
    /// Called after the game has closed and everything else has stopped.
    void AfterClose(Run r) { }
}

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

/// Looks for the game again each time, so one installed while the app is open is found.
public sealed class FreshSetup(Func<IGameSetup> look) : IGameSetup
{
    // Recognising the running game doesn't depend on where it is installed, and is asked very often.
    private readonly IGameSetup any = look();
    public string? Missing() => look().Missing();
    public void Prepare(Run r, int port) => look().Prepare(r, port);
    public OpenCommand Open(Run r) => look().Open(r);
    public bool Matches(ProgramInfo p) => any.Matches(p);
    public void AfterClose(Run r) => look().AfterClose(r);
}

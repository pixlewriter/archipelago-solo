namespace ArchipelagoSolo;

/// How to start one program. Output goes to the log file, never a pipe, so programs keep working if the app quits unexpectedly.
public sealed record Launch(string Program, IReadOnlyList<string> Arguments, string Folder, string Log,
                            IReadOnlyDictionary<string, string> Environment, bool TakesInput = false);

/// A program this app started.
public interface IProgram
{
    int Pid { get; }
    bool IsRunning { get; }
    /// Writes one line to a program started with TakesInput. Does nothing once it has gone.
    void Send(string line);
}

/// Any running program. Command is looked up only when asked for.
public sealed class ProgramInfo(int pid, int parent, string path, Func<string> command)
{
    private readonly Lazy<string> command = new(command);
    public int Pid => pid;
    public int Parent => parent;
    public string Path => path;
    public string Name => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
    public string Command => command.Value;
}

public interface IPrograms
{
    /// Throws NeedsPermissionException when only an administrator may start it.
    IProgram Start(Launch l);
    /// Starts it as administrator after Windows has asked. Returns false if the answer was no.
    bool StartAsAdministrator(Launch l);
    /// Every running program, or null when the list can't be read.
    IReadOnlyList<ProgramInfo>? All();
    /// Asks it to save and finish, as Ctrl+C does.
    void Interrupt(int pid);
    /// Ends it and everything it started, at once. Returns false when that isn't allowed.
    bool End(int pid);
    bool CanEnd(int pid);
}

public sealed class NeedsPermissionException() : SoloException("Only an administrator can start this.");

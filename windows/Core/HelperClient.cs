using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace ArchipelagoSolo;

public interface IHelper
{
    Task<Description> Describe(GameKind k);
    Task<List<Problem>> Validate(Settings s, GameKind k);
    Task<MadeGame> Generate(Settings s, GameKind k, string into);
    Task<Progress> ProgressOf(string gameFile, GameKind k);
    Task<Received> ReceivedIn(string gameFile, GameKind k);
    Task<MissingChecks> MissingIn(string gameFile, GameKind k);
    Task<SpoilerLog> SpoilerIn(string gameFile, GameKind k);

    private static SoloException None => new("Shared runs aren't available here.");
    Task<SpoilerLog> SpoilerIn(string gameFile, GameKind k, int slot) => SpoilerIn(gameFile, k);
    Task<MissingChecks> MissingInRoom(string run, GameKind k) => throw None;
    Task<SharedState> SharedIn(string run, GameKind k) => throw None;
    Task<RoomLookup> RoomAt(string link) => throw None;
    /// What the player can ask a hint for. Without the run's file, that is everything in the game.
    Task<HintList> HintItems(string? gameFile, GameKind k, int slot) => throw None;
    /// What every item does. With the run's file, also how many of each are in it.
    Task<ItemGuide> Guide(GameKind k, string? gameFile, int slot) => throw None;
    Task<RoomLookup.Player[]> PlayersIn(string file) => throw None;
    Task Export(Settings s, GameKind k, OwnPlayer player, string to) => throw None;
    Task<MadeSharedGame> GenerateShared(Settings s, GameKind k, OwnPlayer player, string[] friends, string into) => throw None;
    Task<MadeRoom> MakeRoom(string run, string session) => throw None;
    Task<MadeRoom> UseRoom(string link, string run) => throw None;
}

/// A newly created game: its file, and the name its player has on the server.
/// Checks not done yet, by name, and the run's difficulty as the mod calls it.
public sealed record MissingChecks(List<string> Names, string Difficulty);

public sealed record MadeGame(string File, string Player);

/// Keeps one helper process running and matches replies to requests.
/// If the helper dies, waiting requests fail and the next one starts a new helper.
public sealed class HelperClient(string python, string script, string? log = null, params string[] arguments) : IHelper, IDisposable
{
    /// Where Balatro is, for the item guide. The game's own wording is read from the player's copy.
    public Func<string?>? Balatro { get; init; }
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private readonly Lock gate = new();
    private Process? process;
    private int nextId;
    private readonly Dictionary<int, TaskCompletionSource<string>> waiting = [];

    internal int? ProcessId { get { lock (gate) return process?.Id; } }

    private sealed record Args([property: JsonPropertyName("game")] GameKind? Game = null,
        [property: JsonPropertyName("settings")] Settings? Settings = null,
        [property: JsonPropertyName("out_dir")] string? OutDir = null,
        [property: JsonPropertyName("game_file")] string? GameFile = null,
        [property: JsonPropertyName("run_dir")] string? RunDir = null,
        [property: JsonPropertyName("slot")] int? Slot = null,
        [property: JsonPropertyName("hint_cost")] int? HintCost = null,
        [property: JsonPropertyName("link")] string? Link = null,
        [property: JsonPropertyName("path")] string? Path = null,
        [property: JsonPropertyName("name")] string? Name = null,
        [property: JsonPropertyName("shared_deaths")] bool? SharedDeaths = null,
        [property: JsonPropertyName("balatro")] string? Balatro = null,
        [property: JsonPropertyName("files")] string[]? Files = null,
        [property: JsonPropertyName("session_file")] string? SessionFile = null);
    private sealed record FilePlayers(RoomLookup.Player[] Players);
    private sealed record Request(int Id, string Cmd, Args Args);
    private sealed record Reply<TResult>(int? Id, bool Ok, string? Error, bool? Damaged, TResult? Result);
    private sealed record Problems([property: JsonPropertyName("problems")] List<Problem> Found);

    public Task<Description> Describe(GameKind k) => Ask<Description>("describe", new(k));
    public async Task<List<Problem>> Validate(Settings s, GameKind k) => (await Ask<Problems>("validate", new(k, s))).Found;
    public Task<MadeGame> Generate(Settings s, GameKind k, string into) => Ask<MadeGame>("generate", new(k, s, OutDir: into));
    public Task<Progress> ProgressOf(string gameFile, GameKind k) => Ask<Progress>("progress", new(k, GameFile: gameFile));
    public Task<Received> ReceivedIn(string gameFile, GameKind k) => Ask<Received>("received", new(k, GameFile: gameFile));
    public Task<MissingChecks> MissingIn(string gameFile, GameKind k) => Ask<MissingChecks>("missing", new(k, GameFile: gameFile));

    public Task<SpoilerLog> SpoilerIn(string gameFile, GameKind k) => Ask<SpoilerLog>("spoiler", new(k, GameFile: gameFile));
    public Task<SpoilerLog> SpoilerIn(string gameFile, GameKind k, int slot) => Ask<SpoilerLog>("spoiler", new(k, GameFile: gameFile, Slot: slot));

    public Task<MissingChecks> MissingInRoom(string run, GameKind k) => Ask<MissingChecks>("missing", new(k, RunDir: run));
    public Task<SharedState> SharedIn(string run, GameKind k) => Ask<SharedState>("shared", new(k, RunDir: run));
    public Task<HintList> HintItems(string? gameFile, GameKind k, int slot) => Ask<HintList>("hint_items", new(k, GameFile: gameFile, Slot: slot));
    public Task<ItemGuide> Guide(GameKind k, string? gameFile, int slot) =>
        Ask<ItemGuide>("guide", new(k, GameFile: gameFile, Slot: slot, Balatro: k == GameKind.Balatro ? Balatro?.Invoke() : null));
    public Task<RoomLookup> RoomAt(string link) => Ask<RoomLookup>("room", new(Link: link));
    public async Task<RoomLookup.Player[]> PlayersIn(string file) => (await Ask<FilePlayers>("player_file", new(Path: file))).Players;
    public Task Export(Settings s, GameKind k, OwnPlayer player, string to) =>
        Ask<JsonElement>("export", new(k, s, Name: player.Name, Path: to, SharedDeaths: player.SharedDeaths));
    public Task<MadeSharedGame> GenerateShared(Settings s, GameKind k, OwnPlayer player, string[] friends, string into) =>
        Ask<MadeSharedGame>("generate_shared", new(k, s, OutDir: into, Name: player.Name, SharedDeaths: player.SharedDeaths, Files: friends, HintCost: player.HintPrice));
    public Task<MadeRoom> MakeRoom(string run, string session) => Ask<MadeRoom>("make_room", new(RunDir: run, SessionFile: session));
    public Task<MadeRoom> UseRoom(string link, string run) => Ask<MadeRoom>("use_room", new(RunDir: run, Link: link));

    private static SoloException Gone => new("The settings helper stopped. Try again.");

    private async Task<TResult> Ask<TResult>(string cmd, Args args)
    {
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            var p = Running();
            var id = ++nextId;
            waiting[id] = answer;
            try
            {
                p.StandardInput.WriteLine(JsonSerializer.Serialize(new Request(id, cmd, args), Json.Options));
                p.StandardInput.Flush();
            }
            catch (Exception e) when (e is IOException or InvalidOperationException) { waiting.Remove(id); throw Gone; }
        }
        var reply = JsonSerializer.Deserialize<Reply<TResult>>(await answer.Task, Json.Options)!;
        if (reply.Damaged == true) throw new DamagedGameException();
        if (!reply.Ok) throw new SoloException(reply.Error ?? "Something went wrong.");
        return reply.Result!;
    }

    private Process Running()
    {
        if (process is { HasExited: false }) return process;
        var start = new ProcessStartInfo(python)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8,
            CreateNoWindow = true, UseShellExecute = false,
        };
        foreach (var a in new[] { "-B", "-W", "ignore", script }.Concat(arguments)) start.ArgumentList.Add(a);  // -B: write nothing inside the app
        start.Environment.Clear();
        foreach (var (k, v) in CleanEnvironment.Now()) start.Environment[k] = v;
        Process p;
        try { p = Process.Start(start)!; }
        catch (System.ComponentModel.Win32Exception) { throw new SoloException("The settings helper couldn't start. Is Archipelago still installed?"); }
        process = p;
        // Reading waits, so each stream gets a thread of its own instead of one of the shared ones.
        new Thread(() => ReadReplies(p)) { IsBackground = true, Name = "Helper replies" }.Start();
        new Thread(() => KeepLog(p)) { IsBackground = true, Name = "Helper log" }.Start();
        return p;
    }

    private void ReadReplies(Process p)
    {
        try
        {
            while (p.StandardOutput.ReadLine() is { } line)
            {
                int? id;
                try { id = JsonSerializer.Deserialize<Reply<JsonElement>>(line, Json.Options)?.Id; } catch (JsonException) { continue; }
                TaskCompletionSource<string>? answer = null;
                lock (gate) if (id is { } known) waiting.Remove(known, out answer);
                answer?.SetResult(line);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        List<TaskCompletionSource<string>> left;
        lock (gate)
        {
            if (!ReferenceEquals(p, process)) return;
            process = null;
            left = [.. waiting.Values];
            waiting.Clear();
        }
        foreach (var a in left) a.SetException(Gone);
    }

    private void KeepLog(Process p)
    {
        StreamWriter? file = null;
        try
        {
            if (log is not null) file = new StreamWriter(new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), Utf8) { AutoFlush = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        using (file)
            try { while (p.StandardError.ReadLine() is { } line) file?.WriteLine(line); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    /// The helper ends by itself once nothing can ask it anything.
    public void Dispose()
    {
        Process? p;
        lock (gate) p = process;
        if (p is null) return;
        try { p.StandardInput.Close(); if (!p.WaitForExit(3000)) p.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
    }
}

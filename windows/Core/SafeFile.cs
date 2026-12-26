namespace ArchipelagoSolo;

/// Reads and replaces files that antivirus or the game server may be holding for a moment.
internal static class SafeFile
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    /// A file that isn't there is a real answer. Anything else may pass, so it is tried again for a while.
    private static bool MayPass(Exception e) => e is UnauthorizedAccessException
        || e is IOException && e is not (FileNotFoundException or DirectoryNotFoundException or PathTooLongException);

    internal static async Task<TResult> Retry<TResult>(Func<TResult> work)
    {
        for (var end = DateTime.UtcNow + Patience; ;)
            try { return work(); } catch (Exception e) when (MayPass(e) && DateTime.UtcNow < end) { await Task.Delay(100); }
    }

    /// The same, for work that can't wait any other way.
    internal static TResult Patiently<TResult>(Func<TResult> work)
    {
        for (var end = DateTime.UtcNow + Patience; ;)
            try { return work(); } catch (Exception e) when (MayPass(e) && DateTime.UtcNow < end) { Thread.Sleep(50); }
    }

    internal static byte[] Read(string path) => Patiently(() => ReadOnce(path));

    internal static byte[] ReadOnce(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var m = new MemoryStream();
        f.CopyTo(m);
        return m.ToArray();
    }

    /// Writes beside the file, then swaps it in, so the file is always either old or new and never half of one.
    internal static void Replace(string path, byte[] data)
    {
        var draft = $"{path}.{Guid.NewGuid():N}.new";
        try
        {
            File.WriteAllBytes(draft, data);
            Patiently(() => { File.Move(draft, path, overwrite: true); return true; });
        }
        catch { try { File.Delete(draft); } catch (Exception) { } throw; }
    }
}

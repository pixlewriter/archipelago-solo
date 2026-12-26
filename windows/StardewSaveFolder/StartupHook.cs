using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

/// .NET runs this before the program's own first line, because DOTNET_STARTUP_HOOKS names it.
/// Anything thrown here stops the program, which is what should happen: without this,
/// Stardew Valley would open the person's normal farms.
internal static class StartupHook
{
    public static void Initialize()
    {
        var saves = Environment.GetEnvironmentVariable("SOLO_STARDEW_SAVES");
        if (string.IsNullOrEmpty(saves)) throw new InvalidOperationException("No folder was given for this run's farm.");
        // Otherwise .NET recompiles busy code after a while, and the change made here would be gone.
        if (Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") != "0") throw new InvalidOperationException("DOTNET_TieredCompilation has to be 0.");
        // Programs the game starts are none of this file's business.
        Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", null);
        // Harmony comes in several files, which only SMAPI knows how to find.
        var parts = Path.Combine(AppContext.BaseDirectory, "smapi-internal");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            Path.Combine(parts, name.Name + ".dll") is var file && File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        SaveFolder.Use(Directory.CreateDirectory(saves).FullName);
    }
}

/// Answers with the run's folder whenever something asks Windows for the settings folders.
internal static class SaveFolder
{
    private static string folder = "";

    [MethodImpl(MethodImplOptions.NoInlining)]  // Harmony can only be found once Initialize has set up the search
    internal static void Use(string saves)
    {
        folder = saves;
        var harmony = new Harmony("ArchipelagoSolo.SaveFolder");
        var answer = new HarmonyMethod(typeof(SaveFolder), nameof(Answer));
        harmony.Patch(AccessTools.Method(typeof(Environment), nameof(Environment.GetFolderPath), new[] { typeof(Environment.SpecialFolder) }), answer);
        harmony.Patch(AccessTools.Method(typeof(Environment), nameof(Environment.GetFolderPath), new[] { typeof(Environment.SpecialFolder), typeof(Environment.SpecialFolderOption) }), answer);
        foreach (var f in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            if (Environment.GetFolderPath(f) != saves || Environment.GetFolderPath(f, Environment.SpecialFolderOption.Create) != saves)
                throw new InvalidOperationException("The normal farms couldn't be kept apart from this run's.");
    }

    private static bool Answer(Environment.SpecialFolder __0, ref string __result)
    {
        if (__0 is not (Environment.SpecialFolder.ApplicationData or Environment.SpecialFolder.LocalApplicationData)) return true;
        __result = folder;
        return false;
    }
}

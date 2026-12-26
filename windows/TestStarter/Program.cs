using ArchipelagoSolo;
using ArchipelagoSolo.Windows;

// TestStarter --folders: says which folders Windows gives it
if (args is ["--folders"])
{
    foreach (var f in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.UserProfile })
        Console.WriteLine(Environment.GetFolderPath(f));
    return 0;
}

// TestStarter <log> <folder> <program> <arguments...>
if (!OperatingSystem.IsWindows()) return 1;
var environment = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
    .ToDictionary(e => (string)e.Key, e => (string)(e.Value ?? ""));
var p = new WindowsPrograms(args[2]).Start(new Launch(args[2], args[3..], args[1], args[0], environment, TakesInput: true));
Console.WriteLine(p.Pid);
Thread.Sleep(Timeout.Infinite);
return 0;

using System;
using System.Diagnostics;

// Says which folders Windows gives it, then how many wrong answers came over the next two seconds.
// .NET recompiles busy code while it runs, which can undo a change made at the start.
string Settings() => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
var first = Settings();
Console.WriteLine(first);
Console.WriteLine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
Console.WriteLine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
var wrong = 0;
for (var time = Stopwatch.StartNew(); time.ElapsedMilliseconds < 2000;) if (Settings() != first) wrong++;
Console.WriteLine($"{wrong} wrong");

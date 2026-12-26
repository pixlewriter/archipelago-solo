using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Automation.Peers;
namespace ArchipelagoSolo.App.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SoloApplication>().UseSkia().UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    /// Screens are only ever used from one thread, so every test shares it.
    public static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
}

/// The whole app with sample games, in a window that isn't shown on screen.
public sealed class Shown : IDisposable
{
    internal readonly AppModel Model = Demo.Model();
    internal readonly MainWindow Window;
    public Shown() { Window = new(Model) { Width = 900, Height = 660 }; Window.Show(); }
    public void Dispose() { Window.AllowClosing(); Window.Close(); Model.Dispose(); }

    public async Task Until(Func<bool> test, double seconds = 20)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); !test();)
        {
            if (DateTime.UtcNow > end) throw new TimeoutException("Shown: " + string.Join(" | ", Texts()));
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
        }
        Dispatcher.UIThread.RunJobs();
        Window.UpdateLayout();
    }
    public IEnumerable<T> All<T>() where T : Visual => Window.GetVisualDescendants().OfType<T>().Where(v => v.IsEffectivelyVisible);
    public IEnumerable<string> Texts() => All<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0);
    public bool Says(string text) => Texts().Any(t => t.Contains(text));
    public static string NameOf(Visual v) => v is Avalonia.Controls.Control c ? ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? "" : "";
    public Button ButtonNamed(string name) => All<Button>().LastOrDefault(b => NameOf(b) == name) ?? throw new InvalidOperationException($"No button {name}: " + string.Join(" | ", All<Button>().Select(NameOf)));
    public void Click(string name)
    {
        var b = ButtonNamed(name);
        Assert.True(b.IsEffectivelyEnabled, $"{name} is off");
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
    public Task Picker() => Until(() => Model.Screen == Screen.Picker && Says("Which game?"));
}

public class ScreenTests
{
    private static Task Run(Func<Shown, Task> test) => TestApp.Session.Dispatch(async () => { using var s = new Shown(); await test(s); return 0; }, CancellationToken.None);
    private static async Task WithRuns(Shown s) { await s.Picker(); await Demo.AddSamples(s.Model); await s.Until(() => s.Says("Continue game") && s.Says("Freelancer-style")); }

    [Fact] public Task NoRunsOpensThePicker() => Run(async s =>
    {
        await s.Picker();
        Assert.Contains("shapez's Archipelago mod isn't installed.", s.Texts());
        Assert.False(s.ButtonNamed("shapez. shapez's Archipelago mod isn't installed.").IsEffectivelyEnabled);
        Assert.Equal(GameKinds.All.Length - 1, s.Texts().Count(t => t.Contains("Not tested on Windows yet.")));
    });

    [Fact] public Task StartGroupsRunsByGame() => Run(async s =>
    {
        await WithRuns(s);
        var headings = s.Texts().Where(t => GameKinds.All.Any(k => GameDefinition.Of(k).Title == t)).ToList();
        Assert.Equal(GameStore.Grouped(s.Model.Games).Select(g => GameDefinition.Of(g.Kind).Title), headings);
        Assert.Contains("Professional · last played today", s.Texts());
        s.ButtonNamed("Continue Freelancer-style");
    });

    [Fact] public Task RenamingAndDeletingAskFirst() => Run(async s =>
    {
        await WithRuns(s);
        var g = s.Model.Games.First(x => x.Name == "Freelancer-style");
        s.Window.AskToRename(g);
        await s.Until(() => s.Says("Rename game"));
        s.All<TextBox>().Single().Text = "New name";
        s.Click("Rename");
        await s.Until(() => s.Says("New name") && !s.Says("Rename game"));
        s.Window.AskToDelete(s.Model.Games.First(x => x.Id == g.Id));
        await s.Until(() => s.Says("Move \"New name\" to the Recycle Bin?"));
        s.Click("Cancel");
        await s.Until(() => !s.Says("Recycle Bin"));
        Assert.True(Directory.Exists(g.Folder));
        s.Window.AskToDelete(s.Model.Games.First(x => x.Id == g.Id));
        await s.Until(() => s.Says("Recycle Bin"));
        s.Click("Move to Recycle Bin");
        await s.Until(() => !s.Says("New name"));
        Assert.False(Directory.Exists(g.Folder));
    });

    [Fact] public Task PlayIsOffWhileThereIsAProblem() => Run(async s =>
    {
        await s.Picker();
        s.Click($"HITMAN. {GameDefinition.Of(GameKind.Hitman).Tagline}. Not tested on Windows yet.");
        await s.Until(() => s.Model.Form?.CanPlay == true && s.ButtonNamed("Play").IsEffectivelyEnabled);
        s.Model.Form!.Set("goal_amount", 21);
        await s.Until(() => !s.Model.Form.IsChecking);
        Assert.False(s.ButtonNamed("Play").IsEffectivelyEnabled);
        Assert.Contains("You need 21 missions to win, but only 20 are included.", s.Texts());
        s.Click("Goal, needs fixing");
        await s.Until(() => s.Texts().Count(t => t.Contains("You need 21 missions")) == 2);
    });

    [Theory, InlineData(GameKind.Hitman), InlineData(GameKind.Balatro), InlineData(GameKind.Stardew), InlineData(GameKind.Terraria), InlineData(GameKind.Shapez)]
    public Task EverySettingHasAControlWithAName(GameKind k) => Run(async s =>
    {
        await s.Picker();
        await s.Model.OpenNewGame(k);
        await s.Until(() => s.Model.Form is not null && s.Says(s.Model.Form.Sections[0]));
        var form = s.Model.Form!;
        foreach (var section in form.Sections)
        {
            s.Window.ShowSection(section);
            await s.Until(() => true);
            var rows = s.All<FieldRow>().ToList();
            Assert.Equal(form.Fields(section).Select(f => f.Id), rows.Select(r => r.Field.Id));
            foreach (var r in rows)
            {
                var inputs = r.GetVisualDescendants().OfType<InputElement>().Where(c => c is { Focusable: true, IsEffectivelyVisible: true, TemplatedParent: null }).ToList();
                Assert.True(inputs.Count > 0, $"{section}: {r.Field.Id} has no control");
                Assert.All(inputs, i => Assert.False(string.IsNullOrWhiteSpace(Shown.NameOf(i)), $"{section}: {r.Field.Id} has a control without a name ({i.GetType().Name})"));
            }
        }
    });

    [Fact] public Task ControlsChangeTheSettings() => Run(async s =>
    {
        await s.Picker();
        await s.Model.OpenNewGame(GameKind.Hitman);
        await s.Until(() => s.All<FieldRow>().Any());
        var form = s.Model.Form!;
        FieldRow Row(string id) => s.All<FieldRow>().Single(r => r.Field.Id == id);
        s.Window.ShowSection("Goal");
        await s.Until(() => s.All<FieldRow>().Any(r => r.Field.Id == "goal_amount"));
        Row("goal_amount").GetVisualDescendants().OfType<NumericUpDown>().Single().Value = 7;
        Assert.Equal<SettingValue>(7, form.Settings["goal_amount"]);
        var mode = Row("goal_mode").GetVisualDescendants().OfType<ComboBox>().Single();
        mode.SelectedItem = mode.Items.OfType<Choice>().Single(c => c.Value == "contract_collection");
        await s.Until(() => s.All<FieldRow>().Any(r => r.Field.Id == "goal_required_contract_pieces") && !s.All<FieldRow>().Any(r => r.Field.Id == "goal_amount"));
        s.Window.ShowSection("Missions");
        await s.Until(() => s.All<FieldRow>().Any(r => r.Field.Id == "missions"));
        var before = form.Settings["missions"].List.Count;
        Row("missions").GetVisualDescendants().OfType<ToggleButton>().First(b => b.IsChecked == true).IsChecked = false;
        Assert.Equal(before - 1, form.Settings["missions"].List.Count);
        var targets = Row("random_targets").GetVisualDescendants().OfType<ToggleSwitch>().Single();
        targets.IsChecked = !form.Settings["random_targets"].Bool;
        Assert.Equal(targets.IsChecked, form.Settings["random_targets"].Bool);
        s.Click("Reset");
        await s.Until(() => form.Settings["missions"].List.Count == before);
        Assert.Equal(before, Row("missions").GetVisualDescendants().OfType<ToggleButton>().Count(b => b.IsChecked == true));
    });

    /// Changing a setting mustn't throw away the control being used, or the keyboard loses its place.
    [Fact] public Task TheControlBeingUsedKeepsItsPlace() => Run(async s =>
    {
        await s.Picker();
        await s.Model.OpenNewGame(GameKind.Hitman);
        await s.Until(() => s.All<ToggleButton>().Any());
        var chip = s.All<ToggleButton>().First(b => b.IsChecked == true && b is not ToggleSwitch);
        chip.Focus();
        chip.IsChecked = false;
        await s.Until(() => !s.Model.Form!.IsChecking);
        Assert.True(chip.IsFocused && chip.IsEffectivelyVisible);
    });

    [Fact] public Task ItemsCanBeChosen() => Run(async s =>
    {
        await s.Picker();
        await s.Model.OpenNewGame(GameKind.Hitman);
        await s.Until(() => s.Model.Form is not null && s.All<FieldRow>().Any());
        var form = s.Model.Form!;
        s.Window.ShowSection(form.Sections.First(x => form.Fields(x).Any(f => f.Id == "excluded_items")));
        await s.Until(() => s.All<FieldRow>().Any(r => r.Field.Id == "excluded_items"));
        s.Click($"Choose, {form.Sections.SelectMany(form.Fields).First(f => f.Id == "excluded_items").Label}");
        await s.Until(() => s.All<CheckBox>().Any());
        s.All<TextBox>().Last().Text = "claw ham";
        await s.Until(() => s.All<CheckBox>().Count() == 1);
        s.All<CheckBox>().Single().IsChecked = true;
        Assert.Equal(["Melee - Claw Hammer"], form.Settings["excluded_items"].List);
        s.Click("Done");
        await s.Until(() => !s.All<CheckBox>().Any() && s.Says("Melee - Claw Hammer"));
    });

    [Fact] public Task PlayingShowsConnectionStepsAndItems() => Run(async s =>
    {
        await WithRuns(s);
        s.Click("Continue Community Center run");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Playing && s.Says("Items received"));
        await s.Model.Sequence.Poll();
        await s.Model.UpdateFeed();
        await s.Until(() => s.Says("Progressive Pickaxe"));
        foreach (var t in new[] { "Game server", "Running", "Archipelago connection", "Not connected", "In the game", "Key item", "Progress saves automatically." })
            Assert.True(s.Says(t), $"{t} is missing");
        s.ButtonNamed("Copy localhost:38281");
        Assert.Equal("14", s.Texts().Single(t => t == "14"));
        s.Click("Save and stop");
        await s.Until(() => s.Says("Quit Stardew Valley first, so your last checks are saved."));
        s.Click("OK");
        Demo.CloseGame(s.Model);
        s.Click("Save and stop");
        await s.Until(() => s.Says("Continue game"));
    });

    [Fact] public Task HitmanShowsPopupsAndStopsWithTheGame() => Run(async s =>
    {
        await WithRuns(s);
        var o = (Demo.Overlays)s.Model.Overlays;
        s.Click("Continue Community Center run");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Playing);
        Assert.Empty(o.Popups);
        await s.Model.Sequence.Poll();
        Demo.CloseGame(s.Model);
        await s.Model.SaveAndStop();
        await s.Until(() => s.Says("Continue game"));
        s.Click("Continue Freelancer-style");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Playing && s.Says("Items received"));
        await s.Model.UpdateFeed();
        Assert.Equal(["Item popups are on"], o.Popups);
        await s.Model.Sequence.Poll();
        Demo.CloseGame(s.Model);
        await s.Model.SaveAndStop();
        Assert.Equal("Item popups are on", Assert.Single(o.Popups));
    });

    [Fact] public Task OverlaysNeverTakeTheKeyboard() => Run(async s =>
    {
        await s.Picker();
        using var o = new Overlays();
        o.Popup("Claw Hammer (Melee)", "Picked up: Crowbar");
        o.Popup("New mission: Paris", "Wore disguise: Chef");
        o.List("Isle of Sgail", Enumerable.Range(1, 90).Select(n => $"Item number {n}").ToList());
        await s.Until(() => o.Shown.Count() == 2);
        Assert.All(o.Shown, w => Assert.True(w is { ShowActivated: false, Topmost: true, ShowInTaskbar: false, Focusable: false }));
        var words = o.Shown.SelectMany(w => w.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text).ToList();
        Assert.Contains("Isle of Sgail: 90 left", words);
        Assert.Contains("Item number 90", words);
        Assert.Contains("Claw Hammer (Melee)", words);
        if (Environment.GetEnvironmentVariable("SOLO_PICTURES") is { Length: > 0 } folder)
            foreach (var (w, n) in o.Shown.Select((w, n) => (w, n))) w.CaptureRenderedFrame()!.Save(Path.Combine(folder, $"overlay-{n}.png"), new PngBitmapEncoderOptions());
        o.Toggle();
        await s.Until(() => o.Shown.Count() == 1);
        o.Toggle();
        o.List("", []);
        await s.Until(() => o.Shown.Count() == 1);
    });

    [Fact] public Task ClosingWhilePlayingAsksFirst() => Run(async s =>
    {
        await WithRuns(s);
        s.Click("Continue Freelancer-style");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Starting);
        s.Window.Close();
        await s.Until(() => s.Says("Your game is still starting or saving."));
        s.Click("OK");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Playing);
        s.Window.Close();
        await s.Until(() => s.Says("Save and stop your game?"));
        s.Click("Keep Playing");
        await s.Until(() => !s.Says("Save and stop your game?"));
        Assert.True(s.Window.IsVisible);
        await s.Model.Sequence.Poll();  // sees that the game has opened
        Demo.CloseGame(s.Model);
        await s.Model.Sequence.Poll();
        s.Window.Close();
        await s.Until(() => s.Says("Save and stop your game?"));
        s.Click("Save and Stop");
        await s.Until(() => !s.Window.IsVisible);
    });

    [Fact] public Task ShuttingDownWindowsSavesWithoutAsking() => Run(async s =>
    {
        await WithRuns(s);
        s.Click("Continue Freelancer-style");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Playing);
        Assert.True(await s.Model.Services.IsAlive(Part.Server));
        var ending = (WindowClosingEventArgs)Activator.CreateInstance(typeof(WindowClosingEventArgs),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, [WindowCloseReason.OSShutdown, false], null)!;
        typeof(MainWindow).GetMethod("OnClosing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s.Window, [ending]);
        Assert.False(ending.Cancel);
        Assert.False(await s.Model.Services.IsAlive(Part.Server));
    });

    [Fact] public Task AnOpenGameMustCloseFirst() => Run(async s =>
    {
        await WithRuns(s);
        Demo.OpenGame(s.Model);
        s.Click("Continue Freelancer-style");
        await s.Until(() => s.Says("Quit HITMAN first"));
        Assert.False(s.ButtonNamed("New game").IsEffectivelyEnabled);
        Demo.CloseGame(s.Model);
        s.Click("Try Again");
        await s.Until(() => s.Model.Sequence.Phase == Phase.Playing);
    });

    [Fact] public Task TheSpoilerLogOpensInTheApp() => Run(async s =>
    {
        await WithRuns(s);
        await s.Model.OpenSpoilerLog(s.Model.Games.First(x => x.Name == "Freelancer-style"));
        await s.Until(() => s.Says("Spoiler log") && s.Says("Freelancer-style") && s.Says("3 places"));
        Assert.True(s.Says("Picked up: Crowbar") && s.Says("New mission: Paris") && s.Says("Claw Hammer"));
        Assert.All(s.All<Button>(), b => Assert.NotEmpty(Shown.NameOf(b)));
        var search = s.All<TextBox>().Single();
        search.Text = "claw";
        await s.Until(() => s.Says("1 of 3") && !s.Says("Contract Piece"));
        search.Text = "";
        s.All<CheckBox>().First(c => (string?)c.Content == "Not found yet").IsChecked = true;
        await s.Until(() => s.Says("2 of 3") && !s.Says("Picked up: Crowbar"));
        search.Text = "zzz";
        await s.Until(() => s.Says("Nothing matches."));
        s.Click("Walkthrough");
        await s.Until(() => s.Says("You start with") && s.Says("Step 1") && s.Says("Step 2") && s.Says("Boss"));
        s.Click("Community Center");
        await s.Until(() => s.Says("[Pantry] Dry Bundle (1 required)") && s.Says("1x Corn"));
        s.Click("Settings");
        await s.Until(() => s.Says("Goal Amount"));
        s.Click("Places");
        await s.Until(() => s.All<TextBox>().Single().Text == "zzz");
        s.Click("Back");
        await s.Until(() => s.Says("Continue game"));
    });

    [Fact] public Task EveryButtonHasAName() => Run(async s =>
    {
        await WithRuns(s);
        Assert.All(s.All<Button>(), b => Assert.NotEmpty(Shown.NameOf(b)));
        Assert.DoesNotContain(s.All<Button>().GroupBy(Shown.NameOf), g => g.Key.StartsWith("More for") && g.Count() > 1);
    });

    /// Saves a picture of every screen when asked, to compare with the Mac app's.
    [Fact] public async Task Pictures()
    {
        if (Environment.GetEnvironmentVariable("SOLO_PICTURES") is not { Length: > 0 } folder) return;
        var scale = double.Parse(Environment.GetEnvironmentVariable("SOLO_SCALE") ?? "1");
        Directory.CreateDirectory(folder);
        await Run(async s =>
        {
            s.Window.Width = 820; s.Window.Height = 600;
            s.Window.SetRenderScaling(scale);
            async Task Save(string name) { await s.Until(() => true); await Task.Delay(60); Dispatcher.UIThread.RunJobs(); s.Window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions()); }
            await s.Picker();
            await Save("picker");
            await Demo.AddSamples(s.Model);
            await s.Until(() => s.Says("Freelancer-style"));
            await Save("start");
            if (Environment.GetEnvironmentVariable("SOLO_SPOILERS") is { Length: > 0 })
            {
                foreach (var k in GameKinds.All)
                {
                    await s.Model.OpenSpoilerLog(s.Model.Games.First(g => g.Kind == k));
                    foreach (var tab in s.Model.Spoiler!.Value.Log.More.Select(m => m.Title).Prepend("Settings").Prepend("Walkthrough").Prepend("Places"))
                    {
                        await s.Until(() => s.Says("Spoiler log"));
                        s.Click(tab);
                        await Save($"spoiler-{k.Id()}-{tab}");
                    }
                }
                s.Model.Screen = Screen.Start;
                await s.Until(() => s.Says("Continue game"));
            }
            foreach (var k in GameKinds.All)
            {
                await s.Model.OpenNewGame(k);
                await s.Until(() => s.Model.Form is { IsChecking: false } && s.All<FieldRow>().Any());
                foreach (var x in s.Model.Form!.Sections) { s.Window.ShowSection(x); await Save($"{(k == GameKind.Hitman ? "new" : k.Id())}-{x}"); }
            }
            await s.Model.OpenNewGame(GameKind.Hitman);
            s.Model.Form!.Set("goal_amount", 21);
            s.Window.ShowSection("Goal");
            await s.Until(() => !s.Model.Form.IsChecking);
            await Save("new-problem");
            s.Model.Screen = Screen.Start;
            await s.Until(() => s.Says("Continue game"));
            foreach (var (run, name) in new[] { ("Freelancer-style", "playing"), ("Community Center run", "playing-stardew") })
            {
                var g = s.Model.Games.First(x => x.Name == run);
                var playing = s.Model.Play(g);
                await s.Until(() => s.Says("Items received"));
                await Save(name + "-starting");
                await playing; await s.Model.Sequence.Poll(); await s.Model.UpdateFeed(); await s.Model.UpdatePlayingProgress();
                await Save(name);
                Demo.CloseGame(s.Model);
                await s.Model.SaveAndStop();
            }
        });
    }
}

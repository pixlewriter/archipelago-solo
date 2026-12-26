using System.Diagnostics;
namespace ArchipelagoSolo.Tests;

public sealed class HelperClientTests : IDisposable
{
    private readonly TempFolder dir = new();
    public void Dispose() => dir.Dispose();

    [Fact] public async Task TalksToTheRealHelper()
    {
        var h = T.SettingsHelper;
        var d = await h.Describe(GameKind.Hitman);
        Assert.Equal(22, d.Levels.Count);
        Assert.Equal<SettingValue>(10, d.Defaults["goal_amount"]);
        Assert.Equal<SettingValue>(true, d.Defaults["random_targets"]);
        Assert.Empty(await h.Validate(d.Defaults, GameKind.Hitman));
        Assert.Equal([new Problem("Goal", "You need 21 missions to win, but only 20 are included.")],
            await h.Validate(new(d.Defaults) { ["goal_amount"] = 21 }, GameKind.Hitman));
    }

    [Fact] public async Task ReportsHelperErrors() =>
        await Assert.ThrowsAsync<DamagedGameException>(() => T.SettingsHelper.ProgressOf(dir["nowhere/AP_1.zip"], GameKind.Hitman));

    [Fact] public async Task HelperRecoversAfterCrash()
    {
        using var h = Quick("print(json.dumps({'id': r['id'], 'ok': True, 'result': {'problems': []}}), flush=True)");
        Assert.Empty(await h.Validate([], GameKind.Hitman));
        Process.GetProcessById(h.ProcessId!.Value).Kill();
        await Task.Delay(300);
        Assert.Empty(await h.Validate([], GameKind.Hitman));
    }

    [Fact] public async Task RequestInFlightFailsWhenHelperDies()
    {
        using var h = Quick("pass");
        var answer = h.Validate([], GameKind.Hitman);
        Assert.True(await T.Eventually(() => h.ProcessId != null));
        Process.GetProcessById(h.ProcessId!.Value).Kill();
        Assert.Equal("The settings helper stopped. Try again.", (await Assert.ThrowsAsync<SoloException>(() => answer)).Message);
    }

    [Fact] public async Task MissingPythonIsExplained()
    {
        using var h = new HelperClient(dir["no python"], "x.py");
        Assert.Equal("The settings helper couldn't start. Is Archipelago still installed?",
            (await Assert.ThrowsAsync<SoloException>(() => h.Validate([], GameKind.Hitman))).Message);
    }

    [Fact] public async Task LeavesNoFilesBesideTheHelper()
    {
        dir.Put("h/part.py", "VALUE = 1");
        using (var h = new HelperClient(T.Python, dir.Put("h/h.py", "import part")))
            await Assert.ThrowsAsync<SoloException>(() => h.Validate([], GameKind.Hitman));
        Assert.Equal(["h.py", "part.py"], T.Contents(dir["h"]));
    }

    [Fact] public async Task SteamsSettingsDontReachTheHelperAndTextArrivesWhole()
    {
        Environment.SetEnvironmentVariable("SOLO_FROM_STEAM", "1");
        using var h = Quick("print(json.dumps({'id': r['id'], 'ok': True, 'result': {'problems': [{'section': os.environ.get('SOLO_FROM_STEAM', 'clean'), 'message': r['args']['settings']['n']}]}}, ensure_ascii=False), flush=True)");
        Assert.Equal([new Problem("clean", "Zoë 🎯")], await h.Validate(new() { ["n"] = "Zoë 🎯" }, GameKind.Hitman));
    }

    /// Several questions at once each get their own answer.
    [Fact] public async Task AnswersMatchTheirQuestions()
    {
        using var h = Quick("print(json.dumps({'id': r['id'], 'ok': True, 'result': {'problems': [{'section': '', 'message': str(r['args']['settings']['n'])}]}}), flush=True)");
        var all = await Task.WhenAll(Enumerable.Range(0, 40).Select(n => h.Validate(new() { ["n"] = n }, GameKind.Hitman)));
        Assert.Equal(Enumerable.Range(0, 40).Select(n => $"{n}"), all.Select(p => p[0].Message));
    }

    private HelperClient Quick(string body) => new(T.Python, dir.Put("quick.py", $"import json, os, sys\nfor line in sys.stdin:\n    r = json.loads(line)\n    {body}\n"));
}

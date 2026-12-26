using System.Text.Json;
namespace ArchipelagoSolo.Tests;

public class ModelsTests
{
    [Theory]
    [InlineData("number_of_completions", 4, 10, false, "4 of 10 missions")]
    [InlineData("number_of_completions", 0, 1, false, "0 of 1 mission")]
    [InlineData("contract_collection", 2, 5, false, "2 of 5 Contract Pieces")]
    [InlineData("contract_collection_level_completion", 2, 5, false, "2 of 5 Contract Pieces")]
    [InlineData("contract_collection_level_completion", 5, 5, false, "Final mission not finished")]
    [InlineData("level_completion", 0, 1, false, "Final mission not finished")]
    [InlineData("number_of_completions", 10, 10, true, "Complete")]
    [InlineData("checks", 1, 1, false, "1 of 1 check")]
    [InlineData("checks", 1, 30, false, "1 of 30 checks")]
    public void ProgressText(string mode, int done, int needed, bool complete, string expected) =>
        Assert.Equal(expected, new Progress(mode, done, needed, complete, "casual", 0).Text);

    [Fact] public void FractionIsFullWhenComplete()
    {
        Assert.Equal(1, new Progress("level_completion", 1, 1, true, "", 0).Fraction);
        Assert.Equal(0.25, new Progress("number_of_completions", 1, 4, false, "", 0).Fraction);
        Assert.Equal(0, new Progress("checks", 0, 0, false, "", 0).Fraction);
    }

    [Fact] public void SettingsKeepTheMacShapes()
    {
        const string json = """{"a":true,"b":3,"c":"x","d":["y"],"e":{"z":1}}""";
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<Settings>(json)));
    }

    [Fact] public void SettingsAreEqualByContent()
    {
        Settings a = new() { ["x"] = new[] { "p" }, ["y"] = 1 }, b = new() { ["y"] = 1, ["x"] = new[] { "p" } };
        Assert.True(a.SameAs(b));
        b["x"] = new[] { "q" };
        Assert.False(a.SameAs(b));
    }

    [Fact] public void KindsAreWrittenAsTheHelperExpects() =>
        Assert.Equal("\"stardew\"", JsonSerializer.Serialize(GameKind.Stardew));

    [Fact] public void ProgressIsReadFromTheHelper()
    {
        var p = JsonSerializer.Deserialize<Progress>("""{"goal_mode":"checks","done":1,"needed":2,"complete":false,"detail":"d","checks":3,"total":4}""", Json.Options)!;
        Assert.Equal(new Progress("checks", 1, 2, false, "d", 3, 4), p);
    }
}

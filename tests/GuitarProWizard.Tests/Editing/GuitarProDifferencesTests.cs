using System.Text.RegularExpressions;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Every key that does something else in Guitar Pro is named in the guide's list "Different from Guitar Pro".</summary>
public sealed class GuitarProDifferencesTests
{
    private static string Manual(string name) => File.ReadAllText(RepositoryFile.Path("docs", "manual", name)).Replace("\r\n", "\n");

    private static string GuideList()
    {
        string guide = Manual("guide.md");
        int start = guide.IndexOf("**Different from Guitar Pro.**", StringComparison.Ordinal);
        Assert.True(start >= 0, "The guide has no list of the keys that differ.");
        return guide[start..guide.IndexOf("To have **H** and **S**", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void ScoreKeys_ThatGuitarProUsesForSomethingElse_AreInTheGuideList()
    {
        // The notes say "Guitar Pro's H is Hammer On"; End is listed on Guitar Pro's page for the last bar.
        var keys = Regex.Matches(Manual("keys-guitar-pro.md"), @"Guitar Pro's (\S+) is |Guitar Pro's page lists (\S+) for")
            .Select(match => match.Groups[1].Value + match.Groups[2].Value)
            .Select(key => key.Replace("Shift+Del", "Shift+Delete"))
            .ToList();
        string list = GuideList();

        Assert.True(keys.Count >= 17, $"Only {keys.Count} keys were found in the notes.");
        Assert.All(keys, key => Assert.Contains($"**{key}**", list));
    }

    [Fact]
    public void ToolKeys_ThatGuitarProUsesForSomethingElse_AreInTheGuideList()
    {
        string table = Manual("keys-guitar-pro.md");
        table = table[table.IndexOf("<!-- toolkeys:start -->", StringComparison.Ordinal)..table.IndexOf("<!-- toolkeys:end -->", StringComparison.Ordinal)];
        var keys = Regex.Matches(table, @"^\| `([^`]+)` \|", RegexOptions.Multiline).Select(match => match.Groups[1].Value).ToList();
        string list = GuideList();

        Assert.Equal(8, keys.Count);
        Assert.All(keys, key => Assert.Contains($"**{key}**", list));
    }

    [Theory]
    [InlineData("guide.md")]
    [InlineData("keys-guitar-pro.md")]
    public void TheStaffOfAGuitarTrack_IsReachedWithTab(string name)
    {
        Assert.Contains("press **Tab** to go to the staff", Manual(name));
    }
}

using System.Text.RegularExpressions;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

/// <summary>The texts a buyer reads say how to change to the full version or a new one, and the store notes keep no second copy of the page.</summary>
public sealed class ReleaseTextsTests
{
    private const string UpdateTheAddon = "To update the add-on: close ScoreShaper, delete the old Audio Add-on folder, extract the new zip, start ScoreShaper again.";

    private static string Release(string file) => File.ReadAllText(RepositoryFile.Path("release", file)).ReplaceLineEndings("\n");

    private static string Guide() => File.ReadAllText(RepositoryFile.Path("docs", "manual", "guide.md")).ReplaceLineEndings("\n");

    /// <summary>A heading of the guide and what stands under it, up to the next heading.</summary>
    private static string Chapter(string heading)
    {
        string guide = Guide();
        int start = guide.IndexOf($"\n{heading}\n", StringComparison.Ordinal);
        Assert.True(start >= 0, heading);
        var next = new Regex("\n##+ ").Match(guide, start + heading.Length + 1);
        return next.Success ? guide[start..next.Index] : guide[start..];
    }

    private static string OneLine(string text) => Regex.Replace(text, @"\s+", " ");

    [Fact]
    public void TheWayFromTheDemoToTheFullVersion_IsSaid()
    {
        foreach (string text in new[] { Release("QUICK-START-Demo.txt"), Release("itch-install.txt"), Chapter("## Demo and Full") })
        {
            Assert.Contains("delete the Demo folder", OneLine(text), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWayToUpdateTheAddon_IsSaid()
    {
        foreach (string text in new[]
        {
            Chapter("### Get the Audio Add-on"), Release("itch-install.txt"), Release("QUICK-START.txt"), Release("QUICK-START-Demo.txt"),
        })
        {
            Assert.Contains(UpdateTheAddon, OneLine(text), StringComparison.Ordinal);
        }

        Assert.Contains("Close ScoreShaper first, then download the zip again", Release("itch-install.txt"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWayToANewVersion_NamesTheAudioAddonInTheSameAnswer()
    {
        foreach (string text in new[] { Chapter("## Questions and problems"), Release("QUICK-START.txt") })
        {
            var answers = text.Split("\n\n").Where(paragraph => OneLine(paragraph).Contains("change to a new version", StringComparison.Ordinal));

            Assert.Contains("Audio Add-on", OneLine(Assert.Single(answers)), StringComparison.Ordinal);
        }

        Assert.Contains("If you use the Audio Add-on, move its folder over", Release("itch-description.html"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStoreNotes_LinkToThePageInsteadOfCopyingIt()
    {
        string notes = Release("STORE-LISTING.md");

        Assert.Contains("](itch-description.html)", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("**Long description:**", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("**Feature list", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("> **New in ", notes, StringComparison.Ordinal);
        Assert.Contains("release/out/ScoreShaper-<version>-win-x64.zip` |", notes, StringComparison.Ordinal);
        Assert.Contains("release/out/ScoreShaper-Demo-<version>-win-x64.zip` |", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("USD 12.75", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Printable practice sheets\"", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("pick the preset \"Printable practice sheets, one per instrument\"", notes, StringComparison.Ordinal);
    }
}

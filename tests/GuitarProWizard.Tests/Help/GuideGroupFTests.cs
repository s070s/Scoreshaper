using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

public class GuideGroupFTests
{
    private static string Guide()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder.FullName, "docs", "manual", "guide.md")).ReplaceLineEndings("\n");
    }

    private static string Section(string guide, string heading, string nextHeading)
    {
        int start = guide.IndexOf($"\n{heading}\n", StringComparison.Ordinal);
        Assert.True(start >= 0, heading);
        int end = guide.IndexOf($"\n{nextHeading}", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? guide[start..] : guide[start..end];
    }

    [Fact]
    public void TheMenuBarSentence_NamesEveryMenu()
    {
        string guide = Guide();
        int start = guide.IndexOf("The **menu bar** above the toolbars", StringComparison.Ordinal);
        string paragraph = guide[start..guide.IndexOf("\n\n", start, StringComparison.Ordinal)];

        Assert.All(EditorMenuBar.Menus, menu => Assert.Contains($"**{menu.Title}**", paragraph, StringComparison.Ordinal));
    }

    [Fact]
    public void OldPresetNames_StandNowhereElse()
    {
        string guide = Guide();
        string table = Section(guide, "### Old preset names", "##");
        var oldNames = Regex.Matches(table, @"(?m)^\|\s*([^|*\n-][^|\n]*?)\s*\|").Select(match => match.Groups[1].Value).Skip(1).ToList();
        string rest = guide.Replace(table, "", StringComparison.Ordinal);

        Assert.NotEmpty(oldNames);
        // "By sections" is also the name of a split method today.
        Assert.All(oldNames.Where(name => name != "By sections"), name => Assert.DoesNotContain($"**{name}**", rest, StringComparison.Ordinal));
        Assert.Contains("**Practice parts by section, repeats left out** read the names", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSettingsReference_NamesEveryPageAndEveryRow()
    {
        string reference = Section(Guide(), "## Settings reference", "## Presets");
        string page = AppSource.File("SettingsPage.xaml");
        var pages = Regex.Matches(page, "VerticalAlignment=\"Center\" \\/><TextBlock Text=\"([^\"]+)\" \\/>").Select(match => match.Groups[1].Value);
        var rows = Regex.Matches(page, "SettingRow Title=\"([^\"{]+)\"").Select(match => match.Groups[1].Value.Replace("&amp;", "&", StringComparison.Ordinal));

        var missing = pages.Concat(rows).Distinct().Where(name => !reference.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.Equal("", string.Join("; ", missing));
    }

    [Theory]
    [InlineData("tool-settings.json")]
    [InlineData("remap-tables.json")]
    [InlineData("bend-presets.json")]
    [InlineData("pattern-library.json")]
    [InlineData("tunings.json")]
    [InlineData("track-ranges.json")]
    [InlineData("keyswitch-maps.json")]
    [InlineData("settings.json")]
    [InlineData("presets.json")]
    [InlineData("custom-scales.json")]
    [InlineData("kits.json")]
    [InlineData("song-parts.json")]
    [InlineData("track-colours.json")]
    [InlineData("backing-audio.json")]
    [InlineData("window.json")]
    [InlineData("chord-box-window.json")]
    [InlineData("kit-map-window.json")]
    [InlineData("templates")]
    public void TheSettingsAnswer_NamesEveryStore(string name)
    {
        string guide = Guide();
        int start = guide.IndexOf("**Where are my settings and logs?**", StringComparison.Ordinal);
        string answer = guide[start..guide.IndexOf("\n\n**", start + 10, StringComparison.Ordinal)];

        Assert.Contains($"`{name}`", answer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("With chords ScoreShaper does not notice bends and slides")]
    [InlineData("The key of each is in its tooltip")]
    [InlineData("the tempo is the song's own, as written")]
    [InlineData("from the speed of the fastest track and the number of playing techniques")]
    [InlineData("with the time through for a bar that is played more than once")]
    public void TheCorrectedSentences_AreThere(string words) =>
        Assert.Contains(words, Guide().ReplaceLineEndings(" "), StringComparison.Ordinal);

    [Fact]
    public void TheEditorQuestions_AreEightAndTheirLinksLeadToHeadings()
    {
        string guide = Guide();
        string group = Section(guide, "### In the Editor", "## Support");
        var headings = Regex.Matches(guide, @"(?m)^#{1,4} (.+)$")
            .Select(match => "#" + Regex.Replace(match.Groups[1].Value.ToLowerInvariant(), @"[^\p{L}\p{N} \-]", "").Replace(' ', '-'))
            .ToHashSet();

        Assert.Equal(8, Regex.Count(group, @"(?m)^\*\*[^*]+[.?]\*\*"));
        Assert.All(Regex.Matches(group, @"\]\((#[^)]+)\)"), link => Assert.Contains(link.Groups[1].Value, headings));
        Assert.Contains(EditorTransport.EveryTrackMutedSentence, group, StringComparison.Ordinal);
    }
}

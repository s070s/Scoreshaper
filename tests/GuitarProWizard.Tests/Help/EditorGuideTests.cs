using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

public sealed class EditorGuideTests
{
    private const string KeysStart = "<!-- keys:start -->";
    private const string KeysEnd = "<!-- keys:end -->";

    private static string FindRepositoryFile(string relativePath)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, relativePath);
    }

    /// <summary>
    /// The guide's key tables written from <see cref="AppKeys.Rows"/> (the Shortcuts window's list): a bold group name and a table of keys
    /// for each group, with a larger heading where the keys work ("In the Editor") above the Editor's and the piano roll's groups.
    /// </summary>
    private static string KeyTablesFromHelpText()
    {
        var rows = AppKeys.Rows();
        var blocks = new List<string>();
        string section = "";
        foreach (string group in AppKeys.Groups())
        {
            if (AppKeys.SectionOf(group).Length > 0 && AppKeys.SectionOf(group) != section)
            {
                section = AppKeys.SectionOf(group);
                blocks.Add($"#### {section}");
            }

            var lines = rows.Where(row => row.Group == group).Select(row => $"| `{row.Caption}` | {row.Words} |");
            blocks.Add($"**{group}**\n\n| Key | What it does |\n|---|---|\n" + string.Join("\n", lines));
        }

        return string.Join("\n\n", blocks);
    }

    [Fact]
    public void Guide_KeyTables_MatchTheEditorKeyList()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md"))).Replace("\r\n", "\n");
        int start = guide.IndexOf(KeysStart, StringComparison.Ordinal);
        int end = guide.IndexOf(KeysEnd, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "The guide has no key list between the keys:start and keys:end marks.");

        string written = guide[(start + KeysStart.Length)..end].Trim();

        Assert.True(KeyTablesFromHelpText() == written, "The key list of the guide differs from EditorKeys. It must read:\n\n" + KeyTablesFromHelpText());
    }

    [Fact]
    public void Guide_HasAnEditorChapter()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains("\n## " + "Editor", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void Guide_HasAPianoRollChapter_RightAfterTheEditorChapter()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        int editor = guide.IndexOf("\n## Editor", StringComparison.Ordinal);
        int pianoRoll = guide.IndexOf("\n## Piano roll", StringComparison.Ordinal);
        int audio = guide.IndexOf("\n## Audio input", StringComparison.Ordinal);
        Assert.True(editor >= 0 && pianoRoll > editor && audio > pianoRoll, "The Piano roll chapter must come right after the Editor chapter.");
    }

    [Fact]
    public void Guide_PianoRollChapter_NamesEveryRollToolByItsMenuName()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));
        int start = guide.IndexOf("\n## Piano roll", StringComparison.Ordinal);
        int end = guide.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "The guide has no Piano roll chapter.");
        string chapter = guide[start..end];

        var rollToolTypes = new[] { typeof(RollNoteTools), typeof(RollGuitarTools), typeof(RollViewTools) };
        var rollTools = EditorTools.Registry.All.Where(tool =>
            tool.Key.Scope == EditorKeyScope.Roll || rollToolTypes.Contains(tool.Run.Method.DeclaringType)).ToList();
        Assert.True(rollTools.Count > 0, "No roll tools are registered.");

        var missing = rollTools.Where(tool => !chapter.Contains(tool.Label, StringComparison.Ordinal)).Select(tool => tool.Label).ToList();

        Assert.True(missing.Count == 0, "The Piano roll chapter of the guide does not name these roll tools: " + string.Join(", ", missing));
    }

    [Fact]
    public void Guide_HasAnAudioInputChapter_ThatGuideLinkNames()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains("\n## Audio input", guide, StringComparison.Ordinal);
        Assert.Equal("audio-input", GuideLink.AudioChapter);
    }

    [Fact]
    public void GuideLink_PianoRollChapter_IsTheIdOfThePianoRollHeading()
    {
        Assert.Equal("piano-roll", GuideLink.PianoRollChapter);
        Assert.Contains("#piano-roll", GuideLink.Address(@"C:\Help\Guide.html", GuideLink.PianoRollChapter), StringComparison.Ordinal);
        Assert.True(GuideLink.NeedsRedirectPage(GuideLink.PianoRollChapter));
    }

    [Fact]
    public void GuideLink_SettingsChapter_IsTheIdOfTheSettingsReferenceHeading()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Equal("settings-reference", GuideLink.SettingsChapter);
        Assert.Contains("\n## Settings reference", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void GuideLink_NoChapter_IsTheFileItself()
    {
        Assert.Equal(@"C:\Help\Guide.html", GuideLink.Address(@"C:\Help\Guide.html", ""));
    }

    [Fact]
    public void GuideLink_Chapter_IsAFileAddressWithTheChapterAtTheEnd()
    {
        string address = GuideLink.Address(@"C:\My Help\Guide.html", GuideLink.EditorChapter);

        Assert.Equal("file:///C:/My%20Help/Guide.html#editor", address);
    }

    [Fact]
    public void GuideLink_RedirectPage_IsNeededOnlyWithAChapter()
    {
        Assert.True(GuideLink.NeedsRedirectPage(GuideLink.EditorChapter));
        Assert.False(GuideLink.NeedsRedirectPage(""));
    }

    [Fact]
    public void GuideLink_RedirectPage_GoesToTheFileAddressWithTheChapter()
    {
        string page = GuideLink.RedirectPage(@"C:\Help\Guide.html", GuideLink.EditorChapter);

        Assert.Contains("url=file:///C:/Help/Guide.html#editor\"", page);
        Assert.Contains("href=\"file:///C:/Help/Guide.html#editor\"", page);
    }

    [Fact]
    public void GuideLink_RedirectPage_EscapesSpacesAndGreekLetters()
    {
        string page = GuideLink.RedirectPage(@"C:\Users\Γιώργος Help\Guide.html", GuideLink.EditorChapter);

        Assert.Contains("file:///C:/Users/%CE%93%CE%B9%CF%8E%CF%81%CE%B3%CE%BF%CF%82%20Help/Guide.html#editor", page);
    }
}

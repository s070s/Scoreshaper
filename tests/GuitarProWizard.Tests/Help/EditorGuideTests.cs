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

    /// <summary>The guide's key tables written from <see cref="EditorKeys.HelpText"/>: a bold group name and a table of keys for each group.</summary>
    private static string KeyTablesFromHelpText()
    {
        var groups = EditorKeys.HelpText().Split("\n\n").Select(group =>
        {
            var lines = group.Split('\n');
            var rows = lines.Skip(1).Select(line =>
            {
                int gap = line.IndexOf("  ", StringComparison.Ordinal);
                return $"| `{line[..gap]}` | {line[(gap + 2)..]} |";
            });
            return $"**{lines[0]}**\n\n| Key | What it does |\n|---|---|\n" + string.Join("\n", rows);
        });
        return string.Join("\n\n", groups);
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
    public void Guide_HasAnAudioInputChapter_ThatGuideLinkNames()
    {
        string guide = File.ReadAllText(FindRepositoryFile(Path.Combine("docs", "manual", "guide.md")));

        Assert.Contains("\n## Audio input", guide, StringComparison.Ordinal);
        Assert.Equal("audio-input", GuideLink.AudioChapter);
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

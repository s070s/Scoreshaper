namespace GuitarProWizard.Tests.Editing;

/// <summary>Insert is the screen readers' own key, so the roll's "Add a note" has a menu line and the guide says what to do (R1-U09-017).</summary>
public class RollAddNoteMenuTests
{
    private static string Mouse => AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs");

    [Fact]
    public void TheRollMenus_HaveALineThatAddsANoteAsInsertDoes()
    {
        Assert.Contains("\"Add a note at the cursor\", EditorKeys.ShortcutOf(EditorAction.RollInsertNote), Run: () => AddNoteAtCursor()", Mouse);
        Assert.Contains("lines.Add(AddNoteAtCursorLine());", AppSource.Method(Mouse, "private void ShowNoteMenu("));
        Assert.Equal(2, Mouse.Split("lines.Add(AddNoteAtCursorLine());").Length - 1);
        Assert.Contains("EditorAction.RollInsertNote => AddNoteAtCursor(),", AppSource.File("ViewModels", "PianoRollViewModel.Keys.cs"));
    }

    [Fact]
    public void TheGuide_SaysHowToReachInsertWithAScreenReader()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string guide = File.ReadAllText(Path.Combine(folder.FullName, "docs", "manual", "guide.md"));
        string chapter = guide[guide.IndexOf("\n## Keyboard and screen readers", StringComparison.Ordinal)..];

        Assert.Contains("NVDA+F2", chapter);
        Assert.Contains("Narrator+3", chapter);
        Assert.Contains("Caps Lock", chapter);
    }
}

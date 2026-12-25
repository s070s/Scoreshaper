using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

/// <summary>SS-UX-HELP-B: every key of AppKeys and EditorKeys is shown where its action sits, and the shown text comes from those lists.</summary>
public partial class KeyShownTests
{
    /// <summary>Actions that no single button or menu item stands for: typing keys and moves of the cursor, and Ctrl+Shift+L (a second key of the Select with offset line), which the shortcuts window lists, and Print, whose only line is File > Print… of the menu bar (built from EditorMenuBar, so no XAML names it).</summary>
    private static readonly HashSet<string> KeysWithoutControl =
    [
        "Fret", "EnterNote", "ShorterNote", "LongerNote", "InsertMode", "PreviousBeat", "NextBeat", "Up", "Down", "OctaveUp", "OctaveDown",
        "BarStart", "BarEnd", "SongStart", "SongEnd", "PageUp", "PageDown", "ExtendLeft", "ExtendRight", "SelectAll",
        "ContextMenu", "SelectAlternating", "RollUp", "RollDown", "RollLeft", "RollRight", "RollBeatLeft", "RollBeatRight", "RollDelete", "RollCancel", "RollInsertNote", "RollStampPlace", "RollScrollBack", "RollScrollOn", "Print",
    ];

    [GeneratedRegex("""(ToolTip|InputGestureText)="[^"{][^"]*\b(Ctrl|Shift|Alt)\+(?!mouse)""")]
    private static partial Regex WrittenKeyInAttribute();

    [GeneratedRegex("""InputGestureText="[^{"]""")]
    private static partial Regex WrittenGesture();

    [GeneratedRegex("""\((F\d+|Space|Enter|Tab|Esc|Delete|Insert)\)""")]
    private static partial Regex WrittenKeyInBrackets();

    [Fact]
    public void Xaml_HasNoKeyWrittenByHand()
    {
        foreach (string file in SourceFiles("*.xaml"))
        {
            string text = File.ReadAllText(file);
            Assert.False(WrittenKeyInAttribute().IsMatch(text), $"{Path.GetFileName(file)} writes a key into a tooltip or menu item; use {{app:KeyText}}.");
            Assert.False(WrittenGesture().IsMatch(text), $"{Path.GetFileName(file)} writes an InputGestureText by hand; use {{app:KeyText}}.");
            Assert.False(WrittenKeyInBrackets().IsMatch(text), $"{Path.GetFileName(file)} writes a key in brackets by hand; use {{app:KeyText}}.");
        }
    }

    [Fact]
    public void EveryAppKey_IsShownInAControl()
    {
        string shown = ShownActions();

        foreach (AppKey key in AppKeys.All.Where(key => !KeysWithoutControl.Contains(key.Action.ToString())))
        {
            Assert.True(shown.Contains($"App={key.Action}") || shown.Contains($"AppKeyAction.{key.Action}"), $"{key.Action} ({AppKeys.Caption(key)}) is not shown anywhere.");
        }
    }

    [Fact]
    public void EveryEditorKey_IsShownInAControlOrListedAsWithoutOne()
    {
        string shown = ShownActions();

        foreach (EditorKey key in EditorKeys.All.Where(key => !KeysWithoutControl.Contains(key.Action.ToString())))
        {
            Assert.True(shown.Contains($"Editor={key.Action}") || shown.Contains($"EditorAction.{key.Action}"), $"{key.Action} ({EditorKeys.ShortcutOf(key)}) is not shown anywhere.");
        }
    }

    [Fact]
    public void Tooltips_EndWithTheirKeyInBrackets()
    {
        Assert.Equal("Play (Space)", AppKeys.WithKey("Play", AppKeyAction.PlayOrStop));
        Assert.Equal("All settings (Ctrl+,)", AppKeys.WithKey("All settings", AppKeyAction.Settings));
        Assert.Equal("Undo (Ctrl+Z)", EditorKeys.WithKey("Undo", EditorAction.Undo));
        Assert.Equal("F1", AppKeys.CaptionOf(AppKeyAction.Guide));
    }

    /// <summary>The source of every place that shows a key: the XAML files and the C# lines that ask AppKeys or EditorKeys for a key text, and the lines of the menu bar and the right-click menu that name an action (they show its key).</summary>
    private static string ShownActions()
    {
        var xaml = SourceFiles("*.xaml").Select(File.ReadAllText);
        var codeLines = SourceFiles("*.cs")
            .Where(file => !file.EndsWith(".xaml.cs", StringComparison.Ordinal) && !file.EndsWith("EditorKeyActions.cs", StringComparison.Ordinal))
            .SelectMany(File.ReadLines)
            .Where(line => line.Contains("WithKey(") || line.Contains("ShortcutOf(") || line.Contains("CaptionOf(") || line.Contains("Key(\"")
                || line.Contains("Key(EditorAction.") || line.Contains("Line(\"") || (line.Contains("Line(") && line.Contains("EditorAction.")));
        return string.Join("\n", xaml.Concat(codeLines));
    }

    private static IEnumerable<string> SourceFiles(string pattern)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string source = Path.Combine(folder.FullName, "src");
        return Directory.EnumerateFiles(source, pattern, SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
    }
}

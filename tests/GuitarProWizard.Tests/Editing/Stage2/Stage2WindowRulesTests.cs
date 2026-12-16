using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// E2-0388, E2-0389, E2-0432, E2-0439, E2-0442, E2-0443: the stage 2 windows and menu lines follow the app's dialog rules. Song information, Section, Jump, Chord name,
/// Lyrics, Harmonic, Grace notes, Fingering, Whammy, Bend, Golpe, Rasgueado, Wah-wah, Barre line, Text and Hi-hat open the tool dialog; Chord box and Kit map have windows of their own.
/// </summary>
public partial class Stage2WindowRulesTests
{
    private static readonly string[] ToolDialogToolIds =
    [
        "song-information", "section", "jump", "chord-name", "lyrics", "harmonic", "grace-notes", "fingering",
        "whammy-bar", "guitar-bend", "golpe", "rasgueado", "wah-pedal", "barre-line", "beat-text", "hi-hat-state",
    ];

    // The windows the stage 2 tasks added or reuse as their own, with the file that holds each in the App project.
    private static readonly string[] OwnWindowFiles = ["ChordBoxWindow", "KitMapWindow"];
    private static readonly string[] WindowFiles = [.. OwnWindowFiles, "ToolDialog"];

    // American spellings the app does not use; the texts of the new windows are British.
    [GeneratedRegex(@"\b(colors?|centers?|centered|grays?|behaviors?|favorites?|customi[sz]e|organi[sz]e|recogni[sz]e|analy[sz]e|neighbors?|honors?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AmericanSpelling();

    [GeneratedRegex(@"<(TextBox|ComboBox|DataGrid|ListBox|Slider|app:ChordBoxGrid)(?![\w.])[^>]*>")]
    private static partial Regex FieldElement();

    [GeneratedRegex(@"(Content|Header|Title|Text|ToolTip|AutomationProperties\.Name)=""[^{""][^""]*_[A-Za-z]")]
    private static partial Regex AccessKeyInText();

    // The words a musician reads: the values of the text attributes (not WPF words such as HorizontalAlignment="Center").
    [GeneratedRegex(@"(?:Content|Header|Title|Text|ToolTip|AutomationProperties\.Name)=""([^{""][^""]*)""")]
    private static partial Regex ShownText();

    private static string AppFile(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder.FullName, "src", "GuitarProWizard.App", name));
    }

    private static IEnumerable<MenuBarItem> EveryLine() => EditorMenuBar.Menus.SelectMany(menu => menu.Lines);

    [Fact]
    public void EveryWindowTool_IsRegistered()
    {
        Assert.All(ToolDialogToolIds, id => Assert.NotNull(EditorTools.Registry.All.SingleOrDefault(tool => tool.Id == id)));
        Assert.NotNull(EditorTools.Registry.All.SingleOrDefault(tool => tool.Id == ChordBoxTool.Id));
    }

    [Fact]
    public void TheNoteMenu_HoldsTechniqueTextChordNameChordBoxLyricsAndFingering()
    {
        var note = EditorMenuBar.Menus.Single(menu => menu.Title == "Note");

        Assert.Contains(note.Items, item => item.Label == TechniqueMenu.Title && item.IsGroup);
        Assert.Contains(note.Items, item => item.Label == EditorMenuBar.BeatTextLine);
        Assert.Contains(note.Items, item => item.Label == EditorMenuBar.ChordNameLine);
        Assert.Contains(note.Items, item => item.Label == EditorMenuBar.ChordBoxLine);
        Assert.Contains(note.Items, item => item.Label == EditorMenuBar.LyricsLine);
        Assert.Contains(note.Lines, item => item.Label == "Fingering…");
    }

    [Fact]
    public void ALineThatOpensAWindow_EndsInOneEllipsisSign_AndOtherLinesHaveNone()
    {
        foreach (EditorTool tool in EditorTools.Registry.All)
        {
            bool opensWindow = tool.Fields.Count > 0 || tool.OpensOwnWindow;
            Assert.True(tool.MenuLabel.EndsWith(EditorMenuBar.DialogMark, StringComparison.Ordinal) == opensWindow, $"{tool.Id}: '{tool.MenuLabel}'");
        }

        Assert.EndsWith(EditorMenuBar.DialogMark, EditorTools.Registry.All.Single(tool => tool.Id == ChordBoxTool.Id).MenuLabel);
    }

    [Fact]
    public void NoMenuLine_HasMoreThanOneEllipsisSign_OrOneInTheMiddle_OrAnAccessKey()
    {
        var labels = EveryLine().Select(item => item.Label).Concat(EditorTools.Registry.All.Select(tool => tool.MenuLabel)).ToList();

        foreach (string label in labels)
        {
            Assert.True(label.Count(letter => letter == '…') <= 1, label);
            Assert.True(!label.Contains('…') || label.EndsWith('…'), label);
            Assert.DoesNotContain("_", label);
            Assert.DoesNotContain("&", label);
        }
    }

    [Fact]
    public void EveryField_OfTheWindowTools_HasAWordNameAndAUniqueKey()
    {
        foreach (string id in ToolDialogToolIds)
        {
            var fields = EditorTools.Registry.All.Single(tool => tool.Id == id).Fields;
            Assert.All(fields, field => Assert.False(string.IsNullOrWhiteSpace(field.Label), $"{id} has a field without a name"));
            Assert.Equal(fields.Count, fields.Select(field => field.Key).Distinct().Count());
        }
    }

    [Fact]
    public void TheTextsOfTheWindowTools_AreBritish()
    {
        var texts = EditorTools.Registry.All.Where(tool => ToolDialogToolIds.Contains(tool.Id) || tool.Id == ChordBoxTool.Id)
            .SelectMany(tool => new[] { tool.Label, tool.Key.Words }.Concat(tool.Fields.SelectMany(field => new[] { field.Label }.Concat(field.Choices ?? []))));

        Assert.All(texts, text => Assert.DoesNotMatch(AmericanSpelling(), text));
        var shown = WindowFiles.SelectMany(name => ShownText().Matches(AppFile(name + ".xaml")).Select(match => match.Groups[1].Value)).ToList();
        Assert.NotEmpty(shown);
        Assert.All(shown, text => Assert.DoesNotMatch(AmericanSpelling(), text));
    }

    [Theory]
    [InlineData("ChordBoxWindow")]
    [InlineData("KitMapWindow")]
    [InlineData("ToolDialog")]
    public void TheWindow_IsASmallDialog_NotInTheTaskbar_WithOkAsEnterAndCancelAsEsc(string name)
    {
        string xaml = AppFile(name + ".xaml");

        Assert.Contains("ShowInTaskbar=\"False\"", xaml);
        Assert.Contains("Style=\"{StaticResource WindowStyle}\"", xaml);
        Assert.Single(Regex.Matches(xaml, "IsDefault=\"True\""));
        Assert.Single(Regex.Matches(xaml, "IsCancel=\"True\""));
        Assert.DoesNotMatch(AccessKeyInText(), xaml);
    }

    [Theory]
    [InlineData("ChordBoxWindow")]
    [InlineData("KitMapWindow")]
    [InlineData("ToolDialog")]
    public void TheButtons_AreLast_SoTabEndsOnOkThenCancel(string name)
    {
        string xaml = AppFile(name + ".xaml");

        int okButton = xaml.IndexOf("IsDefault=\"True\"", StringComparison.Ordinal);
        int cancelButton = xaml.IndexOf("IsCancel=\"True\"", StringComparison.Ordinal);
        int lastField = FieldElement().Matches(xaml).Select(match => match.Index).DefaultIfEmpty(0).Max();

        Assert.True(okButton > lastField, "OK comes after the last field");
        Assert.True(cancelButton > okButton, "Cancel comes after OK");
        Assert.DoesNotContain("KeyboardNavigation.TabIndex", xaml);
    }

    [Theory]
    [InlineData("ChordBoxWindow")]
    [InlineData("KitMapWindow")]
    [InlineData("ToolDialog")]
    public void EveryField_OfTheWindow_HasAnAccessibleName(string name)
    {
        foreach (Match field in FieldElement().Matches(AppFile(name + ".xaml")))
        {
            Assert.True(field.Value.Contains("AutomationProperties.Name") || field.Value.Contains("AutomationProperties.LabeledBy"), field.Value);
        }
    }

    [Theory]
    [InlineData("ChordBoxWindow")]
    [InlineData("KitMapWindow")]
    public void TheOwnWindow_OpensOverTheEditor_AndRemembersItsPlace(string name)
    {
        Assert.Contains("Owner = CurrentOwner()", AppFile("Dialogs.cs").Split('\n').Single(line => line.Contains($"new {name}(")));
        Assert.Contains("WindowStartupLocation=\"CenterOwner\"", AppFile(name + ".xaml"));

        string code = AppFile(name + ".xaml.cs");
        Assert.Contains("WindowPlacementKeeper.RestoreDialog(", code);
        Assert.Contains("WindowPlacementKeeper.Save(", code);
    }

    [Fact]
    public void TheExportWindow_IsWideEnoughForItsFourFileTypeButtons()
    {
        // Each file type button takes 120 pixels and the buttons are 16 apart; a narrower window cut the last label to "PNC" (live look, 2026-12-16).
        const int ButtonWidth = 120;
        const int ButtonGap = 16;
        const int ButtonCount = 4;
        string xaml = AppFile("ExportWindow.xaml");

        int width = int.Parse(Regex.Match(xaml, "<StackPanel Margin=\"24\" Width=\"(\\d+)\"").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(ButtonCount, Regex.Count(xaml, "GroupName=\"ExportFormat\""));
        Assert.True(width >= ButtonCount * ButtonWidth + (ButtonCount - 1) * ButtonGap, $"The window content is {width} pixels wide.");
    }

    [Fact]
    public void OnlyTheKitMapWindow_CanBeResized_AndKeepsItsSize()
    {
        Assert.Contains("ResizeMode=\"CanResize\"", AppFile("KitMapWindow.xaml"));
        Assert.Contains("restoreSize: true", AppFile("KitMapWindow.xaml.cs"));
        Assert.Contains("ResizeMode=\"NoResize\"", AppFile("ChordBoxWindow.xaml"));
        Assert.Contains("restoreSize: false", AppFile("ChordBoxWindow.xaml.cs"));
    }
}

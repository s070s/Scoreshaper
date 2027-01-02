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

    // A handler attribute (Click="On…", Checked="On…") inside a style's Setter.Value: WPF wires it to the wrong element and the window fails to open.
    [GeneratedRegex(@"<Setter\.Value>(?:(?!</Setter\.Value>).)*?\s\w+=""On\w+""", RegexOptions.Singleline)]
    private static partial Regex HandlerInSetterValue();

    private static string AppFile(string name) => File.ReadAllText(Path.Combine(AppFolder(), name));

    private static string AppFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "src", "GuitarProWizard.App");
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

    [Fact]
    public void TheSoundWindow_ShowsNoTuning_WhichIsForANewTrackOnly()
    {
        // Track > Sound… reuses the Add track window; it showed an empty Tuning drop-down that did nothing there.
        string code = AppFile("AddTrackWindow.xaml.cs");
        int soundMode = code.IndexOf("Title = \"Sound\";", StringComparison.Ordinal);
        int soundModeEnd = code.IndexOf('}', soundMode);

        Assert.True(soundMode > 0, "the Sound window sets its title");
        Assert.Contains("TuningPanel.Visibility = Visibility.Collapsed;", code[soundMode..soundModeEnd]);
        Assert.Contains("if (!IsNewTrack || Selected?.Choice is not { } instrument)", code);
    }

    [Fact]
    public void TheToolWindowsTickBoxes_FollowTheTickItself_NotOnlyAClick()
    {
        // A tick set through UI Automation (voice control, other assistive tools) raises Checked and Unchecked but no Click, so the rows a tick
        // shows ("Copy to tracks" after "Copy instead of move") and the preview must follow those events.
        string code = AppFile("ToolDialog.xaml.cs");

        Assert.DoesNotContain("box.Click +=", code);
        Assert.DoesNotContain("ShowChangeBox.Click", code);
        Assert.Contains("box.Checked += ", AppFile("Ticks.cs"));
        Assert.Contains("box.Unchecked += ", AppFile("Ticks.cs"));
        Assert.Equal(3, Regex.Count(code, @"Ticks\.WhenTicked\("));
    }

    [Fact]
    public void NoTickBoxOfTheApp_IsFollowedByClickOnly()
    {
        string appFolder = AppFolder();
        foreach (string file in Directory.EnumerateFiles(appFolder, "*.cs").Concat(Directory.EnumerateFiles(Path.Combine(appFolder, "ViewModels"), "*.cs")))
        {
            string code = File.ReadAllText(file);
            var boxes = Regex.Matches(code, @"(\w+) = new (?:System\.Windows\.Controls\.)?(?:Primitives\.)?(?:CheckBox|ToggleButton|RadioButton)\b").Select(match => match.Groups[1].Value);
            Assert.DoesNotContain(boxes.Append("box"), box => Regex.IsMatch(code, $@"\b{box}\.Click \+="));
        }

        Assert.Contains("Ticks.WhenTicked(box, () => OnTrackTicked(box, track));", AppFile("PartsWindow.xaml.cs"));
    }

    [Fact]
    public void ALongTrackName_IsShownWholeInItsTips()
    {
        Assert.Equal("A long name\nChoose the active track", new StatusLine("", "", "A long name", "", "", "", "").TrackTip);
        Assert.Contains("public string NameTip => $\"{ShownName}\\n", AppSource.File("ViewModels", "TrackChoice.cs"));
        Assert.Matches(@"Binding TrackName, Mode=OneWay[^>]*>\s*<DataGridTextColumn\.ElementStyle>\s*<Style TargetType=""TextBlock"">\s*<Setter Property=""TextTrimming"" Value=""CharacterEllipsis"" />\s*<Setter Property=""ToolTip"" Value=""\{Binding TrackName\}"" />", AppFile("SongCheckWindow.xaml"));
        Assert.Matches(@"MaxWidth=""140"" Content=""\{Binding Status\.Track\}""[^>]*ToolTip=""\{Binding Status\.TrackTip\}""", AppFile("EditorView.xaml"));
    }

    [Fact]
    public void EachTrackTickBox_IsNamedByItsTrack_AndTheGroupByTheLabel()
    {
        // The first box of "Copy to tracks" took the field's label as its name, so a screen reader did not say which track it ticks.
        string code = AppFile("ToolDialog.xaml.cs");

        Assert.Contains("AutomationProperties.SetName(box, choice);", code);
        Assert.Contains("AutomationProperties.SetName(panel, field.Label);", code);
    }

    [Fact]
    public void NoWindowWiresAHandlerInsideAStyleSetter_SoEveryWindowOpens()
    {
        // New song crashed on opening: its template lines' Rename and Delete menu had Click handlers inside a Setter.Value.
        var broken = Directory.GetFiles(AppFolder(), "*.xaml", SearchOption.AllDirectories)
            .Where(file => HandlerInSetterValue().IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(broken);
        Assert.Contains("Handler=\"OnTemplateLineLoaded\"", AppFile("NewSongWindow.xaml"));
    }

    [Theory]
    [InlineData("TextWindow")]
    [InlineData("DetailsWindow")]
    public void AWindowShownBesideTheApp_ClosesWithItsCloseButton(string name)
    {
        // Compare songs and the Log are shown with Show, not ShowDialog: their Close button (IsCancel) did nothing, as a Cancel button ends only a modal window.
        Assert.Matches(@"<Button Content=""Close""[^>]*Click=""OnCloseClick""", AppFile(name + ".xaml"));
        Assert.Contains("Close();", AppFile(name + ".xaml.cs"));
        Assert.Contains("IsBeside = true", AppFile("Dialogs.cs").Split('\n').Single(line => line.Contains("new TextWindow(") && line.Contains("Application.Current.MainWindow")));
    }

    [Theory]
    [InlineData("ScaleFinderWindow", "FitList")]
    [InlineData("ChordLibraryWindow", "FingeringList")]
    public void ALineOfTheHarmonyWindows_IsChosenWithEnterToo_NotOnlyWithTheMouse(string name, string list)
    {
        // Find scale of selection could only be used with a mouse; Enter on a line now chooses it, as in the Chord library.
        Assert.Matches($@"<ListBox x:Name=""{list}""[^>]*KeyDown=""OnListKeyDown""", AppFile(name + ".xaml"));
        Assert.Contains("eventArgs.Key == Key.Enter", AppFile(name + ".xaml.cs"));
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

    [Theory]
    [InlineData("KitMapWindow.xaml.cs", "SaveNameBox")]
    [InlineData("PartsWindow.xaml.cs", "NameBox")]
    [InlineData("TuningWindow.xaml.cs", "SaveNameBox")]
    [InlineData("ToolDialog.Saved.cs", "savedNames")]
    public void ANameBoxBesideASaveOrMakeButton_HandlesEnter(string file, string box)
    {
        // Enter went on to the window's default button: Parts closed without making the part, Tuning applied without saving.
        Assert.Contains($"EnterInNameBox.Runs({box}, ", AppFile(file));
        Assert.Contains("eventArgs.Handled = true;", AppFile("EnterInNameBox.cs"));
    }

    [Fact]
    public void OnlyTheKitMapWindow_CanBeResized_AndKeepsItsSize()
    {
        Assert.Contains("ResizeMode=\"CanResize\"", AppFile("KitMapWindow.xaml"));
        Assert.Contains("restoreSize: true", AppFile("KitMapWindow.xaml.cs"));
        Assert.Contains("ResizeMode=\"NoResize\"", AppFile("ChordBoxWindow.xaml"));
        Assert.Contains("restoreSize: false", AppFile("ChordBoxWindow.xaml.cs"));
    }

    /// <summary>The text of the method that starts with this declaration, up to its closing brace.</summary>
    private static string MethodText(string file, string declaration)
    {
        string source = AppFile(file).ReplaceLineEndings("\n");
        int start = source.IndexOf(declaration, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{declaration} is not in {file}.");
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void AKeyThatChangesTheNumberOfTracks_MakesTheTrackListAgainBeforeItShowsTheStates()
    {
        string pressKey = MethodText("ViewModels/EditorViewModel.cs", "public bool PressKey(");

        Assert.Contains("RefreshTrackChoices();", pressKey);
        Assert.DoesNotContain("ShowTrackStates();", pressKey);
    }

    [Fact]
    public void TheTuningWindow_HandsOverAllBoxesAtOnce_AndALeftBoxWritesBackOnlyItself()
    {
        Assert.Contains("state.SetAll(", MethodText("TuningWindow.xaml.cs", "private bool CommitAll()"));
        Assert.DoesNotContain("ShowTuning();", MethodText("TuningWindow.xaml.cs", "private bool Commit(int index)"));
        Assert.Contains("CountBox.SelectedItem = state.StringCount;", MethodText("TuningWindow.xaml.cs", "private void OnCountChanged("));
    }

    [Fact]
    public void TheEditor_FinishesTheTakesAndTheTaps_BeforeAWindowShowsItsChange()
    {
        Assert.Contains("toolRunner.BeforeTrial = FinishWhatIsWaiting;", AppFile("ViewModels/EditorViewModel.cs"));
        string finish = MethodText("ViewModels/EditorViewModel.cs", "private void FinishWhatIsWaiting()");
        Assert.Contains("PianoRoll.FinishRecordingNow();", finish);
        Assert.Contains("FinishScoreTakeNow();", finish);
        Assert.Contains("PianoRoll.SetPendingTapsNow();", finish);
    }

    // ----- Windows that cut off a choice or a string, and the song strip that kept its height (SS-QB-C14-C04) -----

    [Fact]
    public void TheTuningAndChordBoxWindows_GrowWithWhatTheyHold()
    {
        string tuning = AppSource.File("TuningWindow.xaml");
        string chordBox = AppSource.File("ChordBoxWindow.xaml");

        Assert.Contains("DockPanel.Dock=\"Right\" MinWidth=\"170\"", tuning, StringComparison.Ordinal);
        Assert.Contains("<StackPanel Margin=\"24\" MinWidth=\"360\">", chordBox, StringComparison.Ordinal);
        Assert.Equal(6, chordBox.Split("MaxWidth=\"360\"").Length - 1);
    }

    [Fact]
    public void TheSongStrip_IsMeasuredAgainOnlyWhenItsHeightChanged()
    {
        string strip = AppSource.File("EditorOverview.cs");

        Assert.Contains("FrameworkPropertyMetadataOptions.AffectsRender, OnVersionChanged", strip, StringComparison.Ordinal);
        Assert.Contains("(strip.Model?.Height ?? 0) != strip.measuredHeight", strip, StringComparison.Ordinal);
        Assert.Contains("strip.InvalidateMeasure();", strip, StringComparison.Ordinal);
    }
}

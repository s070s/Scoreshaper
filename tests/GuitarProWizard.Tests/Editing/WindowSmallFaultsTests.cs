using System.Text.RegularExpressions;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Small faults of the windows: keys at the mouse release, list buttons at their limit, the curve list, the first focus and more.</summary>
public partial class WindowSmallFaultsTests
{
    [Fact]
    public void TheRoll_HandsOverTheKeysAtTheRelease_AndAtAKeyDuringADrag()
    {
        string view = AppSource.File("PianoRollView.xaml.cs");
        string mouse = AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs");

        Assert.Contains("model.MouseUp(x, y, button, CurrentModifiers());", view);
        Assert.Contains("AddHandler(KeyDownEvent, new KeyEventHandler(OnModifierKeyChanged), handledEventsToo: true);", view);
        Assert.Contains("AddHandler(KeyUpEvent, new KeyEventHandler(OnModifierKeyChanged), handledEventsToo: true);", view);
        Assert.Contains("Model?.RepeatLastMove(CurrentModifiers());", view);
        Assert.Contains("roll.Release(x, y, modifiers);", mouse);
        Assert.Contains("LaneMouseUp(x, y, modifiers);", mouse);
    }

    [Fact]
    public void TheEditorsFileList_ShowsOnlyTheNewestReading()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorFilesViewModel.cs"), "public async Task RefreshAsync()");

        int ticket = method.IndexOf("latestRefresh.Begin()", StringComparison.Ordinal);
        int check = method.IndexOf("if (!latestRefresh.IsLatest(ticket))", StringComparison.Ordinal);
        Assert.True(ticket >= 0 && ticket < method.IndexOf("await ", StringComparison.Ordinal));
        Assert.True(check > ticket && check < method.IndexOf("lists = scanned;", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, 10, true, false)]
    [InlineData(1, 10, true, true)]
    [InlineData(10, 10, false, true)]
    [InlineData(11, 10, false, true)]
    public void PlusAndMinus_CanBeUsedOnlyInsideTheLimits(int count, int most, bool canAdd, bool canRemove)
    {
        Assert.Equal(canAdd, ListButtons.CanAdd(count, most));
        Assert.Equal(canRemove, ListButtons.CanRemove(count));
    }

    [Fact]
    public void PlusAndMinus_SayWhyInTheirTooltip_AlsoWhileGreyed()
    {
        string code = AppSource.File("ToolDialog.Slots.cs");

        Assert.Equal("At most 10 notes.", ListButtons.AddTip(10, "notes"));
        Assert.Equal("Take the last one off.", ListButtons.RemoveTip(1));
        Assert.Equal("There is none to take off.", ListButtons.RemoveTip(0));
        Assert.Contains("ToolTipService.SetShowOnDisabled(add, true);", code);
        Assert.Contains("ToolTipService.SetShowOnDisabled(remove, true);", code);
        Assert.Equal(2, Regex.Count(code, @"add\.Click \+= [\s\S]*?ShowLimit\(add, remove, \w+\.Count, \w+(\.Max)?\);[\s\S]*?remove\.Click"));
    }

    public static TheoryData<bool, int> PresetsAtTwoHeights()
    {
        var data = new TheoryData<bool, int>();
        foreach (int height in new[] { 2, 6 })
        {
            data.Add(false, height);
            data.Add(true, height);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(PresetsAtTwoHeights))]
    public void EveryReadyCurve_IsFoundAgain(bool isWhammy, int height)
    {
        var presets = isWhammy ? WhammyTool.Presets : BendGraphPreset.All;
        for (int index = 0; index < presets.Count; index++)
        {
            var editor = new BendGraphEditor(new BendGraph(isWhammy ? -12 : 0, 12));
            editor.SetCurve(presets[index].Points(height));

            Assert.Equal(index, editor.PresetIndexOf(presets));
        }
    }

    [Fact]
    public void ACurveOfOnesOwn_IsNoReadyCurve()
    {
        var editor = new BendGraphEditor(new BendGraph());
        editor.SetCurve([(0, 0), (15, 3), (30, 1), (60, 7)]);

        Assert.Equal(-1, editor.PresetIndexOf(BendGraphPreset.All));
    }

    [Theory]
    [InlineData("Up", true)]
    [InlineData("Down", true)]
    [InlineData("Left", true)]
    [InlineData("Right", true)]
    [InlineData("PageUp", true)]
    [InlineData("Next", true)]
    [InlineData("Home", true)]
    [InlineData("End", true)]
    [InlineData("B", true)]
    [InlineData("Tab", false)]
    [InlineData("Return", false)]
    [InlineData("Escape", false)]
    [InlineData("F4", false)]
    public void KeysThatWouldChooseALine_OpenTheListInstead(string keyName, bool opens) =>
        Assert.Equal(opens, BendGraphEditor.KeyWouldChooseAPreset(keyName));

    [Fact]
    public void TheCurveList_ShowsTheCurve_AndNeverChangesItByScrolling()
    {
        string method = AppSource.Method(AppSource.File("ToolDialog.Graph.cs"), "private (FrameworkElement, Control, Func<string>, Action<string>) MakeCurve(");

        Assert.Contains("presets.SelectedIndex = editor.PresetIndexOf(presetList);", method);
        Assert.Contains("!isShowingPreset && presets.SelectedIndex >= 0", method);
        Assert.Contains("presets.PreviewMouseWheel +=", method);
        Assert.Contains("presets.PreviewKeyDown +=", method);
        Assert.Contains("BendGraphEditor.KeyWouldChooseAPreset(", method);
        Assert.Contains("presets.IsDropDownOpen = true;", method);
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NotAWord();

    private static string Words(string text) => NotAWord().Replace(text, " ").Trim();

    [Fact]
    public void TheNameOfAButton_HoldsItsWords()
    {
        string[] kinds = ["Button", "ToggleButton", "RadioButton", "CheckBox", "RepeatButton"];
        var wrong = new List<string>();
        foreach (var (file, document) in AppSource.XamlFiles())
        {
            foreach (var element in document.Descendants().Where(element => kinds.Contains(element.Name.LocalName)))
            {
                string? name = element.Attribute("AutomationProperties.Name")?.Value;
                string content = element.Attribute("Content")?.Value ?? "";
                bool hasFixedName = name is not null && !name.StartsWith('{');
                if (!hasFixedName)
                {
                    continue;
                }

                bool isBound = content.StartsWith("{Binding", StringComparison.Ordinal);
                bool hasWords = !content.StartsWith('{') && Words(content).Length > 1;
                if (isBound || (hasWords && !Words(name!).Contains(Words(content), StringComparison.OrdinalIgnoreCase)))
                {
                    wrong.Add($"{file}: \"{content}\" is named \"{name}\"");
                }
            }
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public void TheThreeRefusalsOfTheSavedRow_TakeTheGreenLineAway()
    {
        string code = AppSource.File("ToolDialog.Saved.cs");

        Assert.Contains("DoneText.Text = \"\";", AppSource.Method(code, "private void ShowProblem(string text)"));
        Assert.Equal(1, Regex.Count(code, @"ProblemText\.Text = text;"));
        Assert.DoesNotMatch(@"ProblemText\.Text = (?!text;|"""";)", code);
        Assert.Equal(5, Regex.Count(code, @"ShowProblem\((?!string)"));
    }

    [Fact]
    public void ATickBox_GetsItsExplanationLine_LikeEveryOtherSetting()
    {
        string code = AppSource.File("ToolDialog.xaml.cs");
        string method = AppSource.Method(code, "private Row AddRow(ToolField field, string text)");

        Assert.Equal(2, Regex.Count(method, @"AddExplanation\(\w+, \w+, field\);"));
        string explanation = AppSource.Method(code, "private void AddExplanation(");
        Assert.Contains("AutomationProperties.SetHelpText(focus, field.Explanation);", explanation);
        Assert.Contains("FindResource(\"Hint\")", explanation);
    }

    [GeneratedRegex(@"<(TextBox|ComboBox|DataGrid|ListBox|CheckBox|RadioButton)(?![\w.])")]
    private static partial Regex FieldElement();

    [GeneratedRegex(@"\.Focus\(\)|FirstFocus\.|FocusRow\(")]
    private static partial Regex SetsFocus();

    [Fact]
    public void EveryWindowWithAFieldOrAList_PutsTheKeyboardSomewhere()
    {
        var windows = AppSource.XamlFiles()
            .Select(file => file.Name)
            .Where(name => name.EndsWith("Window.xaml", StringComparison.Ordinal))
            .Where(name => FieldElement().IsMatch(AppSource.File(name)))
            .ToList();

        Assert.Contains("TuningWindow.xaml", windows);
        Assert.DoesNotContain(windows, name => !SetsFocus().IsMatch(AppSource.File(name + ".cs")));
    }

    [Fact]
    public void TheOffScaleList_BuildsOnlyTheRowsInView_AndStillFindsTheNextRow()
    {
        string view = AppSource.File("PianoRollView.xaml");
        int start = view.IndexOf("x:Name=\"OffScaleList\"", StringComparison.Ordinal);
        string list = view[start..view.IndexOf("</ItemsControl>", start, StringComparison.Ordinal)];

        Assert.Contains("VirtualizingPanel.IsVirtualizing=\"True\"", list);
        Assert.Contains("MaxHeight=\"260\"", list);
        Assert.Contains("<VirtualizingStackPanel />", list);
        Assert.Contains("<ScrollViewer CanContentScroll=\"True\" Focusable=\"False\" IsTabStop=\"False\"", list);
        Assert.Contains("BringIndexIntoViewPublic(place)", AppSource.File("RowFocus.cs"));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void TheGetStartedList_ShowsOverAnEmptyTable_WhenNothingRunsOrIsWatched(bool isTableEmpty, bool isBusy, bool isClosed, bool shows)
    {
        var settings = new WizardSettings();
        if (isClosed)
        {
            GetStartedList.Close(settings);
        }

        Assert.Equal(shows, GetStartedList.ShowsInTable(settings, isTableEmpty, isBusy));
    }

    [Fact]
    public void ThePanelOfTheList_FollowsThatRule_NotTheTextAboveIt()
    {
        string window = AppSource.File("MainWindow.xaml");
        string start = AppSource.File("ViewModels", "MainViewModel.GetStarted.cs");

        Assert.Contains("<StackPanel Visibility=\"{Binding ShowsGetStartedInTable, Converter={StaticResource ShowWhenTrue}}\">", window);
        Assert.Contains("GetStartedList.ShowsInTable(Settings.CurrentSettings, Results.Count == 0, !IsIdle)", start);
        Assert.Contains("if (!ShowsGetStartedInTable && !noticeAlreadyShown)", start);
        Assert.Contains("nameof(ShowsGetStartedInTable)", AppSource.File("ViewModels", "MainViewModel.Watch.cs"));
    }

    [Theory]
    [InlineData(AudioStepState.Done, "Reading the sound, done")]
    [InlineData(AudioStepState.Waiting, "Reading the sound, waiting")]
    [InlineData(AudioStepState.Working, "Reading the sound")]
    public void TheNameOfAStep_SaysItsState_AndNothingThatIsReadBesideIt(AudioStepState state, string spoken)
    {
        string time = state == AudioStepState.Working ? "working" : "1 s";

        Assert.Equal(spoken, new StepRow("Reading the sound", state, time, "38 s of sound").Spoken);
    }

    [Fact]
    public void TheStepsName_IsOnATextAScreenReaderFinds()
    {
        string view = AppSource.File("AudioView.xaml");

        Assert.Contains("<TextBlock x:Name=\"StepName\" Text=\"{Binding Name}\" AutomationProperties.Name=\"{Binding Spoken}\"", view);
        Assert.Single(Regex.Matches(view, @"\{Binding Spoken\}"));
    }

    [Fact]
    public void TheFingeringWindowAndTheShowSetting_SayWhichStaffDrawsAMark()
    {
        Assert.Contains("Finger numbers are drawn on the standard staff only: with Tab only they stay in the file but are not drawn.", FingeringTool.Fields[0].Explanation);
        Assert.Contains("Palm mute and harmonic names need the tab; finger numbers, accent, heavy accent, staccato and tenuto need the standard staff.", AppSource.File("SettingsPage.xaml"));
    }
}

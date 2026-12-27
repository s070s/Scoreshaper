using System.Text.RegularExpressions;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The lines of the windows that stay open: what was done, and a refusal that goes when its cause goes. The App cannot be run here, so its files are read.</summary>
public class OpenWindowLinesTests
{
    [Theory]
    [InlineData("PartsWindow")]
    [InlineData("MyScalesWindow")]
    [InlineData("TempoChangesWindow")]
    [InlineData("ChordLibraryWindow")]
    [InlineData("TuningWindow")]
    [InlineData("KitMapWindow")]
    [InlineData("ToolDialog")]
    [InlineData("PresetNameWindow")]
    public void AWindowThatStaysOpen_HasADoneLineWithoutAFixedName(string window)
    {
        string line = Regex.Match(AppSource.File(window + ".xaml"), "<TextBlock [^>]*x:Name=\"DoneText\"[^>]*>").Value;

        Assert.Contains("Style=\"{StaticResource DoneText}\"", line);
        Assert.DoesNotContain("AutomationProperties.Name", line);
    }

    [Fact]
    public void TheDoneLine_IsAnnouncedAndHiddenWhileEmpty()
    {
        string styles = AppSource.File("App.xaml");
        int start = styles.IndexOf("x:Key=\"DoneText\"", StringComparison.Ordinal);
        Assert.True(start >= 0);
        string style = styles[start..styles.IndexOf("</Style>", start, StringComparison.Ordinal)];

        Assert.Contains("app:LiveText.Announces\" Value=\"True\"", style);
        Assert.Contains("<Trigger Property=\"Text\" Value=\"\">", style);
    }

    [Theory]
    [InlineData("PartsWindow.xaml.cs", "Made the part ")]
    [InlineData("PartsWindow.xaml.cs", "Renamed the part to ")]
    [InlineData("PartsWindow.xaml.cs", "Deleted the part ")]
    [InlineData("MyScalesWindow.xaml.cs", "Saved the scale ")]
    [InlineData("TuningWindow.xaml.cs", "Saved the tuning ")]
    [InlineData("KitMapWindow.xaml.cs", "Saved the kit ")]
    [InlineData("TempoChangesWindow.xaml.cs", "ShowDone(result.Message);")]
    [InlineData("ChordLibraryWindow.xaml.cs", "ShowDone(result.Message);")]
    [InlineData("PresetNameWindow.xaml.cs", "Renamed the preset to ")]
    [InlineData("PresetNameWindow.xaml.cs", "Deleted the preset ")]
    public void WhatWasDone_IsSaid(string file, string words) => Assert.Contains(words, AppSource.File(file));

    [Theory]
    [InlineData("TempoChangesWindow.xaml.cs", "private void OnRowPicked(", "ShowProblem(\"\");")]
    [InlineData("KitMapWindow.xaml.cs", "private void OnPicked(", "ShowProblem(state.Problem)")]
    [InlineData("AddTrackWindow.xaml.cs", "private void OnSoundChanged(", "ProblemText.Text = \"\";")]
    [InlineData("AddTrackWindow.xaml.cs", "private void OnNameChanged(", "ProblemText.Text = \"\";")]
    [InlineData("NewSongWindow.xaml.cs", "private void OnTempoChanged(", "ProblemText.Text = \"\";")]
    [InlineData("ChordBoxWindow.xaml.cs", "private void OnNameChanged(", "ProblemText.Text = \"\";")]
    [InlineData("ChordBoxWindow.xaml.cs", "private void OnFirstFretTyped(", "ProblemText.Text = \"\";")]
    [InlineData("MyScalesWindow.xaml.cs", "private void OnNameChanged(", "ShowProblem(\"\")")]
    public void ARedLine_GoesWhenWhatItSpeaksOfChanges(string file, string method, string words)
    {
        string code = AppSource.File(file);
        int start = code.IndexOf(method, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{method} is not in {file}.");

        // A method of one line ends with its semicolon, a longer one with its brace.
        string firstLine = code[start..code.IndexOf('\n', start)];
        string body = firstLine.Contains("=>", StringComparison.Ordinal) ? firstLine : AppSource.Method(code, method);

        Assert.Contains(words, body);
    }

    [Theory]
    [InlineData("TempoChangesWindow.xaml", "TextChanged=\"OnTempoChanged\"")]
    [InlineData("KitMapWindow.xaml", "SelectionChanged=\"OnPicked\"")]
    [InlineData("NewSongWindow.xaml", "TextChanged=\"OnTempoChanged\"")]
    [InlineData("ChordBoxWindow.xaml", "TextChanged=\"OnFirstFretTyped\"")]
    [InlineData("MyScalesWindow.xaml", "TextChanged=\"OnNameChanged\"")]
    [InlineData("ChordBoxWindow.xaml.cs", "BoxGrid.Changed += () => ProblemText.Text = \"\";")]
    [InlineData("ToolDialog.Saved.cs", "savedNames.SelectionChanged += (sender, eventArgs) => ClearLines();")]
    [InlineData("PresetNameWindow.xaml.cs", "NameBox.TextChanged += (sender, eventArgs) => ShowProblem(\"\");")]
    [InlineData("ExportWindow.xaml.cs", "PartList.AddHandler(ButtonBase.ClickEvent, clicked);")]
    [InlineData("ExportWindow.xaml.cs", "RangePanel.AddHandler(ButtonBase.ClickEvent, clicked);")]
    [InlineData("ExportWindow.xaml.cs", "RangePanel.AddHandler(TextBoxBase.TextChangedEvent, typed);")]
    [InlineData("ExportWindow.xaml.cs", "FolderBox.TextChanged += typed;")]
    [InlineData("AudioExportWindow.xaml.cs", "ChoicePanel.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,")]
    [InlineData("DialogWindow.xaml.cs", "InputBox.TextChanged += (sender, eventArgs) => ProblemText.Visibility = Visibility.Collapsed;")]
    [InlineData("SongCheckWindow.xaml", "Margin=\"0,0,0,6\" app:LiveText.Announces=\"True\"")]
    public void TheWindow_IsWiredToTheChange(string file, string words) => Assert.Contains(words, AppSource.File(file));

    [Theory]
    [InlineData("ScaleFinderWindow.xaml.cs", "FitList")]
    [InlineData("ChordLibraryWindow.xaml.cs", "FingeringList")]
    public void Enter_TakesTheLineThatHasTheKeyboard(string file, string list) =>
        Assert.Contains($"(eventArgs.OriginalSource is ListBoxItem line ? line.DataContext : {list}.SelectedItem)", AppSource.File(file));

    [Fact]
    public void TheTempoChangesWindow_OpensOnTheRowOfTheCursor() =>
        Assert.Contains("ShowRows(state.StartRow);", AppSource.File("TempoChangesWindow.xaml.cs"));

    [Fact]
    public void ARenamedTemplate_IsRememberedAlsoAfterCancel()
    {
        Assert.Contains("lastTemplate = isCreated ? window.TemplateName : window.LastTemplate;", AppSource.File("Dialogs.cs"));
        string newSong = AppSource.File("ViewModels", "EditorViewModel.cs");
        int ask = newSong.IndexOf("Dialogs.AskNewSong(", StringComparison.Ordinal);
        int save = newSong.IndexOf("editorSettings().NewSongTemplate = template;", StringComparison.Ordinal);
        int created = newSong.IndexOf("if (result is not null)", ask, StringComparison.Ordinal);
        Assert.InRange(save, ask, created);
    }
}

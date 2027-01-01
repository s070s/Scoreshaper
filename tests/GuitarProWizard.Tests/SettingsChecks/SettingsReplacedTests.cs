using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>After "Reset all settings" every part that holds something of the settings shows it again (R1-C13-008, R3-D10-002, R1-C17-017).</summary>
public class SettingsReplacedTests
{
    [Fact]
    public void AReset_TellsEveryPart_BeforeTheSettingsAreSaved()
    {
        string reset = AppSource.Method(AppSource.File("ViewModels", "MainViewModel.SettingsFile.cs"), "private void ResetAllSettings()");

        int told = reset.IndexOf("ShowReplacedSettings();", StringComparison.Ordinal);
        Assert.True(told > reset.IndexOf("Settings.Load(fresh);", StringComparison.Ordinal));
        Assert.True(told < reset.IndexOf("SaveLastSettings();", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("LoadGetStartedRows();")]
    [InlineData("OnPropertyChanged(nameof(ShowGetStarted));")]
    [InlineData("OnPropertyChanged(nameof(ShowsGetStartedInTable));")]
    [InlineData("OnPropertyChanged(nameof(ShowDragHint));")]
    [InlineData("OnPropertyChanged(nameof(ShowDragTip));")]
    [InlineData("OnPropertyChanged(nameof(ShowEditorTip));")]
    [InlineData("OnPropertyChanged(nameof(ShowAudioTip));")]
    [InlineData("Midi.ShowChoice();")]
    [InlineData("SoundPage.ShowChoice();")]
    [InlineData("Editor.SettingsReplaced();")]
    public void TheStartPageTheTipsTheMidiPageAndTheEditor_AreAmongThem(string call)
    {
        string source = AppSource.File("ViewModels", "MainViewModel.GetStarted.cs");

        Assert.Contains(call, AppSource.Method(source, "private void ShowReplacedSettings()"));
    }

    [Theory]
    [InlineData("toolRunner.ShowsChange = editorSettings().ToolShowsChange;")]
    [InlineData("PianoRoll.Show(ShowsRoll);")]
    [InlineData("screen.IsScoreHidden = !ShowsScore;")]
    [InlineData("ShowSavedView();")]
    [InlineData("ApplyPlaySettings();")]
    [InlineData("Redraw();")]
    [InlineData("OnPropertyChanged(string.Empty);")]
    public void TheEditor_ReadsItsViewAndPlayChoicesAgain(string call)
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains(call, AppSource.Method(source, "public void SettingsReplaced()"));
    }

    /// <summary>A view choice that a song is shown with; a new one belongs in ShowSavedView, which a reset runs again.</summary>
    [Theory]
    [InlineData("UsesLineLayout")]
    [InlineData("ZoomPercent")]
    [InlineData("FitsWidth")]
    [InlineData("HideEmptyStaves")]
    [InlineData("ColourVoices")]
    [InlineData("EditOneVoice")]
    [InlineData("HideEmptyRests")]
    [InlineData("MultiBarRests")]
    [InlineData("ConcertPitch")]
    public void EveryViewChoice_IsHandedToTheOpenSong(string choice)
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("settings." + choice, AppSource.Method(source, "private void ShowSavedView()"));
    }
}

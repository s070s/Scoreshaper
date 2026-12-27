using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Help;

/// <summary>Faults nobody expected: what the box says, the song marked as not saved, the choices that stay on and the windows' owner.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class UnexpectedProblemTests
{
    private const string LookSentence = "Look at the song in the Editor before you save it: your last step may be done or not.";

    [Fact]
    public void TheBox_SaysThatTheFilesWereNotChanged_AndAsksToLookAtAnOpenSong()
    {
        Assert.Equal("Your song files were not changed.", ProblemTexts.FilesUnchanged);
        Assert.Equal("Your song files were not changed, and the app is still open.", ProblemTexts.WhileRunning(isSongOpen: false));
        Assert.Equal($"Your song files were not changed, and the app is still open. {LookSentence}", ProblemTexts.WhileRunning(isSongOpen: true));
    }

    [Fact]
    public void TheThreeBoxes_UseTheSentence_AndTheOneOfLastTimeDoesNotSayStillOpen()
    {
        string dialogs = AppSource.File("Dialogs.cs");

        Assert.Contains("StillRunningText() + \" If it happens again", AppSource.Method(dialogs, "public static void ShowUnexpectedProblem("));
        string lastTime = AppSource.Method(dialogs, "public static void ShowClosedLastTime(");
        Assert.Contains("ProblemTexts.FilesUnchanged", lastTime);
        Assert.DoesNotContain("still open", lastTime);
        Assert.Contains("hit a problem. {Dialogs.StillRunningText()}", AppSource.File("App.xaml.cs"));
        Assert.DoesNotContain("Nothing in your songs was changed", dialogs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStepThatThrows_LeavesTheSongNotSaved_AndRaisesNoChange(bool throwsAtUndo)
    {
        Score score = TestSongs.FromBarFrets(3);
        var history = new EditHistory(score);
        var command = new ThrowingCommand { ThrowsAtUndo = throwsAtUndo };
        if (throwsAtUndo)
        {
            history.Do(command);
            history.MarkSaved();
        }

        int changes = 0;
        history.Changed += () => changes++;

        Action step = throwsAtUndo ? () => history.Undo() : () => history.Do(command);
        Assert.Throws<InvalidOperationException>(step);

        Assert.True(history.IsModified);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void FileWindows_AreTiedToTheWindowInFront()
    {
        string dialogs = AppSource.File("Dialogs.cs");

        Assert.DoesNotContain("ShowDialog(Application.Current.MainWindow)", dialogs);
        Assert.Contains("CurrentOwner() is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()", dialogs);
    }

    [Fact]
    public void TheShell_PassesOnEveryError_AndUndoSaysItsSentenceForEveryOne()
    {
        Assert.Contains("catch (Exception error)\n            {\n                // Nothing else", AppSource.File("RecycleBinShell.cs"));
        string undo = AppSource.Method(AppSource.File("ViewModels", "MainViewModel.Run.cs"), "private async Task UndoDeleteAsync(");
        Assert.Contains("catch (Exception error)\n", undo);
    }

    [Fact]
    public void RowsOfChoices_PutTheLastChoiceBack()
    {
        Assert.Contains("list.SelectedItem = eventArgs.RemovedItems[0];", AppSource.File("KeepOneChosen.cs"));
        Assert.Contains("Property=\"app:KeepOneChosen.IsOn\" Value=\"True\"", AppSource.File("App.xaml"));
        string page = AppSource.File("SettingsPage.xaml");
        Assert.Contains("AutomationProperties.Name=\"Settings pages\" app:KeepOneChosen.IsOn=\"True\"", page);
        Assert.Contains("AutomationProperties.Name=\"Remove\" app:KeepOneChosen.IsOn=\"True\"", page);
    }

    [Fact]
    public void ASavedChoiceThatNoChoiceHas_LoadsTheDefault()
    {
        using var temp = new TempFolder("unknown-choices");
        var settings = new WizardSettings();
        settings.Look.Theme = (LookTheme)(-1);
        settings.Look.MainColour = (LookColour)(-1);
        settings.Look.Motion = (LookMotion)9;
        settings.Sound.Engine = (SoundEngine)(-1);
        settings.Sound.BankPath = @"D:\Banks\big.sf2";
        new SettingsStore(temp.Path).SaveLast(settings);

        WizardSettings loaded = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(LookTheme.Windows, loaded.Look.Theme);
        Assert.Equal(LookColour.ScoreShaperBlue, loaded.Look.MainColour);
        Assert.Equal(LookMotion.FollowWindows, loaded.Look.Motion);
        Assert.Equal(SoundEngine.ScoreShaper, loaded.Sound.Engine);
        Assert.Equal(@"D:\Banks\big.sf2", loaded.Sound.BankPath);
    }

    private sealed class ThrowingCommand : IEditCommand
    {
        public bool ThrowsAtUndo { get; init; }

        public string Description => "Fail";

        public EditResult Apply(Score score) => ThrowsAtUndo ? EditResult.Done([]) : throw new InvalidOperationException("half-way");

        public void Undo(Score score) => throw new InvalidOperationException("half-way");
    }
}

using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Windows restarts and nobody answers the Save question: the settings are saved and a backup copy is on its way before it.</summary>
public sealed class LeaveAtSessionEndTests
{
    [Theory]
    [InlineData(true, true, true, "copy,question")]
    [InlineData(true, true, false, "question")]
    [InlineData(true, false, true, "question")]
    [InlineData(false, true, true, "question")]
    public void WhenWindowsEnds_ADueCopyStartsBeforeTheQuestion(bool isWindowsEnding, bool hasUnsavedChanges, bool changedSinceBackup, string expected)
    {
        var steps = new List<string>();

        bool mayLeave = EditorBackups.AskWithCopyFirst(isWindowsEnding, demoEdition: false, hasUnsavedChanges, changedSinceBackup,
            () => steps.Add("copy"),
            () =>
            {
                steps.Add("question");
                return false;
            });

        Assert.False(mayLeave);
        Assert.Equal(expected, string.Join(",", steps));
    }

    [Fact]
    public void TheApp_SavesTheSettingsFirst_AndMakesTheCopyBesideTheWindow()
    {
        string ending = AppSource.Method(AppSource.File("MainWindow.xaml.cs"), "private void OnSessionEnding(");
        string backups = AppSource.File("ViewModels", "EditorViewModel.Backups.cs");
        string copy = AppSource.Method(backups, "private void StartBackupBesideTheQuestion()");

        int saved = ending.IndexOf("viewModel.SaveLastSettings();", StringComparison.Ordinal);
        Assert.True(saved >= 0 && saved < ending.IndexOf("viewModel.Editor.ConfirmLeaveAtSessionEnd()", StringComparison.Ordinal));
        Assert.True(ending.LastIndexOf("viewModel.SaveLastSettings();", StringComparison.Ordinal) > saved);
        Assert.Contains("_ = MakeBackup(screen, CurrentBackupInfo, backupRound);", copy);
        Assert.Contains("EditorBackups.AskWithCopyFirst(", backups);
        Assert.Contains("AskWithCopyFirst(() => SaveFlow().ConfirmLeave(", AppSource.File("ViewModels", "EditorViewModel.cs"));
    }
}

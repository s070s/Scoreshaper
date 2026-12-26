namespace GuitarProWizard.Tests.Editing;

/// <summary>A new "Minutes between backups" reaches the running timer at once; the App is pinned by its source.</summary>
public class BackupIntervalTests
{
    [Fact]
    public void TheWindowTellsTheEditorWhenTheMinutesChange_AlsoAfterResetAllSettings()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("viewModel.Settings.PropertyChanged += OnBackupMinutesChanged;", window);
        // Reset all settings loads new settings, which is told with an empty name.
        Assert.Contains("eventArgs.PropertyName is \"\" or nameof(SettingsViewModel.BackupMinutes)", window);
        Assert.Contains("viewModel.Editor.ApplyBackupInterval();", window);
        Assert.Contains("OnPropertyChanged(string.Empty);", AppSource.File("ViewModels", "SettingsViewModel.cs"));
    }

    [Fact]
    public void TheEditorSetsTheRunningTimersInterval_OnlyForAnotherNumberOfMinutes()
    {
        string backups = AppSource.File("ViewModels", "EditorViewModel.Backups.cs");

        Assert.Contains("public void ApplyBackupInterval()", backups);
        Assert.Contains("if (!backupTimer.IsEnabled || minutes == timedMinutes)", backups);
    }
}

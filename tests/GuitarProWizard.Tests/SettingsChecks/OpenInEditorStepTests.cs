using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The Get started step "Open a part in the Editor" ticks when the part is in the Editor, not when the command starts (R7-H19-004).</summary>
public class OpenInEditorStepTests
{
    [Fact]
    public void TheStep_IsTickedByTheActionOfAPartRow_WhichRunsAfterTheOpening()
    {
        string command = AppSource.Method(AppSource.File("ViewModels", "MainViewModel.RowMenu.cs"), "private void OpenInEditor()");

        Assert.Contains("bool opensPart = !OpensOriginalSong();", command);
        Assert.Contains("OpenSongInEditorArea(path, opensPart ? () => MarkStarted(GetStartedStep.OpenInEditor) : null);", command);
        Assert.Single(command.Split("MarkStarted(").Skip(1));
    }

    [Fact]
    public void TheAction_RunsOnlyWithThatSongOpen_SoNotAfterCancelOrAFileThatCannotBeRead()
    {
        string area = AppSource.File("ViewModels", "MainViewModel.FrontPage.cs");
        Assert.Contains("Editor.OpenPathThen(path, whenShown);", AppSource.Method(area, "private void OpenSongInEditorArea(string path, Action? whenShown)"));

        string backups = AppSource.File("ViewModels", "EditorViewModel.Backups.cs");
        string open = AppSource.Method(backups, "public void OpenPathThen(");
        Assert.Contains("OpenPath(path, () =>", open);
        Assert.Contains("if (IsOpenSong(path))", open);
    }
}

using System.Text.RegularExpressions;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A value still being typed in the side panel is taken in before the song is written anywhere (SS-QB-C14-B26).</summary>
public class CommitBeforeWriteTests
{
    [Theory]
    [InlineData("Export", "private void OpenExport(")]
    [InlineData("Export", "private void ExportTextTab(")]
    [InlineData("Export", "private void ExportMusicXml(")]
    [InlineData("Export", "private void ExportAudio(")]
    [InlineData("Export", "private void SaveAsTemplate(")]
    [InlineData("Export", "private void CopyTextTab(")]
    [InlineData("Print", "private void OpenPrint(")]
    public void TheAction_TakesInWhatIsTyped_BeforeItReadsTheSong(string part, string declaration)
    {
        string method = AppSource.Method(AppSource.File("ViewModels", $"EditorViewModel.{part}.cs"), declaration);

        int commit = method.IndexOf("SongReadyToWrite()", StringComparison.Ordinal);
        Assert.True(commit >= 0, "the action asks for the song ready to be written");
        // The song is read as current.Something, or handed on as an argument (audio).
        var read = Regex.Match(method, @"\bcurrent[.,]");
        Assert.True(read.Success && commit < read.Index, "the song is read after that");
    }

    [Fact]
    public void TheHelper_Commits_AndSaveUsesItToo()
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("private void TakeTypedValue() => CommitPendingInput?.Invoke();", viewModel);
        Assert.Contains("TakeTypedValue();", AppSource.Method(viewModel, "private EditorScreen? SongReadyToWrite("));
        // EditorSaveFlow asks this before every save (EditorSaveFlowTests).
        Assert.Contains("public bool SongIsReady() => editor.screen is not null && editor.openSong is not null && editor.SongReadyToWrite() is not null;", viewModel);
    }
}

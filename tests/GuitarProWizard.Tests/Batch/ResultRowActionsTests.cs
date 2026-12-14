using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The right-click menu of a result row (which file it uses, when it is greyed) and the rules of the drag hint line and tip.</summary>
public sealed class ResultRowActionsTests : IDisposable
{
    private readonly TempFolder temp = new("rowmenu");

    public void Dispose() => temp.Dispose();

    private string Touch(string name)
    {
        string path = Path.Combine(temp.Path, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    [Fact]
    public void SongFile_ExistingOriginal_IsThatFile()
    {
        string original = Touch("song.gp");

        Assert.Equal(original, ResultRowActions.SongFile(original));
    }

    [Fact]
    public void SongFile_MissingOrEmptyPath_IsNull()
    {
        Assert.Null(ResultRowActions.SongFile(Path.Combine(temp.Path, "gone.gp")));
        Assert.Null(ResultRowActions.SongFile(""));
    }

    [Fact]
    public void HasFile_WrittenPartWithAMusicFile_IsTrue() =>
        Assert.True(ResultRowActions.HasFile(FileStatus.Success, ["a.gp", "a.pdf"]));

    [Theory]
    [InlineData(FileStatus.Failed)]
    [InlineData(FileStatus.Skipped)]
    [InlineData(FileStatus.Cancelled)]
    [InlineData(FileStatus.Pending)]
    public void HasFile_RowWithoutAWrittenFile_IsFalse(FileStatus status) =>
        Assert.False(ResultRowActions.HasFile(status, ["a.gp"]));

    [Fact]
    public void HasFile_OnlyASheet_IsFalse() =>
        Assert.False(ResultRowActions.HasFile(FileStatus.Success, ["a.pdf"]));

    [Fact]
    public void TargetFile_GuitarProAndMidi_ChoosesGuitarPro()
    {
        string midi = Touch("part.mid");
        string guitarPro = Touch("part.gp");

        Assert.Equal(guitarPro, ResultRowActions.TargetFile([midi, guitarPro]));
    }

    [Fact]
    public void TargetFile_OnlyMidi_ChoosesMidi()
    {
        string midi = Touch("part.mid");

        Assert.Equal(midi, ResultRowActions.TargetFile([midi]));
    }

    [Fact]
    public void TargetFile_FullSpeedBeforeAPracticeSpeed()
    {
        string slow = Touch("part (70%).gp");
        string full = Touch("part (100%).gp");

        Assert.Equal(full, ResultRowActions.TargetFile([slow, full]));
    }

    [Fact]
    public void TargetFile_FileGoneFromTheDisk_IsNull() =>
        Assert.Null(ResultRowActions.TargetFile([Path.Combine(temp.Path, "gone.gp")]));

    [Fact]
    public void TargetFile_NoFiles_IsNull() =>
        Assert.Null(ResultRowActions.TargetFile([]));

    [Fact]
    public void HintLine_StaysUntilTheFirstDrag_AndStaysGoneAfterARestart()
    {
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        Assert.True(DragHints.ShowHintLine(settings));

        settings.MarkTipSeen(DragHints.DraggedOnceName);
        store.SaveLast(settings);

        Assert.False(DragHints.ShowHintLine(store.LoadLast()));
    }

    [Fact]
    public void Tip_NeedsAFinishedRunWithParts()
    {
        var settings = new WizardSettings();

        Assert.False(DragHints.ShowTip(settings, hasFinishedRunWithParts: false));
        Assert.True(DragHints.ShowTip(settings, hasFinishedRunWithParts: true));
    }

    [Fact]
    public void Tip_ShowsOnce_GotItKeepsItGoneAfterARestart()
    {
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        settings.MarkTipSeen(DragHints.TipName);
        store.SaveLast(settings);

        Assert.False(DragHints.ShowTip(store.LoadLast(), hasFinishedRunWithParts: true));
    }

    [Fact]
    public void Tip_AfterTheFirstDrag_IsNotNeeded()
    {
        var settings = new WizardSettings();
        settings.MarkTipSeen(DragHints.DraggedOnceName);

        Assert.False(DragHints.ShowTip(settings, hasFinishedRunWithParts: true));
    }
}

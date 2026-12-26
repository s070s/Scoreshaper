using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Playback;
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

    private static PartFiles Part(FileStatus status, params string[] outputs) => new(status, outputs);

    [Theory]
    [InlineData(FileStatus.Failed)]
    [InlineData(FileStatus.Skipped)]
    [InlineData(FileStatus.Pending)]
    [InlineData(FileStatus.Cancelled)]
    public void SongRow_WithoutAWrittenPart_OpensTheOriginal(FileStatus status)
    {
        string original = Touch("song.gp");

        Assert.True(ResultRowActions.CanOpenSongRow([], original));
        Assert.False(ResultRowActions.SongRowOpensItsPart([Part(status, "a.gp")]));
        Assert.True(ResultRowActions.CanOpenSongRow([Part(status, "a.gp")], original));
        Assert.False(ResultRowActions.HasFile(status, []));
    }

    [Fact]
    public void SongRow_OfACatalogueRun_OpensTheOriginal_ButShowsNoFolder()
    {
        Assert.True(ResultRowActions.CanOpenSongRow([], Touch("song.gp")));
        Assert.False(ResultRowActions.HasFile(FileStatus.Success, []));
    }

    [Fact]
    public void SongRow_WithoutItsOriginalAndWithoutAWrittenPart_OpensNothing() =>
        Assert.False(ResultRowActions.CanOpenSongRow([], Path.Combine(temp.Path, "gone.gp")));

    [Fact]
    public void SongRow_WithOneWrittenPart_OpensThatPart_AlsoWhenTheOriginalIsGone()
    {
        PartFiles[] parts = [Part(FileStatus.Success, "a.gp")];

        Assert.True(ResultRowActions.SongRowOpensItsPart(parts));
        Assert.True(ResultRowActions.CanOpenSongRow(parts, ""));
    }

    [Fact]
    public void SongRow_WithSeveralParts_OpensTheOriginal_AndTheMenuSaysSo()
    {
        Assert.False(ResultRowActions.SongRowOpensItsPart([Part(FileStatus.Success, "a.gp"), Part(FileStatus.Success, "b.gp")]));
        Assert.Equal("Open the original song in the Editor", ResultRowActions.EditorMenuText(2));
        Assert.Equal("Open the original song with your default program", ResultRowActions.DefaultProgramMenuText(2));
        Assert.Equal("Open in the Editor", ResultRowActions.EditorMenuText(1));
        Assert.Equal("Open with your default program", ResultRowActions.DefaultProgramMenuText(0));
    }

    [Theory]
    [InlineData("part.musicxml")]
    [InlineData("part.txt")]
    public void ARowWithOnlyMusicXmlOrTextTab_HasAFile(string name)
    {
        string written = Touch(name);

        Assert.True(ResultRowActions.HasFile(FileStatus.Success, [written]));
        Assert.Equal(written, ResultRowActions.TargetFile([written]));
        // No drag handle: ResultRow.CanDrag asks this.
        Assert.NotEqual("", PartPlayback.WhyNotPlayable(FileStatus.Success, [written]));
    }

    [Fact]
    public void TargetFile_FullSpeedMusicXml_BeforeAPracticeSpeed()
    {
        string slow = Touch("part (70%).musicxml");
        string full = Touch("part (100%).musicxml");

        Assert.Equal(full, ResultRowActions.TargetFile([slow, full]));
    }
}

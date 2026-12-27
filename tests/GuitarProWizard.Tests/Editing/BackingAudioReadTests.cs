using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What the Editor does while the audio file of a song is read: it starts nothing by itself, keeps the start and says what goes on.</summary>
public sealed class BackingAudioReadTests
{
    private const string File = "C:\\MUSIC\\band.mp3";

    private static readonly BackingAudioRead Added = new(File, 1.5, IsNew: true);

    private static readonly BackingAudioRead Again = new(File, 1.5, IsNew: false);

    private static readonly string Reading = BackingAudioText.Reading("band.mp3");

    [Fact]
    public void AFileThatIsReadAgain_DoesNotStartThePlayingSongAgain_ANewOneDoes()
    {
        Assert.False(Again.RestartsSong);
        Assert.True(Added.RestartsSong);
    }

    [Fact]
    public void ANewFileTakesTheTimeTyped_AFileReadAgainKeepsThePresentOne()
    {
        var changedMeanwhile = new BackingAudioEntry(File, 4);

        Assert.Equal(1.5, Added.StartToUse(changedMeanwhile));
        Assert.Equal(4, Again.StartToUse(changedMeanwhile));
        Assert.Equal(1.5, Again.StartToUse(null));
        Assert.Equal(1.5, Again.StartToUse(new BackingAudioEntry("C:\\MUSIC\\other.mp3", 4)));
    }

    [Fact]
    public void Play_SaysWhatIsRead_OnlyWhileTheAudioIsNotReady()
    {
        Assert.Equal("", BackingAudioRead.SentenceAtPlay(null, isReady: false));
        Assert.Equal(BackingAudioText.StillReading, BackingAudioRead.SentenceAtPlay(Again, isReady: false));
        Assert.Equal(Reading, BackingAudioRead.SentenceAtPlay(Added, isReady: false));
        Assert.Equal("", BackingAudioRead.SentenceAtPlay(Again, isReady: true));
    }

    [Fact]
    public void TheReadingLineOfAnOpenedSong_CoversNoOtherSentence_AndGoesWhenTheReadingIsDone()
    {
        Assert.Equal(Reading, Again.LineAtStart(""));
        Assert.Null(Again.LineAtStart("The song was opened with a change."));
        Assert.Equal(Reading, Added.LineAtStart("Something else."));
        Assert.Equal("", Again.LineAfter(Reading));
        Assert.Equal("Saved.", Again.LineAfter("Saved."));
    }

    [Fact]
    public void ASongSavedUnderANewName_KeepsTheRememberedFileThatIsStillRead()
    {
        var present = new BackingAudioEntry("C:\\MUSIC\\other.mp3", 2);

        Assert.Equal(new BackingAudioEntry(File, 1.5), BackingAudioRead.EntryToKeep(null, Again));
        Assert.Null(BackingAudioRead.EntryToKeep(null, Added));
        Assert.Null(BackingAudioRead.EntryToKeep(null, null));
        Assert.Equal(present, BackingAudioRead.EntryToKeep(present, Added));
    }

    [Fact]
    public void AfterANewFileThatCannotBeRead_TheRememberedOneIsReadOnceMore()
    {
        var remembered = new BackingAudioEntry("C:\\MUSIC\\old.mp3", 2);

        Assert.Equal(new BackingAudioRead(remembered.Path, 2, IsNew: false), Added.AfterFailure(null, remembered, _ => true));
        Assert.Null(Added.AfterFailure(remembered, remembered, _ => true));
        Assert.Null(Again.AfterFailure(null, remembered, _ => true));
        Assert.Null(Added.AfterFailure(null, null, _ => true));
        Assert.Null(Added.AfterFailure(null, remembered, _ => false));
    }

    [Theory]
    [InlineData(false, false, 75)]
    [InlineData(true, true, 75)]
    [InlineData(true, false, 100)]
    public void APlayStartedWithoutTheAudio_KeepsItsSpeedUntilItEnds(bool hasAudio, bool startedBefore, int shown)
    {
        Assert.Equal(shown, BackingAudioRead.ShownSpeed(hasAudio, startedBefore, 75));
    }

    private static string Method(string file, string declaration) => AppSource.Method(AppSource.File("ViewModels", file), declaration);

    [Fact]
    public void TheEditor_AsksTheseRules()
    {
        const string audio = "EditorViewModel.BackingAudio.cs";
        string used = Method(audio, "private void UseBackingAudio(");
        string prepared = Method(audio, "private Action? PrepareBackingAudio(");

        Assert.Contains("if (read.RestartsSong)", used, StringComparison.Ordinal);
        Assert.Contains("read.StartToUse(backingEntry)", used, StringComparison.Ordinal);
        Assert.Contains("BackingAudioRead.SentenceAtPlay(backingRead", prepared, StringComparison.Ordinal);
        Assert.Contains("if (backingRead is null)", prepared, StringComparison.Ordinal);
        Assert.Contains("BackingAudioRead.EntryToKeep(backingEntry, backingRead)", Method(audio, "private void KeepBackingAudioFor("), StringComparison.Ordinal);
        Assert.Contains("read.AfterFailure(", Method(audio, "private async Task LoadBackingAudioAsync("), StringComparison.Ordinal);
        Assert.Contains("backingRead = null;", Method(audio, "private void ForgetBackingAudio("), StringComparison.Ordinal);
        Assert.Contains("playStartedBeforeAudio = false;", Method("EditorViewModel.cs", "private void ShowPlayState("), StringComparison.Ordinal);
        Assert.Contains("playStartedBeforeAudio = startAudio is null && !HasBackingAudio;", Method("EditorViewModel.cs", "private void Play("), StringComparison.Ordinal);
    }
}

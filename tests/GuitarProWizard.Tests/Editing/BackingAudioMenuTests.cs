using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Play menu's Add audio file… line (SS-ED4-AUDIO-READ): in the Play menu, five words at most, a window follows, no key, on with a song open (also in the Demo) and off without one.</summary>
public sealed class BackingAudioMenuTests
{
    private const int MostWords = 5;
    private const int MostLines = 24;

    private static readonly EditorMenuState Ready = new(true, true, true, true, true, true, true, true, true);

    private static MenuBarMenu Play() => EditorMenuBar.Menus.Single(menu => menu.Title == "Play");

    private static MenuBarItem Line() => Play().Lines.Single(item => item.Setting == MenuSetting.BackingAudio);

    [Fact]
    public void PlayMenu_HasTheLine_WithItsWords_AndNoKey_AndStaysShort()
    {
        Assert.Equal("Add audio file…", EditorMenuBar.AddAudioLine);
        Assert.Equal(EditorMenuBar.AddAudioLine, Line().Label);
        Assert.Equal("", Line().KeyText);
        Assert.EndsWith(EditorMenuBar.DialogMark, Line().Label, StringComparison.Ordinal);
        Assert.InRange(Line().Label.Split(' ').Length, 1, MostWords);
        // The choices of the four lists open beside their line, so they do not make the menu longer.
        Assert.InRange(Play().Items.Count(item => !item.IsSeparator), 1, MostLines);
    }

    [Fact]
    public void TheLine_IsNotInTheFileMenu_WhichIsFull()
    {
        var file = EditorMenuBar.Menus.Single(menu => menu.Title == "File");

        Assert.DoesNotContain(file.Lines, item => item.Setting == MenuSetting.BackingAudio);
    }

    [Fact]
    public void TheLine_IsOnWithASong_AlsoInTheDemo_AndOffWithoutOne()
    {
        Assert.True(EditorMenuBar.IsEnabled(Line(), Ready));
        Assert.True(EditorMenuBar.IsEnabled(Line(), Ready with { CanSave = false }));
        Assert.False(EditorMenuBar.IsEnabled(Line(), Ready with { HasSong = false }));
        Assert.Equal(EditorMenuBar.NeedsSongReason, EditorMenuBar.OffReason(Line(), Ready with { HasSong = false }));
    }

    [Fact]
    public void TheLine_RunsItsOwnSetting_NotAKeyAction()
    {
        Assert.Null(Line().Action);
        Assert.False(EditorMenuBar.IsTickOnly(MenuSetting.BackingAudio));
    }

    [Fact]
    public void TheSentences_AreShortAndPlain_AndNameTheMenuLineWhenTheFileIsMissing()
    {
        string missing = BackingAudioText.NotFound("band.mp3");

        Assert.Contains("band.mp3", missing, StringComparison.Ordinal);
        Assert.Contains(EditorMenuBar.AddAudioLine, missing, StringComparison.Ordinal);
        Assert.Contains("plays without it", missing, StringComparison.Ordinal);
        Assert.Contains("100%", BackingAudioText.SpeedOff, StringComparison.Ordinal);
    }

    private static string ViewModel => AppSource.File("ViewModels", "EditorViewModel.BackingAudio.cs").ReplaceLineEndings("\n");

    [Fact]
    public void SpeakersThatGoAway_AreSaidInTheStatusLine()
    {
        string player = AppSource.File("Sound", "BackingAudioPlayer.cs");

        Assert.Contains("PlaybackStopped +=", player, StringComparison.Ordinal);
        Assert.Contains("BackingAudioText.SpeakersLost", player, StringComparison.Ordinal);
        Assert.Contains("backingPlayer.Prepare(data, ShowNotice)", ViewModel, StringComparison.Ordinal);
    }

    [Fact]
    public void ClosingASong_PutsTheAudioBackToFullVolumeAndNotMuted_ButReadingAgainDoesNot()
    {
        int start = ViewModel.IndexOf("private void ForgetBackingAudio()", StringComparison.Ordinal);
        string cleanUp = ViewModel[start..ViewModel.IndexOf("\n    }", start, StringComparison.Ordinal)];
        int readStart = ViewModel.IndexOf("private async Task LoadBackingAudioAsync", StringComparison.Ordinal);
        string reading = ViewModel[readStart..ViewModel.IndexOf("private void ForgetBackingAudio()", StringComparison.Ordinal)];

        Assert.Contains("BackingVolume = FullVolumePercent;", cleanUp, StringComparison.Ordinal);
        Assert.Contains("BackingMuted = false;", cleanUp, StringComparison.Ordinal);
        Assert.DoesNotContain("BackingMuted = false", reading, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAudioStartWindow_OffersTheStartOfAMissingFile()
    {
        Assert.Contains("missingEntry = entry;", ViewModel, StringComparison.Ordinal);
        Assert.Contains("BackingAudioStore.OfferedStart(backingEntry, missingEntry, takenOffEntry, path)", ViewModel, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InsertingAndDeletingBars_SayThatTheRecordingDoesNotMove_OnlyWithAnAddedFile(bool hasAudio)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(":1 1.6 | 2.6 |"), "", SongPlace.New, [], []));
        screen.HasAddedAudio = () => hasAudio;

        var inserted = screen.Apply(new InsertBarsCommand(1, 2));
        var deleted = screen.Apply(new DeleteBarsCommand(1, 2));
        var other = screen.Apply(new SetSectionCommand(0, new SectionMarker("A", "")));

        Assert.True(inserted.Success && deleted.Success && other.Success);
        Assert.Equal(hasAudio, inserted.Message.EndsWith(BackingAudioText.BarsDoNotMoveIt, StringComparison.Ordinal));
        Assert.Equal(hasAudio, deleted.Message.EndsWith(BackingAudioText.BarsDoNotMoveIt, StringComparison.Ordinal));
        Assert.DoesNotContain(BackingAudioText.BarsDoNotMoveIt, other.Message);
    }

    [Fact]
    public void TheWindow_SaysWhetherAnAudioFileIsAdded()
    {
        Assert.Contains("screen.HasAddedAudio = () => backingEntry is not null;", AppSource.File("ViewModels", "EditorViewModel.cs"));
    }
}

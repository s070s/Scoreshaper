using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Delete on a rest leaves empty space: the time stays, later notes keep their start, nothing sounds there, undo brings the rest back.</summary>
public class EmptySpaceTests
{
    // Tempo 120: a quarter note is 500 ms.
    private const string Tempo = "\\tempo 120 ";
    private const string Bars = Tempo + ". :4 0.6 r 2.6 3.6 | 7.6 7.6 7.6 7.6 |";
    private const string TrailingRestBars = Tempo + ". :4 0.6 2.6 3.6 r | 7.6 7.6 7.6 7.6 |";

    private static SelectedItem Whole(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static Voice VoiceOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0];

    private static List<double> NoteStarts(Score score) =>
        VoiceOf(score, 0).Beats.Where(beat => beat.Notes.Count > 0).Select(beat => beat.AbsolutePlaybackStart).ToList();

    private static List<double> SoundStarts(Score score)
    {
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out var sound, out string problem), problem);
        return sound!.Events.Where(message => message.IsNoteOn).Select(message => message.Milliseconds).ToList();
    }

    [Fact]
    public void Delete_ARest_LeavesEmptySpace_AndTheLaterNotesKeepTheirStart()
    {
        var score = TestSongs.FromAlphaTex(Bars);
        var startsBefore = NoteStarts(score);

        var result = new DeleteSelectionCommand([Whole(0, 1)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(startsBefore, NoteStarts(score));
        Assert.True(VoiceOf(score, 0).Beats[1].IsEmpty);
        Assert.Equal(4, VoiceOf(score, 0).Beats.Count);
    }

    [Fact]
    public void Delete_ARest_Undo_BringsTheRestBack()
    {
        var score = TestSongs.FromAlphaTex(Bars);
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        Assert.True(history.Do(new DeleteSelectionCommand([Whole(0, 1)])).Success);
        history.Undo();

        Assert.False(VoiceOf(score, 0).Beats[1].IsEmpty);
        Assert.True(VoiceOf(score, 0).Beats[1].IsRest);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.True(VoiceOf(score, 0).Beats[1].IsEmpty);
    }

    [Fact]
    public void Playback_SendsNoNoteInTheEmptySpace_AndTheLaterNotesStayInPlace()
    {
        var score = TestSongs.FromAlphaTex(Bars);
        var soundBefore = SoundStarts(score);
        Assert.True(new DeleteSelectionCommand([Whole(0, 1)]).Apply(score).Success);

        var soundAfter = SoundStarts(score);

        Assert.Equal(soundBefore, soundAfter);
        Assert.DoesNotContain(soundAfter, start => start is >= 500 and < 1000);
    }

    [Fact]
    public void ABarWithEmptySpace_IsNoLengthProblem_AndSavesAsMidiAndGuitarPro()
    {
        var score = TestSongs.FromAlphaTex(Bars);
        EditTestHelper.AssertSavesAsMidi(score, new DeleteSelectionCommand([Whole(0, 1)]));

        Assert.Empty(BarRules.FindLengthProblems(score));
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(Bars), new DeleteSelectionCommand([Whole(0, 1)]), Song("0.6 r 2.6 3.6 | 7.6 7.6 7.6 7.6 |"));
    }

    [Fact]
    public void Delete_TheLastRestOfABar_LeavesEmptySpaceAtTheEnd()
    {
        var score = TestSongs.FromAlphaTex(TrailingRestBars);
        var startsBefore = NoteStarts(score);

        Assert.True(new DeleteSelectionCommand([Whole(0, 3)]).Apply(score).Success);

        Assert.Equal(startsBefore, NoteStarts(score));
        Assert.True(VoiceOf(score, 0).Beats[3].IsEmpty);
        Assert.Equal(SoundStarts(TestSongs.FromAlphaTex(TrailingRestBars)), SoundStarts(score));
    }

    [Fact]
    public void Cursor_StepsOverTheEmptySpace_AndSelectingItAgainIsRefusedPlainly()
    {
        var score = TestSongs.FromAlphaTex(Bars);
        Assert.True(new DeleteSelectionCommand([Whole(0, 1)]).Apply(score).Success);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, 0);

        cursor.NextBeat();
        Assert.Equal((0, 1), (cursor.Bar, cursor.Beat));
        cursor.NextBeat();
        Assert.Equal((0, 2), (cursor.Bar, cursor.Beat));
        Assert.Equal("This bar is empty: place a note first.", new DeleteSelectionCommand([Whole(0, 1)]).Apply(score).Message);
    }

    [Fact]
    public void CopyAndPaste_OfABarWithEmptySpace_KeepTheLaterNotesInPlace()
    {
        var score = TestSongs.FromAlphaTex(Tempo + ". :4 0.6 r 2.6 3.6 | r r r r |");
        Assert.True(new DeleteSelectionCommand([Whole(0, 1)]).Apply(score).Success);

        var copied = ClipboardContent.Copy(score, [Whole(0, 0), Whole(0, 1), Whole(0, 2), Whole(0, 3)], out string problem);
        Assert.Equal("", problem);
        var paste = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 0));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(paste);

        Assert.True(result.Success, result.Message);
        var pasted = VoiceOf(score, 1).Beats.Where(beat => beat.Notes.Count > 0).Select(beat => beat.PlaybackStart).ToList();
        Assert.Equal([0d, 1920d, 2880d], pasted);
        Assert.True(VoiceOf(score, 1).Beats[1].IsEmpty);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ABarOfOnlyEmptySpace_IsAnEmptyBar_AndUndoBringsTheWholeBarRestBack()
    {
        var score = TestSongs.FromAlphaTex(Tempo + ". :4 r.1 | :4 7.6 7.6 7.6 7.6 |");
        var history = new EditHistory(score);

        Assert.True(history.Do(new DeleteSelectionCommand([Whole(0, 0)])).Success);
        Assert.True(VoiceOf(score, 0).IsEmpty);
        history.Undo();

        Assert.False(VoiceOf(score, 0).IsEmpty);
        Assert.Empty(BarRules.FindLengthProblems(score));
    }
}

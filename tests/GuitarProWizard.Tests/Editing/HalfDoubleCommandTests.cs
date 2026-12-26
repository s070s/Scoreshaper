using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class HalfDoubleCommandTests
{
    private static HalfDoubleCommand HalfTime(int bar, params int[] beats) => new([.. beats.Select(beat => new SelectedItem(Beat(bar, beat), null))], true);

    private static HalfDoubleCommand DoubleTime(int bar, params int[] beats) => new([.. beats.Select(beat => new SelectedItem(Beat(bar, beat), null))], false);

    [Fact]
    public void HalfTime_DoublesEveryLengthAndPushesTheLaterMusicOverTheBarLine_TheEmptyEndGoes()
    {
        string song = Song("1.6 2.6 3.6 4.6 | r.1 |");

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), HalfTime(0, 0, 1, 2, 3), Song("1.6.2 2.6.2 | 3.6.2 4.6.2 |"));
    }

    [Fact]
    public void DoubleTime_HalvesEveryLengthAndPullsTheLaterMusicOver_TheSpaceAtTheEndBecomesRests()
    {
        string song = Song("1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |");

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), DoubleTime(0, 0, 1, 2, 3), Song("1.6.8 2.6.8 3.6.8 4.6.8 5.6.4 6.6.4 | 7.6.4 8.6.4 r.2 |"));
    }

    [Fact]
    public void HalfTime_CutsALongerNoteAtTheBarLineIntoTiedPieces_AndUndoAndRedoGiveTheSameFile()
    {
        string song = Song("1.6 2.6 3.6.2 | r.1 |");
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), HalfTime(0, 2), Song("1.6 2.6 3.6.2 | -.6.2 r.2 |"));

        var score = TestSongs.FromAlphaTex(song);
        Assert.True(HalfTime(0, 2).Apply(score).Success);
        Assert.True(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);

        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), HalfTime(0, 2));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), HalfTime(0, 2));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(song), HalfTime(0, 2));
    }

    [Fact]
    public void HalfTime_RefusesWhenNotesWouldBePushedOutOfTheSong_AndChangesNothing()
    {
        AssertRefused(Song("1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |"), HalfTime(0, 0, 1, 2, 3), "The longer notes need more room than the bars after the selection have, so nothing was changed: select fewer notes, or add empty bars after them first (Ctrl+Insert).");
    }

    [Fact]
    public void DoubleTime_LeavesALengthThatCannotBeWritten_AndNamesIt()
    {
        string song = "\\title \"T\" . :4 1.6 2.6 3.6 :8 4.6 :16 5.6 :32 6.6 :64 7.6 7.6 |";
        var score = TestSongs.FromAlphaTex(song);

        var result = DoubleTime(0, 5, 6, 7).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 2 beats whose new length cannot be written as one note: bar 1, beat 4. Notes are written from 1/64 to 1/1, plain or dotted: change the selection or the setting so the new lengths fit.", result.Message);
        var expected = TestSongs.FromAlphaTex("\\title \"T\" . :4 1.6 2.6 3.6 :8 4.6 :16 5.6 :64 6.6 7.6 7.6 r");
        Assert.Equal(EditTestHelper.NoteFacts(expected), EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void DoubleTime_RefusesWhenNoSelectedLengthCanBeWritten()
    {
        AssertRefused("\\title \"T\" . :4 1.6 2.6 3.6 :8 4.6 :16 5.6 :32 6.6 :64 7.6 7.6 |", DoubleTime(0, 6, 7), "Skipped 2 beats whose new length cannot be written as one note: bar 1, beat 4. Notes are written from 1/64 to 1/1, plain or dotted: change the selection or the setting so the new lengths fit.");
    }

    [Fact]
    public void HalfTime_RefusesATupletInTheChangedRange()
    {
        AssertRefused("\\title \"T\" . :4 1.6 :8 2.6 {tu 3} 3.6 {tu 3} 4.6 {tu 3} r.2 |", HalfTime(0, 0), "A tuplet in bar 1 cannot be changed, so nothing was changed: leave it out of the selection, or make its notes plain first.");
    }

    private static AlphaTab.Model.Note FirstNote(AlphaTab.Model.Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    [Theory]
    [InlineData(false, 77)]
    [InlineData(true, 306)]
    public void TheSwingDelayGrowsAndShrinksWithTheNote_AndUndoBringsItBack(bool halfTime, int delay)
    {
        const string bars = "1.6.8 2.6.8 r.4 r.2 | r.1";
        var score = TestSongs.FromAlphaTex(Song(bars));
        var swung = FirstNote(score, 0, 1);
        var values = new NotePerformance(OffsetTicks: 153, SwingTicks: 153);
        NotePerformances.Set(swung, values);
        var command = halfTime ? HalfTime(0, 0, 1) : DoubleTime(0, 0, 1);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((delay, delay), (NotePerformances.Get(swung)!.OffsetTicks, NotePerformances.Get(swung)!.SwingTicks));
        command.Undo(score);
        Assert.Equal(values, NotePerformances.Get(swung));
    }

    [Fact]
    public void HalfTime_ScalesANoteCutAtABarLineOnce_AndDoubleTime_LeavesAMovedNoteItsDelay()
    {
        var cut = TestSongs.FromAlphaTex(Song("1.6 2.6 3.6.2 | r.1 |"));
        var moved = TestSongs.FromAlphaTex(Song("1.6.8 2.6.8 3.6.4 r.2 | r.1"));
        var cutNote = FirstNote(cut, 0, 2);
        var movedNote = FirstNote(moved, 0, 2);
        NotePerformances.Set(cutNote, new NotePerformance(OffsetTicks: 153));
        NotePerformances.Set(movedNote, new NotePerformance(OffsetTicks: 153));

        Assert.True(HalfTime(0, 2).Apply(cut).Success);
        Assert.True(DoubleTime(0, 0).Apply(moved).Success);

        Assert.Equal(306, NotePerformances.Get(cutNote)!.OffsetTicks);
        Assert.Equal(153, NotePerformances.Get(movedNote)!.OffsetTicks);
    }

    [Fact]
    public void DoubleTime_SqueezesAnExactPitchCurve()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 r r r | r.1"));
        var note = FirstNote(score, 0, 0);
        NotePerformances.Set(note, new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(240, 4000), new PitchWheelPoint(480, 0)]));

        Assert.True(DoubleTime(0, 0).Apply(score).Success);

        Assert.Equal([0, 120, 240], NotePerformances.Get(note)!.Wheel.Select(point => point.Tick));
    }
}

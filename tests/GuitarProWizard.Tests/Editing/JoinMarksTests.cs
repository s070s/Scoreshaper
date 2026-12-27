using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R5-F01-003: Join keeps the text, chord name and lyrics of the later notes, or says what goes.</summary>
public class JoinMarksTests
{
    private static JoinCommand JoinFirst(int count) => new([.. Enumerable.Range(0, count).Select(beat => Beat(0, beat))]);

    private static IList<Beat> Beats(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;

    private static void Mark(Beat beat, string text, string chord, string syllable)
    {
        beat.Voice.Bar.Staff.AddChord(chord, new Chord { Name = chord, ShowDiagram = false });
        beat.Text = text;
        beat.ChordId = chord;
        beat.Lyrics = [syllable];
    }

    [Fact]
    public void Join_GivesTheMarksOfTheLaterNoteToTheJoinedNote()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 |"));
        Mark(Beats(score)[1], "slower", "G", "la");

        EditTestHelper.AssertUndoRestoresBytes(score, JoinFirst(2));
        var result = JoinFirst(2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal("slower", Beats(score)[0].Text);
        Assert.Equal("G", Beats(score)[0].ChordId);
        Assert.Equal(["la"], Beats(score)[0].Lyrics!);
    }

    [Fact]
    public void Join_WhenBothNotesHaveMarks_TheFirstStayAndTheMessageNamesTheOthers()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 |"));
        Mark(Beats(score)[0], "faster", "C", "do");
        Mark(Beats(score)[1], "slower", "G", "la");

        EditTestHelper.AssertUndoRestoresBytes(score, JoinFirst(2));
        var result = JoinFirst(2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("faster", Beats(score)[0].Text);
        Assert.Equal("C", Beats(score)[0].ChordId);
        Assert.Equal(
            "The text \"slower\" was removed with the joined note. The chord name \"G\" was removed with the joined note. The lyrics \"la\" were removed with the joined note.",
            result.Message);
    }

    [Fact]
    public void Join_AMarkStaysAtItsPlaceWhenATiedPieceStartsThere()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.8 2.6.8 3.6.8 5.6.8 7.6.8 r.8 r.4 |"));
        Mark(Beats(score)[4], "here", "G", "la");

        var result = JoinFirst(5).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Null(Beats(score)[0].ChordId);
        Assert.Equal("here", Beats(score)[1].Text);
        Assert.Equal("G", Beats(score)[1].ChordId);
    }

    // ----- The end of the last note (R7-H12-008) -----

    [Theory]
    [InlineData("sl", SlideOutType.Legato, false)]
    [InlineData("sod", SlideOutType.OutDown, false)]
    [InlineData("h", SlideOutType.None, true)]
    public void Join_TakesTheSlideOrHammerOnOfTheLastNote(string mark, SlideOutType slide, bool isHammer)
    {
        var score = TestSongs.FromAlphaTex(Song($"5.6 5.6{{{mark}}} 7.6 r |"));

        EditTestHelper.AssertUndoRestoresBytes(score, JoinFirst(2));
        var result = JoinFirst(2).Apply(score);

        Assert.True(result.Success, result.Message);
        var joined = Beats(score)[0].Notes[0];
        Assert.Equal((slide, isHammer), (joined.SlideOutType, joined.IsHammerPullOrigin));
        Assert.Equal(7, Beats(score)[1].Notes[0].Fret);
    }

    [Fact]
    public void Join_WhenTheLastNoteHasNoMark_DropsTheMarkOfTheFirst()
    {
        var score = TestSongs.FromAlphaTex(Song("5.6{h} 5.6 7.6 r |"));

        EditTestHelper.AssertUndoRestoresBytes(score, JoinFirst(2));
        Assert.True(JoinFirst(2).Apply(score).Success);

        Assert.False(Beats(score)[0].Notes[0].IsHammerPullOrigin);
    }

    [Fact]
    public void Join_IntoTiedPieces_PutsTheMarkOnTheLastPiece()
    {
        var score = TestSongs.FromAlphaTex(Song("5.6 5.6 :8 5.6{sl} 7.6 r.4 |"));

        Assert.True(JoinFirst(3).Apply(score).Success);

        Assert.Equal(SlideOutType.None, Beats(score)[0].Notes[0].SlideOutType);
        Assert.True(Beats(score)[1].Notes[0].IsTieDestination);
        Assert.Equal(SlideOutType.Legato, Beats(score)[1].Notes[0].SlideOutType);
    }
}

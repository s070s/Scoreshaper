using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Audio;

/// <summary>Keep and Delete work on the unsure note under the cursor, and Next and Previous go on from the cursor's place.</summary>
public class AudioReviewCursorTests
{
    // Unsure: bar 1 beat 1, bar 1 beat 3 and bar 2 beat 2. Bar 1 beat 2 and bar 3 beat 1 are sure.
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | r 2.6 r r |";

    private sealed record Session(EditorScreen Screen, AudioReview Review, IReadOnlyList<NoteMark> Marks);

    private static NoteMark MarkOf(Note note) =>
        new(0, (int)note.Beat.Voice.Bar.Index, (int)note.Beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: 0, AfterBend: false);

    private static Note NoteAt(Score score, int bar, int beat, int voice = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat].Notes[0];

    private static Session Start(string alphaTex, Func<Score, IEnumerable<Note>> unsure)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var marks = unsure(score).Select(MarkOf).ToList();
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], new AudioCheck(Checked: false, marks)));
        return new Session(screen, screen.Review!, marks);
    }

    private static Session ThreeMarks() => Start(Song, score => [NoteAt(score, 0, 0), NoteAt(score, 0, 2), NoteAt(score, 1, 1)]);

    private static void MoveCursor(Session session, int bar, int beat, int stringNumber = 1)
    {
        var target = session.Screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];
        session.Screen.Cursor.MoveTo(target, StaffKind.Tab, stringNumber, null);
        session.Review.FollowCursor(session.Screen.Cursor);
    }

    [Fact]
    public void Delete_TakesTheNoteUnderTheCursor()
    {
        var session = ThreeMarks();
        MoveCursor(session, 1, 1);
        Assert.Equal(session.Marks[2], session.Review.Current);

        Assert.True(session.Review.Delete(session.Review.Current!).Success);

        Assert.Equal([session.Marks[0], session.Marks[1]], session.Review.UnsureNotes);
        Assert.Empty(session.Screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[1].Notes);
        Assert.Single(session.Screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
    }

    [Fact]
    public void Keep_TakesTheNoteUnderTheCursor()
    {
        var session = ThreeMarks();
        MoveCursor(session, 1, 1);
        Assert.Equal(session.Marks[2], session.Review.Current);

        Assert.True(session.Review.Keep(session.Review.Current!).Success);

        Assert.Equal([session.Marks[0], session.Marks[1]], session.Review.UnsureNotes);
    }

    [Theory]
    [InlineData(0, 1, 1)] // a sure note
    [InlineData(2, 0, 1)] // a rest
    [InlineData(0, 0, 2)] // an empty string of the beat of an unsure note
    public void NoNoteIsCurrent_WhenTheCursorIsNotOnAnUnsureOne(int bar, int beat, int stringNumber)
    {
        var session = ThreeMarks();

        MoveCursor(session, bar, beat, stringNumber);

        Assert.Null(session.Review.Current);
        Assert.Equal(3, session.Review.Left);
    }

    [Theory]
    [InlineData(0, 3, 2, 1)] // between the second and the third
    [InlineData(0, 1, 1, 0)] // between the first and the second
    [InlineData(2, 1, 0, 2)] // after the last
    public void NextAndPrevious_GoOnFromTheCursorsPlace(int bar, int beat, int nextMark, int previousMark)
    {
        var session = ThreeMarks();

        MoveCursor(session, bar, beat);
        Assert.Equal(session.Marks[nextMark], session.Review.Next());

        MoveCursor(session, bar, beat);
        Assert.Equal(session.Marks[previousMark], session.Review.Previous());
    }

    /// <summary>Two voices with a note on one string at one place: the mark's pitch says which one it is.</summary>
    [Fact]
    public void TheMarkOfTheOtherVoiceOnTheSameString_IsFoundByItsPitch()
    {
        var session = Start("\\title \"T\" . \\track \"A\" :4 3.6 r r r | r.1 | \\voice 5.6.4 r r r | r.1 |", score => [NoteAt(score, 0, 0, voice: 1)]);

        MoveCursor(session, 0, 0);

        Assert.Null(session.Review.Current);
        Assert.True(session.Review.Delete(session.Marks[0]).Success);
        var bar = session.Screen.Score.Tracks[0].Staves[0].Bars[0];
        Assert.Single(bar.Voices[0].Beats[0].Notes);
        Assert.Empty(bar.Voices[1].Beats[0].Notes);
    }

    [Fact]
    public void GoToMark_OfANoteInVoiceTwo_MakesThatNoteCurrent()
    {
        var session = Start("\\title \"T\" . \\track \"A\" :4 3.6 3.6 r r | r.1 | \\voice 5.5.4 7.5 r r | r.1 |", score => [NoteAt(score, 0, 1, voice: 1)]);

        session.Screen.GoToMark(session.Marks[0]);
        session.Review.FollowCursor(session.Screen.Cursor);

        Assert.Equal(session.Marks[0], session.Review.Current);
    }
}

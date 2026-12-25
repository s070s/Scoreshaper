using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A typed letter means the written note of the bar's key.</summary>
public class LetterKeyTests
{
    private const int MiddleC = 60;

    [Fact]
    public void FromLetter_TheKeyRaisesOrLowersTheLetter()
    {
        Assert.Equal(58, PitchInput.FromLetter('B', MiddleC, -1));
        Assert.Equal(59, PitchInput.FromLetter('B', MiddleC, 0));
        Assert.Equal(MiddleC, PitchInput.FromLetter('B', MiddleC, 7));
    }

    [Theory]
    [InlineData(false, 64)]
    [InlineData(true, 65)]
    public void TypeLetter_OnATrackWrittenTwoSemitonesHigher_MeansTheNoteTheStaffShows(bool concertPitch, int sounding)
    {
        // The song is in C, so the track's staff shows D major: its F is an F sharp, which sounds E.
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 r.1 |"), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new SetWrittenPitchCommand(0, 2)).Success);
        screen.SetConcertPitch(concertPitch);
        screen.Cursor.MoveTo(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], StaffKind.Standard, null, MiddleC);

        Assert.True(screen.Entry.TypeLetter('F').Success);

        Assert.Equal(sounding, (int)screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].RealValue);
    }
}

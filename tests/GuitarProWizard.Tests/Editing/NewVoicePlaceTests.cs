using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R2-B05-004: the first entry of a voice the bar does not have yet goes to the time of the cursor's beat.</summary>
public class NewVoicePlaceTests
{
    private const string Quarters = "\\title \"T\" . :4 5.6 6.6 7.6 8.6 |";
    private const string SixEight = "\\title \"T\" . \\ts 6 8 :8 5.6 6.6 7.6 8.6 9.6 10.6 |";
    private const string Triplet = "\\title \"T\" . :4 5.6 :8 6.6{tu 3} 7.6{tu 3} 8.6{tu 3} :2 9.6 |";

    private static EditorScreen Open(string song, int beatsOn)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        for (int moved = 0; moved < beatsOn; moved++)
        {
            screen.Cursor.NextBeat();
        }

        screen.Cursor.SetVoice(2);
        return screen;
    }

    /// <summary>Voice 2 of bar 1: where each beat starts and its fret ("r" for a rest).</summary>
    private static string VoiceTwo(EditorScreen screen) => string.Join(" ", screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats
        .Select(beat => $"{beat.DisplayStart}:{(beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret)))}"));

    [Theory]
    [InlineData(Quarters, 2, "0:r 1920:3 2880:r")]
    [InlineData(SixEight, 3, "0:r 1440:3 1920:r")]
    [InlineData(Triplet, 2, "0:r 960:3 1920:r")]
    public void ATypedFret_GoesToTheTimeOfTheCursor_AsOneUndoStep(string song, int beatsOn, string expectedStart)
    {
        var screen = Open(song, beatsOn);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Entry.TypeFret(3);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.StartsWith(expectedStart[..expectedStart.LastIndexOf(' ')], VoiceTwo(screen));
        Assert.Equal((1, 1), (screen.Cursor.VoiceIndex, screen.Cursor.Beat));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ARest_GoesToTheTimeOfTheCursor_AndTheCursorGoesOn()
    {
        var screen = Open(Quarters, 2);

        Assert.True(screen.Entry.EnterRest().Success);

        Assert.Equal("0:r 1920:r 2880:r", VoiceTwo(screen));
        Assert.Equal(2, screen.Cursor.Beat);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void APlayedKey_GoesToTheTimeOfTheCursor()
    {
        var screen = Open(Quarters, 2);

        var result = screen.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [new PlayedKey(45, 90)]));

        Assert.True(result.Success, result.Message);
        var played = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.Single(beat => beat.Notes.Count > 0);
        Assert.Equal((1920, 45), ((int)played.DisplayStart, (int)played.Notes[0].RealValue));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}

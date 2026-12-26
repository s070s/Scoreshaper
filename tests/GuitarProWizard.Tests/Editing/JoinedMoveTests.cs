using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Refret and the move by semitones keep joined notes on one string (R1-U06-004), and open strings can leave their fret area (R2-B15-002).</summary>
public class JoinedMoveTests
{
    // 7.4 {h} 9.4 = A3 hammered on to B3 on the D string; the chord is the three highest open strings G3, B3 and E4.
    private const string HammerOn = "\\title \"T\" . :4 7.4 {h} 9.4 r r |";
    private const string OpenChord = "\\title \"T\" . :4 (0.1 0.2 0.3) r r r |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static List<Note> Notes(EditorScreen screen) => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    /// <summary>The string as Guitar Pro numbers it (1 = the highest) and the fret of each note.</summary>
    private static List<(int String, int Fret)> Places(EditorScreen screen) => [.. Notes(screen).Select(note => (7 - (int)note.String, (int)note.Fret))];

    private static EditResult Refret(EditorScreen screen, params (string Key, string Text)[] settings)
    {
        screen.Selection.SelectNotes(Notes(screen));
        var tool = EditorTools.Registry.ForId("refret")!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    [Fact]
    public void Refret_KeepsAHammerOnOnOneString()
    {
        var screen = Open(HammerOn);

        var result = Refret(screen, ("lowestFret", "0"), ("highestFret", "5"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(3, 2), (3, 4)], Places(screen));
        Assert.NotNull(Notes(screen)[0].HammerPullDestination);
    }

    [Fact]
    public void Refret_LeavesAHammerOnThatNoStringHolds()
    {
        var screen = Open(HammerOn);

        var result = Refret(screen, ("highestString", "2"), ("lowestString", "2"));

        Assert.False(result.Success);
        Assert.Equal([(4, 7), (4, 9)], Places(screen));
    }

    [Fact]
    public void Transpose_SaysWhenAJoinIsLost()
    {
        // Frets 0 and 24 of the low E string: up a semitone no string holds both notes.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 {h} 24.6 r r |");
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        Assert.Same(notes[1], notes[0].HammerPullDestination);
        var items = notes.Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))).ToList();

        var result = new TransposeSelectionCommand(items, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("hammer-on, pull-off or slide was lost", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Transpose_MovesAJoinedPairToAStringThatHoldsBoth(int semitones)
    {
        // Frets 5 and 23 of the G string: two semitones up the second needs another string, which takes the first too.
        var screen = Open("\\title \"T\" . :4 5.3 {h} 23.3 r r |");
        var items = Notes(screen).Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))).ToList();

        Assert.True(screen.Apply(new TransposeSelectionCommand(items, semitones)).Success);

        Assert.Equal(Places(screen)[0].String, Places(screen)[1].String);
    }

    [Fact]
    public void Refret_MovesOpenStringsIntoTheFretArea()
    {
        var screen = Open(OpenChord);
        var pitches = Notes(screen).Select(note => (int)note.RealValue).Order().ToList();

        var result = Refret(screen, ("lowestFret", "3"), ("highestFret", "8"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(2, 5), (3, 4), (4, 5)], Places(screen).Order());
        Assert.Equal(pitches, Notes(screen).Select(note => (int)note.RealValue).Order().ToList());
    }

    [Fact]
    public void Refret_MovesTwoOpenStringsIntoTheFretArea()
    {
        var screen = Open("\\title \"T\" . :4 (0.1 0.2) r r r |");

        var result = Refret(screen, ("lowestFret", "3"), ("highestFret", "8"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(2, 5), (3, 4)], Places(screen).Order());
    }
}

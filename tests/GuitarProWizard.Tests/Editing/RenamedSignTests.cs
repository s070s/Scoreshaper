using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A Guitar Pro file forces a sharp, flat or natural on every note; a note moved to another name must lose that sign.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RenamedSignTests
{
    // F sharp on the high string, then C sharp held over the bar line.
    private const string Song = "\\title \"T\" . :4 2.1 r r 2.2 | -.2 r r r |";
    private const int TopString = 6;

    /// <summary>The song as it comes back from a saved .gp file, with a sign forced on every note.</summary>
    private static Score SavedSong()
    {
        var score = TestSongs.RoundTrip(TestSongs.FromAlphaTex(Song));
        foreach (var note in Notes(score))
        {
            note.AccidentalMode = NoteAccidentalMode.ForceSharp;
        }

        return score;
    }

    private static List<Note> Notes(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();

    private static List<NoteAccidentalMode> Signs(Score score) => Notes(score).Select(note => note.AccidentalMode).ToList();

    /// <summary>Applies the command, checks the signs of the three notes, and that undo gives every sign back.</summary>
    private static void AssertSigns(Score score, IEditCommand command, params NoteAccidentalMode[] expected)
    {
        var before = Signs(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Signs(score));
        command.Undo(score);
        Assert.Equal(before, Signs(score));
    }

    private const NoteAccidentalMode Kept = NoteAccidentalMode.ForceSharp;
    private const NoteAccidentalMode Dropped = NoteAccidentalMode.Default;

    private static SelectedItem FirstBeat => new(new BeatPosition(0, 0, 0, 0, 0), null);

    [Theory]
    [InlineData(-1, Dropped)]
    [InlineData(12, Kept)]
    public void Transpose_DropsTheSignOfARenamedNoteOnly(int semitones, NoteAccidentalMode moved)
    {
        AssertSigns(SavedSong(), new TransposeSelectionCommand([FirstBeat], semitones), moved, Kept, Kept);
        AssertSigns(SavedSong(), new TransposeNotesCommand([FirstBeat], semitones), moved, Kept, Kept);
    }

    [Fact]
    public void ATypedFret_DropsTheSign()
    {
        AssertSigns(SavedSong(), new SetFretCommand(new BeatPosition(0, 0, 0, 0, 0), TopString, 1), Dropped, Kept, Kept);
    }

    [Fact]
    public void KeepFrets_DropsTheSigns_AlsoOfTheHeldPartOfATie()
    {
        int[] halfStepDown = [39, 44, 49, 54, 58, 63];

        AssertSigns(SavedSong(), new SetTuningCommand(0, halfStepDown, 0, TuningKeep.Frets), Dropped, Dropped, Dropped);
    }

    [Theory]
    [InlineData(2, Dropped)]
    [InlineData(12, Kept)]
    public void WrittenPitch_DropsTheSignsUnlessItMovesByOctaves(int higher, NoteAccidentalMode expected)
    {
        var score = SavedSong();
        int semitonesAbove = SetWrittenPitchCommand.Of(score.Tracks[0]) + higher;

        AssertSigns(score, new SetWrittenPitchCommand(0, semitonesAbove), expected, expected, expected);
    }

    [Fact]
    public void ANewInstrument_KeepsAWrittenPitchOfTheTracksOwn_SoTheSignsStay()
    {
        var score = SavedSong();
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = -2;
        const int SteelStringGuitar = 25;

        AssertSigns(score, new SetInstrumentCommand(0, SteelStringGuitar), Kept, Kept, Kept);
        Assert.Equal(-2, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
    }
}

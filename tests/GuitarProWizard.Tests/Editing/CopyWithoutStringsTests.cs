using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A copy of a track without strings has none either, so its notes can be edited (R1-C06-006).</summary>
[Collection(AlphaTabCollection.Name)]
public class CopyWithoutStringsTests
{
    private const int Guitar = 25;
    private const int Bass = 33;

    private static Score PianoTurnedInto(int program)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument 0 :4 c4 c4 r r |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].IsTieDestination = true;
        BarRules.Finish(score.Tracks[0].Staves[0].Bars);
        Assert.True(new SetInstrumentCommand(0, program).Apply(score).Success);
        return score;
    }

    [Theory]
    [InlineData(Guitar, false)]
    [InlineData(Bass, false)]
    [InlineData(Guitar, true)]
    [InlineData(Bass, true)]
    public void TheCopy_HasNoStrings_KeepsPitches_AndCanBeEdited(int program, bool isNewTrack)
    {
        var score = PianoTurnedInto(program);
        var items = Enumerable.Range(0, 2).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();
        IEditCommand command = isNewTrack ? new NewTrackCommand(items) : new DuplicateTrackCommand(0);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var copy = score.Tracks[1].Staves[0];
        Assert.False(copy.IsStringed);
        Assert.False(copy.ShowTablature);
        var notes = copy.Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        Assert.Equal([60, 60], notes.Select(note => (int)note.RealValue));
        // New track starts every copied note anew, on a track with strings too.
        Assert.Equal(!isNewTrack, notes[1].IsTieDestination);
        var later = new SetLengthCommand([new BeatPosition(1, 0, 0, 0, 2)], Duration.Eighth).Apply(score);
        Assert.True(later.Success, later.Message);
    }
}

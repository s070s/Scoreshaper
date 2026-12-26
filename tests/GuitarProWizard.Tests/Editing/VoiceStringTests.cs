using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A move in the Editor never puts two voices on one string at the same moment.</summary>
public class VoiceStringTests
{
    // Voice 1 has the open D string, voice 2 C on the A string.
    // Two bars in each voice: with one, alphaTex puts the second voice into the next bar.
    private const string TwoVoices = "\\title \"T\" . \\track \"G\" :4 0.4 r r r | r.1 | \\voice :4 3.5 r r r | r.1 |";

    private static SelectedItem InVoice(int voice) => new(new BeatPosition(0, 0, 0, voice, 0), null);

    private static Note NoteOfVoice(Score score, int voice) => score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats[0].Notes[0];

    [Fact]
    public void Transpose_DoesNotPutANoteOnTheStringOfTheOtherVoice()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var result = new TransposeSelectionCommand([InVoice(0), InVoice(1)], -2).Apply(score);

        Assert.True(result.Success, result.Message);
        // alphaTab counts the strings from the lowest.
        Assert.Equal((1, 8), ((int)NoteOfVoice(score, 0).String, (int)NoteOfVoice(score, 0).Fret));
        Assert.Equal((2, 1), ((int)NoteOfVoice(score, 1).String, (int)NoteOfVoice(score, 1).Fret));
    }

    [Fact]
    public void Refret_DoesNotPutANoteOnTheStringOfTheOtherVoice()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var result = new RefretCommand([InVoice(0)], 5, 6, 0, 24).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((1, 10), ((int)NoteOfVoice(score, 0).String, (int)NoteOfVoice(score, 0).Fret));
    }
}

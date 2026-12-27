using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A note named with its octave is spelled for the key of its bar, in the Song check and in the tip of a red note (R10-L19-003).</summary>
[Collection(AlphaTabCollection.Name)]
public class BarSpelledNoteNameTests
{
    // MIDI 70, the black key above the A over middle C.
    private const int BlackKey = 70;

    [Theory]
    [InlineData(-1, "Bb4")]
    [InlineData(0, "A#4")]
    public void TheNameFollowsTheKeyOfTheBar(int keySignature, string name)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 6.1 r r r |");
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.KeySignature = (AlphaTab.Model.KeySignature)keySignature;

        Assert.Equal(name, KeySpelling.NameWithOctave(BlackKey, bar));
        Assert.Equal(
            $"{name} is above the range of this track (E2 to A4)",
            TrackRanges.OutsideSentence(new PitchRange(40, 69), BlackKey, bar));
    }

    [Fact]
    public void TheSongCheck_SpellsTheRedNoteForItsBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" \\ks F :4 6.1 r r r |");
        TrackRanges.Set(score.Tracks[0], new PitchRange(40, 69));

        var problems = SongCheck.Run(score);

        Assert.Contains(problems, problem => problem.Detail == "Bb4 is outside the range of Lead (E2 to A4)");
    }
}

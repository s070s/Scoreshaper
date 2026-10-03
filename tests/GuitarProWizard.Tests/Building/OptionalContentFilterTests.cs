using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Building;

public class OptionalContentFilterTests
{
    [Fact]
    public void RemovingTechniques_FromATiedBend_LetsThePartFinish()
    {
        // Bar 1: a bent note tied to the next note, so alphaTab links the second note to the bend.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.3{b (0 4)} -.3 r r |");
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(2).Select(beat => beat.Notes[0]).ToList();
        Assert.NotNull(notes[1].BendOrigin);

        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });
        score.Finish(ScoreReader.CreateAlphaTabSettings());

        Assert.Equal(BendType.None, notes[0].BendType);
        Assert.Null(notes[1].BendOrigin);
    }
}

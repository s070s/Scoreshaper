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

    [Fact]
    public void RemovingTechniques_KeepsAMutedNoteMuted()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 x.3 3.3 r r |");
        var mutedNote = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.True(mutedNote.IsDead);

        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });

        Assert.True(mutedNote.IsDead);
    }
    [Fact]
    public void RemovingTechniques_LeavesNoneOfTheLaterMarks()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.3 5.3 r r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var (first, second) = (beats[0].Notes[0], beats[1].Notes[0]);
        beats[0].Fade = (FadeType)1;
        beats[0].WahPedal = (WahPedal)1;
        beats[0].Rasgueado = (Rasgueado)1;
        beats[0].Golpe = (GolpeType)1;
        beats[0].IsLegatoOrigin = true;
        first.IsLeftHandTapped = true;
        first.Ornament = (NoteOrnament)1;
        first.SlurDestination = second;
        second.SlurOrigin = first;
        second.IsSlurDestination = true;

        OptionalContentFilter.Apply(score, new KeepSettings { PlayingTechniques = false });

        Assert.Equal((FadeType.None, WahPedal.None, Rasgueado.None, GolpeType.None, false),
            (beats[0].Fade, beats[0].WahPedal, beats[0].Rasgueado, beats[0].Golpe, beats[0].IsLegatoOrigin));
        Assert.Equal((false, NoteOrnament.None, false, false), (first.IsLeftHandTapped, first.Ornament, first.IsSlurOrigin, second.IsSlurDestination));
        Assert.Null(second.SlurOrigin);
    }
}

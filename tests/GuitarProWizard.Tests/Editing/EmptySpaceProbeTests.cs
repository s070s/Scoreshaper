using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Probe for "empty space in a bar": how alphaTab times a voice whose beats add up to less than the bar, and whether a marker beat can keep later notes in place.
/// </summary>
public class EmptySpaceProbeTests
{
    private const string BarWithRest = "0.6 r 3.6 0.6 |";
    private const double QuarterTicks = 960;

    private static Voice FirstVoice(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0];

    [Fact]
    public void RemovingARestBeat_PullsTheLaterNotesEarlier_AndTheVoiceIsShorterThanTheBar()
    {
        var score = TestSongs.FromAlphaTex(Song(BarWithRest));
        var voice = FirstVoice(score);
        Assert.Equal(2 * QuarterTicks, voice.Beats[2].PlaybackStart);

        voice.Beats.RemoveAt(1);
        BarRules.Finish([voice.Bar]);

        Assert.Equal(QuarterTicks, voice.Beats[1].PlaybackStart);
        Assert.Equal(3 * QuarterTicks, voice.CalculateDuration());
        Assert.Contains(BarRules.FindLengthProblems(score), problem => !problem.IsTooLong);
    }

    [Fact]
    public void ARestBeatTurnedIntoAnEmptyBeat_KeepsTheLaterStarts_StaysSilent_AndSaves()
    {
        var score = TestSongs.FromAlphaTex(Song(BarWithRest));
        var voice = FirstVoice(score);
        var startsBefore = voice.Beats.Select(beat => beat.PlaybackStart).ToList();

        voice.Beats[1].IsEmpty = true;
        BarRules.Finish([voice.Bar]);

        Assert.Equal(startsBefore, voice.Beats.Select(beat => beat.PlaybackStart).ToList());
        Assert.False(voice.IsEmpty);
        Assert.True(voice.Beats[1].IsRest);
        Assert.Equal(4 * QuarterTicks, voice.CalculateDuration());
        Assert.Equal("", BarRules.Check([voice.Bar]));

        var midi = MidiWriter.ToBytes(score);
        Assert.Equal("", OutputValidator.CheckMidi(midi));
        var content = new ExpectedContent(1, 1, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out var reopened));
        var reopenedVoice = reopened!.Tracks[0].Staves[0].Bars[0].Voices[0];
        Assert.Equal(startsBefore, reopenedVoice.Beats.Select(beat => beat.PlaybackStart).ToList());
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Moving drum hits to another drum track keeps the drum itself: a rim shot stays a rim shot and a half-open hi-hat stays half open.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumMoveTests
{
    private const int SourceTrack = 1;
    private const int TargetTrack = 2;

    private static Score TwoKits()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums + " \\track \"D2\" \\instrument percussion :4 42 38 42 38 |");
        return WithStandardDrumList(score);
    }

    private static InstrumentArticulation PlayedBy(Track track, Note note) => track.PercussionArticulations[(int)note.PercussionArticulation];

    [Fact]
    public void ARimShotAndAHalfOpenHiHat_StayWhatTheyAre_InTheTargetKit()
    {
        var score = TwoKits();
        Assert.True(new RimShotCommand(Beats(SourceTrack, 1), isOn: true).Apply(score).Success);
        Assert.True(new HiHatStateCommand(Beats(SourceTrack, 0)).Apply(score).Success);
        var source = score.Tracks[SourceTrack];
        var target = score.Tracks[TargetTrack];
        Assert.True(RimShots.IsRimShot(PlayedBy(source, NoteAt(score, SourceTrack, 1))));
        Assert.Equal(HiHatState.HalfOpen, HiHatStates.Of(PlayedBy(source, NoteAt(score, SourceTrack, 0))));
        int drumsBefore = target.PercussionArticulations.Count;

        DrumSounds.MoveVoice(source.Staves[0].Bars[0].Voices[0], source, target);

        Assert.True(RimShots.IsRimShot(PlayedBy(target, NoteAt(score, SourceTrack, 1))));
        Assert.Equal(HiHatState.HalfOpen, HiHatStates.Of(PlayedBy(target, NoteAt(score, SourceTrack, 0))));
        Assert.False(RimShots.IsRimShot(PlayedBy(target, NoteAt(score, SourceTrack, 3))), "a plain snare stays a plain snare");
        Assert.Equal(HiHatState.Closed, HiHatStates.Of(PlayedBy(target, NoteAt(score, SourceTrack, 2))));
        Assert.Equal(drumsBefore, target.PercussionArticulations.Count);
    }

    [Fact]
    public void ADrumTheTargetKitLacks_FallsBackToTheDrumWithTheSameNumberAndLine()
    {
        var score = TwoKits();
        Assert.True(new RimShotCommand(Beats(SourceTrack, 1), isOn: true).Apply(score).Success);
        var source = score.Tracks[SourceTrack];
        var target = score.Tracks[TargetTrack];
        target.PercussionArticulations.Remove(target.PercussionArticulations.Single(RimShots.IsRimShot));

        DrumSounds.MoveVoice(source.Staves[0].Bars[0].Voices[0], source, target);

        Assert.True(RimShots.IsSnare(PlayedBy(target, NoteAt(score, SourceTrack, 1))));
    }
}

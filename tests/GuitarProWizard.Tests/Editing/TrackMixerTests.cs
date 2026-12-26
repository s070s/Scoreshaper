using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

public class TrackMixerTests
{
    private const string ThreeTracks =
        "\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | \\track \"C\" :4 3.6 3.6 3.6 3.6 |";

    [Fact]
    public void EveryTrackIsHeard_UntilOneIsMuted()
    {
        var mixer = new TrackMixer(TestSongs.FromAlphaTex(ThreeTracks));
        Assert.Empty(mixer.SilentTracks());

        mixer.SetMuted(1, true);

        Assert.Equal([1], mixer.SilentTracks());
        Assert.True(mixer.IsMuted(1));
    }

    [Fact]
    public void WhileATrackIsSoloed_OnlySoloedTracksAreHeard_EvenAMutedOne()
    {
        var mixer = new TrackMixer(TestSongs.FromAlphaTex(ThreeTracks));
        mixer.SetMuted(0, true);
        mixer.SetSoloed(0, true);
        mixer.SetSoloed(2, true);

        Assert.Equal([1], mixer.SilentTracks());

        mixer.SetSoloed(0, false);
        mixer.SetSoloed(2, false);
        Assert.Equal([0], mixer.SilentTracks());
    }

    [Fact]
    public void ATrackKeepsItsStateWhenTheTrackListChanges_AndChangedIsRaisedOnlyForRealChanges()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var mixer = new TrackMixer(score);
        int changes = 0;
        mixer.Changed += (_, _) => changes++;

        mixer.SetMuted(2, true);
        mixer.SetMuted(2, true);
        mixer.SetMuted(7, true);
        var move = new MoveTrackCommand(2, -1);
        Assert.True(move.Apply(score).Success);

        Assert.Equal(1, changes);
        Assert.True(mixer.IsMuted(1));
        Assert.False(mixer.IsMuted(2));
        var delete = new DeleteTrackCommand(1);
        Assert.True(delete.Apply(score).Success);
        Assert.Empty(mixer.SilentTracks());
        delete.Undo(score);
        Assert.Equal([1], mixer.SilentTracks());
    }

    private const int OwnVolume = 12;
    private const int OwnBalance = 8;

    /// <summary>A song whose first track has a written volume of 12 (of 16) and the centre balance, so a percent maps to a whole level.</summary>
    private static Score SongWithOwnLevels()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        score.Tracks[0].PlaybackInfo.Volume = OwnVolume;
        score.Tracks[0].PlaybackInfo.Balance = OwnBalance;
        return score;
    }

    private static List<ControlChangeEvent> ControllersAtStart(byte[] midi, int channel) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Time == 0 && timed.Event is ControlChangeEvent change && change.Channel == channel)
            .Select(timed => (ControlChangeEvent)timed.Event)];

    [Fact]
    public void VolumeAndPan_MapBothWays_AndTheSongsOwnVolumeIs100Percent()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);

        Assert.Equal(100, mixer.VolumePercent(0));
        Assert.Equal(0, mixer.Pan(0));

        mixer.SetVolume(0, 50);
        mixer.SetPan(0, -50);

        Assert.Equal(6, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(4, score.Tracks[0].PlaybackInfo.Balance);
        Assert.Equal(50, mixer.VolumePercent(0));
        Assert.Equal(-50, mixer.Pan(0));

        mixer.SetVolume(0, 0);
        mixer.SetPan(0, 100);

        Assert.Equal(0, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(16, score.Tracks[0].PlaybackInfo.Balance);
        mixer.SetVolume(0, 100);
        mixer.SetPan(0, -100);
        Assert.Equal(OwnVolume, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(0, score.Tracks[0].PlaybackInfo.Balance);
        Assert.Equal(100, mixer.VolumePercent(0));
    }

    [Fact]
    public void ValuesOutsideTheRange_AreCut_AndAnUnknownTrackIsLeftAlone()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);

        mixer.SetVolume(0, 250);
        mixer.SetPan(0, -400);
        mixer.SetVolume(9, 10);
        mixer.SetPan(9, 10);

        Assert.Equal(133, mixer.VolumePercent(0));
        Assert.Equal(-100, mixer.Pan(0));
        Assert.Equal(100, mixer.VolumePercent(9));
        Assert.Equal(0, mixer.Pan(9));
        Assert.Empty(mixer.LiveMessages(9));
    }

    // ----- Above 100: a track that was saved quieter can be turned up again (R5-F08-001) -----

    private static Score SongWithOwnVolume(int volume)
    {
        var score = SongWithOwnLevels();
        score.Tracks[0].PlaybackInfo.Volume = volume;
        return score;
    }

    /// <summary>The highest percent the volume command takes; one more is refused. The song is left as it was.</summary>
    private static void AssertHighestPercent(Score score, int highest)
    {
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.False(history.Do(new SetTrackVolumeCommand(mixer, 0, highest + 1)).Success);
        Assert.True(history.Do(new SetTrackVolumeCommand(mixer, 0, highest)).Success);
        Assert.Equal(16, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(highest, mixer.VolumePercent(0));

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ASilentTrack_ShowsZero_AndReachesLevel16At100Percent()
    {
        var score = SongWithOwnVolume(0);

        Assert.Equal(0, new TrackMixer(score).VolumePercent(0));
        AssertHighestPercent(score, 100);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void OneArrowStep_ReachesTheNeighbourLevel_AtEveryOwnVolume(int direction)
    {
        const int SliderStep = 5;
        for (int ownVolume = 1; ownVolume <= 16; ownVolume++)
        {
            var score = SongWithOwnVolume(ownVolume);
            var mixer = new TrackMixer(score);
            for (int level = 0; level <= 16; level++)
            {
                mixer.Restore(0, new TrackLevels(level, 8));
                int wanted = Math.Clamp(mixer.VolumePercent(0) + (direction * SliderStep), 0, mixer.MaximumVolumePercent(0));

                mixer.SetVolume(0, mixer.KeyStepVolume(0, wanted));

                Assert.Equal((ownVolume, level, Math.Clamp(level + direction, 0, 16)), (ownVolume, level, (int)score.Tracks[0].PlaybackInfo.Volume));
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void OneArrowStep_ReachesTheNeighbourLevel_OnThePan(int direction)
    {
        const int SliderStep = 5;
        var score = SongWithOwnVolume(13);
        var mixer = new TrackMixer(score);
        for (int level = 0; level <= 16; level++)
        {
            mixer.Restore(0, new TrackLevels(13, level));
            int wanted = Math.Clamp(mixer.Pan(0) + (direction * SliderStep), TrackMixer.LeftPan, TrackMixer.RightPan);

            mixer.SetPan(0, mixer.KeyStepPan(0, wanted));

            Assert.Equal((level, Math.Clamp(level + direction, 0, 16)), (level, (int)score.Tracks[0].PlaybackInfo.Balance));
        }
    }

    [Fact]
    public void TheWindow_UsesTheKeyStep_ForAChangeThatIsNoDrag()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void OnTrackLevelChanged(");

        Assert.Contains("KeyStepVolume(", method);
        Assert.Contains("KeyStepPan(", method);
    }

    [Theory]
    [InlineData(13, 123)]
    [InlineData(12, 133)]
    [InlineData(5, 320)]
    public void AQuietTrack_GoesAbove100_UpToLevel16(int ownVolume, int highestPercent)
    {
        var score = SongWithOwnVolume(ownVolume);

        Assert.Equal(100, new TrackMixer(score).VolumePercent(0));
        AssertHighestPercent(score, highestPercent);
    }

    [Fact]
    public void ATrackOfVolume5_CanReach13()
    {
        var score = SongWithOwnVolume(5);
        var mixer = new TrackMixer(score);

        mixer.SetVolume(0, 260);

        Assert.Equal(13, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(260, mixer.VolumePercent(0));
    }

    [Fact]
    public void ATrackSavedSilent_CanBeTurnedUpAfterOpeningTheSongAgain()
    {
        var score = SongWithOwnLevels();
        new TrackMixer(score).SetVolume(0, 0);
        using var folder = new TempFolder("mixer");
        string target = Path.Combine(folder.Path, "silent.gp");
        Assert.Equal("", new SongSaver(_ => "", _ => true, null, false).Save(score, target));
        var opened = ScoreReader.LoadFile(target);
        var mixer = new TrackMixer(opened);
        Assert.Equal(0, mixer.VolumePercent(0));

        mixer.SetVolume(0, 100);

        Assert.Equal(16, opened.Tracks[0].PlaybackInfo.Volume);
    }

    [Fact]
    public void ADuplicateOfATurnedDownTrack_CanBeTurnedUp()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        mixer.SetVolume(0, 25);
        Assert.True(new DuplicateTrackCommand(0).Apply(score).Success);
        // The copy has the source's own level, so it is at 25 percent of it too.
        Assert.Equal(25, mixer.VolumePercent(1));

        mixer.SetVolume(1, 100);

        Assert.Equal(12, score.Tracks[1].PlaybackInfo.Volume);
        Assert.Equal(3, score.Tracks[0].PlaybackInfo.Volume);
    }

    // ----- Volume and pan changes inside the song follow the mixer (R1-U07-005) -----

    private const int ChangeVolume = 10;
    private const int ChangeBalance = 4;
    private const long SecondBar = 3840;
    private const string TwoBars = "\\track \"A\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";

    private static void AddChange(Score score, int bar, AutomationType type, int value) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(new Automation { Type = type, Value = value, IsLinear = false });

    /// <summary>Volume 12 and the centre balance, with a change to volume 10 and balance 4 at bar 2.</summary>
    private static Score SongWithChanges(string song = TwoBars)
    {
        var score = TestSongs.FromAlphaTex(song);
        score.Tracks[0].PlaybackInfo.Volume = OwnVolume;
        score.Tracks[0].PlaybackInfo.Balance = OwnBalance;
        AddChange(score, 1, AutomationType.Volume, ChangeVolume);
        AddChange(score, 1, AutomationType.Balance, ChangeBalance);
        return score;
    }

    /// <summary>The value in force on the track's channel once everything at the tick is sent.</summary>
    private static int ControllerAt(Score score, int controller, long tick, int track = 0)
    {
        int channel = (int)score.Tracks[track].PlaybackInfo.PrimaryChannel;
        return MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Time <= tick && timed.Event is ControlChangeEvent change && change.Channel == channel && change.ControlNumber == controller)
            .Select(timed => (int)((ControlChangeEvent)timed.Event).ControlValue).Last();
    }

    [Theory]
    [InlineData(100, 80)]
    [InlineData(50, 40)]
    [InlineData(0, 0)]
    public void AVolumeChangeInTheSong_IsScaledByTheSlider(int percent, int expected)
    {
        var score = SongWithChanges();
        new TrackMixer(score).SetVolume(0, percent);

        Assert.Equal(expected, ControllerAt(score, 7, SecondBar));
    }

    [Fact]
    public void APanChangeInTheSong_MovesWithTheSlider_AndStaysInRange()
    {
        var score = SongWithChanges();
        var mixer = new TrackMixer(score);

        mixer.SetPan(0, 50);
        Assert.Equal((12 * 8, 8 * 8), (ControllerAt(score, 10, 0), ControllerAt(score, 10, SecondBar)));

        mixer.SetPan(0, -100);
        Assert.Equal(0, ControllerAt(score, 10, SecondBar));
    }

    [Fact]
    public void UndoAndReset_GiveBackTheSongsOwnSound_AndAnUntouchedMixerChangesNoByte()
    {
        var score = SongWithChanges();
        byte[] plain = MidiWriter.ToBytes(score);
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        Assert.Equal(100, mixer.VolumePercent(0));
        Assert.Equal(plain, MidiWriter.ToBytes(score));

        Assert.True(history.Do(new SetTrackVolumeCommand(mixer, 0, 50)).Success);
        history.Undo();
        Assert.Equal(plain, MidiWriter.ToBytes(score));

        mixer.SetVolume(0, 50);
        mixer.SetPan(0, 50);
        Assert.True(history.Do(new ResetTrackMixCommand(mixer, 0)).Success);
        Assert.Equal(plain, MidiWriter.ToBytes(score));
    }

    [Fact]
    public void AChangeInsideARepeat_IsScaledEveryTimeItIsPlayed()
    {
        var score = SongWithChanges("\\track \"A\" \\ro :4 0.6 0.6 0.6 0.6 | \\rc 2 0.6 0.6 0.6 0.6 |");
        new TrackMixer(score).SetVolume(0, 50);

        Assert.Equal(40, ControllerAt(score, 7, SecondBar));
        Assert.Equal(40, ControllerAt(score, 7, 3 * SecondBar));
    }

    [Fact]
    public void AfterAFade_TheVolumeGivenBack_IsTheScaledChange()
    {
        var score = SongWithChanges();
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[1].Fade = FadeType.VolumeSwell;
        new TrackMixer(score).SetVolume(0, 50);

        Assert.Equal(40, ControllerAt(score, 7, SecondBar + (2 * 960)));
    }

    [Fact]
    public void ADuplicateTrackAndADuplicateSection_FollowTheSliderToo()
    {
        var score = SongWithChanges();
        score.MasterBars[1].Section = new Section { Marker = "A", Text = "" };
        var mixer = new TrackMixer(score);
        mixer.SetVolume(0, 50);
        Assert.True(new DuplicateSectionCommand(1).Apply(score).Success);
        Assert.True(new DuplicateTrackCommand(0).Apply(score).Success);

        Assert.Equal(40, ControllerAt(score, 7, 2 * SecondBar));
        Assert.Equal(40, ControllerAt(score, 7, 2 * SecondBar, track: 1));

        mixer.SetVolume(0, 100);
        mixer.SetVolume(1, 100);
        Assert.Equal(80, ControllerAt(score, 7, 2 * SecondBar));
        Assert.Equal(80, ControllerAt(score, 7, 2 * SecondBar, track: 1));
    }

    [Fact]
    public void ANewPartOfATurnedDownTrack_CanBeTurnedUpAgain()
    {
        var score = SongWithChanges();
        new TrackMixer(score).SetVolume(0, 50);
        var items = Enumerable.Range(0, 2).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)).ToList();

        var part = NewPart.Build(score, items, out string problem);

        Assert.Equal("", problem);
        // A part is made through the Guitar Pro format, which holds no volume changes; the own level goes along.
        Assert.Equal(50, new TrackMixer(part!).VolumePercent(0));
    }

    [Fact]
    public void ATrackThatStartsSilent_KeepsItsFirstChange_WithAnUntouchedMixer()
    {
        var score = SongWithChanges();
        score.Tracks[0].PlaybackInfo.Volume = 0;
        AddChange(score, 0, AutomationType.Volume, 13);
        StartVolumeFixer.Fix(score);

        Assert.Equal(100, new TrackMixer(score).VolumePercent(0));
        Assert.Equal(13 * 8, ControllerAt(score, 7, 0));
    }

    [Fact]
    public void Mute_KeepsTheVolumeAndPan()
    {
        var mixer = new TrackMixer(SongWithOwnLevels());
        mixer.SetVolume(0, 25);
        mixer.SetPan(0, 25);

        mixer.SetMuted(0, true);

        Assert.Equal(25, mixer.VolumePercent(0));
        Assert.Equal(25, mixer.Pan(0));
        Assert.Equal([0], mixer.SilentTracks());
    }

    [Fact]
    public void GuitarProFile_KeepsVolumeAndPan()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        mixer.SetVolume(0, 50);
        mixer.SetPan(0, 50);
        using var folder = new TempFolder("mixer");
        string target = Path.Combine(folder.Path, "mixer.gp");

        Assert.Equal("", new SongSaver(_ => "", _ => true, null, false).Save(score, target));

        var info = ScoreReader.LoadFile(target).Tracks[0].PlaybackInfo;
        Assert.Equal(6, info.Volume);
        Assert.Equal(12, info.Balance);
    }

    [Fact]
    public void VolumeAndPan_SnapToTheWholeLevelsTheGuitarProFileHolds()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        mixer.SetVolume(0, 33);
        mixer.SetPan(0, 37);
        using var folder = new TempFolder("mixer");
        string target = Path.Combine(folder.Path, "mixer.gp");

        Assert.Equal("", new SongSaver(_ => "", _ => true, null, false).Save(score, target));

        var info = ScoreReader.LoadFile(target).Tracks[0].PlaybackInfo;
        Assert.Equal(4, info.Volume);
        Assert.Equal(11, info.Balance);
        Assert.Equal(33, mixer.VolumePercent(0));
        Assert.Equal(38, mixer.Pan(0));
    }

    [Fact]
    public void MidiFile_HasControllers7And10AtTheStartOfTheTracksChannel_AsTheLiveMessagesSendThem()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        mixer.SetVolume(0, 50);
        mixer.SetPan(0, 50);
        int channel = (int)score.Tracks[0].PlaybackInfo.PrimaryChannel;

        var controllers = ControllersAtStart(MidiWriter.ToBytes(score), channel);

        Assert.Equal(6 * 8, controllers.Last(change => change.ControlNumber == 7).ControlValue);
        Assert.Equal(12 * 8, controllers.Last(change => change.ControlNumber == 10).ControlValue);
        var live = mixer.LiveMessages(0).Where(message => message.Channel == channel).ToList();
        Assert.Equal(controllers.Last(change => change.ControlNumber == 7).ControlValue, live.Single(message => message.Data1 == 7).Data2);
        Assert.Equal(controllers.Last(change => change.ControlNumber == 10).ControlValue, live.Single(message => message.Data1 == 10).Data2);
    }

    [Fact]
    public void LevelsChanged_NamesTheTrack_ForEverySetAndRestore()
    {
        var mixer = new TrackMixer(SongWithOwnLevels());
        var changed = new List<int>();
        mixer.LevelsChanged += changed.Add;

        mixer.SetVolume(1, 20);
        mixer.SetPan(1, 0);
        mixer.Restore(1, mixer.OwnLevels(1));

        Assert.Equal([1, 1, 1], changed);
    }

    [Fact]
    public void Reset_GivesBackTheSongsOwnValues_AndIsRefusedWhenThereIsNothingToReset()
    {
        var score = SongWithOwnLevels();
        score.Tracks[0].PlaybackInfo.Balance = 5;
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        Assert.False(history.Do(new ResetTrackMixCommand(mixer, 0)).Success);

        mixer.SetVolume(0, 10);
        mixer.SetPan(0, 90);
        Assert.True(history.Do(new ResetTrackMixCommand(mixer, 0)).Success);

        Assert.Equal(OwnVolume, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(5, score.Tracks[0].PlaybackInfo.Balance);
        history.Undo();
        Assert.Equal(1, score.Tracks[0].PlaybackInfo.Volume);
        Assert.False(history.Do(new ResetTrackMixCommand(mixer, 7)).Success);
    }

    [Fact]
    public void OneDrag_IsOneUndoStep_ThatPutsBackTheValueBeforeTheDrag()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        var beforeDrag = mixer.LevelsOf(0);

        foreach (int percent in new[] { 75, 50, 25 })
        {
            mixer.SetVolume(0, percent);
        }

        Assert.True(history.Do(new SetTrackVolumeCommand(mixer, 0, 25, beforeDrag)).Success);

        Assert.Equal(1, history.UndoSteps);
        Assert.Equal("Undo Change track volume", history.UndoText);
        history.Undo();
        Assert.Equal(beforeDrag, mixer.LevelsOf(0));
        history.Redo();
        Assert.Equal(25, mixer.VolumePercent(0));
    }

    [Fact]
    public void PanDrag_IsOneUndoStep_AndKeepsTheVolume()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        mixer.SetVolume(0, 50);
        var beforeDrag = mixer.LevelsOf(0);
        mixer.SetPan(0, 25);
        mixer.SetPan(0, -75);

        Assert.True(history.Do(new SetTrackPanCommand(mixer, 0, -75, beforeDrag)).Success);

        Assert.Equal(50, mixer.VolumePercent(0));
        Assert.Equal(-75, mixer.Pan(0));
        history.Undo();
        Assert.Equal(beforeDrag, mixer.LevelsOf(0));
    }

    [Fact]
    public void ValuesOutsideTheRangeAreRefused_AndLeaveTheSongAsItWas()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        var before = mixer.LevelsOf(0);

        Assert.False(history.Do(new SetTrackVolumeCommand(mixer, 0, 134)).Success);
        Assert.False(history.Do(new SetTrackPanCommand(mixer, 0, -101)).Success);
        Assert.False(history.Do(new SetTrackVolumeCommand(mixer, 5, 50)).Success);

        Assert.Equal(0, history.UndoSteps);
        Assert.Equal(before, mixer.LevelsOf(0));
    }

    [Fact]
    public void MixerCommands_KeepPlayingWhileTheyAreDoneUndoneAndRedone_AnyOtherEditStopsIt()
    {
        var score = SongWithOwnLevels();
        var mixer = new TrackMixer(score);
        var history = new EditHistory(score);
        var keeps = new List<bool>();
        history.Changed += () => keeps.Add(history.ChangeKeepsPlaying);

        history.Do(new SetTrackVolumeCommand(mixer, 0, 50));
        history.Undo();
        history.Redo();
        history.Do(new SetTrackNameCommand(0, "Other", ""));
        history.MarkSaved();

        Assert.Equal([true, true, true, false, false], keeps);
        Assert.False(history.ChangeKeepsPlaying);
    }
}

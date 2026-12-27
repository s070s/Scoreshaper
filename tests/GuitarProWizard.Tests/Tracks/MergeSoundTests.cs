using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Chord = AlphaTab.Model.Chord;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Tracks;

/// <summary>Merged tracks play the first track's sound, volume and pan; texts and chord names of rest bars stay.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MergeSoundTests
{
    private const string FirstGuitar = "\\track \"A\" \\instrument 30 :1 3.6 | r | 3.6 |";
    private const string SecondGuitar = "\\track \"B\" \\instrument 29 :1 5.6 | 5.6 | 5.6 |";
    // alphaTab writes 960 ticks to a quarter note, so bar 2 of a 4/4 song starts here.
    private const long BarTwoTicks = 3840;

    private static IReadOnlyList<string> Merge(Score score) =>
        TrackOperationRunner.Apply(score, [new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" }], OperationTiming.BeforeSplit);

    private static Beat FirstBeat(Score score, int track, int bar) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[0];

    private static void Change(Beat beat, AutomationType type, int value) =>
        beat.Automations.Add(new Automation { Type = type, Value = value, RatioPosition = 0 });

    private static Score WithChangesOfTheSecondGuitar()
    {
        var score = TrackSongs.Build(FirstGuitar, SecondGuitar);
        var beat = FirstBeat(score, 1, 2);
        Change(beat, AutomationType.Instrument, 27);
        Change(beat, AutomationType.Bank, 1);
        Change(beat, AutomationType.Volume, 5);
        Change(beat, AutomationType.Balance, 3);
        return score;
    }

    private static List<Automation> Changes(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations)];

    private static void AssertOnlyTheFirstSound(Score score)
    {
        var changes = Changes(score);
        Assert.Equal([30.0], changes.Where(change => change.Type == AutomationType.Instrument).Select(change => change.Value).Distinct());
        Assert.DoesNotContain(changes, change => change.Type == AutomationType.Volume && change.Value == 5);
        Assert.DoesNotContain(changes, change => change.Type == AutomationType.Balance && change.Value == 3);
    }

    [Fact]
    public void Merge_PlaysTheFirstTracksSoundVolumeAndPan_AlsoInTheSavedFile()
    {
        var score = WithChangesOfTheSecondGuitar();
        var playback = score.Tracks[0].PlaybackInfo;
        var expected = ((int)playback.Program, (int)playback.Volume, (int)playback.Balance);

        Merge(score);

        AssertOnlyTheFirstSound(score);
        var saved = TrackSongs.RoundTrip(score);
        AssertOnlyTheFirstSound(saved);
        Assert.Equal([30], ProgramChanges(saved).Select(change => change.Program).Distinct());
        var kept = saved.Tracks[0].PlaybackInfo;
        Assert.Equal(expected, ((int)kept.Program, (int)kept.Volume, (int)kept.Balance));
    }

    [Fact]
    public void Merge_AChangeOfTheFirstTrackOnARestBar_IsStillThere()
    {
        var score = TrackSongs.Build(FirstGuitar, SecondGuitar);
        // A sound change, because alphaTab's Guitar Pro file, which the merge copies the song through, keeps no volume change.
        Change(FirstBeat(score, 0, 1), AutomationType.Instrument, 27);

        Merge(score);

        var saved = TrackSongs.RoundTrip(score);
        var changes = saved.Tracks[0].Staves[0].Bars[1].Voices.SelectMany(voice => voice.Beats.Take(1)).SelectMany(beat => beat.Automations);
        Assert.Contains(changes, change => change.Type == AutomationType.Instrument && change.Value == 27);
        Assert.Contains((BarTwoTicks, 27), ProgramChanges(score));
        Assert.Contains((BarTwoTicks, 27), ProgramChanges(saved));
    }

    /// <summary>Each MIDI program change with its time.</summary>
    private static List<(long Ticks, int Program)> ProgramChanges(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is ProgramChangeEvent)
            .Select(timed => (timed.Time, (int)((ProgramChangeEvent)timed.Event).ProgramNumber))];

    [Fact]
    public void Merge_ATextAndAChordNameOnARestBar_StayWhileTheOtherTrackPlays()
    {
        var score = TrackSongs.Build("\\track \"A\" :1 r | 3.6 |", "\\track \"B\" :1 5.6 | r |");
        FirstBeat(score, 0, 0).Text = "Fade Out";
        score.Tracks[1].Staves[0].AddChord("1", new Chord { Name = "G7", ShowDiagram = false });
        FirstBeat(score, 1, 1).ChordId = "1";

        var warnings = Merge(score);

        Assert.Empty(warnings);
        var bars = TrackSongs.RoundTrip(score).Tracks[0].Staves[0].Bars;
        Assert.Contains(bars[0].Voices.SelectMany(voice => voice.Beats), beat => beat.Text == "Fade Out");
        Assert.Contains(bars[1].Voices.SelectMany(voice => voice.Beats), beat => beat.Chord?.Name == "G7");
    }

    [Fact]
    public void Merge_FourPlayingVoices_StillMerge_AndTheWarningNamesTheBarWhoseTextWasLeftOut()
    {
        string[] parts = [.. Enumerable.Range(1, 4).Select(number => $"\\track \"G{number}\" :1 {number}.6 |"), "\\track \"G5\" :1 r |"];
        var score = TrackSongs.Build(parts);
        FirstBeat(score, 4, 0).Text = "Solo";

        var warnings = Merge(score);

        Assert.Single(score.Tracks);
        Assert.Equal(2, warnings.Count);
        Assert.Contains("bar 1", warnings[0]);
        Assert.Equal("Merge: 3 notes share a string with another voice (bar 1). Check song lists them.", warnings[1]);
    }

    [Fact]
    public void EditorMerge_TakesTheSoundVolumeAndPanOfTheJoinedTrackOut_AndUndoBringsThemBack()
    {
        var score = WithChangesOfTheSecondGuitar();

        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);

        AssertOnlyTheFirstSound(score);
        AssertOnlyTheFirstSound(TrackSongs.RoundTrip(score));
        EditTestHelper.AssertUndoAndRedo(WithChangesOfTheSecondGuitar(), new MergeTracksAsVoicesCommand([0, 1]));
    }

    [Fact]
    public void Merge_TakesThePedalOfTheJoinedTrack_WhenTheFirstHasNone()
    {
        var score = TrackSongs.TwoGuitars();
        PutPedal(score, 1, 0);

        var warnings = Merge(score);

        Assert.Empty(warnings);
        Assert.Equal(0, Assert.Single(score.Tracks[0].Staves[0].Bars[0].SustainPedals).RatioPosition);
        Assert.Single(TrackSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].SustainPedals);
    }

    [Fact]
    public void Merge_KeepsThePedalOfTheFirstTrack_AndNamesTheOtherOne()
    {
        var score = TrackSongs.TwoGuitars();
        PutPedal(score, 0, 0);
        PutPedal(score, 1, 0.5);

        var warnings = Merge(score);

        Assert.Contains("The sustain pedal of Rhythm Guitar was left out, because a staff has only one pedal.", Assert.Single(warnings), StringComparison.Ordinal);
        Assert.Equal(0, Assert.Single(score.Tracks[0].Staves[0].Bars[0].SustainPedals).RatioPosition);
    }

    private static void PutPedal(Score score, int track, double place)
    {
        var bar = score.Tracks[track].Staves[0].Bars[0];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = place });
    }
}

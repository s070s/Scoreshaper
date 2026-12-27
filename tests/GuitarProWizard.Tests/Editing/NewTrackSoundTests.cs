using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>New track from a selection plays what the source track plays at the selected bars, not what it starts with.</summary>
[Collection(AlphaTabCollection.Name)]
public class NewTrackSoundTests
{
    private const string Bar = "3.6 3.6 3.6 3.6 | ";

    // Above middle C, so a piano with two staves keeps these notes on the first one.
    private const string HighBar = "3.1 3.1 3.1 3.1 | ";

    private static Score Guitar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" \\instrument 29 :4 " + string.Concat(Enumerable.Repeat(Bar, 5)));
        score.Tracks[0].PlaybackInfo.Volume = 9;
        score.Tracks[0].PlaybackInfo.Balance = 3;
        return score;
    }

    private static NewTrackCommand SelectBar(int bar) => new([new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)]);

    private static void AssertNewTrack(Score score, int bar, int program)
    {
        var command = SelectBar(bar);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var copy = score.Tracks[1];
        Assert.Equal(program, (int)copy.PlaybackInfo.Program);
        Assert.Equal((9d, 3d), (copy.PlaybackInfo.Volume, copy.PlaybackInfo.Balance));
        command.Undo(score);
        Assert.Single(score.Tracks);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ASelectionBehindASoundChange_GetsTheLaterSound_AndTheSourcesVolumeAndPan()
    {
        var score = Guitar();
        Assert.True(new SetSoundChangeCommand(0, 2, 30).Apply(score).Success);

        AssertNewTrack(score, 4, 30);
    }

    [Fact]
    public void ASelectionBeforeAnyChange_GetsTheSoundOfTheStart()
    {
        var score = Guitar();
        Assert.True(new SetSoundChangeCommand(0, 2, 30).Apply(score).Success);

        AssertNewTrack(score, 0, 29);
    }

    [Fact]
    public void AVolumeChangedBeforeTheSelection_IsInForceInTheNewTrack()
    {
        var score = Guitar();
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 5 });

        Assert.True(SelectBar(4).Apply(score).Success);

        Assert.Equal([5d], VolumesOnBar5(score));
    }

    private static List<double> VolumesOnBar5(Score score) =>
        [.. score.Tracks[1].Staves[0].Bars[4].Voices[0].Beats[0].Automations.Where(change => change.Type == AutomationType.Volume).Select(change => change.Value)];

    /// <summary>The program, volume and pan each note of the track is played with, by its tick and pitch.</summary>
    private static Dictionary<(long Tick, int Pitch), string> PlayedWith(Score score, int track)
    {
        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        int channel = (int)score.Tracks[track].PlaybackInfo.PrimaryChannel;
        var events = MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.GetTimedEvents())
            .Where(timed => timed.Event is ChannelEvent sent && sent.Channel == channel)
            .OrderBy(timed => timed.Time).ThenBy(timed => timed.Event is NoteOnEvent);
        var played = new Dictionary<(long Tick, int Pitch), string>();
        int program = -1;
        int volume = -1;
        int pan = -1;
        foreach (var timed in events)
        {
            program = timed.Event is ProgramChangeEvent change ? change.ProgramNumber : program;
            volume = timed.Event is ControlChangeEvent loudness && loudness.ControlNumber == 7 ? loudness.ControlValue : volume;
            pan = timed.Event is ControlChangeEvent side && side.ControlNumber == 10 ? side.ControlValue : pan;
            if (timed.Event is NoteOnEvent note && note.Velocity > 0)
            {
                played[(timed.Time, note.NoteNumber)] = $"{program}/{volume}/{pan}";
            }
        }

        return played;
    }

    private static void Add(Score score, int bar, int beat, int voice = 0, int staff = 0)
    {
        var automations = score.Tracks[0].Staves[staff].Bars[bar].Voices[voice].Beats[beat].Automations;
        automations.Add(Automation.BuildInstrumentAutomation(false, 0, 40));
        automations.Add(new Automation { Type = AutomationType.Volume, Value = 5 });
        automations.Add(new Automation { Type = AutomationType.Balance, Value = 14 });
    }

    private static List<SelectedItem> Beats(int bar, params int[] beats) =>
        [.. beats.Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null))];

    private static void AssertPlaysAsTheSource(Score score, List<SelectedItem> selected)
    {
        var result = new NewTrackCommand(selected).Apply(score);

        Assert.True(result.Success, result.Message);
        var source = PlayedWith(score, 0);
        var copy = PlayedWith(score, 1);
        Assert.Equal(selected.Count, copy.Count);
        Assert.All(copy, note => Assert.Equal(source[note.Key], note.Value));
    }

    [Fact]
    public void AChangeOnAnUnselectedBeatOfTheFirstBar_IsPlayed()
    {
        var score = Guitar();
        Add(score, 1, 0);

        AssertPlaysAsTheSource(score, [.. Beats(1, 2, 3), .. Beats(2, 0)]);
    }

    [Fact]
    public void AChangeOnAnUnselectedBeatBetweenSelectedOnes_IsPlayed()
    {
        var score = Guitar();
        Add(score, 1, 2);

        AssertPlaysAsTheSource(score, [.. Beats(1, 0, 1, 3), .. Beats(2, 0)]);
    }

    [Fact]
    public void AChangeOnASelectedBeat_StandsThereOnce()
    {
        var score = Guitar();
        Add(score, 1, 2);

        AssertPlaysAsTheSource(score, Beats(1, 0, 1, 2, 3));
        Assert.Equal(3, score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[2].Automations.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void AChangeInTheSecondVoice_IsPlayed(int markedBar)
    {
        var score = Guitar();
        Assert.True(new MoveToVoiceCommand(Beats(markedBar, 1), 2).Apply(score).Success);
        Add(score, markedBar, 1, voice: 1);

        AssertPlaysAsTheSource(score, [.. Beats(1, 0, 2, 3), .. Beats(2, 0)]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void AChangeOnTheSecondStaff_IsPlayed(int markedBar)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument piano \\tuning E4 B3 G3 D3 A2 E2 :4 " + string.Concat(Enumerable.Repeat(HighBar, 3)));
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        Add(score, markedBar, 0, staff: 1);

        AssertPlaysAsTheSource(score, [.. Beats(1, 0, 2, 3), .. Beats(2, 0)]);
    }

    [Fact]
    public void ADrumTrack_GetsTheSourcesVolumeAndPan()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 42 38 42 | 36 42 38 42 |");
        score.Tracks[0].PlaybackInfo.Volume = 9;
        score.Tracks[0].PlaybackInfo.Balance = 3;

        AssertNewTrack(score, 1, (int)score.Tracks[0].PlaybackInfo.Program);
    }
}

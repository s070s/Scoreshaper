using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A sound, volume or pan change of a bar whose first voice is unused stands where the player reads it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HeardSoundTests
{
    private const long BarTicks = 3840;
    private const sbyte Whole = -2;
    private const sbyte Half = -1;
    private const sbyte Quarter = 0;
    private const int VolumeController = 7;
    private const int PanController = 10;
    private const int Distortion = 30;
    private const string TwoVoices = "\\title \"T\" . \\track \"G\" \\voice :1 3.6 | 3.6 \\voice :1 5.6 | 5.6";

    private static TestBeat Struck(sbyte duration, TestMix? mix = null) => new() { Duration = duration, Notes = [new TestNote(1, 0)], Mix = mix };

    private static TestBeat Unused(sbyte duration, TestMix? mix = null) => new() { Duration = duration, IsUnused = true, Mix = mix };

    /// <summary>Three bars with two half notes in voice 2; the first voice of the middle bar is the given unused beats.</summary>
    private static byte[] Song(params TestBeat[] unused) => new OldSongBuilder { SecondVoice = [Struck(Half), Struck(Half)] }
        .Build([[Struck(Whole)]], [unused], [[Struck(Whole)]]);

    private static IEnumerable<TimedEvent> Events(Score score) => MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents();

    private static List<(long Ticks, int Value)> Controllers(Score score, int controller) =>
        [.. Events(score)
            .Where(timed => timed.Event is ControlChangeEvent change && (int)(byte)change.ControlNumber == controller)
            .Select(timed => (timed.Time, (int)(byte)((ControlChangeEvent)timed.Event).ControlValue))];

    private static List<(long Ticks, int Program)> Programs(Score score) =>
        [.. Events(score)
            .Where(timed => timed.Event is ProgramChangeEvent)
            .Select(timed => (timed.Time, (int)(byte)((ProgramChangeEvent)timed.Event).ProgramNumber))];

    private static Bar BarAt(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar];

    private static void LeaveUnused(Score score, int bar)
    {
        BarAt(score, bar).Voices[0].Beats[0].IsEmpty = true;
        score.Finish(new AlphaTab.Settings());
    }

    private static void AddVolume(Beat beat, int volume) =>
        beat.Automations.Add(new Automation { Type = AutomationType.Volume, Value = volume });

    [Fact]
    public void AChangeOnAnUnusedFirstVoice_IsHeardAtThatBar()
    {
        var score = ScoreReader.Load(Song(Unused(Whole, new TestMix(Volume: 13, Pan: 3, Instrument: Distortion))));

        Assert.Contains((BarTicks, 104), Controllers(score, VolumeController));
        Assert.Contains((BarTicks, 24), Controllers(score, PanController));
        Assert.Contains((BarTicks, Distortion), Programs(score));
    }

    [Fact]
    public void AChangeInTheMiddleOfTheBar_GoesToTheFirstNoteAtOrAfterIt()
    {
        var score = ScoreReader.Load(Song(Unused(Quarter), Unused(Quarter, new TestMix(Volume: 13)), Unused(Half)));

        var volumes = Controllers(score, VolumeController);
        Assert.Contains((BarTicks + (BarTicks / 2), 104), volumes);
        Assert.DoesNotContain((BarTicks, 104), volumes);
        Assert.DoesNotContain((BarTicks + (BarTicks / 4), 104), volumes);
    }

    [Fact]
    public void AChangeAfterTheLastNoteStarts_GoesToTheNextBar()
    {
        var score = ScoreReader.Load(Song(Unused(Half), Unused(Quarter), Unused(Quarter, new TestMix(Volume: 13))));

        var volumes = Controllers(score, VolumeController);
        Assert.Contains((2 * BarTicks, 104), volumes);
        Assert.DoesNotContain((BarTicks, 104), volumes);
    }

    [Fact]
    public void AChangeOfTheSameKindThatTheUsedVoiceHas_Stays()
    {
        byte[] bytes = new OldSongBuilder { SecondVoice = [Struck(Half, new TestMix(Volume: 5)), Struck(Half)] }
            .Build([[Struck(Whole)]], [[Unused(Whole, new TestMix(Volume: 13))]]);

        var volumes = Controllers(ScoreReader.Load(bytes), VolumeController);

        Assert.Contains((BarTicks, 40), volumes);
        Assert.DoesNotContain((BarTicks, 104), volumes);
    }

    [Fact]
    public void AUsedFirstVoice_ABarEmptyInAllVoices_AndADrumStaff_KeepTheirChanges()
    {
        var used = TestSongs.FromAlphaTex(TwoVoices);
        var silent = TestSongs.FromAlphaTex(TwoVoices);
        var drums = TestSongs.FromAlphaTex(TwoVoices);
        LeaveUnused(drums, 1);
        BarAt(silent, 1).Voices[1].Beats[0].IsEmpty = true;
        LeaveUnused(silent, 1);
        drums.Tracks[0].Staves[0].IsPercussion = true;

        foreach (var score in new[] { used, silent, drums })
        {
            var beat = BarAt(score, 1).Voices[0].Beats[0];
            AddVolume(beat, 13);

            HeardSoundFixer.Fix(score);

            Assert.Single(beat.Automations, mark => mark.Type == AutomationType.Volume);
        }
    }

    [Fact]
    public void ASecondStaff_KeepsItsChanges()
    {
        var score = LowerStaffSongs.OpenPiano().Score;
        var bar = score.Tracks[0].Staves[1].Bars[1];
        var voice = new Voice();
        bar.AddVoice(voice);
        voice.AddBeat(new Beat());
        var beat = bar.Voices[0].Beats[0];
        foreach (var lowerBeat in bar.Voices[0].Beats)
        {
            lowerBeat.IsEmpty = true;
        }

        score.Finish(new AlphaTab.Settings());
        AddVolume(beat, 13);

        HeardSoundFixer.Fix(score);

        Assert.Single(beat.Automations, mark => mark.Type == AutomationType.Volume);
    }

    [Fact]
    public void OpeningTheSongTwice_GivesTheSameSong()
    {
        byte[] bytes = Song(Unused(Whole, new TestMix(Volume: 13, Instrument: Distortion)));

        Assert.Equal(EditTestHelper.SavedContent(ScoreReader.Load(bytes)), EditTestHelper.SavedContent(ScoreReader.Load(bytes)));
    }

    [Fact]
    public void ASavedGuitarProFile_SoundsTheSame_AndNamesNoSoundChangeAsLost()
    {
        var opened = ScoreReader.Load(Song(Unused(Whole, new TestMix(Instrument: Distortion))));

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(opened));

        Assert.Contains((BarTicks, Distortion), Programs(reopened));
        Assert.Equal(Programs(opened), Programs(reopened));
        Assert.Equal(Controllers(opened, VolumeController), Controllers(reopened, VolumeController));
        Assert.DoesNotContain(GuitarProSounds.ChangedParts(opened, reopened), part => part.Contains("sound change", StringComparison.Ordinal));
    }

    [Fact]
    public void APartThatStartsAtSuchABar_SetsTheSoundWhereItIsHeard()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        LeaveUnused(score, 0);
        var inForce = new Dictionary<AutomationType, double> { [AutomationType.Instrument] = Distortion, [AutomationType.Volume] = 5 };

        SoundCarrier.CarryIntoBar(score.Tracks[0], 0, startsAfterGap: true, inForce, new Dictionary<AutomationType, double>());

        Assert.Contains((0L, Distortion), Programs(score));
        Assert.Contains((0L, 40), Controllers(score, VolumeController));
    }

    [Fact]
    public void SoundChange_OnSuchABar_IsHeard_IsFoundAgainAfterASave_AndUndoes()
    {
        var score = ScoreReader.Load(Song(Unused(Whole)));
        var before = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        Assert.True(history.Do(new SetSoundChangeCommand(0, 1, Distortion)).Success);

        Assert.Contains((BarTicks, Distortion), Programs(score));
        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        Assert.Contains((BarTicks, Distortion), Programs(reopened));
        Assert.Equal("Distortion guitar", BarAt(reopened, 1).Voices[1].Beats[0].Text);
        Assert.True(new RemoveSoundChangeCommand(0, 1).Apply(reopened).Success);
        Assert.DoesNotContain((BarTicks, Distortion), Programs(reopened));
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SoundChange_OnARepeatBar_WritesItOutFirst_AndIsHeard(bool hasTheChangeAlready)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 3.6 | r |");
        var bar = BarAt(score, 1);
        bar.SimileMark = SimileMark.Simple;
        if (hasTheChangeAlready)
        {
            bar.Voices[0].Beats[0].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, Distortion));
        }

        var before = EditTestHelper.SavedContent(score);
        var command = new SetSoundChangeCommand(0, 1, Distortion);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Bar 2 repeated the bar before. Its notes are written out now, so you can change them.", result.Message);
        Assert.Equal(SimileMark.None, bar.SimileMark);
        Assert.Contains((BarTicks, Distortion), Programs(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TempoRamp_WritesItsWordOnTheHeardBeat()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        LeaveUnused(score, 0);
        var command = new TempoRampCommand(0, 0, 2, 140, 100, true);

        Assert.True(command.Apply(score).Success);

        var heard = BarAt(score, 0).Voices[1].Beats[0];
        Assert.Equal(TempoRampCommand.SlowDownText, heard.Text);
        command.Undo(score);
        Assert.True(string.IsNullOrEmpty(heard.Text));
    }
}

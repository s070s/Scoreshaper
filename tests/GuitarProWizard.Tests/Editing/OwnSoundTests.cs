using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A new sound for a track reaches every mark that only repeats the track's sound, and later sound changes keep their place (R11-M08-002).</summary>
[Collection(AlphaTabCollection.Name)]
public class OwnSoundTests
{
    private const int SteelGuitar = 25;
    private const int ChurchOrgan = 19;
    private const int CleanGuitar = 27;
    private const int Overdrive = 29;
    private const int Distortion = 30;
    private const int SynthBass = 38;

    private static Score Song(int bars, int program = SteelGuitar) =>
        TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" \\instrument {program} :4 {string.Concat(Enumerable.Repeat("0.4 2.4 3.4 5.4 | ", bars))}");

    private static void Mark(Score score, int bar, int program) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, program));

    /// <summary>Every sound mark of the track as "bar:program".</summary>
    private static string Marks(Score score) => string.Join(" ", ScoreFacts.AllBeats(score.Tracks[0]).SelectMany(beat => beat.Automations
        .Where(mark => mark.Type == AutomationType.Instrument).Select(mark => $"{beat.Voice.Bar.Index + 1}:{mark.Value}")));

    private static List<int> MidiPrograms(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks().SelectMany(chunk => chunk.Events)
            .OfType<ProgramChangeEvent>().Select(change => (int)(byte)change.ProgramNumber)];

    private static IEditCommand NewSound(string name) => name switch
    {
        "sound" => new ChangeSoundCommand(0, ChurchOrgan),
        "details" => new SetInstrumentCommand(0, Overdrive),
        _ => new ChangeInstrumentCommand(0, InstrumentSetups.Find("Banjo")!, false),
    };

    private static Score FourMarks()
    {
        var score = Song(25);
        Mark(score, 8, SteelGuitar);
        Mark(score, 16, SteelGuitar);
        Mark(score, 24, Distortion);
        return score;
    }

    [Theory]
    [InlineData("sound", 19)]
    [InlineData("details", 29)]
    [InlineData("instrument", 105)]
    public void ANewSound_ChangesEveryMarkThatRepeatsTheOldOne_AndStopsAtAnotherSound(string name, int program)
    {
        var score = FourMarks();

        var result = NewSound(name).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"1:{program} 9:{program} 17:{program} 25:{Distortion}", Marks(score));
        Assert.DoesNotContain(SteelGuitar, MidiPrograms(score));
        EditTestHelper.AssertUndoRestoresBytes(FourMarks(), NewSound(name));
    }

    private static Score StartsWithAnotherSoundThanItsNumber()
    {
        var score = Song(17, Distortion);
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Automations.First(mark => mark.Type == AutomationType.Instrument).Value = CleanGuitar;
        Mark(score, 8, CleanGuitar);
        Mark(score, 16, Distortion);
        return score;
    }

    [Theory]
    [InlineData("sound", 19)]
    [InlineData("details", 29)]
    public void TheOwnSound_IsTheOneTheTrackStartsWith(string name, int program)
    {
        var score = StartsWithAnotherSoundThanItsNumber();

        var result = NewSound(name).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"1:{program} 9:{program} 17:{Distortion}", Marks(score));
        EditTestHelper.AssertUndoRestoresBytes(StartsWithAnotherSoundThanItsNumber(), NewSound(name));
    }

    [Fact]
    public void ASoundTheMusicianSetWithSoundChange_StaysWithAllThatFollows()
    {
        var score = Song(17);
        Mark(score, 8, SteelGuitar);
        score.Tracks[0].Staves[0].Bars[8].Voices[0].Beats[0].Text = InstrumentFamilies.SoundName(SteelGuitar);
        Mark(score, 16, SteelGuitar);

        var result = new ChangeSoundCommand(0, ChurchOrgan).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"1:{ChurchOrgan} 9:{SteelGuitar} 17:{SteelGuitar}", Marks(score));
    }

    private static string SoundsOfTrack(Score score, int track) => string.Join(" ", ScoreFacts.AllBeats(score.Tracks[track])
        .SelectMany(beat => beat.Automations).Where(mark => mark.Type == AutomationType.Instrument).Select(mark => $"{mark.Value}"));

    [Fact]
    public void OtherTracks_AndTheKitOfADrumTrack_KeepTheirMarks()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . \\track \"G\" \\instrument 25 :4 0.4 2.4 3.4 5.4 | \\track \"H\" \\instrument 25 :4 0.4 2.4 3.4 5.4 | \\track \"D\" \\instrument percussion :4 42 38 42 38 |");
        string other = SoundsOfTrack(score, 1);
        string drums = SoundsOfTrack(score, 2);

        var result = new ChangeSoundCommand(0, ChurchOrgan).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"{ChurchOrgan}", SoundsOfTrack(score, 0));
        Assert.Equal(other, SoundsOfTrack(score, 1));
        Assert.Equal(drums, SoundsOfTrack(score, 2));
    }

    private static Score PianoWithMarksInTwoStavesAndVoices()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument 0 :4 c5 c3 c5 c3 | c5 c3 c5 c3 | c5 c3 c5 c3 |");
        var split = new SetStavesCommand(0, true).Apply(score);
        Assert.True(split.Success, split.Message);
        var staves = score.Tracks[0].Staves;
        staves[1].Bars[1].Voices[0].Beats[0].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 0));
        staves[0].Bars[2].Voices[0].Beats[0].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 0));
        return score;
    }

    [Fact]
    public void RepeatedMarks_OfBothStavesFollow_AndUndoGivesEveryMarkBack()
    {
        var score = PianoWithMarksInTwoStavesAndVoices();

        var result = new ChangeSoundCommand(0, ChurchOrgan).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"{ChurchOrgan} {ChurchOrgan} {ChurchOrgan}", SoundsOfTrack(score, 0));
        EditTestHelper.AssertUndoRestoresBytes(PianoWithMarksInTwoStavesAndVoices(), new ChangeSoundCommand(0, ChurchOrgan));
    }

    private static IEditCommand Tool(string name) => name switch
    {
        "duplicate section" => new DuplicateSectionCommand(0),
        "repeat selected" => new RepeatSelectedCommand([.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(Beat(0, beat), null))], 2),
        "bar before" => new InsertBarsCommand(0, 1),
        "grace note" => new GraceNoteCommand([new SelectedItem(Beat(0, 0), null)]),
        _ => new InsertBeatCommand(Beat(0, 0), Duration.Quarter),
    };

    private static Score WithSection()
    {
        var score = Song(3);
        var named = new SetSectionCommand(0, new SectionMarker("A", "Intro")).Apply(score);
        Assert.True(named.Success, named.Message);
        return score;
    }

    [Theory]
    [InlineData("duplicate section")]
    [InlineData("repeat selected")]
    [InlineData("bar before")]
    [InlineData("grace note")]
    [InlineData("inserted note")]
    public void AfterATool_ANewSoundIsStillHeardEverywhere(string tool)
    {
        var score = WithSection();
        var applied = Tool(tool).Apply(score);
        Assert.True(applied.Success, applied.Message);

        var result = new ChangeSoundCommand(0, ChurchOrgan).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain(SteelGuitar, MidiPrograms(score));
    }

    private static Score WithChangeAtBarTwo(string alphaTex)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var changed = new SetSoundChangeCommand(0, 1, SynthBass).Apply(score);
        Assert.True(changed.Success, changed.Message);
        return score;
    }

    private static Score OneVoice() => WithChangeAtBarTwo("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |");

    private static Score TwoVoices() =>
        WithChangeAtBarTwo("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice r.1 | :1 7.5 | r.1 |");

    private static string Sounds(Score score) => string.Join(" / ", SoundCarrier.ReadSoundsAtBarStarts(score.Tracks[0])
        .Select(sounds => string.Join(",", sounds.OrderBy(sound => sound.Key).Select(sound => $"{sound.Key}={sound.Value}"))));

    /// <summary>The sound at every bar start stays, the change is where it is heard (with its name), Undo gives the same bytes, and it can be taken off again.</summary>
    private static void AssertChangeStays(Func<Score> open, Func<IEditCommand> command)
    {
        var score = open();
        string sounds = Sounds(score);

        var result = command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounds, Sounds(score));
        var heard = SoundPlace.HeardBeat(score.Tracks[0].Staves[0].Bars[1])!;
        Assert.Contains(heard.Automations, mark => mark.Type == AutomationType.Instrument && (int)mark.Value == SynthBass);
        Assert.Equal(InstrumentFamilies.SoundName(SynthBass), heard.Text);
        EditTestHelper.AssertUndoRestoresBytes(open(), command());
        var removed = new RemoveSoundChangeCommand(0, 1).Apply(score);
        Assert.True(removed.Success, removed.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SwapAndCopyVoice_KeepTheSoundChangeOfALaterBar(bool swap) =>
        AssertChangeStays(TwoVoices, () => new CopyVoiceCommand(0, 0, 1, 1, 2, 1, swap));

    [Fact]
    public void MoveToVoice_KeepsTheSoundChangeOfALaterBar() =>
        AssertChangeStays(OneVoice, () => new MoveToVoiceCommand([new SelectedItem(Beat(1, 0), null)], 2));

    [Fact]
    public void AGraceNoteBeforeTheFirstBeat_TakesTheSoundChange() =>
        AssertChangeStays(OneVoice, () => new GraceNoteCommand([new SelectedItem(Beat(1, 0), null)]));
}

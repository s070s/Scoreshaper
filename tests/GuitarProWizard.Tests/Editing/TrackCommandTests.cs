using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class TrackCommandTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TrackA = "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | ";
    private const string TrackB = "\\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | ";
    private const string TrackC = "\\track \"C\" :4 7.6 7.6 7.6 7.6 | r r r r | ";
    private const string ThreeTracks = Header + TrackA + TrackB + TrackC;
    private const int OverdrivenGuitar = 29;
    private const int Piano = 0;
    private const int ElectricBass = 33;
    private const int HighestGuitarFret = 24;

    /// <summary>Steel guitar, overdriven guitar, FX 1, honky-tonk piano and synth lead 6: names that need the sentence-case rule and the kept "FX".</summary>
    private static readonly int[] SampleSoundPrograms = [25, 29, 96, 3, 85];

    private static Score Reopened(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private static string[] Names(Score score) => score.Tracks.Select(track => track.Name).ToArray();

    /// <summary>The instrument (program) the saved MIDI file sets on each channel.</summary>
    private static List<(int Channel, int Program)> MidiPrograms(Score score) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks().SelectMany(chunk => chunk.Events)
            .OfType<ProgramChangeEvent>().Select(change => ((int)(byte)change.Channel, (int)(byte)change.ProgramNumber)).ToList();

    private static List<MidiEvent> EventsOf(byte[] midi) => MidiFile.Read(new MemoryStream(midi)).GetTrackChunks().SelectMany(chunk => chunk.Events).ToList();

    /// <summary>Saved and reopened as expected (notes and track count), MIDI saves, undo gives the same content.</summary>
    private static void Prove(string song, Func<IEditCommand> command, string expectedSong)
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), command(), expectedSong);
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), command());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command());
    }

    [Fact]
    public void AddTrack_Guitar_HasStaffAndTabInEveryBarAndItsOwnSoundAndChannels()
    {
        Prove(Header + TrackA + TrackB, () => new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Lead"),
            Header + TrackA + TrackB + "\\track \"Lead\" r.1 | r.1 |");

        var score = TestSongs.FromAlphaTex(Header + TrackA + TrackB);
        Assert.True(new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Lead").Apply(score).Success);
        var added = Reopened(score).Tracks[2];

        Assert.Equal("Lead", added.Name);
        Assert.Equal(OverdrivenGuitar, added.PlaybackInfo.Program);
        Assert.True(added.Staves[0].ShowStandardNotation && added.Staves[0].ShowTablature);
        Assert.Equal(6, added.Staves[0].Tuning.Count);
        var imported = TestSongs.FromAlphaTex(Header + "\\track \"G\" \\instrument 29 :4 0.6 |");
        Assert.Equal(imported.Tracks[0].Staves[0].DisplayTranspositionPitch, added.Staves[0].DisplayTranspositionPitch);
        Assert.Equal(2, added.Staves[0].Bars.Count);

        var channels = score.Tracks.Select(track => (int)track.PlaybackInfo.PrimaryChannel).ToList();
        Assert.Equal(3, channels.Distinct().Count());
        Assert.Contains((channels[2], OverdrivenGuitar), MidiPrograms(score));
    }

    [Fact]
    public void AddTrack_BassAndPiano_BassHasTabAndPianoHasOnlyTheStaff()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new AddTrackCommand(InstrumentFamily.Bass, ElectricBass, "Bass").Apply(score).Success);
        Assert.True(new AddTrackCommand(InstrumentFamily.Keys, Piano, "Piano").Apply(score).Success);
        var reopened = Reopened(score);

        Assert.Equal(4, reopened.Tracks[1].Staves[0].Tuning.Count);
        Assert.True(reopened.Tracks[1].Staves[0].ShowTablature);
        Assert.False(reopened.Tracks[2].Staves[0].IsStringed);
        Assert.False(reopened.Tracks[2].Staves[0].ShowTablature);
        Assert.Contains(((int)reopened.Tracks[2].PlaybackInfo.PrimaryChannel, Piano), MidiPrograms(score));
    }

    [Fact]
    public void AddTrack_RefusesAWrongSoundAndABlankName()
    {
        AssertRefused(TwoBars, new AddTrackCommand(InstrumentFamily.Bass, OverdrivenGuitar, "Bass"), "Sound 29 is not a Bass sound.");
        AssertRefused(TwoBars, new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, " "), "Give the track a name.");
    }

    [Fact]
    public void AddTrack_Drums_GetsADrumStaffWithTheStandardKitOnTheDrumChannel_TakesHits_AndDeletes()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);
        var add = new AddTrackCommand(InstrumentFamily.Drums, 0, "Drums");
        Assert.True(add.Apply(score).Success);
        var hit = new AddDrumHitCommand(new BeatPosition(1, 0, 0, 0, 0), 38);
        Assert.True(hit.Apply(score).Success, "hit");
        var kick = new AddDrumHitCommand(new BeatPosition(1, 0, 1, 0, 0), 36);
        Assert.True(kick.Apply(score).Success, "kick");

        var drums = Reopened(score).Tracks[1];
        Assert.True(drums.Staves[0].IsPercussion);
        Assert.Equal((9, 9), ((int)drums.PlaybackInfo.PrimaryChannel, (int)drums.PlaybackInfo.SecondaryChannel));
        Assert.NotEmpty(drums.PercussionArticulations);
        // Each bar of the new track keeps its own music when the song is saved.
        Assert.Equal(38, MusicReader.SoundingPitch(drums.Staves[0].Bars[0].Voices[0].Beats[0].Notes.Single()));
        Assert.Equal(36, MusicReader.SoundingPitch(drums.Staves[0].Bars[1].Voices[0].Beats[0].Notes.Single()));
        Assert.Equal(score.MasterBars.Count, drums.Staves[0].Bars.Count);

        var delete = new DeleteTrackCommand(1);
        Assert.True(delete.Apply(score).Success);
        Assert.Single(score.Tracks);
        delete.Undo(score);
        kick.Undo(score);
        hit.Undo(score);
        add.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    /// <summary>The notes of one track as (bar, voice, beat, string, fret, pitch, length, tied), for comparing a copy with its source.</summary>
    private static List<(int Bar, int Voice, int Beat, double String, double Fret, double Pitch, double Length, bool Tied)> MusicOf(Track track) =>
        [.. track.Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes.Select(note =>
            ((int)beat.Voice.Bar.Index, (int)beat.Voice.Index, (int)beat.Index, note.String, note.Fret, note.RealValue, beat.PlaybackDuration, note.IsTieDestination)))];

    [Fact]
    public void DuplicateTrack_Twice_GivesTwoNames()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Lead\" :1 0.6 |");

        Assert.True(new DuplicateTrackCommand(0).Apply(score).Success);
        Assert.True(new DuplicateTrackCommand(0).Apply(score).Success);

        Assert.Equal(["Lead", "Lead copy 2", "Lead copy"], Names(score));
    }

    [Fact]
    public void DuplicateTrack_PutsAFullCopyRightAfterTheTrack_TiesAndTupletsIncluded_AndUndoTakesItOut()
    {
        const string Song = Header + "\\track \"A\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 -.6 :8 3.5 {tu 3} 3.5 {tu 3} 3.5 {tu 3} :4 0.6 | 5.6 5.6 5.6 5.6 | " + TrackC;
        var score = TestSongs.FromAlphaTex(Song);
        score.Tracks[0].Staves[0].Capo = 2;
        var before = EditTestHelper.SavedContent(score);
        var command = new DuplicateTrackCommand(0);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["A", "A copy", "C"], Names(score));
        var reopened = Reopened(score);
        Assert.Equal(MusicOf(reopened.Tracks[0]), MusicOf(reopened.Tracks[1]));
        Assert.Contains(MusicOf(reopened.Tracks[1]), note => note.Tied);
        Assert.Equal(3, reopened.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.Count(beat => beat.TupletNumerator == 3));
        Assert.Equal(reopened.Tracks[0].Staves[0].Tuning, reopened.Tracks[1].Staves[0].Tuning);
        Assert.Equal(2, reopened.Tracks[1].Staves[0].Capo);
        Assert.NotEqual(score.Tracks[0].PlaybackInfo.PrimaryChannel, score.Tracks[1].PlaybackInfo.PrimaryChannel);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DuplicateTrack_OfADrumTrack_KeepsTheDrumsOnTheDrumChannel()
    {
        var score = TestSongs.FromAlphaTex(Header + TrackA + "\\track \"Drums\" \\instrument percussion :4 36 42 38 42 | 36 36 38 r | ");

        Assert.True(new DuplicateTrackCommand(1).Apply(score).Success);

        var reopened = Reopened(score);
        Assert.Equal(3, reopened.Tracks.Count);
        Assert.True(reopened.Tracks[2].Staves[0].IsPercussion);
        Assert.Equal(9, (int)reopened.Tracks[2].PlaybackInfo.PrimaryChannel);
        var sounds = (Track track) => track.Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => string.Join(",", beat.Notes.Select(MusicReader.SoundingPitch))).ToList();
        Assert.Equal(sounds(reopened.Tracks[1]), sounds(reopened.Tracks[2]));
    }

    [Fact]
    public void AddTrackChoices_OfferEveryInstrument_TheTuningsOfGuitarsAndBasses_AndAFreeName()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);

        Assert.Equal(1 + 128, AddTrackChoices.Lines(withDrums: true).Count);
        Assert.Equal((InstrumentFamily.Drums, 0), (AddTrackChoices.Find("Drums")!.Family, AddTrackChoices.Find("Drums")!.Program));
        Assert.Equal((InstrumentFamily.Bass, 33), (AddTrackChoices.Find("Electric bass (finger)")!.Family, AddTrackChoices.Find("Electric bass (finger)")!.Program));
        Assert.Null(AddTrackChoices.Find("Electric Bass (finger)"));
        Assert.Null(AddTrackChoices.Find("Kazoo"));
        var guitar = AddTrackChoices.TuningsFor(InstrumentFamily.Guitars);
        Assert.Equal("6 strings: Standard", guitar[0].Name);
        Assert.Equal([40, 45, 50, 55, 59, 64], guitar[0].LowToHigh);
        Assert.Contains(guitar, choice => choice.LowToHigh.Length == 8);
        Assert.Equal([28, 33, 38, 43], AddTrackChoices.TuningsFor(InstrumentFamily.Bass)[0].LowToHigh);
        Assert.Empty(AddTrackChoices.TuningsFor(InstrumentFamily.Keys));
        Assert.Equal(("Piano", "B 2"), (AddTrackChoices.FreeName(score, "Piano"), AddTrackChoices.FreeName(score, "B")));
    }

    [Fact]
    public void SoundList_Has128SoundsIn16FamiliesOfEightPlusDrums_InSentenceCase_AndAnExistingTrackDoesNotGetDrums()
    {
        var lines = AddTrackChoices.Lines(withDrums: true);
        var pitched = AddTrackChoices.Lines(withDrums: false);

        Assert.Equal(["Drums"], lines.Take(1).Select(line => line.Group));
        Assert.Equal(pitched, lines.Skip(1));
        Assert.Equal(16, pitched.Select(line => line.Group).Distinct().Count());
        Assert.All(pitched.GroupBy(line => line.Group), family => Assert.Equal(8, family.Count()));
        Assert.Equal(InstrumentFamilies.SoundFamilies, pitched.Select(line => line.Group).Distinct());
        Assert.Equal(Enumerable.Range(0, 128), pitched.Select(line => line.Choice.Program));
        Assert.DoesNotContain(pitched, line => line.Choice.Family == InstrumentFamily.Drums);
        Assert.Equal(["Acoustic guitar (steel)", "Overdriven guitar", "FX 1 (rain)", "Honky-tonk piano", "Synth lead 6 (vowel)"],
            SampleSoundPrograms.Select(program => pitched[program].Name));
        Assert.Equal(("Guitar", "Percussive"), (pitched[25].Group, pitched[115].Group));
        Assert.All(pitched, line => Assert.True(line.Name == InstrumentFamilies.SoundName(line.Choice.Program) && char.IsUpper(line.Name[0])));
    }

    [Fact]
    public void SoundList_FindBox_KeepsTheLinesWithTheTextInTheirNameInAnyCase_AsFindASongDoes()
    {
        Assert.Equal(129, AddTrackChoices.Matching(true, "").Count);
        Assert.Equal(129, AddTrackChoices.Matching(true, "  ").Count);
        Assert.Equal(["Acoustic guitar (nylon)", "Acoustic guitar (steel)"], AddTrackChoices.Matching(false, " ACOUSTIC GUITAR ").Select(line => line.Name));
        Assert.Contains(AddTrackChoices.Matching(true, "drum"), line => line.Name == "Drums");
        Assert.DoesNotContain(AddTrackChoices.Matching(false, "drum"), line => line.Name == "Drums");
        Assert.Empty(AddTrackChoices.Matching(true, "kazoo"));
    }

    [Fact]
    public void SoundList_ClickPlaysAShortChordOnTheTracksMiddleNoteWithThatSound()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 0.6 12.1 | r r r r |");
        var track = score.Tracks[0];
        var lowest = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Min(note => (int)note.RealValue);
        var highest = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Max(note => (int)note.RealValue);
        int middle = (lowest + highest) / 2;

        Assert.Equal([middle, middle + 4, middle + 7], AddTrackChoices.ChordOnMiddleNote(track));
        Assert.Equal([60, 64, 67], AddTrackChoices.ChordOnMiddleNote(null));

        var events = EventsOf(AddTrackChoices.PreviewMidi(track, AddTrackChoices.Find("Violin")!)!);
        Assert.Equal(40, (int)events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
        Assert.Equal([middle, middle + 4, middle + 7], events.OfType<NoteOnEvent>().Select(note => (int)note.NoteNumber));
        Assert.Equal(25, (int)track.PlaybackInfo.Program);

        var drumEvents = EventsOf(AddTrackChoices.PreviewMidi(null, AddTrackChoices.Find("Drums")!)!);
        Assert.All(drumEvents.OfType<NoteOnEvent>(), note => Assert.Equal(9, (int)(byte)note.Channel));
    }

    [Fact]
    public void SoundNameOf_IsTheSentenceCaseNameOrDrums()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        Assert.True(new ChangeSoundCommand(1, OverdrivenGuitar).Apply(score).Success);
        score.Tracks[2].Staves[0].IsPercussion = true;

        Assert.Equal(["Acoustic guitar (steel)", "Overdriven guitar", "Drums"], score.Tracks.Select(AddTrackChoices.SoundNameOf));
    }

    [Fact]
    public void ChangeSound_SetsOnlyTheProgram_KeepsTuningAndStaff_IsKeptInTheWrittenGpAndMid_AndUndoAndRedoGoBack()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var staff = score.Tracks[1].Staves[0];
        var tuningBefore = staff.Tuning.ToList();
        var viewBefore = (staff.ShowStandardNotation, staff.ShowTablature, staff.IsStringed);
        var notesBefore = EditTestHelper.NoteFacts(score);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new ChangeSoundCommand(1, Piano)).Success);

        Assert.Equal(1, history.UndoSteps);
        Assert.Equal(Piano, (int)score.Tracks[1].PlaybackInfo.Program);
        Assert.Equal(25, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(tuningBefore, staff.Tuning.ToList());
        Assert.Equal(viewBefore, (staff.ShowStandardNotation, staff.ShowTablature, staff.IsStringed));
        Assert.Equal(notesBefore, EditTestHelper.NoteFacts(score));
        Assert.Equal(Piano, (int)Reopened(score).Tracks[1].PlaybackInfo.Program);
        Assert.Contains((2, Piano), MidiPrograms(score));
        Assert.Equal(tuningBefore, Reopened(score).Tracks[1].Staves[0].Tuning.ToList());
        var after = EditTestHelper.SavedContent(score);

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(25, (int)score.Tracks[1].PlaybackInfo.Program);
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
        Assert.Equal(Piano, (int)score.Tracks[1].PlaybackInfo.Program);
    }

    [Fact]
    public void ChangeSound_AcceptsAnySoundOfAnyFamily_AndTheStaffShiftFollowsGuitarAndBass()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var staff = score.Tracks[0].Staves[0];
        double guitarShift = staff.DisplayTranspositionPitch;

        Assert.True(new ChangeSoundCommand(0, 73).Apply(score).Success); // a flute on a guitar's strings
        Assert.True(staff.IsStringed);
        Assert.Equal(guitarShift + 12, staff.DisplayTranspositionPitch);

        Assert.True(new ChangeSoundCommand(0, ElectricBass).Apply(score).Success);
        Assert.Equal(guitarShift, staff.DisplayTranspositionPitch);
    }

    [Fact]
    public void ChangeSound_Refuses_ADrumTrack_ANoSuchTrack_ASoundOutsideTheList_AndTheSoundTheTrackHas()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        score.Tracks[1].Staves[0].IsPercussion = true;

        Assert.Equal("A drum track has no strings, tuning or sound to change.", new ChangeSoundCommand(1, Piano).Apply(score).Message);
        AssertRefused(ThreeTracks, new ChangeSoundCommand(3, Piano), "There is no such track in this song.");
        AssertRefused(ThreeTracks, new ChangeSoundCommand(0, 128), "Sound 128 is not one of the 128 General MIDI sounds.");
        AssertRefused(ThreeTracks, new ChangeSoundCommand(0, -1), "Sound -1 is not one of the 128 General MIDI sounds.");
        AssertRefused(ThreeTracks, new ChangeSoundCommand(0, 25), "This track has this sound already.");
    }

    [Fact]
    public void ChangeSound_FirstBeatSoundFollows_AndLaterSoundChangesStay()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var bars = score.Tracks[0].Staves[0].Bars;
        var first = Automation.BuildInstrumentAutomation(false, 0, 25);
        var later = Automation.BuildInstrumentAutomation(false, 0, ElectricBass);
        bars[0].Voices[0].Beats[0].Automations.Add(first);
        bars[1].Voices[0].Beats[0].Automations.Add(later);
        var command = new ChangeSoundCommand(0, Piano);

        Assert.True(command.Apply(score).Success);
        Assert.Equal((Piano, ElectricBass), ((int)first.Value, (int)later.Value));

        command.Undo(score);
        Assert.Equal((25, ElectricBass), ((int)first.Value, (int)later.Value));
    }

    /// <summary>
    /// The song a sound is changed in, three ways a track can start: a song read from a file (its first beat has the sound), a track whose first beat has no sound change,
    /// and a track added in the editor. alphaTab's Guitar Pro writer keeps a track's sound only as the instrument change on its first beat; it ignores the track's program number
    /// when one is there, so a program set alone comes back as the old sound (the probe's program 29 coming back as 25 was that, not a table of sounds).
    /// </summary>
    private static (Score Score, int Track) SongWithATrackAt(string start, int program)
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        int track = start == "added" ? 1 : 0;
        if (start == "added")
        {
            Assert.True(new AddTrackCommand(InstrumentFamily.Keys, Piano, "K").Apply(score).Success);
        }

        if (start == "no first sound")
        {
            var firstBeat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
            RemoveSounds(firstBeat);
        }

        // The track starts at another sound than the one the test changes it to (the first try is refused when the track has that other sound already).
        new ChangeSoundCommand(track, (program + 1) % 128).Apply(score);
        Assert.NotEqual(program, (int)score.Tracks[track].PlaybackInfo.Program);
        return (score, track);
    }

    private static void RemoveSounds(Beat beat)
    {
        foreach (var sound in beat.Automations.Where(automation => automation.Type == AutomationType.Instrument).ToList())
        {
            beat.Automations.Remove(sound);
        }
    }

    public static TheoryData<string> TrackStarts => new("read from a file", "no first sound", "added");

    [Theory]
    [MemberData(nameof(TrackStarts))]
    public void ChangeSound_Every128Program_IsKeptByAMidiSave_AndByAGuitarProSave_NoneIsLost(string start)
    {
        var lostInGuitarPro = new List<int>();
        for (int program = 0; program < 128; program++)
        {
            var (score, track) = SongWithATrackAt(start, program);
            Assert.True(new ChangeSoundCommand(track, program).Apply(score).Success);

            int channel = (int)score.Tracks[track].PlaybackInfo.PrimaryChannel;
            Assert.Contains((channel, program), MidiPrograms(score));
            if ((int)Reopened(score).Tracks[track].PlaybackInfo.Program != program)
            {
                lostInGuitarPro.Add(program);
            }
        }

        // The count of the programs a Guitar Pro save cannot keep: none.
        Assert.Empty(lostInGuitarPro);
    }

    [Fact]
    public void ChangeSound_ATrackWithoutAFirstBeatSound_GetsOne_AndUndoTakesItAway()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var firstBeat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        RemoveSounds(firstBeat);
        var command = new ChangeSoundCommand(0, Piano);

        Assert.True(command.Apply(score).Success);
        Assert.Equal([Piano], firstBeat.Automations.Where(automation => automation.Type == AutomationType.Instrument).Select(automation => (int)automation.Value));

        command.Undo(score);
        Assert.DoesNotContain(firstBeat.Automations, automation => automation.Type == AutomationType.Instrument);
    }

    [Fact]
    public void GuitarProSave_NamesASoundItDoesNotKeepAndTheOneItBecomes_AMidiSaveAndAKeptSoundGiveNoWarning()
    {
        // The file keeps a track's sound only on its first beat: without one there, the sound comes back as the piano.
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.Tracks[0].PlaybackInfo.Program = OverdrivenGuitar;
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Automations.Clear();
        var saver = new SongSaver(_ => "", _ => true, null, false);
        using var folder = new TempFolder("soundwarning");

        Assert.Equal("", saver.Save(score, Path.Combine(folder.Path, "a.gp"), null, out string guitarProWarning));
        Assert.Equal("", saver.Save(score, Path.Combine(folder.Path, "a.mid"), null, out string midiWarning));

        Assert.Contains($"the sound of the track {score.Tracks[0].Name} (Overdriven guitar) became Acoustic grand piano", guitarProWarning);
        Assert.Equal("", midiWarning);
        Assert.Equal(OverdrivenGuitar, (int)score.Tracks[0].PlaybackInfo.Program);

        Assert.True(new ChangeSoundCommand(0, Piano).Apply(score).Success);
        Assert.Equal("", saver.Save(score, Path.Combine(folder.Path, "b.gp"), null, out string keptWarning));
        Assert.Equal("", keptWarning);
    }

    private static int TrackChannel(Score score, int track) => (int)score.Tracks[track].PlaybackInfo.PrimaryChannel;

    private static List<double> SoundChangesAt(Score score, int track, int bar) =>
        [.. score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Where(automation => automation.Type == AutomationType.Instrument).Select(automation => automation.Value)];

    [Fact]
    public void SetSoundChange_PutsTheSoundOnTheBarsFirstBeatWithItsNameAbove_IsKeptInTheWrittenGpAndMid_AndUndoAndRedoGoBack()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetSoundChangeCommand(0, 1, OverdrivenGuitar)).Success);

        Assert.Equal(1, history.UndoSteps);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(score, 0, 1));
        Assert.Equal("Overdriven guitar", score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        Assert.Equal(25, (int)score.Tracks[0].PlaybackInfo.Program);
        var reopened = Reopened(score);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(reopened, 0, 1));
        Assert.Equal("Overdriven guitar", reopened.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        Assert.Equal(25, (int)reopened.Tracks[0].PlaybackInfo.Program);
        Assert.Contains((0, OverdrivenGuitar), MidiPrograms(score));
        var after = EditTestHelper.SavedContent(score);

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Empty(SoundChangesAt(score, 0, 1));
        Assert.Null(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        Assert.DoesNotContain((0, OverdrivenGuitar), MidiPrograms(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SetSoundChange_PlaysFromThatBar_TheMidiChangesSoundWhereTheBarStarts()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new SetSoundChangeCommand(0, 1, ElectricBass).Apply(score).Success);

        var chunk = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks().First(candidate => candidate.Events.OfType<ProgramChangeEvent>().Any(change => (int)change.ProgramNumber == ElectricBass));
        long barTicks = 4 * 960; // alphaTab's MIDI writes 960 ticks to a quarter note
        long atTick = 0;
        long changeTick = -1;
        foreach (var midiEvent in chunk.Events)
        {
            atTick += midiEvent.DeltaTime;
            if (midiEvent is ProgramChangeEvent change && (int)change.ProgramNumber == ElectricBass)
            {
                changeTick = atTick;
            }
        }

        Assert.Equal(barTicks, changeTick);
    }

    [Fact]
    public void SetSoundChange_ABarWithAChangeTakesTheNewSound_AndUndoGivesTheOldOneBack()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new SetSoundChangeCommand(0, 1, OverdrivenGuitar).Apply(score).Success);
        var second = new SetSoundChangeCommand(0, 1, Piano);

        Assert.True(second.Apply(score).Success);
        Assert.Equal([Piano], SoundChangesAt(score, 0, 1));
        Assert.Equal("Acoustic grand piano", score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);

        second.Undo(score);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(score, 0, 1));
        Assert.Equal("Overdriven guitar", score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
    }

    [Fact]
    public void SetSoundChange_KeepsATextTheMusicianWroteOnTheBeat_AndRemovingTheChangeKeepsItToo()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var beat = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0];
        beat.Text = "Solo";

        Assert.True(new SetSoundChangeCommand(0, 1, OverdrivenGuitar).Apply(score).Success);
        Assert.Equal("Solo", beat.Text);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(score, 0, 1));

        var remove = new RemoveSoundChangeCommand(0, 1);
        Assert.True(remove.Apply(score).Success);
        Assert.Equal("Solo", beat.Text);
        Assert.Empty(SoundChangesAt(score, 0, 1));

        remove.Undo(score);
        Assert.Equal("Solo", beat.Text);
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(score, 0, 1));
    }

    [Fact]
    public void RemoveSoundChange_TakesTheChangeAndItsNameOffTheBar_UndoAndRedoGoBack()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new SetSoundChangeCommand(0, 1, OverdrivenGuitar).Apply(score).Success);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new RemoveSoundChangeCommand(0, 1)).Success);

        Assert.Equal(1, history.UndoSteps);
        Assert.Empty(SoundChangesAt(score, 0, 1));
        Assert.Null(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        Assert.DoesNotContain((0, OverdrivenGuitar), MidiPrograms(score));
        Assert.Empty(SoundChangesAt(Reopened(score), 0, 1));
        var after = EditTestHelper.SavedContent(score);

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal([OverdrivenGuitar], SoundChangesAt(score, 0, 1));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SoundChange_Refuses_TheFirstBar_ADrumTrack_ANoSuchBarOrTrack_ASoundOutsideTheList_ASecondSameChange_AndARemoveWithoutOne()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        score.Tracks[1].Staves[0].IsPercussion = true;

        Assert.Equal("The first bar has the track's own sound: change it with Sound in the track's menu.", new SetSoundChangeCommand(0, 0, Piano).Apply(score).Message);
        Assert.Equal("A drum track has no strings, tuning or sound to change.", new SetSoundChangeCommand(1, 1, Piano).Apply(score).Message);
        Assert.Equal("There is no such bar in this song.", new SetSoundChangeCommand(0, 2, Piano).Apply(score).Message);
        Assert.Equal("There is no such track in this song.", new SetSoundChangeCommand(3, 1, Piano).Apply(score).Message);
        Assert.Equal("Sound 128 is not one of the 128 General MIDI sounds.", new SetSoundChangeCommand(0, 1, 128).Apply(score).Message);
        Assert.Equal("This bar has no sound change.", new RemoveSoundChangeCommand(0, 1).Apply(score).Message);
        Assert.Equal("The first bar has the track's own sound: change it with Sound in the track's menu.", new RemoveSoundChangeCommand(0, 0).Apply(score).Message);

        Assert.True(new SetSoundChangeCommand(0, 1, Piano).Apply(score).Success);
        Assert.Equal("This bar has this sound change already.", new SetSoundChangeCommand(0, 1, Piano).Apply(score).Message);
    }

    [Fact]
    public void SoundChange_Every128Program_AtALaterBar_IsKeptByAGuitarProSaveAndAMidiSave()
    {
        var lostInGuitarPro = new List<int>();
        for (int program = 0; program < 128; program++)
        {
            var score = TestSongs.FromAlphaTex(TwoBars);
            Assert.True(new SetSoundChangeCommand(0, 1, program).Apply(score).Success);

            Assert.Contains((TrackChannel(score, 0), program), MidiPrograms(score));
            if (!SoundChangesAt(Reopened(score), 0, 1).Contains(program))
            {
                lostInGuitarPro.Add(program);
            }
        }

        Assert.Empty(lostInGuitarPro);
    }

    [Fact]
    public void AddTrack_WithATuning_GivesTheNewTrackThoseStrings()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        int[] dropA7 = [33, 40, 45, 50, 55, 59, 64];

        Assert.True(new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Seven", dropA7).Apply(score).Success);

        var staff = Reopened(score).Tracks[1].Staves[0];
        Assert.Equal(dropA7, staff.Tuning.Reverse().Select(pitch => (int)pitch));
        Assert.True(staff.ShowTablature);
    }

    [Fact]
    public void SetInstrument_OnAnEmptyTrack_GivesItTheStaffOfTheNewInstrument_AndUndoPutsTheOldOneBack()
    {
        var score = TestSongs.FromAlphaTex(Header + TrackA + "\\track \"E\" \\tuning E4 B3 G3 D3 A2 D2 :1 r | r | ");
        var before = EditTestHelper.SavedContent(score);
        var staff = score.Tracks[1].Staves[0];

        var toPiano = new SetInstrumentCommand(1, Piano);
        Assert.True(toPiano.Apply(score).Success);
        Assert.Equal((false, false, true), (staff.IsStringed, staff.ShowTablature, staff.ShowStandardNotation));
        var toBass = new SetInstrumentCommand(1, ElectricBass);
        Assert.True(toBass.Apply(score).Success);
        Assert.Equal([28, 33, 38, 43], staff.Tuning.Reverse().Select(pitch => (int)pitch));
        Assert.Equal((true, Clef.F4), (staff.ShowTablature, staff.Bars[1].Clef));
        Assert.True(Reopened(score).Tracks[1].Staves[0].IsStringed);

        toBass.Undo(score);
        toPiano.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SetInstrument_KeepsTheStringsOfAnEmptyGuitarThatStaysAGuitar_AndOfATrackWithNotes()
    {
        var score = TestSongs.FromAlphaTex(Header + TrackA + "\\track \"E\" \\tuning E4 B3 G3 D3 A2 D2 :1 r | r | ");
        int[] dropD = [38, 45, 50, 55, 59, 64];

        Assert.True(new SetInstrumentCommand(1, OverdrivenGuitar).Apply(score).Success);
        Assert.True(new SetInstrumentCommand(0, Piano).Apply(score).Success);

        Assert.Equal(dropD, score.Tracks[1].Staves[0].Tuning.Reverse().Select(pitch => (int)pitch));
        Assert.True(score.Tracks[0].Staves[0].IsStringed);
        Assert.Equal(Piano, (int)score.Tracks[0].PlaybackInfo.Program);
    }

    [Fact]
    public void DeleteTrack_TakesTheTrackWithItsMusicAndTheLastTrackStays()
    {
        Prove(ThreeTracks, () => new DeleteTrackCommand(1), Header + TrackA + TrackC);
        AssertRefused(TwoBars, new DeleteTrackCommand(0), "A song needs at least one track: the last track cannot be deleted.");
        AssertRefused(ThreeTracks, new DeleteTrackCommand(3), "There is no such track in this song.");
    }

    [Fact]
    public void MoveTrack_UpAndDownChangeTheOrderAndTheEndsAreRefused()
    {
        Prove(ThreeTracks, () => new MoveTrackCommand(2, -1), Header + TrackA + TrackC + TrackB);
        Prove(ThreeTracks, () => new MoveTrackCommand(0, 1), Header + TrackB + TrackA + TrackC);
        AssertRefused(ThreeTracks, new MoveTrackCommand(0, -1), "This is the first track already.");
        AssertRefused(ThreeTracks, new MoveTrackCommand(2, 1), "This is the last track already.");

        var score = TestSongs.FromAlphaTex(ThreeTracks);
        Assert.True(new MoveTrackCommand(2, -1).Apply(score).Success);
        Assert.Equal(["A", "C", "B"], Names(Reopened(score)));
        Assert.Equal([0, 1, 2], score.Tracks.Select(track => (int)track.Index));
    }

    [Fact]
    public void Selection_StaysValidWhenTracksAreRemovedOrMoved()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var selection = new Selection();
        selection.SelectBeat(score.Tracks[2].Staves[0].Bars[0].Voices[0].Beats[0]);

        Assert.True(new MoveTrackCommand(2, -1).Apply(score).Success);
        selection.Refresh(score);
        Assert.Equal(2, Assert.Single(selection.Items).Position.Track);

        Assert.True(new DeleteTrackCommand(1).Apply(score).Success);
        selection.Refresh(score);
        Assert.True(selection.IsEmpty);
        Assert.Null(selection.Anchor);
    }

    [Fact]
    public void SetTrackName_SetsBothNamesAndAnEmptyShortNameIsMadeFromTheName()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        Assert.True(new SetTrackNameCommand(1, "Rhythm Guitar Left", "RhL").Apply(score).Success);
        Assert.True(new SetTrackNameCommand(2, "Rhythm Guitar Right", "").Apply(score).Success);
        var reopened = Reopened(score);

        Assert.Equal(("Rhythm Guitar Left", "RhL"), (reopened.Tracks[1].Name, reopened.Tracks[1].ShortName));
        Assert.Equal(("Rhythm Guitar Right", "Rhythm..."), (reopened.Tracks[2].Name, reopened.Tracks[2].ShortName));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(ThreeTracks), new SetTrackNameCommand(1, "New", "N"));
        AssertRefused(ThreeTracks, new SetTrackNameCommand(1, " ", "N"), "Give the track a name.");
    }

    [Fact]
    public void SetInstrument_KeepsTheNotesAndTheMidiFileSetsTheNewSound()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.NoteFacts(score);
        Assert.True(new SetInstrumentCommand(0, OverdrivenGuitar).Apply(score).Success);

        Assert.Equal(before, EditTestHelper.NoteFacts(Reopened(score)));
        Assert.Equal(OverdrivenGuitar, Reopened(score).Tracks[0].PlaybackInfo.Program);
        Assert.Contains((0, OverdrivenGuitar), MidiPrograms(score));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), new SetInstrumentCommand(0, OverdrivenGuitar));
    }

    [Fact]
    public void SetInstrument_RefusesNotesOutsideTheRangeAndDrumTracks()
    {
        string highNote = Song($"{HighestGuitarFret}.1 0.6 |");
        AssertRefused(highNote, new SetInstrumentCommand(0, ElectricBass), "Bar 1: E6 is outside the range of the new sound (E1 to G4).");
        AssertRefused(TwoBars, new SetInstrumentCommand(1, Piano), "There is no such track in this song.");

        var score = TestSongs.FromAlphaTex(ThreeTracks);
        score.Tracks[1].Staves[0].IsPercussion = true;
        var result = new SetInstrumentCommand(1, OverdrivenGuitar).Apply(score);
        Assert.False(result.Success);
        Assert.Equal("A drum track has no strings, tuning or sound to change.", result.Message);
        Assert.False(new SetStaffViewCommand(1, true, false).Apply(score).Success);
    }

    [Fact]
    public void SetStaffView_ShowsStaffTabOrBothInTheSavedFileAndUndoGoesBack()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new SetStaffViewCommand(0, false, true).Apply(score).Success);
        var tabOnly = Reopened(score).Tracks[0].Staves[0];
        Assert.False(tabOnly.ShowStandardNotation);
        Assert.True(tabOnly.ShowTablature);

        Assert.True(new SetStaffViewCommand(0, true, false).Apply(score).Success);
        var staffOnly = Reopened(score).Tracks[0].Staves[0];
        Assert.True(staffOnly.ShowStandardNotation);
        Assert.False(staffOnly.ShowTablature);

        var command = new SetStaffViewCommand(0, true, true);
        Assert.True(command.Apply(score).Success);
        Assert.True(Reopened(score).Tracks[0].Staves[0].ShowTablature);
        command.Undo(score);
        Assert.False(score.Tracks[0].Staves[0].ShowTablature);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), new SetStaffViewCommand(0, false, true));
    }

    [Fact]
    public void SetStaffView_RefusesNothingShownAndATabForAnInstrumentWithoutStrings()
    {
        AssertRefused(TwoBars, new SetStaffViewCommand(0, false, false), "Show the standard staff, the tab or both.");

        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new AddTrackCommand(InstrumentFamily.Keys, Piano, "Piano").Apply(score).Success);
        var result = new SetStaffViewCommand(1, true, true).Apply(score);
        Assert.False(result.Success);
        Assert.Equal("This track has no strings, so it has no tab.", result.Message);
    }

    [Fact]
    public void AddTrack_TheEighthPitchedTrack_TakesTheOneFreeChannel_AndTheNextIsRefused()
    {
        var score = Tracks.TrackSongs.ManyGuitars(7);

        Assert.True(new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Eighth").Apply(score).Success);

        var added = score.Tracks[7].PlaybackInfo;
        Assert.Equal(added.PrimaryChannel, added.SecondaryChannel);
        Assert.NotEqual(9, (int)added.PrimaryChannel);
        Assert.DoesNotContain((int)added.PrimaryChannel, score.Tracks.Take(7).Select((_, index) => TrackChannel(score, index)));
        var refused = new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Ninth").Apply(score);
        Assert.False(refused.Success);
        Assert.Equal("There is no free sound channel left for another track with notes; drum tracks can still be added.", refused.Message);
        Assert.True(new AddTrackCommand(InstrumentFamily.Drums, 0, "Drums").Apply(score).Success);
    }

    [Fact]
    public void AddTrack_AfterOpeningNineTracksSixWithBends_ATenthStillFits()
    {
        var parts = Enumerable.Range(1, 9).Select(number => $"\\track \"G{number}\" :4 {(number <= 6 ? "7.3{b (0 4)}" : "0.6")} r r r |");
        var score = Tracks.TrackSongs.Build([.. parts]);

        Assert.True(new AddTrackCommand(InstrumentFamily.Guitars, OverdrivenGuitar, "Tenth").Apply(score).Success);

        int tenth = TrackChannel(score, 9);
        Assert.DoesNotContain(score.Tracks.Take(9), track => (int)track.PlaybackInfo.PrimaryChannel == tenth || (int)track.PlaybackInfo.SecondaryChannel == tenth);
    }

    /// <summary>A piano track with two staves and a sustain pedal under the second bar of the left hand.</summary>
    private static Score TwoStaffPiano()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"P\" \\instrument 0 :4 c5 e3 e5 g2 | c5 d5 c3 b2 |");
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var bar = score.Tracks[0].Staves[1].Bars[1];
        bar.SustainPedals.Add(new SustainPedalMarker { PedalType = SustainPedalMarkerType.Down, RatioPosition = 0, Bar = bar });
        bar.SustainPedals.Add(new SustainPedalMarker { PedalType = SustainPedalMarkerType.Up, RatioPosition = 0.5, Bar = bar });
        return score;
    }

    /// <summary>Each staff: bar by bar its clef, its pitches and its pedal marks.</summary>
    private static string StavesOfTrack(Track track) => string.Join(" || ", track.Staves.Select(staff => string.Join(" | ", staff.Bars.Select(bar =>
        $"{bar.Clef} {string.Join(",", bar.Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue))} {string.Join(",", bar.SustainPedals.Select(pedal => pedal.PedalType))}"))));

    [Fact]
    public void DuplicateTrack_OfATwoStaffPiano_CopiesBothStavesAndThePedals_AndUndoTakesItOut()
    {
        var score = TwoStaffPiano();
        var before = EditTestHelper.SavedContent(score);
        var command = new DuplicateTrackCommand(0);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var reopened = Reopened(score);
        Assert.Equal(2, reopened.Tracks[1].Staves.Count);
        Assert.Equal(StavesOfTrack(reopened.Tracks[0]), StavesOfTrack(reopened.Tracks[1]));
        Assert.Contains("52", StavesOfTrack(reopened.Tracks[1]));
        Assert.Contains("Down,Up", StavesOfTrack(reopened.Tracks[1]));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
    private static Score EmptyTwoStaffPiano()
    {
        var score = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 r r r r |");
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        return score;
    }

    [Fact]
    public void AnEmptyTwoStaffPiano_ChangedToAGuitar_HasOneStaffWithSixStrings_AndUndoGivesTwoStavesBack()
    {
        var score = EmptyTwoStaffPiano();
        EditTestHelper.AssertUndoRestoresBytes(score, new SetInstrumentCommand(0, 25));

        var result = new SetInstrumentCommand(0, 25).Apply(score);

        Assert.True(result.Success, result.Message);
        var staff = Assert.Single(score.Tracks[0].Staves);
        Assert.Equal((6, true), (staff.Tuning.Count, staff.ShowTablature));
    }

    [Fact]
    public void AnEmptyTwoStaffPiano_ChangedToAnOrgan_KeepsBothStavesAndTheirClefs()
    {
        var score = EmptyTwoStaffPiano();

        Assert.True(new SetInstrumentCommand(0, 19).Apply(score).Success);

        Assert.Equal([Clef.G2, Clef.F4], score.Tracks[0].Staves.Select(staff => staff.Bars[0].Clef));
    }

    [Theory]
    [InlineData(29, Ottavia._8vb)]
    [InlineData(33, Ottavia.Regular)]
    public void AnEmptyTrackWithAnOctaveSign_KeepsItWithItsStringsAndClef_AndLosesItWithAnotherClef(int program, Ottavia expected)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\instrument 27 \\tuning E4 B3 G3 D3 A2 E2 :1 r | r |");
        var bars = score.Tracks[0].Staves[0].Bars;
        foreach (var bar in bars)
        {
            bar.ClefOttava = Ottavia._8vb;
        }

        var command = new SetInstrumentCommand(0, program);
        Assert.True(command.Apply(score).Success);

        Assert.All(bars, bar => Assert.Equal(expected, bar.ClefOttava));
        command.Undo(score);
        Assert.All(bars, bar => Assert.Equal(Ottavia._8vb, bar.ClefOttava));
    }

    [Fact]
    public void DuplicateTrack_CopiesTheSetPitchRange_AndADefaultRangeStaysTheDefault()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var set = new GuitarProWizard.Core.Editing.PitchRange(40, 72);
        TrackRanges.Set(score.Tracks[0], set);

        Assert.True(new DuplicateTrackCommand(0).Apply(score).Success);

        Assert.Equal(set, TrackRanges.Custom(score.Tracks[1]));
        TrackRanges.Set(score.Tracks[1], new GuitarProWizard.Core.Editing.PitchRange(45, 60));
        Assert.Equal(set, TrackRanges.Custom(score.Tracks[0]));
        Assert.True(new DuplicateTrackCommand(2).Apply(score).Success);
        Assert.Null(TrackRanges.Custom(score.Tracks[3]));
    }

    // A six-string track whose strings carry the given tuning name.
    private static Score WithTuning(int program, string tuning, int[] lowToHigh, string name, int fret = 0)
    {
        var score = TestSongs.FromAlphaTex($"{Header}\\track \"X\" \\instrument {program} \\tuning {tuning} :4 {fret}.6 {fret}.5 {fret}.4 {fret}.3 |");
        score.Tracks[0].Staves[0].StringTuning = new Tuning(name, [.. lowToHigh.Reverse().Select(pitch => (double)pitch)], false);
        return score;
    }

    private static IEditCommand ToGuitar(string command) => command switch
    {
        "instrument" => new ChangeInstrumentCommand(0, InstrumentSetups.Find("Guitar")!, false),
        "sound" => new ChangeSoundCommand(0, 25),
        _ => new SetInstrumentCommand(0, 25),
    };

    private static readonly int[] GuitarStrings = [40, 45, 50, 55, 59, 64];

    [Theory]
    [InlineData("instrument")]
    [InlineData("sound")]
    [InlineData("track list")]
    public void ABassThatBecomesAGuitar_GetsTheGuitarsNameForTheSameStrings_AndUndoGivesTheOldOne(string command)
    {
        Score Bass() => WithTuning(33, "E4 B3 G3 D3 A2 E2", GuitarStrings, "E A D G B E");
        var score = Bass();

        Assert.True(ToGuitar(command).Apply(score).Success);

        Assert.Equal("Standard", score.Tracks[0].Staves[0].StringTuning.Name);
        Assert.Equal("Standard", Reopened(score).Tracks[0].Staves[0].StringTuning.Name);
        var again = Bass();
        EditTestHelper.AssertUndoRestoresBytes(again, ToGuitar(command));
        Assert.Equal("E A D G B E", again.Tracks[0].Staves[0].StringTuning.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuitarThatGetsABassSound_CallsTheBassStringsStandard(bool isSoundOnly)
    {
        int[] lowStrings = [23, 28, 33, 38, 43, 48];
        var score = WithTuning(25, "C3 G2 D2 A1 E1 B0", lowStrings, GuitarProWizard.Core.Pitch.Tunings.NameOf(lowStrings, isBass: false), fret: 5);
        IEditCommand command = isSoundOnly ? new ChangeSoundCommand(0, ElectricBass) : new SetInstrumentCommand(0, ElectricBass);

        Assert.True(command.Apply(score).Success);

        Assert.Equal("Standard", score.Tracks[0].Staves[0].StringTuning.Name);
    }

    [Theory]
    [InlineData("instrument")]
    [InlineData("sound")]
    [InlineData("track list")]
    public void ATuningNameThatWasTypedOrComesFromTheFile_Stays(string command)
    {
        var score = WithTuning(33, "E4 B3 G3 D3 A2 E2", GuitarStrings, "My six");

        Assert.True(ToGuitar(command).Apply(score).Success);

        Assert.Equal("My six", score.Tracks[0].Staves[0].StringTuning.Name);
    }

    [Fact]
    public void AChangeBetweenTwoGuitarSounds_LeavesTheTuningAsItIs()
    {
        var score = WithTuning(25, "E4 B3 G3 D3 A2 E2", GuitarStrings, "Standard");
        var tuning = score.Tracks[0].Staves[0].StringTuning;

        Assert.True(new ChangeSoundCommand(0, OverdrivenGuitar).Apply(score).Success);

        Assert.Same(tuning, score.Tracks[0].Staves[0].StringTuning);
    }
}

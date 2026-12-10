using AlphaTab.Model;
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

    private static Score Reopened(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private static string[] Names(Score score) => score.Tracks.Select(track => track.Name).ToArray();

    /// <summary>The instrument (program) the saved MIDI file sets on each channel.</summary>
    private static List<(int Channel, int Program)> MidiPrograms(Score score) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks().SelectMany(chunk => chunk.Events)
            .OfType<ProgramChangeEvent>().Select(change => ((int)(byte)change.Channel, (int)(byte)change.ProgramNumber)).ToList();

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
        AssertRefused(TwoBars, new AddTrackCommand(InstrumentFamily.Bass, OverdrivenGuitar, "Bass"), "Instrument 29 is not a Bass sound.");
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

        // Flute is in both lists.
        Assert.Equal(NewSongChoices.Instruments.Count + 128 - 1, AddTrackChoices.InstrumentNames.Count);
        Assert.Equal((InstrumentFamily.Drums, 0), (AddTrackChoices.Find("Drums")!.Family, AddTrackChoices.Find("Drums")!.Program));
        Assert.Equal((InstrumentFamily.Bass, 33), (AddTrackChoices.Find("Electric Bass (finger)")!.Family, AddTrackChoices.Find("Electric Bass (finger)")!.Program));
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
        AssertRefused(highNote, new SetInstrumentCommand(0, ElectricBass), "Bar 1: E6 is outside the range of the new instrument (E1 to G4).");
        AssertRefused(TwoBars, new SetInstrumentCommand(1, Piano), "There is no such track in this song.");

        var score = TestSongs.FromAlphaTex(ThreeTracks);
        score.Tracks[1].Staves[0].IsPercussion = true;
        var result = new SetInstrumentCommand(1, OverdrivenGuitar).Apply(score);
        Assert.False(result.Success);
        Assert.Equal("A drum track has no strings, tuning or instrument sound to change.", result.Message);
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
        Assert.Equal("This instrument has no strings, so it has no tab.", result.Message);
    }
}

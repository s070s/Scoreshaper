using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Editing;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Midi;

public class MidiImporterPerformanceTests
{
    private const int Quarter = 480;
    private const int DrumChannel = 9;

    // MIDI ticks of the file are half the ticks of the song (alphaTab counts 960 to the quarter note).
    private const int SongTicksPerMidiTick = 2;

    private readonly record struct Hit(long Time, long Length, int Pitch, int Velocity);

    private static byte[] MidiOf(int channel, params Hit[] notes)
    {
        var chunk = notes.Select(note => new Melanchall.DryWetMidi.Interaction.Note((SevenBitNumber)note.Pitch, note.Length, note.Time)
        {
            Velocity = (SevenBitNumber)note.Velocity,
            Channel = (FourBitNumber)channel,
        }).ToTrackChunk();
        // With an instrument set, or a warning would say that the file names none.
        chunk.Events.Insert(0, new ProgramChangeEvent((SevenBitNumber)0) { Channel = (FourBitNumber)channel });
        using var stream = new MemoryStream();
        new MidiFile(chunk) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) }.Write(stream);
        return stream.ToArray();
    }

    private static List<AlphaTab.Model.Note> SoundingNotes(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Where(note => !note.IsTieDestination)];

    // Three notes: a quarter on the grid, a quarter that starts 7 ticks late, a note that sounds 7 ticks longer than a quarter.
    private static readonly Hit[] Played =
    [
        new(0, Quarter, 40, 100),
        new(Quarter + 7, Quarter, 43, 60),
        new(2 * Quarter, Quarter + 7, 45, 90),
    ];

    [Fact]
    public void Import_KeepsVelocityOffsetAndLengthOfEachNote()
    {
        var notes = SoundingNotes(MidiImporter.ToScore(MidiOf(0, Played), []));

        Assert.Equal(3, notes.Count);
        var first = NotePerformances.Get(notes[0])!;
        Assert.Equal(100, first.Velocity);
        Assert.Equal(0, first.OffsetTicks);
        Assert.Null(first.LengthTicks);
        var second = NotePerformances.Get(notes[1])!;
        Assert.Equal(60, second.Velocity);
        Assert.Equal(7 * SongTicksPerMidiTick, second.OffsetTicks);
        Assert.Null(second.LengthTicks);
        var third = NotePerformances.Get(notes[2])!;
        Assert.Equal(90, third.Velocity);
        Assert.Equal(0, third.OffsetTicks);
        Assert.Equal((Quarter + 7) * SongTicksPerMidiTick, third.LengthTicks);
    }

    [Fact]
    public void Import_StillSnapsToTheGrid_SoBarsAndRhythmAreTheSameAsForExactTiming()
    {
        Hit[] exact = [new(0, Quarter, 40, 100), new(Quarter, Quarter, 43, 60), new(2 * Quarter, Quarter, 45, 90)];

        var played = MidiImporter.ToScore(MidiOf(0, Played), []);
        var snapped = MidiImporter.ToScore(MidiOf(0, exact), []);

        Assert.Equal(EditTestHelper.NoteFacts(snapped), EditTestHelper.NoteFacts(played));
        Assert.Equal(snapped.MasterBars.Count, played.MasterBars.Count);
    }

    [Fact]
    public void Import_AFlatFileGivesNotesWithoutValues()
    {
        var flat = Played.Select(note => new Hit((note.Time / Quarter) * Quarter, Quarter, note.Pitch, 100)).ToArray();

        var score = MidiImporter.ToScore(MidiOf(0, flat), []);

        Assert.All(SoundingNotes(score), note => Assert.Null(NotePerformances.Get(note)));
    }

    [Fact]
    public void Import_DrumHitsKeepTheirVelocityButNoLength()
    {
        Hit[] hits = [new(0, 30, 36, 120), new(Quarter, 30, 38, 50)];

        var notes = SoundingNotes(MidiImporter.ToScore(MidiOf(DrumChannel, hits), []));

        Assert.Equal([120, 50], notes.Select(note => NotePerformances.Get(note)!.Velocity));
        Assert.All(notes, note => Assert.Null(NotePerformances.Get(note)!.LengthTicks));
    }

    // Beat 1 of bar 2.
    private const long BarTwo = 4 * Quarter;

    private static List<int?> Velocities(Score score) => [.. SoundingNotes(score).Select(note => (int?)NotePerformances.Get(note)!.Velocity)];

    [Fact]
    public void Import_AFlamKeepsTheLoudHit_AndSaysThatOneWasLeftOut()
    {
        Hit[] flam = [new(BarTwo - 19, 10, 38, 30), new(BarTwo, 10, 38, 115)];
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(MidiOf(DrumChannel, flam), warnings);

        Assert.Equal([115], Velocities(score));
        Assert.EndsWith(": 1 hit was too close to another hit of the same drum to be written and was left out.", Assert.Single(warnings));
    }

    [Fact]
    public void Import_TwoEqualNotesOnTheSameTick_AreOneNoteWithoutAWarning()
    {
        // The third hit is softer: a file with one loudness throughout gets no velocity values at all.
        Hit[] doubled = [new(BarTwo, 10, 38, 80), new(BarTwo, 10, 38, 80), new(BarTwo + Quarter, 10, 38, 50)];
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(MidiOf(DrumChannel, doubled), warnings);

        Assert.Equal([80, 50], Velocities(score));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Import_TwoCloseNotesOfOnePitch_KeepTheLouderOne()
    {
        Hit[] doubled = [new(BarTwo, Quarter, 60, 40), new(BarTwo + 8, Quarter, 60, 100)];
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(MidiOf(0, doubled), warnings);

        Assert.Equal([100], Velocities(score));
        Assert.EndsWith(": 1 note was too close to another note of the same pitch to be written and was left out.", Assert.Single(warnings));
    }

    [Fact]
    public void Import_NotesPlayedOneAfterTheOtherThatLandOnOnePlace_AreNamedWithTheirBar()
    {
        // 25 ticks are 26 ms at 120 bpm.
        Hit[] run = [new(BarTwo, Quarter, 60, 90), new(BarTwo + 25, Quarter - 25, 64, 90)];
        var warnings = new List<string>();

        MidiImporter.ToScore(MidiOf(0, run), warnings);

        Assert.EndsWith(": 2 notes in bar 2 were too fast to be written one after the other and stand on top of each other.", Assert.Single(warnings));
    }

    [Fact]
    public void Import_AStrummedChord_HasNoWarning()
    {
        Hit[] strum = [new(BarTwo, Quarter, 60, 90), new(BarTwo + 5, Quarter - 5, 64, 90), new(BarTwo + 10, Quarter - 10, 67, 90)];
        var warnings = new List<string>();

        MidiImporter.ToScore(MidiOf(0, strum), warnings);

        Assert.Empty(warnings);
    }

    [Fact]
    public void ImportThenMidiSave_GivesBackTheExactVelocityStartAndLength()
    {
        var score = MidiImporter.ToScore(MidiOf(0, Played), []);

        var written = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).ToList();

        Assert.Equal(Played.Select(note => note.Velocity), written.Select(note => (int)note.Velocity));
        Assert.Equal(Played.Select(note => note.Time * SongTicksPerMidiTick), written.Select(note => note.Time));
        Assert.Equal(Played.Select(note => note.Length * SongTicksPerMidiTick), written.Select(note => note.Length));
    }
}

using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

/// <summary>The singer of a karaoke file, the .kar ending, and MIDI notes that start and never end.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class KaraokeAndUnendedNoteTests
{
    private const int Eighth = Quarter / 2;

    private static (long Tick, MidiEvent Event) Text(string text) => (0, new TextEvent(text));

    private static (long Tick, MidiEvent Event) Start(long tick, int pitch) => (tick, new NoteOnEvent((SevenBitNumber)pitch, (SevenBitNumber)100));

    private static (long Tick, MidiEvent Event) End(long tick, int pitch) => (tick, new NoteOffEvent((SevenBitNumber)pitch, (SevenBitNumber)0));

    private static List<(long Start, long End, int Pitch)> NotesOf(MidiSong song) =>
        [.. song.Parts.Single().Notes.OrderBy(note => note.StartTick).ThenBy(note => note.Pitch).Select(note => (note.StartTick, note.EndTick, note.Pitch))];

    [Fact]
    public void AKaraokeFile_GivesItsTitleAndSinger()
    {
        byte[] midi = BytesOf(Chunk([Text("@TMy Song"), Text("@TThe Singer"), .. NoteEvents(0, Quarter, 52)]));

        var score = MidiImporter.ToScore(midi, []);

        Assert.Equal("My Song", score.Title);
        Assert.Equal("The Singer", score.Artist);
    }

    [Fact]
    public void OneTitleLine_GivesNoSinger()
    {
        var song = MidiFileReader.Read(BytesOf(Chunk([Text("@TMy Song"), .. NoteEvents(0, Quarter, 52)])));

        Assert.Equal("My Song", song.Title);
        Assert.Equal("", song.Artist);
    }

    [Fact]
    public void AKarFile_IsListedAndCountedAsMid()
    {
        var ticked = new HashSet<string>([InputFileTypes.Midi], StringComparer.OrdinalIgnoreCase);
        var skipped = new SkippedFiles();
        skipped.CountOtherType(".KAR");

        Assert.True(SourceScanner.IsSongFile("song.kar", FileAttributes.Normal, ticked));
        Assert.Contains("1 .mid file", skipped.Describe(), StringComparison.Ordinal);
        Assert.True(RollMidiImport.HasMidiEnding("song.KAR"));
    }

    [Fact]
    public void AKarFileWithOtherContent_IsRefusedAsADamagedMidFileIs()
    {
        using var folder = new TempFolder("kar");
        string karaoke = Path.Combine(folder.Path, "a.kar");
        string midi = Path.Combine(folder.Path, "a.mid");
        File.WriteAllText(karaoke, "not a song");
        File.WriteAllText(midi, "not a song");

        var ofKaraoke = Record.Exception(() => ScoreReader.LoadFile(karaoke));
        var ofMidi = Record.Exception(() => ScoreReader.LoadFile(midi));

        Assert.NotNull(ofKaraoke);
        Assert.Equal(ofMidi!.Message, ofKaraoke.Message);
    }

    [Fact]
    public void ANoteWithoutAnEnd_IsHeldToTheEndOfTheTrack_AndSaid()
    {
        var warnings = new List<string>();
        byte[] midi = BytesOf(Chunk([ProgramAt(0, 25), Start(0, 40), .. NoteEvents(Quarter * 2, Bar, 43)]));

        var song = MidiFileReader.Read(midi, warnings);

        Assert.Equal([(0L, (long)Bar, 40), (Quarter * 2L, (long)Bar, 43)], NotesOf(song));
        Assert.Equal(["1 note had no end in this file and was held to the end of the track."], warnings);
    }

    [Fact]
    public void TwoStartsAndOneEnd_GiveTwoNotesOneAfterTheOther_WithoutAWarning()
    {
        var warnings = new List<string>();
        byte[] midi = BytesOf(Chunk(ProgramAt(0, 25), Start(0, 40), Start(Quarter, 40), End(Quarter * 2, 40)));

        var song = MidiFileReader.Read(midi, warnings);

        Assert.Equal([(0L, (long)Quarter, 40), ((long)Quarter, Quarter * 2L, 40)], NotesOf(song));
        Assert.Empty(warnings);
    }

    [Fact]
    public void AFileWhoseNotesAllEnd_IsReadAsBefore()
    {
        var warnings = new List<string>();
        byte[] midi = BytesOf(Chunk([ProgramAt(0, 25), .. NoteEvents(0, Quarter, 40), .. NoteEvents(Eighth, Quarter, 43)]));

        var song = MidiFileReader.Read(midi, warnings);

        Assert.Equal([(0L, (long)Quarter, 40), ((long)Eighth, (long)Quarter, 43)], NotesOf(song));
        Assert.Empty(warnings);
    }

    [Fact]
    public void AFileCutInsideAHeldNote_KeepsThatNote()
    {
        byte[] whole = BytesOf(Chunk([.. NoteEvents(0, Quarter, 40), Start(Quarter, 45), End(Bar, 45)]));
        // The last end and the end mark of the track are gone.
        byte[] cut = whole[..^9];

        var score = MidiImporter.ToScore(cut, []);

        Assert.Equal([40, 45], TrackSongs.Notes(score.Tracks[0]).Where(note => !note.IsTieDestination).Select(note => (int)note.RealValue));
    }
}

using System.Buffers.Binary;
using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Midi;

/// <summary>The title of a MIDI file, the silent bars at its end, bars too long for Guitar Pro, its size and the notes left out of a chord.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiTitleAndBarTests
{
    private const string Guitar = "Distortion Guitar, channel 1";
    // alphaTab has a type of this name too.
    private const int Bar = MidiTestFiles.Bar;

    private static readonly int[] SevenNotes = [40, 45, 50, 55, 59, 64, 67];

    private static (long Tick, MidiEvent Event) Name(string name) => (0, new SequenceTrackNameEvent(name));

    private static (long Tick, MidiEvent Event) Text(long tick, string text) => (tick, new TextEvent(text));

    private static List<string> PartNames(MidiSong song) => [.. song.Parts.Select(part => part.Name)];

    [Fact]
    public void AFileWithOneTrack_HasItsNameAsTitle_AndNamesThePartsByTheirSounds()
    {
        byte[] midi = BytesOf(Chunk(
            [Name("My Song"), ProgramAt(0, 30), ProgramAt(0, 33, 2), .. NoteEvents(0, Quarter, 52), .. NoteEvents(0, Quarter, 40, 2)]));

        var song = MidiFileReader.Read(midi);

        Assert.Equal("My Song", song.Title);
        Assert.Equal([Guitar, "Electric Bass (finger), channel 3"], PartNames(song));
    }

    [Fact]
    public void AFileWithOneTrackOfOneInstrument_KeepsItsNameForTheTrackToo()
    {
        var song = MidiFileReader.Read(BytesOf(Chunk([Name("Lead"), ProgramAt(0, 30), .. NoteEvents(0, Quarter, 52)])));

        Assert.Equal("Lead", song.Title);
        Assert.Equal(["Lead"], PartNames(song));
    }

    [Fact]
    public void AKaraokeTitle_GoesBeforeTheNameOfTheTrack()
    {
        byte[] midi = BytesOf(Chunk(
            [Name("Soft karaoke"), Text(0, "@KMIDI KARAOKE FILE"), Text(0, "@TMy Song"), Text(0, "@TThe Singer"), .. NoteEvents(0, Quarter, 52)]));

        Assert.Equal("My Song", MidiFileReader.Read(midi).Title);
    }

    [Fact]
    public void SoftKaraoke_IsNoTitle()
    {
        byte[] midi = BytesOf(Chunk([Name("Soft Karaoke"), .. NoteEvents(0, Quarter, 52)]));

        Assert.Equal("", MidiFileReader.Read(midi).Title);
    }

    [Fact]
    public void AFileWithSeveralNamedTracks_KeepsItsTitleAndNames()
    {
        byte[] midi = BytesOf(
            Chunk(Name("My Song")),
            Chunk([Name("First"), ProgramAt(0, 30), .. NoteEvents(0, Quarter, 52)]),
            Chunk([Name("Second"), ProgramAt(0, 30, 1), .. NoteEvents(0, Quarter, 55, 1)]));

        var song = MidiFileReader.Read(midi);

        Assert.Equal("My Song", song.Title);
        Assert.Equal(["First", "Second"], PartNames(song));
    }

    [Fact]
    public void TheMidiFileOfASong_OpensWithItsTitle_AndNoExtraTrack()
    {
        var original = TestSongs.FromAlphaTex("\\title \"My Song\" . \\track \"Lead\" :4 0.6 0.6 0.6 0.6 |");

        byte[] midi = MidiWriter.ToBytes(original);
        var score = MidiImporter.ToScore(midi, []);

        Assert.Equal("My Song", score.Title);
        Assert.Equal(["Lead"], TrackSongs.Names(score));
        Assert.Single(NamesOf(midi), name => name == "My Song");
    }

    [Fact]
    public void TheMidiFileOfASongWithoutTitle_HasNoNameInItsFirstTrack()
    {
        byte[] midi = MidiWriter.ToBytes(TestSongs.FromAlphaTex(":4 0.6 r r r |"));

        using var stream = new MemoryStream(midi);
        var first = MidiFile.Read(stream).GetTrackChunks().First();

        Assert.Empty(first.Events.OfType<SequenceTrackNameEvent>());
    }

    private static List<string> NamesOf(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        return [.. MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events.OfType<SequenceTrackNameEvent>()).Select(name => name.Text)];
    }

    /// <summary>One track with a note in each of the first two bars, and the end of the track at the given tick.</summary>
    private static byte[] TwoBarsThatEndAt(long endTick) => BytesOf(Chunk(
        [ProgramAt(0, 30), .. NoteEvents(0, Quarter, 52), .. NoteEvents(Bar, Bar + Quarter, 55), Text(endTick, "end")]));

    [Theory]
    [InlineData(7680, 4)] // the end of bar 4
    [InlineData(3850, 2)] // a few ticks after bar 2
    [InlineData(4320, 2)] // a beat after bar 2
    [InlineData(1920000, 102)] // far away: 100 bars more, no more
    public void SilentBarsUpToTheEndOfTheTrack_AreKept(long endTick, int bars)
    {
        var score = MidiImporter.ToScore(TwoBarsThatEndAt(endTick), []);

        Assert.Equal(bars, score.MasterBars.Count);
    }

    [Fact]
    public void AFileWithoutAnEndMark_EndsWithItsLastNote()
    {
        const int EndMarkLength = 4;
        const int TrackLengthPlace = 18;
        byte[] whole = TwoBarsThatEndAt(4 * Bar);
        byte[] cut = whole[..^EndMarkLength];
        BinaryPrimitives.WriteInt32BigEndian(cut.AsSpan(TrackLengthPlace), BinaryPrimitives.ReadInt32BigEndian(cut.AsSpan(TrackLengthPlace)) - EndMarkLength);

        var score = MidiImporter.ToScore(cut, []);

        Assert.Equal(2, score.MasterBars.Count);
    }

    [Fact]
    public void AnEmptyLastBar_IsStillThereAfterTheSongWasSavedAsMidi()
    {
        var original = TestSongs.FromAlphaTex(":4 0.6 r r r | r.1 |");

        var score = MidiImporter.ToScore(MidiWriter.ToBytes(original), []);

        Assert.Equal(2, score.MasterBars.Count);
    }

    /// <summary>A guitar with a quarter note at each of the given quarters, in the given time signatures.</summary>
    private static byte[] InSignatures((int Quarter, int Beats)[] signatures, params int[] noteQuarters) => BytesOf(
        Chunk(signatures.Select(signature => ((long)signature.Quarter * Quarter, (MidiEvent)new TimeSignatureEvent((byte)signature.Beats, 4)))),
        Chunk([ProgramAt(0, 30), .. noteQuarters.SelectMany(at => NoteEvents((long)at * Quarter, (long)(at + 1) * Quarter, 52))]));

    private static List<int> Numerators(Score score) => [.. score.MasterBars.Select(bar => (int)bar.TimeSignatureNumerator)];

    private static bool StartsWithANote(Score score, int bar) => !score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].IsRest;

    [Fact]
    public void ABarOfFortyBeats_IsCutIntoBarsOfThirtyTwoAndEight_WithAWarning()
    {
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(InSignatures([(0, 40)], 0, 32), warnings);

        Assert.Equal([32, 8], Numerators(score));
        Assert.True(StartsWithANote(score, 0));
        Assert.True(StartsWithANote(score, 1));
        Assert.Contains("A bar of 40/4 is longer than Guitar Pro allows, so it was cut into shorter bars.", warnings);
    }

    [Fact]
    public void ABarOfFortyBeats_StaysWholeWhenOnlyItsStartHasANote()
    {
        var score = MidiImporter.ToScore(InSignatures([(0, 40)], 0), []);

        Assert.Equal([32, 8], Numerators(score));
    }

    [Fact]
    public void ABarOfThirtyTwoBeats_IsNotCut()
    {
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(InSignatures([(0, 32)], 0), warnings);

        Assert.Equal([32], Numerators(score));
        Assert.DoesNotContain(warnings, warning => warning.Contains("longer than", StringComparison.Ordinal));
    }

    [Fact]
    public void AChangeOfSignatureBehindALongBar_FallsOnItsBarLine()
    {
        var score = MidiImporter.ToScore(InSignatures([(0, 40), (40, 4)], 0, 40), []);

        Assert.Equal([32, 8, 4], Numerators(score));
        Assert.True(StartsWithANote(score, 2));
    }

    [Fact]
    public void ATinyFileWithVeryLongBarsAndSeveralTracks_IsRefused()
    {
        // One tick to the quarter note: a note a few bytes long lies almost 10,000 bars of 32/1 behind the start.
        const long FarAway = 1_270_000;
        var conductor = Chunk((0, new TimeSignatureEvent(32, 1)));
        var tracks = Enumerable.Range(0, 4).Select(_ => Chunk([ProgramAt(0, 30), .. NoteEvents(FarAway, FarAway + 1, 52)]));
        var file = new MidiFile([conductor, .. tracks]) { TimeDivision = new TicksPerQuarterNoteTimeDivision(1) };
        using var stream = new MemoryStream();
        file.Write(stream);
        var song = MidiFileReader.Read(stream.ToArray());

        var error = Assert.Throws<InvalidDataException>(() => MidiToAlphaTex.Write(song, [], out _));

        Assert.Contains("whole notes over all its tracks", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongSongWithManyTracks_IsStillWritten()
    {
        var track = Chunk([ProgramAt(0, 30), .. NoteEvents(399L * Bar, 399L * Bar + Quarter, 52)]);
        var chunks = Enumerable.Range(0, 40).Select(_ => (TrackChunk)track.Clone()).ToArray();

        _ = MidiToAlphaTex.Write(MidiFileReader.Read(BytesOf(chunks)), [], out var written);

        Assert.Equal(40, written.Count);
    }

    private static List<string> WarningsFor(params (long Tick, int Pitch)[] notes)
    {
        byte[] midi = BytesOf(Chunk([ProgramAt(0, 30), .. notes.SelectMany(note => NoteEvents(note.Tick, note.Tick + Quarter, note.Pitch))]));
        var warnings = new List<string>();
        MidiImporter.ToScore(midi, warnings);
        return warnings;
    }

    private static (long Tick, int Pitch)[] SevenNoteChord() => [.. SevenNotes.Select(pitch => (0L, pitch))];

    private const string NoFreeString = Guitar + ": 1 note had no free string in its chord and was left out of bar 1.";

    [Fact]
    public void AChordWithMoreNotesThanStrings_SaysSo() => Assert.Contains(NoFreeString, WarningsFor(SevenNoteChord()));

    [Fact]
    public void ANoteAboveTheLastFret_IsCalledOutsideTheStringsAndFrets()
    {
        var warnings = WarningsFor((0, 40), (Quarter, 100));

        Assert.Contains($"{Guitar}: 1 note could not be written (outside 6 strings and 24 frets) and was left out of bar 1.", warnings);
    }

    [Fact]
    public void ATrackWithBothReasons_GetsBothSentences()
    {
        var warnings = WarningsFor([.. SevenNoteChord(), (Bar, 100)]);

        Assert.Contains(NoFreeString, warnings);
        Assert.Contains($"{Guitar}: 1 note could not be written (outside 6 strings and 24 frets) and was left out of bar 2.", warnings);
    }
}

using System.Globalization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>One note of a MIDI file, as a test compares it: its track, start, length, pitch and channel.</summary>
public sealed record MidiNote(string Track, long Start, long Length, int Pitch, int Channel);

public static class MidiNotes
{
    public static List<MidiNote> Of(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        var file = MidiFile.Read(stream);
        var notes = new List<MidiNote>();
        foreach (var chunk in file.GetTrackChunks())
        {
            string name = chunk.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text ?? "";
            notes.AddRange(chunk.GetNotes().Select(note => new MidiNote(name, note.Time, note.Length, note.NoteNumber, note.Channel)));
        }

        return [.. notes.OrderBy(note => note.Track, StringComparer.Ordinal).ThenBy(note => note.Start).ThenBy(note => note.Pitch)];
    }

    /// <summary>The notes of a part moved later by the given ticks.</summary>
    public static IEnumerable<MidiNote> Shifted(IEnumerable<MidiNote> notes, long ticks) =>
        notes.Select(note => note with { Start = note.Start + ticks });

    public static List<MidiNote> Sorted(IEnumerable<MidiNote> notes) =>
        [.. notes.OrderBy(note => note.Track, StringComparer.Ordinal).ThenBy(note => note.Start).ThenBy(note => note.Pitch)];

    /// <summary>Tempo and time signature events with their time, tracks ignored.</summary>
    public static List<string> SongEvents(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        var events = new List<(long Time, string Text)>();
        foreach (var chunk in MidiFile.Read(stream).GetTrackChunks())
        {
            long time = 0;
            foreach (var midiEvent in chunk.Events)
            {
                time += midiEvent.DeltaTime;
                if (midiEvent is SetTempoEvent tempo)
                {
                    events.Add((time, $"tempo {tempo.MicrosecondsPerQuarterNote}"));
                }
                else if (midiEvent is TimeSignatureEvent signature)
                {
                    events.Add((time, $"time {signature.Numerator}/{signature.Denominator}"));
                }
            }
        }

        return [.. events.OrderBy(item => item.Time).ThenBy(item => item.Text, StringComparer.Ordinal).Select(item => $"{item.Time}: {item.Text}")];
    }
}

public sealed class MidiJoinerTests
{
    private const int Quarter = 960;
    private const int ThreeFourBar = Quarter * 3;
    private const int FourFourBar = Quarter * 4;

    // Part A: two bars of 3/4 at tempo 100 with a lead and a bass. Part B: two bars of 4/4 at tempo 140 with the bass only.
    // Part C: one bar of 4/4 with the lead only.
    private const string PartA = "\\title \"A\" \\tempo 100 . \\track \"Lead\" \\instrument 25 \\ts 3 4 :4 0.6 2.6 3.6 | 5.6 5.6 5.6 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 | 2.4 2.4 2.4 |";
    private const string PartB = "\\title \"B\" \\tempo 140 . \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 3.4 3.4 3.4 3.4 | 4.4 4.4 4.4 4.4 |";
    private const string PartC = "\\title \"C\" \\tempo 90 . \\track \"Lead\" \\instrument 25 :4 7.6 7.6 7.6 7.6 |";

    private static byte[] MidiOf(string alphaTex) => MidiWriter.ToBytes(TestSongs.FromAlphaTex(alphaTex));

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Join_PartsFollowEachOtherWithTheirNotesTempoAndTimeSignatures(int gapBars)
    {
        byte[] partA = MidiOf(PartA);
        byte[] partB = MidiOf(PartB);
        byte[] partC = MidiOf(PartC);
        // The gap bars have the time signature of the bar before: 3/4 after part A, 4/4 after part B.
        long startB = 2 * ThreeFourBar + gapBars * ThreeFourBar;
        long startC = startB + 2 * FourFourBar + gapBars * FourFourBar;

        byte[] joined = MidiJoiner.Join([partA, partB, partC], gapBars);

        Assert.Equal("", OutputValidator.CheckMidi(joined));
        var expected = MidiNotes.Sorted(MidiNotes.Of(partA)
            .Concat(MidiNotes.Shifted(MidiNotes.Of(partB), startB))
            .Concat(MidiNotes.Shifted(MidiNotes.Of(partC), startC)));
        Assert.Equal(expected, MidiNotes.Of(joined));
        var expectedSongEvents = MidiNotes.SongEvents(partA)
            .Concat(ShiftedSongEvents(partB, startB))
            .Concat(ShiftedSongEvents(partC, startC));
        Assert.Equal(expectedSongEvents.Order(StringComparer.Ordinal), MidiNotes.SongEvents(joined).Order(StringComparer.Ordinal));
    }

    private static IEnumerable<string> ShiftedSongEvents(byte[] part, long ticks) => MidiNotes.SongEvents(part).Select(text =>
    {
        int colon = text.IndexOf(':');
        return $"{long.Parse(text[..colon], CultureInfo.InvariantCulture) + ticks}{text[colon..]}";
    });

    [Fact]
    public void Join_TracksAreMatchedByInstrument_AndAMissingInstrumentIsSilent()
    {
        byte[] joined = MidiJoiner.Join([MidiOf(PartA), MidiOf(PartB), MidiOf(PartC)], 0);

        var notes = MidiNotes.Of(joined);
        var tracks = notes.Select(note => note.Track).Distinct().Order().ToList();
        Assert.Equal(["Bass", "Lead"], tracks);
        long endOfB = 2 * ThreeFourBar + 2 * FourFourBar;
        long startOfC = endOfB;
        // The bass plays in parts A and B only, the lead in parts A and C only.
        Assert.All(notes.Where(note => note.Track == "Bass"), note => Assert.True(note.Start < endOfB));
        Assert.All(notes.Where(note => note.Track == "Lead"), note => Assert.True(note.Start < 2 * ThreeFourBar || note.Start >= startOfC));
        Assert.Equal(6 + 8, notes.Count(note => note.Track == "Bass"));
        Assert.Equal(6 + 4, notes.Count(note => note.Track == "Lead"));
        using var stream = new MemoryStream(joined);
        Assert.Equal(3, MidiFile.Read(stream).GetTrackChunks().Count());
    }

    [Theory]
    [InlineData("\\ac :4 0.6 | 1.6 2.6 3.6 5.6 |", "1/4", Quarter, "4/4", FourFourBar)]
    [InlineData("\\ts 3 4 \\ac :4 0.6 0.6 | 1.6 2.6 3.6 |", "1/2", 2 * Quarter, "3/4", ThreeFourBar)]
    [InlineData("\\ts 6 8 \\ac :8 0.6 1.6 1.6 | 1.6 2.6 3.6 5.6 5.6 5.6 |", "3/8", 3 * Quarter / 2, "6/8", ThreeFourBar)]
    public void Join_APartWithAPickup_KeepsItsLastBarAndTheNextPartStartsAfterIt(string bars, string pickupSignature, int pickupTicks, string signature, int barTicks)
    {
        byte[] pickup = MidiOf($"\\title \"P\" \\tempo 100 . \\track \"Lead\" \\instrument 25 {bars}");
        byte[] next = MidiOf(PartC);

        byte[] joined = MidiJoiner.Join([pickup, next], 0);

        Assert.Equal([$"0: time {pickupSignature}", $"{pickupTicks}: time {signature}"], TimeSignatures(pickup));
        var expected = MidiNotes.Sorted(MidiNotes.Of(pickup).Concat(MidiNotes.Shifted(MidiNotes.Of(next), pickupTicks + barTicks)));
        Assert.Equal(expected, MidiNotes.Of(joined));
    }

    [Fact]
    public void Write_ARepeatedPickup_IsAShortBarEachTimeItPlays()
    {
        byte[] midi = MidiOf("\\title \"P\" . \\ac \\ro :4 0.6 | \\rc 2 1.6 2.6 3.6 5.6 |");

        int secondPass = Quarter + FourFourBar;
        Assert.Equal(
            ["0: time 1/4", $"{Quarter}: time 4/4", $"{secondPass}: time 1/4", $"{secondPass + Quarter}: time 4/4"],
            TimeSignatures(midi));
    }

    private static IEnumerable<string> TimeSignatures(byte[] midi) => MidiNotes.SongEvents(midi).Where(text => text.Contains("time", StringComparison.Ordinal));

    [Fact]
    public void Join_ANoteRingingPastThePartEnd_EndsWhereTheNextPartBegins()
    {
        // A whole note in a 3/4 bar rings one beat past the bar; the next part starts with the same pitch.
        const string ringing = "\\title \"R\" \\tempo 100 . \\track \"Lead\" \\instrument 25 \\ts 3 4 :1 0.6 |";
        const string next = "\\title \"N\" \\tempo 100 . \\track \"Lead\" \\instrument 25 \\ts 3 4 :4 0.6 0.6 0.6 |";

        byte[] joined = MidiJoiner.Join([MidiOf(ringing), MidiOf(next)], 0);

        var notes = MidiNotes.Of(joined);
        Assert.Equal(4, notes.Count);
        var ringingNote = notes[0];
        Assert.Equal(0, ringingNote.Start);
        Assert.Equal(ThreeFourBar, ringingNote.Length);
    }

    [Fact]
    public void Join_APartThatEndsWithEmptyBars_KeepsThoseBars()
    {
        const string endsWithRests = "\\title \"E\" \\tempo 100 . \\track \"Lead\" \\instrument 25 :4 0.6 0.6 0.6 0.6 | r r r r | r r r r |";

        byte[] joined = MidiJoiner.Join([MidiOf(endsWithRests), MidiOf(PartC)], 1);

        // Three bars of the first part and one gap bar come before the second part, whose last note is its fourth beat.
        long lastStart = MidiNotes.Of(joined).Max(note => note.Start);
        Assert.Equal(4 * FourFourBar + 3 * Quarter, lastStart);
    }

    [Fact]
    public void Join_APartWhoseLastBarIsEmptyInOneTrack_KeepsItsFullBarCount()
    {
        // The bass has nothing in the last bar; MidiWriter's own file must still give the part its two bars.
        const string bassStopsEarly = "\\title \"S\" \\tempo 100 . \\track \"Lead\" \\instrument 25 :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | " +
            "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 0.4 | r r r r |";

        byte[] joined = MidiJoiner.Join([MidiOf(bassStopsEarly), MidiOf(PartC)], 0);

        long lastStart = MidiNotes.Of(joined).Where(note => note.Track == "Lead").Max(note => note.Start);
        Assert.Equal(2 * FourFourBar + 3 * Quarter, lastStart);
    }

    [Fact]
    public void Join_APartWhoseLastBarIsEmptyInEveryTrack_KeepsItsFullBarCount()
    {
        const string bothStop = "\\title \"S\" \\tempo 100 . \\track \"Lead\" \\instrument 25 :4 0.6 0.6 0.6 0.6 | r r r r | " +
            "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 0.4 | r r r r |";

        byte[] joined = MidiJoiner.Join([MidiOf(bothStop), MidiOf(PartC)], 0);

        long lastStart = MidiNotes.Of(joined).Where(note => note.Track == "Lead").Max(note => note.Start);
        Assert.Equal(2 * FourFourBar + 3 * Quarter, lastStart);
    }

    [Fact]
    public void Join_TwoTracksWithTheSameNameAndProgram_StayTwoTracks()
    {
        const string twoGuitars = "\\title \"G\" . \\track \"Guitar\" \\instrument 25 :4 0.6 0.6 0.6 0.6 | \\track \"Guitar\" \\instrument 25 :4 2.6 2.6 2.6 2.6 |";

        byte[] joined = MidiJoiner.Join([MidiOf(twoGuitars), MidiOf(twoGuitars)], 1);

        using var stream = new MemoryStream(joined);
        Assert.Equal(3, MidiFile.Read(stream).GetTrackChunks().Count());
        Assert.Equal(16, MidiNotes.Of(joined).Count);
    }

    [Fact]
    public void Join_KeepsEveryByteOfAccentedAndGreekTrackNames()
    {
        byte[] part = MidiOf("\\title \"N\" . \\track \"José\" \\instrument 25 :4 0.6 0.6 0.6 0.6 | \\track \"Κιθάρα\" \\instrument 25 :4 2.6 2.6 2.6 2.6 |");

        byte[] joined = MidiJoiner.Join([part, part], 0);

        // The song's title and the two tracks; a joined track keeps the name event of every part it is made of.
        Assert.Equal(3, NameBytes(part).Count);
        Assert.Equal(NameBytes(part), NameBytes(joined).Distinct());
    }

    /// <summary>The MIDI file of one bar, with this name (null for none) on its track of the tempos.</summary>
    private static byte[] PartOfSong(string? title, int tempo)
    {
        using var input = new MemoryStream(MidiOf($"\\tempo {tempo} . :4 0.6 0.6 0.6 0.6 |"));
        var file = MidiFile.Read(input);
        var conductor = file.GetTrackChunks().First();
        conductor.Events.RemoveAll(midiEvent => midiEvent is SequenceTrackNameEvent);
        if (title is not null)
        {
            conductor.Events.Insert(0, new SequenceTrackNameEvent(title));
        }

        using var output = new MemoryStream();
        file.Write(output);
        return output.ToArray();
    }

    /// <summary>The names on each track of the file that has no notes, one list for each of them.</summary>
    private static List<List<string>> NamesOfTracksWithoutNotes(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        return [.. MidiFile.Read(stream).GetTrackChunks().Where(chunk => chunk.GetNotes().Count == 0)
            .Select(chunk => chunk.Events.OfType<SequenceTrackNameEvent>().Select(name => name.Text).ToList())];
    }

    [Theory]
    [InlineData("First", "Second")]
    [InlineData(null, "Second")]
    public void Join_PartsOfSeveralSongs_GiveOneTempoTrackWithoutATitle(string? first, string? second)
    {
        byte[] joined = MidiJoiner.Join([PartOfSong(first, 120), PartOfSong(second, 90)], 0);

        Assert.Empty(Assert.Single(NamesOfTracksWithoutNotes(joined)));
        var songEvents = MidiNotes.SongEvents(joined);
        Assert.Contains("0: tempo 500000", songEvents);
        Assert.Contains(songEvents, songEvent => songEvent.StartsWith("3840: tempo 6666", StringComparison.Ordinal));
    }

    [Fact]
    public void Join_PartsOfOneSong_KeepItsTitleOnce()
    {
        byte[] joined = MidiJoiner.Join([PartOfSong("Song", 120), PartOfSong("Song", 120)], 0);

        Assert.Equal(["Song"], Assert.Single(NamesOfTracksWithoutNotes(joined)));
    }

    /// <summary>Every track name, each byte as one character.</summary>
    private static List<string> NameBytes(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        var file = MidiFile.Read(stream, new ReadingSettings { TextEncoding = System.Text.Encoding.Latin1 });
        return [.. file.GetTrackChunks().SelectMany(chunk => chunk.Events.OfType<SequenceTrackNameEvent>()).Select(name => name.Text)];
    }

    [Fact]
    public void Join_AFileThatIsNotMidi_FailsWithAPlainSentence()
    {
        var error = Assert.ThrowsAny<Exception>(() => MidiJoiner.Join([MidiOf(PartA), [1, 2, 3]], 0));

        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }
}

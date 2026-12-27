using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>A grace note before a note of a swung pair leaves both main notes at their swung places.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GraceSwingTests
{
    // Frets from 15 on are the grace notes; on the lowest string they are the pitches from 55 on.
    private const int LowestGracePitch = 55;
    private const string Swing = "\\tf t8 ";

    private static readonly long[] SwungStarts = [0, 640, 960, 1600, 1920, 2560, 2880, 3520];

    private static Score Song(string sign, string beats) => TestSongs.FromAlphaTex($"\\title \"T\" . {sign}:8 {beats} |");

    private static List<Melanchall.DryWetMidi.Interaction.Note> Notes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time)];

    private static List<long> MainStarts(Score score) => [.. Notes(score).Where(note => note.NoteNumber < LowestGracePitch).Select(note => note.Time)];

    [Theory]
    [InlineData("1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6")]
    [InlineData("1.6 15.6{gr} 2.6 3.6 4.6 5.6 6.6 7.6 8.6")]
    [InlineData("1.6 2.6 3.6 15.6{gr} 4.6 5.6 6.6 7.6 8.6")]
    [InlineData("1.6 2.6 3.6 4.6 15.6{gr} 5.6 6.6 7.6 8.6")]
    [InlineData("1.6 2.6 3.6 15.6{gr} 16.6{gr} 4.6 5.6 6.6 7.6 8.6")]
    public void TheMainNotesStandWhereTheyStandWithoutAGraceNote(string beats)
    {
        Assert.Equal(SwungStarts, MainStarts(Song(Swing, beats)));
    }

    [Fact]
    public void TheGraceNoteGoesWithItsNote_AndNothingOverlaps()
    {
        var notes = Notes(Song(Swing, "1.6 2.6 3.6 15.6{gr} 4.6 5.6 6.6 7.6 8.6"));

        Assert.Equal(1480, notes[3].Time);
        Assert.Equal(1480, notes[2].EndTime);
        Assert.Equal(1600, notes[3].EndTime);
        Assert.Equal(1920, notes[4].EndTime);
    }

    [Fact]
    public void AFlamOnADrumsOffBeat_LeavesTheHitAtItsSwungPlace()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"D\" \\instrument percussion {Swing}:8 42 42 42 38{{gr}} 42 42 42 42 42 |");

        Assert.Equal(SwungStarts, Notes(score).Where(note => note.NoteNumber == 42).Select(note => note.Time));
    }

    [Fact]
    public void TheBendOfAMovedNote_StartsWithIt()
    {
        var score = Song(Swing, "1.6 2.6 3.6 15.6{gr} 4.6{b (0 4)} 5.6 6.6 7.6 8.6");

        var bent = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is PitchBendEvent bend && bend.PitchValue != 8192).Select(timed => timed.Time).ToList();

        Assert.NotEmpty(bent);
        Assert.All(bent, time => Assert.True(time >= 1600, $"a bend event at {time}"));
    }

    [Fact]
    public void AnArpeggioBehindAGraceNote_IsSpreadFromItsSwungPlace()
    {
        var score = TestSongs.FromAlphaTex(
            $"\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano {Swing}:8 c4 d4 e4 a5{{gr}} (g4 b4 d5){{au 120}} c4 d4 e4 f4 |");

        var chord = Notes(score).Where(note => note.Time > 1480 && note.Time < 1920).Select(note => note.Time);

        Assert.Equal([1600, 1660, 1720], chord);
    }

    [Fact]
    public void AGraceNoteWithItsOwnLoudness_KeepsIt()
    {
        var score = Song(Swing, "1.6 2.6 3.6 15.6{gr} 4.6 5.6 6.6 7.6 8.6");
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0], new NotePerformance(Velocity: 23));

        var grace = Assert.Single(Notes(score), note => note.NoteNumber >= LowestGracePitch);

        Assert.Equal(23, (int)grace.Velocity);
    }

    // The second opening grace note has the pitch of the note behind it, as the flam of a drum has.
    [Theory]
    [InlineData("15.6{gr}", new long[] { 120, 640, 960, 1600, 1920, 2560, 2880, 3520 })]
    [InlineData("1.6{gr}", new long[] { 0, 120, 640, 960, 1600, 1920, 2560, 2880, 3520 })]
    public void AGraceNoteBeforeTheVeryFirstNote_LeavesThatNoteAfterIt_AndSwung(string grace, long[] starts)
    {
        var score = Song(Swing, $"{grace} 1.6 16.6{{gr}} 2.6 3.6 4.6 5.6 6.6 7.6 8.6");

        var main = Notes(score).Where(note => note.NoteNumber < LowestGracePitch).ToList();

        Assert.Equal(starts, main.Select(note => note.Time));
        // The first note of the song ends at the swung place, where the grace note of the second one begins.
        Assert.Equal(520, main.First(note => note.Time == 120).EndTime);
    }

    [Fact]
    public void ASongWithoutSwing_KeepsTheNotesAtTheirWrittenPlaces()
    {
        var starts = MainStarts(Song("", "1.6 2.6 3.6 15.6{gr} 4.6 5.6 6.6 7.6 8.6"));

        Assert.Equal([0, 480, 960, 1440, 1920, 2400, 2880, 3360], starts);
    }
}

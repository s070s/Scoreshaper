using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The bends of a .gp3, .gp4 or .gp5 song keep the places of the file: alphaTab cuts the middle points, so a quick bend would be a slow one.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldBendTests
{
    // The file counts a quarter tone as 25.
    private const int FileQuarterTone = 25;
    private const sbyte Whole = -2;
    private const byte Tied = 2;

    private static (int Offset, int Value)[] InFile(string curve)
    {
        Assert.True(BendGraph.TryParse(curve, out var points));
        return [.. points.Select(point => (point.Offset, point.Value * FileQuarterTone))];
    }

    private static TestNote Bent(int line, string curve) => new(line, 5) { Bend = InFile(curve) };

    private static byte[] WholeNoteSong(int version, params TestNote[] notes) =>
        new OldSongBuilder { Version = version }.Build([[new TestBeat { Duration = Whole, Notes = notes }]]);

    private static Note NoteAt(Score score, int beat, int line = 1) =>
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes.Single(note => (int)note.String == line);

    private static string BendTextOf(Note note) =>
        BendGraph.TextOf(note.BendPoints!.Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value))));

    /// <summary>Where in the first note the pitch wheel first reaches its highest value, as a share of the note from 0 to 60.</summary>
    private static double PlaceOfTheTop(Score score)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var note = midi.GetNotes().First();
        var wheel = midi.GetTimedEvents().Where(timed => timed.Event is PitchBendEvent).ToList();
        int top = wheel.Max(timed => (int)((PitchBendEvent)timed.Event).PitchValue);
        long reached = wheel.First(timed => ((PitchBendEvent)timed.Event).PitchValue == top).Time;
        return (reached - note.Time) * 60.0 / note.Length;
    }

    private static void AssertTopAt(int place, Score score) => Assert.InRange(PlaceOfTheTop(score), place - 3, place + 1);

    [Theory]
    [InlineData(300, "0:0 30:4 60:4", "0:0 30:4", 30)]
    [InlineData(300, "0:0 15:4 60:4", "0:0 15:4", 15)]
    [InlineData(300, "0:0 15:2 60:2", "0:0 15:2", 15)]
    [InlineData(300, "0:0 30:2 60:2", "0:0 30:2", 30)]
    [InlineData(406, "0:0 30:4 60:4", "0:0 30:4", 30)]
    [InlineData(406, "0:0 15:4 60:4", "0:0 15:4", 15)]
    [InlineData(406, "0:0 15:2 60:2", "0:0 15:2", 15)]
    [InlineData(406, "0:0 30:2 60:2", "0:0 30:2", 30)]
    [InlineData(500, "0:0 30:4 60:4", "0:0 30:4", 30)]
    [InlineData(500, "0:0 15:4 60:4", "0:0 15:4", 15)]
    [InlineData(500, "0:0 15:2 60:2", "0:0 15:2", 15)]
    [InlineData(500, "0:0 30:2 60:2", "0:0 30:2", 30)]
    [InlineData(510, "0:0 30:4 60:4", "0:0 30:4", 30)]
    public void AQuickBend_ThatIsThenHeld_ArrivesWhereTheFileSays(int version, string inFile, string kept, int place)
    {
        byte[] bytes = WholeNoteSong(version, Bent(1, inFile));

        var score = ScoreReader.Load(bytes);

        Assert.Equal((kept, BendType.Bend), (BendTextOf(NoteAt(score, 0)), NoteAt(score, 0).BendType));
        AssertTopAt(place, score);
        Assert.Equal(EditTestHelper.SavedContent(score), EditTestHelper.SavedContent(ScoreReader.Load(bytes)));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    public void AQuickBend_StaysQuick_AfterAnEditInTheBar_ARunAndASave(int version)
    {
        var plain = new TestBeat { Notes = [new TestNote(1, 3)] };
        var bent = new TestBeat { Notes = [Bent(1, "0:0 30:4 60:4")] };
        var score = ScoreReader.Load(new OldSongBuilder { Version = version }.Build([[bent, plain, new TestBeat(), new TestBeat()]]));

        Assert.True(new SetFretCommand(NoteCommandTests.Beat(0, 1), 1, 7).Apply(score).Success);
        var run = ScoreBuilder.Build(new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(score))), [0], [0], new KeepSettings()).Score;

        foreach (var song in new[] { score, run, TestSongs.RoundTrip(score) })
        {
            Assert.Equal("0:0 30:4", BendTextOf(NoteAt(song, 0)));
            AssertTopAt(30, song);
        }
    }

    [Theory]
    [InlineData(300)]
    [InlineData(500)]
    public void TwoBentNotesOfOneBeat_EachKeepTheirOwnCurve(int version)
    {
        var score = ScoreReader.Load(WholeNoteSong(version, Bent(1, "0:0 30:4 60:4"), Bent(2, "0:0 15:2 60:2")));

        Assert.Equal("0:0 30:4", BendTextOf(NoteAt(score, 0, 1)));
        Assert.Equal("0:0 15:2", BendTextOf(NoteAt(score, 0, 2)));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(500)]
    public void ABendOnATiedNote_AndTheBendBeforeIt_KeepTheirPlaces(int version)
    {
        var first = new TestBeat { Notes = [Bent(1, "0:0 15:4 60:4")] };
        var held = new TestBeat { Notes = [Bent(1, "0:4 30:0 60:0") with { Kind = Tied }] };

        var score = ScoreReader.Load(new OldSongBuilder { Version = version }.Build([[first, held, new TestBeat(), new TestBeat()]]));

        Assert.Equal("0:0 15:4", BendTextOf(NoteAt(score, 0)));
        Assert.True(NoteAt(score, 1).IsContinuedBend);
        Assert.Equal(("0:4 30:0", BendType.Release), (BendTextOf(NoteAt(score, 1)), NoteAt(score, 1).BendType));
    }

    [Fact]
    public void ABentNote_WithAPlainNoteHeldAfterIt_ArrivesAtTheHalfOfItsFirstPart()
    {
        var first = new TestBeat { Notes = [Bent(1, "0:0 30:4 60:4")] };
        var held = new TestBeat { Notes = [new TestNote(1, 5) { Kind = Tied }] };

        var score = ScoreReader.Load(new OldSongBuilder().Build([[first, held, new TestBeat(), new TestBeat()]]));

        Assert.Equal("0:0 30:4", BendTextOf(NoteAt(score, 0)));
        Assert.False(NoteAt(score, 1).HasBend);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(500)]
    public void AStraightBend_IsUnchanged(int version)
    {
        var score = ScoreReader.Load(WholeNoteSong(version, Bent(1, "0:0 60:4")));

        Assert.Equal("0:0 60:4", BendTextOf(NoteAt(score, 0)));
        AssertTopAt(60, score);
    }

    [Fact]
    public void AGuitarProSong_KeepsItsBendAsAlphaTabReadsIt()
    {
        var made = TestSongs.FromAlphaTex("\\title \"T\" . :1 5.6{b (0 4)} |");

        var score = ScoreReader.Load(TestSongs.ToGuitarProBytes(made));

        Assert.Equal("0:0 60:4", BendTextOf(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]));
    }
}

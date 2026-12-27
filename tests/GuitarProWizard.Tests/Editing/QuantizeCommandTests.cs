using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class QuantizeCommandTests
{
    private const int StartOffset = 7;
    private const int QuarterTicks = 960;

    private static QuantizeCommand Quantize(string grid, int strength) => new(VelocityTestSong.FirstBar(), new QuantizeSettings(QuantizeGrid.Ticks(grid), strength));

    private static int[] Offsets(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    private static long[] MidiStarts(string path) =>
        [.. MidiFile.Read(path).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order()];

    /// <summary>The offsets of the quarter notes that sit on the grid (a quarter note is not on a quarter-triplet grid, so that one is left out).</summary>
    private static int[] OnGridOffsets(Score score, string grid) =>
        [.. Offsets(score).Where((_, index) => index * QuarterTicks % QuantizeGrid.Ticks(grid) == 0)];

    [Fact]
    public void Grid_HasEveryLengthFromAQuarterToA64th_AndTheTripletOfEach()
    {
        Assert.Equal([960, 480, 240, 120, 60, 640, 320, 160, 80, 40], QuantizeGrid.Names.Select(QuantizeGrid.Ticks));
        Assert.Equal(0, QuantizeGrid.Ticks("1/3"));
    }

    [Fact]
    public void Quantize_FullStrengthClearsTheOffsetOfNotesOnTheGrid_OnEveryGrid()
    {
        foreach (string grid in QuantizeGrid.Names)
        {
            var score = VelocityTestSong.Make();

            Assert.True(Quantize(grid, 100).Apply(score).Success, grid);

            Assert.Equal(Enumerable.Repeat(0, OnGridOffsets(score, grid).Length), OnGridOffsets(score, grid));
        }
    }

    [Fact]
    public void Quantize_HalfStrengthHalvesTheOffset_OnEveryGrid()
    {
        foreach (string grid in QuantizeGrid.Names)
        {
            var score = VelocityTestSong.Make();

            Assert.True(Quantize(grid, 50).Apply(score).Success, grid);

            Assert.Equal(Enumerable.Repeat(4, OnGridOffsets(score, grid).Length), OnGridOffsets(score, grid));
        }
    }

    [Fact]
    public void Quantize_AnOffsetPastHalfAGridStepSnapsToTheNextPoint_AndTheNotationStays()
    {
        var score = VelocityTestSong.Make();
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(Velocity: 20, OffsetTicks: 130));
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Quantize("1/16", 100).Apply(score).Success);

        Assert.Equal(240, Offsets(score)[0]);
        Assert.Equal(20, VelocityTestSong.Velocities(score)[0]);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Quantize_OnlyChangesTheSelectedNotes_AndRefusesZeroStrengthOrNoSelection()
    {
        var score = VelocityTestSong.Make();

        Assert.True(new QuantizeCommand([new SelectedItem(NoteCommandTests.Beat(0, 1), null)], new QuantizeSettings(240, 100)).Apply(score).Success);
        Assert.Equal([StartOffset, 0, StartOffset, StartOffset], Offsets(score));

        Assert.Equal("No selected note moves with these settings.", Quantize("1/16", 0).Apply(score).Message);
        Assert.Equal("Nothing is selected.", new QuantizeCommand([], new QuantizeSettings(240, 100)).Apply(score).Message);
    }

    [Fact]
    public void Quantize_MidiSaveMovesEveryStartByTheExactChange_AndUndoRestoresTheFile()
    {
        using var folder = new TempFolder("quantize");
        var score = VelocityTestSong.Make();
        string before = Path.Combine(folder.Path, "before.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, before, out _));
        var startsBefore = MidiStarts(before);

        EditTestHelper.AssertUndoRestoresBytes(score, Quantize("1/8", 100));
        Assert.True(Quantize("1/8", 100).Apply(score).Success);
        string after = Path.Combine(folder.Path, "after.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, after, out string warning));

        Assert.Equal("", warning);
        var startsAfter = MidiStarts(after);
        for (int index = 0; index < 4; index++)
        {
            Assert.Equal(-StartOffset, startsAfter[index] - startsBefore[index]);
        }
    }

    private const string OffGridSong = "\\title \"T\" . \\track \"A\" :4 0.6 :8 2.6 :16 3.6 :8 5.6 :16 0.6 :4 2.6 :8 3.6 |";
    private const int EighthGrid = 480;

    private static List<SelectedItem> AllBeats() => [.. Enumerable.Range(0, 7).Select(beat => new SelectedItem(NoteCommandTests.Beat(0, beat), null))];

    private static List<(double Start, int Duration)> Rhythm(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (beat.DisplayStart, (int)beat.Duration))];

    [Fact]
    public void Quantize_WithEndsMovesTheSoundEndToTheGrid_AndWithoutEndsLeavesTheLength()
    {
        var withEnds = VelocityTestSong.Make();
        var withoutEnds = VelocityTestSong.Make();
        foreach (var score in new[] { withEnds, withoutEnds })
        {
            NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(LengthTicks: 1100));
        }

        Assert.True(new QuantizeCommand(VelocityTestSong.FirstBar(), new QuantizeSettings(240, 100, IncludeEnds: true)).Apply(withEnds).Success);
        Assert.True(new QuantizeCommand(VelocityTestSong.FirstBar(), new QuantizeSettings(240, 100)).Apply(withoutEnds).Success);

        Assert.Equal(1200, NotePerformances.Get(ScoreFacts.AllNotes(withEnds).First())!.LengthTicks);
        Assert.Equal(1100, NotePerformances.Get(ScoreFacts.AllNotes(withoutEnds).First())!.LengthTicks);
        Assert.All(ScoreFacts.AllNotes(withEnds).Skip(1).Take(3), note => Assert.Null(NotePerformances.Get(note)!.LengthTicks));
    }

    [Fact]
    public void Quantize_WithEnds_TreatsATiedNoteAsOneSound()
    {
        // An eighth tied to a quarter (1440 ticks, ends at 1440) on a quarter grid: the end snaps to 960 or 1920 as one sound, not by the first piece (480).
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :8 3.6 :4 -.6 :4 5.6 :4 5.6 :8 5.6 |");
        var first = ScoreFacts.AllNotes(score).First();
        var items = new List<SelectedItem> { new(NoteCommandTests.Beat(0, 0), null) };

        Assert.True(new QuantizeCommand(items, new QuantizeSettings(QuarterTicks, 100, IncludeEnds: true)).Apply(score).Success);

        // 1440 is half way between 960 and 1920: rounds away from zero to 1920, which is longer than the written 1440.
        Assert.Equal(1920, NotePerformances.Get(first)!.LengthTicks);
    }

    [Fact]
    public void Quantize_WithEndsWritesTheExactSoundLengthInAMidiSave()
    {
        using var folder = new TempFolder("quantizeends");
        var score = VelocityTestSong.Make();
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(OffsetTicks: 0, LengthTicks: 1100));

        Assert.True(new QuantizeCommand(VelocityTestSong.FirstBar(), new QuantizeSettings(240, 100, IncludeEnds: true)).Apply(score).Success);
        string path = Path.Combine(folder.Path, "ends.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, path, out _));

        var timed = MidiFile.Read(path).GetTimedEvents().ToList();
        long on = timed.Where(entry => entry.Event is NoteOnEvent).Min(entry => entry.Time);
        long off = timed.Where(entry => entry.Event is NoteOffEvent).Min(entry => entry.Time);
        Assert.Equal(1200, off - on);
    }

    [Fact]
    public void Quantize_WrittenMovePutsOffGridBeatsOnTheGridAndKeepsPitchAndTheBarLength()
    {
        var score = TestSongs.FromAlphaTex(OffGridSong);
        var factsBefore = EditTestHelper.NoteFacts(score);

        var result = new QuantizeCommand([new SelectedItem(NoteCommandTests.Beat(0, 3), null)], new QuantizeSettings(EighthGrid, 100, MoveWritten: true)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal([(0, 4), (960, 8), (1440, 8), (1920, 16), (2160, 16), (2400, 4), (3360, 8)], Rhythm(score));
        Assert.Equal(factsBefore.Select(fact => (fact.String, fact.Fret, fact.Pitch)), EditTestHelper.NoteFacts(score).Select(fact => (fact.String, fact.Fret, fact.Pitch)));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void Quantize_WrittenMoveThenUndoAndRedo_GivesTheSameSongAndNextNoteId()
    {
        var score = TestSongs.FromAlphaTex(OffGridSong);

        EditTestHelper.AssertRedoRepeatsApply(score, new QuantizeCommand([new SelectedItem(NoteCommandTests.Beat(0, 3), null)], new QuantizeSettings(EighthGrid, 100, MoveWritten: true)));
    }

    [Fact]
    public void Quantize_WrittenMoveKeepsTheSoundWhereItWas_ThenSnapsItByTheStrength()
    {
        var score = TestSongs.FromAlphaTex(OffGridSong);
        var moved = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0];

        Assert.True(new QuantizeCommand([new SelectedItem(NoteCommandTests.Beat(0, 3), null)], new QuantizeSettings(EighthGrid, 50, MoveWritten: true)).Apply(score).Success);

        // The sound started at 1680, the written note is now at 1920 and the sound goes half way from 1680 to 1920.
        Assert.Equal(-120, NotePerformances.Get(moved)!.OffsetTicks);
    }

    [Fact]
    public void Quantize_WrittenMoveLeavesABeatWhoseLengthCannotBeWritten_AndNamesIt_AndUndoRestoresTheFile()
    {
        var score = TestSongs.FromAlphaTex(OffGridSong);
        var command = new QuantizeCommand(AllBeats(), new QuantizeSettings(EighthGrid, 100, MoveWritten: true));
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat whose place on the grid is already taken by another note: bar 1, beat 3. Choose a finer grid, or delete one of the two notes first.", result.Message);
        Assert.Equal([(0, 4), (960, 8), (1440, 8), (1920, 16), (2160, 16), (2400, 4), (3360, 8)], Rhythm(score));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal([(0, 4), (960, 8), (1440, 16), (1680, 8), (2160, 16), (2400, 4), (3360, 8)], Rhythm(score));
    }

    [Fact]
    public void Quantize_WrittenMoveOnlyTouchesBeatsOffTheGrid()
    {
        var score = TestSongs.FromAlphaTex(OffGridSong);

        var result = new QuantizeCommand([new SelectedItem(NoteCommandTests.Beat(0, 1), null), new SelectedItem(NoteCommandTests.Beat(0, 2), null)], new QuantizeSettings(EighthGrid, 100, MoveWritten: true)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("No selected note moves with these settings.", result.Message);
        Assert.Equal([(0, 4), (960, 8), (1440, 16), (1680, 8), (2160, 16), (2400, 4), (3360, 8)], Rhythm(score));
    }

    [Theory]
    [InlineData(":32 0.6 1.6 r r r r r r :4 r r r |", 240, 50, 180)]
    [InlineData(":32 0.6 1.6 r r r r r r :4 r r r |", 240, 75, 210)]
    [InlineData(":32 0.6 1.6 r r r r r r :4 r r r |", 240, 90, 228)]
    [InlineData(":32 0.6 1.6 r r r r r r :4 r r r |", 240, 100, 240)]
    [InlineData(":16 r 1.6 r r :4 r r r |", 480, 90, 456)]
    public void Quantize_WithEnds_NeverTurnsAShortNoteIntoAClick(string bar, int grid, int strength, int ticks)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + bar);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var note = beats.Where(beat => beat.Notes.Count > 0).Last().Notes[0];
        var command = new QuantizeCommand([new SelectedItem(BeatPosition.Of(note.Beat), null)], new QuantizeSettings(grid, strength, IncludeEnds: true));

        Assert.True(command.Apply(score).Success);

        Assert.Equal(ticks, NotePerformances.Get(note)!.LengthTicks);
        command.Undo(score);
        Assert.Null(NotePerformances.Get(note));
    }
}

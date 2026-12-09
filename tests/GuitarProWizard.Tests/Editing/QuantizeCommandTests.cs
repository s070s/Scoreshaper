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
}

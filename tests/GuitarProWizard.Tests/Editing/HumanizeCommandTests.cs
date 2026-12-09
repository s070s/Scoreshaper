using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class HumanizeCommandTests
{
    private const int VelocityRange = 10;
    private const int TimingTicks = 6;
    private const int StartOffset = 7;

    private static HumanizeCommand Humanize(int seed, int velocityRange = VelocityRange, int timingTicks = TimingTicks) =>
        new(VelocityTestSong.FirstBar(), velocityRange, timingTicks, seed);

    private static int[] Offsets(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(VelocityTestSong.Start.Length).Select(note => NotePerformances.Get(note)!.OffsetTicks)];

    private static long[] MidiStarts(string path) =>
        [.. MidiFile.Read(path).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order()];

    [Fact]
    public void Humanize_ValuesStayInsideTheRangesNoteByNote_AndTheNotationStaysOnTheGrid()
    {
        var score = VelocityTestSong.Make();
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Humanize(3).Apply(score).Success);

        var velocities = VelocityTestSong.Velocities(score);
        var offsets = Offsets(score);
        for (int index = 0; index < velocities.Length; index++)
        {
            Assert.InRange(velocities[index], Math.Max(1, VelocityTestSong.Start[index] - VelocityRange), Math.Min(127, VelocityTestSong.Start[index] + VelocityRange));
            Assert.InRange(offsets[index], StartOffset - TimingTicks, StartOffset + TimingTicks);
        }

        Assert.NotEqual(VelocityTestSong.Start, velocities);
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Humanize_SameSeedGivesTheSameResult_AnotherSeedAnotherOne()
    {
        var first = VelocityTestSong.Make();
        var second = VelocityTestSong.Make();
        var other = VelocityTestSong.Make();

        Assert.True(Humanize(42).Apply(first).Success);
        Assert.True(Humanize(42).Apply(second).Success);
        Assert.True(Humanize(43).Apply(other).Success);

        Assert.Equal(VelocityTestSong.Velocities(first), VelocityTestSong.Velocities(second));
        Assert.Equal(Offsets(first), Offsets(second));
        Assert.NotEqual(Offsets(first).Concat(VelocityTestSong.Velocities(first)), Offsets(other).Concat(VelocityTestSong.Velocities(other)));
    }

    [Fact]
    public void Humanize_AWideRangeKeepsVelocitiesInside1To127()
    {
        var score = VelocityTestSong.Make();

        Assert.True(Humanize(9, velocityRange: 63, timingTicks: 0).Apply(score).Success);

        Assert.All(VelocityTestSong.Velocities(score), velocity => Assert.InRange(velocity, 1, 127));
        Assert.Equal(Enumerable.Repeat(StartOffset, 4), Offsets(score));
    }

    [Fact]
    public void Humanize_MidiSaveHoldsTheExactVelocityAndTimingChange()
    {
        using var folder = new TempFolder("humanize");
        var score = VelocityTestSong.Make();
        string before = Path.Combine(folder.Path, "before.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, before, out _));
        var offsetsBefore = Offsets(score);
        var startsBefore = MidiStarts(before);

        Assert.True(Humanize(5).Apply(score).Success);
        string after = Path.Combine(folder.Path, "after.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, after, out string warning));

        Assert.Equal("", warning);
        Assert.Equal(VelocityTestSong.Velocities(score), VelocityTestSong.MidiVelocities(after).Take(4));
        var startsAfter = MidiStarts(after);
        var offsetsAfter = Offsets(score);
        for (int index = 0; index < offsetsAfter.Length; index++)
        {
            Assert.Equal(offsetsAfter[index] - offsetsBefore[index], startsAfter[index] - startsBefore[index]);
        }
    }

    [Fact]
    public void Humanize_RefusesWhenBothRangesAreZero_AndWithNothingSelected()
    {
        var score = VelocityTestSong.Make();

        var none = Humanize(1, 0, 0).Apply(score);
        Assert.False(none.Success);
        Assert.Equal("No selected note changes with these amounts.", none.Message);
        Assert.Equal("Nothing is selected.", new HumanizeCommand([], 5, 5, 1).Apply(score).Message);
    }

    [Fact]
    public void Humanize_UndoPutsEveryNoteBackExactly_AlsoANoteThatHadNoValues()
    {
        var score = TestSongs.FromAlphaTex(VelocityTestSong.Tex);

        EditTestHelper.AssertUndoRestoresBytes(score, Humanize(11));

        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
    }
}

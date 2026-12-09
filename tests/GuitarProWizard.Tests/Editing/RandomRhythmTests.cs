using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RandomRhythmTests
{
    private const int Bar = 3840;
    private const int Eighth = 480;
    private static readonly int[] TwoBars = [Bar, Bar];
    private static readonly int[] WrittenLengths = [240, 480, 720, 960];

    [Fact]
    public void SameSeed_GivesTheSameRhythm_AndAnotherSeedAnotherOne()
    {
        var first = RandomRhythm.Build(TwoBars, Eighth, 50, 2, 7);

        Assert.Equal(first, RandomRhythm.Build(TwoBars, Eighth, 50, 2, 7));
        Assert.NotEqual(first, RandomRhythm.Build(TwoBars, Eighth, 50, 2, 8));
    }

    [Fact]
    public void FixedSeed_GivesTheseNotesNoteByNote()
    {
        var notes = RandomRhythm.Build([Bar], Eighth, 50, 2, 7);

        Assert.Equal([(0, 960), (1440, 480), (2400, 960)], notes.Select(note => (note.Start, note.Length)));
    }

    [Fact]
    public void Density0_GivesNoNotes_AndDensity100_StartsANoteOnEveryStep()
    {
        Assert.Empty(RandomRhythm.Build(TwoBars, Eighth, 0, 4, 1));

        var full = RandomRhythm.Build(TwoBars, Eighth, 100, 1, 1);

        Assert.Equal(Enumerable.Range(0, 16).Select(step => step * Eighth), full.Select(note => note.Start));
        Assert.All(full, note => Assert.Equal(Eighth, note.Length));
    }

    [Fact]
    public void LongerNotes_FillTheBarsExactly_NeverCrossABarLine_AndAreWrittenLengths()
    {
        int[] bars = [Bar, 2880, Bar];
        var notes = RandomRhythm.Build(bars, 240, 100, 5, 3);

        int expected = 0;
        foreach (var note in notes)
        {
            Assert.Equal(expected, note.Start);
            Assert.Contains(note.Length, WrittenLengths);
            expected += note.Length;
        }

        Assert.Equal(bars.Sum(), expected);
        int[] barEnds = [Bar, Bar + 2880, bars.Sum()];
        Assert.All(notes, note => Assert.True(barEnds.Where(end => end > note.Start).Min() >= note.Start + note.Length));
    }
}

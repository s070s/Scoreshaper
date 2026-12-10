using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

[Collection(AlphaTabCollection.Name)]
public sealed class ScaleRemapTests
{
    private const int C = 0;
    private const int D = 2;

    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, C);

    private static ScaleChoice Choice(string name, int root) => new(ScaleTable.Find(name)!, root);

    private static int[] Map(int[] pitches, ScaleChoice source, ScaleChoice target, OutOfScaleRule rule) =>
        pitches.Select(pitch => ScaleRemap.Map(pitch, source, target, rule)).ToArray();

    // C4 D4 E4 F4 G4 A4 B4 C5
    private static readonly int[] CMajorOctave = [60, 62, 64, 65, 67, 69, 71, 72];

    [Fact]
    public void Map_NearestNote_MovesEachNoteToTheClosestTargetNote_ATieGoesDown()
    {
        var minorPentatonic = Choice("Minor Pentatonic", C);
        int[] expected = [60, 63, 63, 65, 67, 70, 70, 72];

        Assert.Equal(expected, CMajorOctave.Select(pitch => ScaleRemap.Map(pitch, CMajor, minorPentatonic, OutOfScaleRule.Nearest, NoteMatch.NearestNote)));
        // Automatic: the scales differ in size, so the nearest note; for scales of one size, step by step.
        Assert.Equal(expected, CMajorOctave.Select(pitch => ScaleRemap.Map(pitch, CMajor, minorPentatonic, OutOfScaleRule.Nearest, NoteMatch.Automatic)));
        Assert.Equal(Map(CMajorOctave, CMajor, Choice("Natural Minor", C), OutOfScaleRule.Nearest),
            CMajorOctave.Select(pitch => ScaleRemap.Map(pitch, CMajor, Choice("Natural Minor", C), OutOfScaleRule.Nearest, NoteMatch.Automatic)));
        // The note moves with the root first: C major to D major pentatonic (D E F# A B).
        Assert.Equal(66, ScaleRemap.Map(64, CMajor, Choice("Major Pentatonic", D), OutOfScaleRule.Nearest, NoteMatch.NearestNote));
    }

    [Fact]
    public void Map_MajorToMinor_EveryDegreeBecomesTheSameDegree()
    {
        // C minor: C D Eb F G Ab Bb, so the third, sixth and seventh move down a semitone.
        Assert.Equal([60, 62, 63, 65, 67, 68, 70, 72], Map(CMajorOctave, CMajor, Choice("Natural Minor", C), OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_ToAnotherRoot_UsesTheNearestTargetRootAndKeepsTheRegister()
    {
        // C major to D major: every note two semitones up. C major to G major (root 7, the nearest G is 5 below): the same notes five semitones down.
        Assert.Equal([62, 64, 66, 67, 69, 71, 73, 74], Map(CMajorOctave, CMajor, Choice("Major", D), OutOfScaleRule.Nearest));
        Assert.Equal([55, 57, 59, 60, 62, 64, 66, 67], Map(CMajorOctave, CMajor, Choice("Major", 7), OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_SameScaleAndRoot_ChangesNothing()
    {
        Assert.Equal(CMajorOctave, Map(CMajorOctave, CMajor, CMajor, OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_MajorToPentatonic_KeepsTheOrderAndTheRange()
    {
        // 7 degrees onto 5 (target degree = degree x 5 / 7): C C Eb F F G Bb... in C minor pentatonic C Eb F G Bb.
        var minorPentatonic = Choice("Minor Pentatonic", C);
        Assert.Equal([60, 60, 63, 65, 65, 67, 70, 72], Map(CMajorOctave, CMajor, minorPentatonic, OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_PentatonicToMajor_SpreadsOverTheLongerScale()
    {
        // C major pentatonic C D E G A (degrees 0-4) onto 7 notes (degree x 7 / 5): degrees 0 1 2 4 5 = C D E G A.
        int[] pentatonicNotes = [60, 62, 64, 67, 69, 72];
        Assert.Equal([60, 62, 64, 67, 69, 72], Map(pentatonicNotes, Choice("Major Pentatonic", C), CMajor, OutOfScaleRule.Nearest));
        // The minor pentatonic C Eb F G Bb onto the major scale: degrees 0 1 2 4 5 = C D E G A.
        Assert.Equal([60, 62, 64, 67, 69], Map([60, 63, 65, 67, 70], Choice("Minor Pentatonic", C), CMajor, OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_ACustomScale_UsesItsNotes()
    {
        // Custom notes C, E and G (bits 0, 4 and 7 = 145) as the target: the 7 degrees of C major become degrees 0 0 0 1 1 2 2 (degree x 3 / 7).
        Assert.True(ScaleTable.TryCustom(145, out var triad));
        Assert.Equal([60, 60, 60, 64, 64, 67, 67, 72], Map(CMajorOctave, CMajor, new ScaleChoice(triad!, C), OutOfScaleRule.Nearest));

        // And as the source: C, E and G are degrees 0, 1, 2 of 3 and become degrees 0, 2, 4 of 7 in C natural minor (C, Eb, G).
        Assert.Equal([60, 63, 67, 72], Map([60, 64, 67, 72], new ScaleChoice(triad!, C), Choice("Natural Minor", C), OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_ANoteOutsideTheScale_NearestMovesItFirstAndATieGoesDown()
    {
        // C#4 is as near to C as to D: a tie goes down, so it is mapped like C (to C in C minor). F#4 is a tie too: F.
        var minor = Choice("Natural Minor", C);
        Assert.Equal(60, ScaleRemap.Map(61, CMajor, minor, OutOfScaleRule.Nearest));
        Assert.Equal(65, ScaleRemap.Map(66, CMajor, minor, OutOfScaleRule.Nearest));
        // G# is a tie between G and A: it goes down to G.
        Assert.Equal(67, ScaleRemap.Map(68, CMajor, CMajor, OutOfScaleRule.Nearest));
        // In C major pentatonic (C D E G A) the F (65) is nearer to E (64) than to G (67).
        Assert.Equal(64, ScaleRemap.Map(65, Choice("Major Pentatonic", C), Choice("Major Pentatonic", C), OutOfScaleRule.Nearest));
    }

    [Fact]
    public void Map_ANoteOutsideTheScale_KeepLeavesItAlone()
    {
        var minor = Choice("Natural Minor", C);
        Assert.Equal(61, ScaleRemap.Map(61, CMajor, minor, OutOfScaleRule.Keep));
        Assert.Equal(66, ScaleRemap.Map(66, CMajor, minor, OutOfScaleRule.Keep));
        // Notes inside the scale still map.
        Assert.Equal(63, ScaleRemap.Map(64, CMajor, minor, OutOfScaleRule.Keep));
    }

    [Fact]
    public void Map_WorksInEveryOctave()
    {
        var minor = Choice("Natural Minor", C);
        Assert.Equal(39, ScaleRemap.Map(40, CMajor, minor, OutOfScaleRule.Nearest));
        Assert.Equal(99, ScaleRemap.Map(100, CMajor, minor, OutOfScaleRule.Nearest));
    }
}

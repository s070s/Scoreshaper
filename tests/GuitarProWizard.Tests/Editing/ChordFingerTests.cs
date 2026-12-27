using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A chord shape needs no more than four fingers where one does (SS-QB17-C03-B01).</summary>
public sealed class ChordFingerTests
{
    private const int HighestFretSearched = 15;
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    private static string Shape(string quality, int root)
    {
        var spec = new ChordSpec(root, ChordQualities.Find(quality)!);
        int[] classes = [.. ChordTones.PitchClasses(spec)];
        return string.Join(' ', ChordShapes.Find(Standard, 24, classes, root, standsOnItsRoot: true)!);
    }

    [Theory]
    [InlineData("Major", 6, "2 4 4 3 2 2")]
    [InlineData("Dominant 7", 0, "-1 3 5 3 1 0")]
    public void AShapeThatNeededFiveFingers_IsNotTheFirstChoice(string quality, int root, string expected) =>
        Assert.Equal(expected, Shape(quality, root));

    [Theory]
    [InlineData("Dominant 7", 7, "3 2 0 0 0 1")]
    [InlineData("Major", 5, "1 0 3 2 1 1")]
    [InlineData("Minor", 6, "2 0 4 2 2 2")]
    [InlineData("Major", 10, "-1 1 0 3 3 1")]
    [InlineData("Major", 11, "-1 2 1 4 0 2")]
    [InlineData("Minor 7", 7, "3 1 0 0 3 1")]
    [InlineData("Major", 0, "-1 3 2 0 1 0")]
    [InlineData("Major", 2, "-1 -1 0 2 3 2")]
    [InlineData("Major", 4, "0 2 2 1 0 0")]
    [InlineData("Major", 7, "3 2 0 0 0 3")]
    [InlineData("Minor", 9, "-1 0 2 2 1 0")]
    [InlineData("Minor", 4, "0 2 2 0 0 0")]
    public void AShapeOfFourFingersOrFewer_StaysTheFirstChoice(string quality, int root, string expected) =>
        Assert.Equal(expected, Shape(quality, root));

    [Theory]
    [InlineData("40,45,50,55,59,64")]
    [InlineData("38,45,50,55,59,64")]
    [InlineData("35,40,45,50,55,59,64")]
    public void EveryChordThatHasAShape_HasOne_AndTheListHoldsNoFiveFingerShapeBesideAnEasierOne(string tuning)
    {
        int[] open = [.. tuning.Split(',').Select(pitch => int.Parse(pitch, System.Globalization.CultureInfo.InvariantCulture))];
        foreach (var quality in ChordQualities.All)
        {
            for (int root = 0; root < 12; root++)
            {
                int[] classes = [.. ChordTones.PitchClasses(new ChordSpec(root, quality))];
                var all = ChordShapes.FindAll(open, HighestFretSearched, classes, root, standsOnItsRoot: true);
                var first = ChordShapes.Find(open, HighestFretSearched, classes, root, standsOnItsRoot: true);

                Assert.Equal(all.Count > 0, first is not null);
                if (first is not null && all.Any(shape => Fingers(shape) <= 4))
                {
                    Assert.True(Fingers(first) <= 4, $"{quality.Name} on {root}: {string.Join(' ', first)}");
                    Assert.All(all, shape => Assert.True(Fingers(shape) <= 4, $"{quality.Name} on {root}: {string.Join(' ', shape)}"));
                }
            }
        }
    }

    /// <summary>One finger for each run of strings at one fret with no open or lower string between.</summary>
    internal static int Fingers(int[] shape) =>
        shape.Where(fret => fret > 0).Distinct()
            .Sum(fret => new string([.. shape.Where(other => other != -1 && other <= fret).Select(other => other == fret ? 'x' : ' ')])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
}

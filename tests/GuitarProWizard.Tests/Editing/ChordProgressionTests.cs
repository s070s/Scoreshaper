using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class ChordProgressionTests
{
    private const int CRoot = 0;
    private const int ARoot = 9;

    private static ScaleChoice Key(string scale, int root) => new(ScaleTable.Find(scale)!, root);

    private static List<string> Names(string typed, ScaleChoice key) =>
        [.. ChordProgression.Parse(typed, key, out _)!.Select(chord => ChordLabel.Name(chord, false))];

    [Fact]
    public void RomanNumerals_InCMajor_GiveCAmFG_AndTheSameWithSpacesOrCommas()
    {
        Assert.Equal(["C", "Am", "F", "G"], Names("I-vi-IV-V", Key("Major", CRoot)));
        Assert.Equal(["C", "Am", "F", "G"], Names("I vi IV V", Key("Major", CRoot)));
        Assert.Equal(["C", "Am", "F", "G7"], Names("I, vi, IV, V7", Key("Major", CRoot)));
    }

    [Fact]
    public void RomanNumerals_InAMinor_FollowTheDegreesOfTheScale_AndCapitalsMakeMajorChords()
    {
        // A natural minor: A B C D E F G. The degree comes from the scale, the capital or small letter says major or minor.
        Assert.Equal(["Am", "F", "C", "G"], Names("i-VI-III-VII", Key("Natural Minor", ARoot)));
        Assert.Equal(["A", "Fm", "D", "E"], Names("I-vi-IV-V", Key("Natural Minor", ARoot)));
        Assert.Equal(["Am", "Dm", "E", "G"], Names("i iv V bVII", Key("Harmonic Minor", ARoot)));
    }

    [Fact]
    public void ChordNamesMixWithNumerals_AndBadWordsAreListed()
    {
        Assert.Equal(["C", "Em7", "F", "G"], Names("I Em7 IV V", Key("Major", CRoot)));

        Assert.Null(ChordProgression.Parse("I-vi-X-V-foo", Key("Major", CRoot), out string problem));
        Assert.Equal("Not a chord in Major: X, foo. Type Roman numerals such as I, vi, IV or V7, or chord names such as Am7.", problem);
    }

    [Fact]
    public void AScaleWithoutSevenNotes_AndAnEmptyText_AreRefused()
    {
        Assert.Null(ChordProgression.Parse("I V", Key("Major Pentatonic", CRoot), out string scaleProblem));
        Assert.Equal("Roman numerals need a scale of seven notes: Major Pentatonic has 5.", scaleProblem);
        Assert.Null(ChordProgression.Parse("  ", Key("Major", CRoot), out string emptyProblem));
        Assert.Equal("Type the chords of the progression, such as I-vi-IV-V.", emptyProblem);
    }
}

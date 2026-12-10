using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

public sealed class ScaleTableTests
{
    // Every built-in scale with its intervals written out by hand (not derived from the table's own masks).
    public static TheoryData<string, int[]> ExpectedScales => new()
    {
        { "Major", [0, 2, 4, 5, 7, 9, 11] },
        { "Natural Minor", [0, 2, 3, 5, 7, 8, 10] },
        { "Dorian", [0, 2, 3, 5, 7, 9, 10] },
        { "Phrygian", [0, 1, 3, 5, 7, 8, 10] },
        { "Lydian", [0, 2, 4, 6, 7, 9, 11] },
        { "Mixolydian", [0, 2, 4, 5, 7, 9, 10] },
        { "Locrian", [0, 1, 3, 5, 6, 8, 10] },
        { "Harmonic Minor", [0, 2, 3, 5, 7, 8, 11] },
        { "Melodic Minor", [0, 2, 3, 5, 7, 9, 11] },
        { "Harmonic Major", [0, 2, 4, 5, 7, 8, 11] },
        { "Phrygian Dominant", [0, 1, 4, 5, 7, 8, 10] },
        { "Locrian Natural 6", [0, 1, 3, 5, 6, 9, 10] },
        { "Ionian Augmented", [0, 2, 4, 5, 8, 9, 11] },
        { "Dorian Sharp 4", [0, 2, 3, 6, 7, 9, 10] },
        { "Lydian Sharp 2", [0, 3, 4, 6, 7, 9, 11] },
        { "Altered Diminished", [0, 1, 3, 4, 6, 8, 9] },
        { "Lydian Dominant", [0, 2, 4, 6, 7, 9, 10] },
        { "Locrian Natural 2", [0, 2, 3, 5, 6, 8, 10] },
        { "Altered", [0, 1, 3, 4, 6, 8, 10] },
        { "Dorian Flat 2", [0, 1, 3, 5, 7, 9, 10] },
        { "Lydian Augmented", [0, 2, 4, 6, 8, 9, 11] },
        { "Mixolydian Flat 6", [0, 2, 4, 5, 7, 8, 10] },
        { "Double Harmonic", [0, 1, 4, 5, 7, 8, 11] },
        { "Hungarian Minor", [0, 2, 3, 6, 7, 8, 11] },
        { "Hungarian Major", [0, 3, 4, 6, 7, 9, 10] },
        { "Neapolitan Minor", [0, 1, 3, 5, 7, 8, 11] },
        { "Neapolitan Major", [0, 1, 3, 5, 7, 9, 11] },
        { "Major Pentatonic", [0, 2, 4, 7, 9] },
        { "Minor Pentatonic", [0, 3, 5, 7, 10] },
        { "Blues", [0, 3, 5, 6, 7, 10] },
        { "Major Blues", [0, 2, 3, 4, 7, 9] },
        { "Hirajoshi", [0, 2, 3, 7, 8] },
        { "In Sen", [0, 1, 5, 7, 10] },
        { "Egyptian", [0, 2, 5, 7, 10] },
        { "Whole Tone", [0, 2, 4, 6, 8, 10] },
        { "Augmented", [0, 3, 4, 7, 8, 11] },
        { "Diminished Whole-Half", [0, 2, 3, 5, 6, 8, 9, 11] },
        { "Diminished Half-Whole", [0, 1, 3, 4, 6, 7, 9, 10] },
        { "Bebop Dominant", [0, 2, 4, 5, 7, 9, 10, 11] },
        { "Bebop Major", [0, 2, 4, 5, 7, 8, 9, 11] },
        { "Bebop Dorian", [0, 2, 3, 4, 5, 7, 9, 10] },
        { "Chromatic", [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11] },
    };

    [Theory]
    [MemberData(nameof(ExpectedScales))]
    public void Scale_HasTheExactIntervals(string name, int[] expected)
    {
        Scale? scale = ScaleTable.Find(name);

        Assert.NotNull(scale);
        Assert.Equal(expected, scale.Intervals);
    }

    [Fact]
    public void Table_Holds42UniqueScalesAndNothingElse()
    {
        Assert.Equal(42, ScaleTable.All.Count);
        Assert.Equal(ScaleTable.All.Count, ScaleTable.All.Select(scale => scale.Mask).Distinct().Count());
        Assert.Equal(ExpectedScales.Count, ScaleTable.All.Count);
        Assert.Equal(ScaleTable.All.Count, ScaleTable.All.Select(scale => scale.Name).Distinct().Count());
        Assert.Equal("Major", ScaleTable.All[0].Name);
    }

    [Fact]
    public void Modes_AreTheMajorScaleRotated()
    {
        // Ionian, Dorian, Phrygian, Lydian, Mixolydian, Aeolian, Locrian start on degrees 1 to 7 of the major scale.
        string[] modes = ["Major", "Dorian", "Phrygian", "Lydian", "Mixolydian", "Natural Minor", "Locrian"];
        int[] major = [0, 2, 4, 5, 7, 9, 11];
        for (int degree = 0; degree < modes.Length; degree++)
        {
            int[] rotated = major.Select(note => (note - major[degree] + 12) % 12).Order().ToArray();
            Assert.Equal(rotated, ScaleTable.Find(modes[degree])!.Intervals);
        }
    }

    [Fact]
    public void Contains_ChecksEveryPitchNoteByNote()
    {
        // G major (root 7): G A B C D E F#, in several octaves.
        Scale major = ScaleTable.Find("major")!;
        int[] gMajorClasses = [7, 9, 11, 0, 2, 4, 6];
        for (int pitch = 0; pitch <= 127; pitch++)
        {
            Assert.Equal(gMajorClasses.Contains(pitch % 12), major.Contains(7, pitch));
        }
    }

    [Fact]
    public void Find_IgnoresCapitalsAndUnknownNamesGiveNull()
    {
        Assert.Equal("Blues", ScaleTable.Find(" blues ")!.Name);
        Assert.Null(ScaleTable.Find("Custom"));
        Assert.Null(ScaleTable.Find(null));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0b101010110101)]
    [InlineData(4095)]
    public void TryCustom_AcceptsAnyTwelveBitMask(int mask)
    {
        Assert.True(ScaleTable.TryCustom(mask, out Scale? scale));
        Assert.Equal(ScaleTable.CustomName, scale.Name);
        Assert.Equal(mask, scale.Mask);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4096)]
    [InlineData(-1)]
    public void TryCustom_RejectsEmptyAndOversizedMasks(int mask)
    {
        Assert.False(ScaleTable.TryCustom(mask, out Scale? scale));
        Assert.Null(scale);
    }

    [Fact]
    public void TryCustom_ListsTheChosenNotes()
    {
        Assert.True(ScaleTable.TryCustom(0b100010010001, out Scale? scale));
        Assert.Equal([0, 4, 7, 11], scale.Intervals);
    }
}

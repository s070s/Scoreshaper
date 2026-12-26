using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>Chord names written with the printed flat and sharp signs (U+266D, U+266F), as newer Guitar Pro files have them.</summary>
public class PrintedChordSignTests
{
    [Theory]
    [InlineData("B♭5", 2, "C5")]
    [InlineData("F♯m", 1, "Gm")]
    [InlineData("D/F♯", 2, "E/G♯")]
    [InlineData("E♭sus4", 5, "A♭sus4")]
    [InlineData("Bridge", 2, "Bridge")]
    [InlineData("B♭ section", 2, "B♭ section")]
    public void Transpose_ReadsAndWritesThePrintedSigns(string name, int semitones, string expected) =>
        Assert.Equal(expected, ChordNames.Transpose(name, semitones, null));

    [Theory]
    [InlineData("B♭", 10, null)]
    [InlineData("D/F♯", 2, 6)]
    [InlineData("♭VII", 10, null)]
    public void Parse_ReadsThePrintedSigns(string name, int root, int? bass)
    {
        var chord = BarChords.Parse(name, 0);

        Assert.NotNull(chord);
        Assert.Equal((root, bass), (chord.Root, chord.Bass));
    }
}

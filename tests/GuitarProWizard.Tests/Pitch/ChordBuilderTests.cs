using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

public sealed class ChordBuilderTests
{
    // Every chord kind on C with its pitch classes written out by hand (not derived from the table's own offsets).
    public static TheoryData<string, int[]> ExpectedQualities => new()
    {
        { "Major", [0, 4, 7] },
        { "Minor", [0, 3, 7] },
        { "Diminished", [0, 3, 6] },
        { "Augmented", [0, 4, 8] },
        { "Suspended 2", [0, 2, 7] },
        { "Suspended 4", [0, 5, 7] },
        { "6", [0, 4, 7, 9] },
        { "Minor 6", [0, 3, 7, 9] },
        { "Dominant 7", [0, 4, 7, 10] },
        { "Major 7", [0, 4, 7, 11] },
        { "Minor 7", [0, 3, 7, 10] },
        { "Minor Major 7", [0, 3, 7, 11] },
        { "Half-diminished 7", [0, 3, 6, 10] },
        { "Diminished 7", [0, 3, 6, 9] },
        { "7 Suspended 4", [0, 5, 7, 10] },
        { "Dominant 9", [0, 4, 7, 10, 2] },
        { "Major 9", [0, 4, 7, 11, 2] },
        { "Minor 9", [0, 3, 7, 10, 2] },
        { "Dominant 11", [0, 4, 7, 10, 2, 5] },
        { "Minor 11", [0, 3, 7, 10, 2, 5] },
        { "Dominant 13", [0, 4, 7, 10, 2, 9] },
        { "Major 13", [0, 4, 7, 11, 2, 9] },
        { "Minor 13", [0, 3, 7, 10, 2, 9] },
    };

    private static ChordSpec Spec(string quality, int root = 0) => new(root, ChordQualities.Find(quality)!);

    [Theory]
    [MemberData(nameof(ExpectedQualities))]
    public void PitchClasses_OfEveryKind_AreTheExpectedNotesOnC(string quality, int[] expected) =>
        Assert.Equal(expected, ChordTones.PitchClasses(Spec(quality)));

    [Fact]
    public void PitchClasses_MoveWithTheRoot()
    {
        // A minor 7 on A is A C E G; E major on E is E G# B.
        Assert.Equal([9, 0, 4, 7], ChordTones.PitchClasses(Spec("Minor 7", 9)));
        Assert.Equal([4, 8, 11], ChordTones.PitchClasses(Spec("Major", 4)));
    }

    [Fact]
    public void OmittedTones_LeaveOutTheRoot_TheThird_OrTheFifth_OfEveryKindThatHasThem()
    {
        Assert.Equal([0, 4, 10], ChordTones.PitchClasses(Spec("Dominant 7") with { OmitFifth = true }));
        Assert.Equal([0, 7, 10], ChordTones.PitchClasses(Spec("Dominant 7") with { OmitThird = true }));
        Assert.Equal([4, 7, 10], ChordTones.PitchClasses(Spec("Dominant 7") with { OmitRoot = true }));
        Assert.Equal([0, 3, 9], ChordTones.PitchClasses(Spec("Diminished 7") with { OmitFifth = true }));
        Assert.Equal([0, 4], ChordTones.PitchClasses(Spec("Augmented") with { OmitFifth = true }));
    }

    [Theory]
    [InlineData("9", new[] { 0, 4, 7, 2 })]
    [InlineData("b9", new[] { 0, 4, 7, 1 })]
    [InlineData("#9", new[] { 0, 4, 7, 3 })]
    [InlineData("11", new[] { 0, 4, 7, 5 })]
    [InlineData("#11", new[] { 0, 4, 7, 6 })]
    [InlineData("b13", new[] { 0, 4, 7, 8 })]
    [InlineData("13", new[] { 0, 4, 7, 9 })]
    [InlineData("None", new[] { 0, 4, 7 })]
    public void AddedInterval_IsStackedAboveTheChord(string added, int[] expected) =>
        Assert.Equal(expected, ChordTones.PitchClasses(Spec("Major") with { Added = added }));

    [Fact]
    public void AddedInterval_AlreadyInTheChord_IsNotAddedTwice()
    {
        Assert.Equal([0, 4, 7, 10, 2], ChordTones.PitchClasses(Spec("Dominant 9") with { Added = "9" }));
        Assert.Equal([0, 2, 7], ChordTones.PitchClasses(Spec("Suspended 2") with { Added = "9" }));
    }

    [Fact]
    public void Problem_NamesAChordWithTooFewNotesAndAnInversionThatIsTooHigh()
    {
        Assert.Equal("", Spec("Major").Problem());
        Assert.Equal("", (Spec("Major") with { Inversion = 2 }).Problem());
        Assert.Equal("This chord has 3 notes, so the inversion can be 0 to 2.", (Spec("Major") with { Inversion = 3 }).Problem());
        Assert.Equal("A chord needs at least two notes: leave fewer tones out.", (Spec("Major") with { OmitThird = true, OmitFifth = true }).Problem());
    }
}

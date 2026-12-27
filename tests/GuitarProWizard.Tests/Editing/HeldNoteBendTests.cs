using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class HeldNoteBendTests
{
    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private const string Held = "\\title \"T\" . :4 5.6 -.6 -.6 8.6 |";
    private const string NotStruck = "A held note is not struck again, so its bend starts where the note before it ends";

    private static string Bends(Score score) => string.Join(",", Enumerable.Range(0, 4).Select(beat =>
    {
        var points = BeatAt(score, beat).Notes[0].BendPoints;
        return points is null || points.Count == 0 ? "none" : $"{points[0].Value}>{points[^1].Value}";
    }));

    private static GuitarBendCommand Bend(GuitarBendSettings settings, params int[] beats) => new(Beats(0, beats), settings);

    private static GuitarBendSettings Kind(GuitarBendKind kind, int quarters = 4) => new(kind, quarters);

    private static GuitarBendSettings Curve(int from, int to) => GuitarBendSettings.ForCurve([(0, from), (60, to)]);

    public static TheoryData<string, string> OnAnUnbentHeldNote => new()
    {
        { "Bend", "none,0>4,none,none" },
        { "Bend and release", "none,0>0,none,none" },
        { "Curve", "none,0>2,none,none" },
    };

    [Theory]
    [MemberData(nameof(OnAnUnbentHeldNote))]
    public void ABendOnAHeldNote_IsKeptByASave_AndUndone(string shape, string expected)
    {
        var settings = shape == "Curve" ? Curve(0, 2) : Kind(GuitarBendKind.All.First(kind => kind.Name == shape));

        string applied = AssertKeptByASaveAndUndoneByUndo(TestSongs.FromAlphaTex(Held), Bend(settings, 1), Bends);

        Assert.Equal(expected, applied);
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(2, 4)]
    public void ADrawnCurveFromTheHeightOfAHeldBend_IsWritten(int from, int to)
    {
        var score = TestSongs.FromAlphaTex(Held);
        Assert.True(Bend(Kind(GuitarBendKind.Bend, from), 0).Apply(score).Success);

        var result = Bend(Curve(from, to), 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith($"0>{from},{from}>{to},", Bends(TestSongs.RoundTrip(score)));
    }

    [Theory]
    [InlineData("Release", "0>4,none,4>0,none")]
    [InlineData("Hold", "0>4,none,4>4,none")]
    public void ReleaseAndHold_LookPastAPlainHeldPart(string name, string expected)
    {
        var score = TestSongs.FromAlphaTex(Held);
        Assert.True(Bend(Kind(GuitarBendKind.Bend), 0).Apply(score).Success);

        var result = Bend(Kind(GuitarBendKind.All.First(kind => kind.Name == name), 0), 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Bends(score));
    }

    [Theory]
    [InlineData("Bend")]
    [InlineData("Pre-bend")]
    public void ABendThatDoesNotStartWhereTheHeldNoteIs_IsRefused(string shape)
    {
        var score = TestSongs.FromAlphaTex(Held);
        if (shape == "Bend")
        {
            Assert.True(Bend(Kind(GuitarBendKind.Bend), 0).Apply(score).Success);
        }

        var result = Bend(Kind(GuitarBendKind.All.First(kind => kind.Name == shape)), 1).Apply(score);

        Assert.False(result.Success);
        Assert.Contains(NotStruck, result.Message);
    }

    [Fact]
    public void AWholeSelectedTie_IsBentOnce()
    {
        var score = TestSongs.FromAlphaTex(Held);

        var result = Bend(GuitarBendSettings.Default, 0, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Select the first note of the tie", result.Message);
        Assert.StartsWith("0>4,", Bends(score));
    }
}

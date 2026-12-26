using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A screen reader reads the ToString of a list row: it must be the row's own words, not the program's.</summary>
public sealed class ScreenReaderRowTests
{
    private static void AssertReadsAs(string expected, object row)
    {
        Assert.Equal(expected, row.ToString());
        Assert.DoesNotContain("{", row.ToString());
        Assert.DoesNotContain(row.GetType().Name, row.ToString());
    }

    [Fact]
    public void ScaleFit_AndChordFingering_AreReadAsTheirLines()
    {
        var fit = new ScaleFit(new ScaleChoice(ScaleTable.All[0], 9), 1, 0.5);
        var fingering = new ChordFingering([-1, 3, 2, 0, 1, 0], [], 3, 1);

        AssertReadsAs(fit.Label, fit);
        AssertReadsAs("x 3 2 0 1 0, frets 1 to 3", fingering);
        Assert.Equal("x32010   frets 1 to 3", fingering.Label);
    }

    [Fact]
    public void GridStep_AndTempoRow_AreReadAsTheirLines()
    {
        AssertReadsAs("1/16", new RollGridStep("1/16", 240, default, false));
        AssertReadsAs("Bar 3, tempo 120", new TempoChangeRow(3, 120));
    }

    [Theory]
    [InlineData(12, "Snare, 38, used 12 times")]
    [InlineData(1, "Snare, 38, used 1 time")]
    public void KitRow_SaysItsNameNumberAndUse(int used, string expected)
    {
        AssertReadsAs(expected, new KitRow(new KitPiece("Snare", 38, 3, KitHead.Normal), used));
    }

    [Fact]
    public void SongCheckRow_SaysKindTrackBarVoiceAndProblem()
    {
        var row = new SongCheckRow(new SongCheckProblem(SongCheckKind.BarLength, 0, 0, 2, 0, "Too long"), "Guitar");

        AssertReadsAs($"{row.Kind}, Guitar, bar 3, voice 1, Too long", row);
    }

    [Theory]
    [InlineData("PianoRollViewModel.Scale.cs", "public sealed record StampChordItem", "public override string ToString() => Name;")]
    [InlineData("KeyChoiceRow.cs", "public sealed partial class KeyChoiceRow", "public override string ToString()")]
    public void RowsOfTheApp_HaveTheirOwnToString(string file, string type, string toString)
    {
        string source = AppSource.File("ViewModels", file);
        string body = source[source.IndexOf(type, StringComparison.Ordinal)..];
        body = body[..body.IndexOf("\n}\n", StringComparison.Ordinal)];

        Assert.Contains(toString, body);
    }
}

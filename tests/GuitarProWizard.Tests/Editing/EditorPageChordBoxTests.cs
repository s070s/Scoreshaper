using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The row of chord boxes above the first line of music is on the Editor's page, as on paper.</summary>
[Collection(AlphaTabCollection.Name)]
public class EditorPageChordBoxTests
{
    private const double PageWidth = 1200;
    private const int Bars = 30;

    private static Score Song(string start = "")
    {
        string bars = string.Concat(Enumerable.Repeat(":4 0.6 2.5 2.4 0.3 | ", Bars));
        return TestSongs.FromAlphaTex($"{start}. \\track \"G\" \\tuning E4 B3 G3 D3 A2 D2 {bars}");
    }

    private static Beat BeatOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0];

    private static SetChordBoxCommand AddBox(Score score, int bar) =>
        new([new SelectedItem(BeatPosition.Of(BeatOf(score, bar)), null)], ChordBox.FromName(score.Tracks[0].Staves[0], "Am"));

    private static (double Height, string Pixels) Look(EditorLine line) => (line.Height, SheetPictures.Pixels(line.Picture));

    private static void AssertNoOverlap(IReadOnlyList<EditorLine> lines)
    {
        for (int index = 1; index < lines.Count; index++)
        {
            Assert.True(lines[index - 1].Top + lines[index - 1].Height <= lines[index].Top + 1, $"line {index} lies over the one before");
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\\title \"T\" ")]
    public void ABoxAddedInALaterLine_ShowsAboveTheFirstLine_AndUndoTakesItAway(string start)
    {
        var score = Song(start);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var before = Look(page.DrawWindow(0, Bars)[0]);
        var third = page.Lines[2];
        var command = AddBox(score, third.FirstBar);

        Assert.True(command.Apply(score).Success);
        page.MarkChanged(third.FirstBar);
        page.RedrawChangedLine(third.FirstBar);
        var after = page.DrawWindow(0, Bars);

        Assert.True(after[0].Height > before.Height + 20, "the row of boxes adds to the first line");
        AssertNoOverlap(after);
        command.Undo(score);
        page.MarkChanged(third.FirstBar);
        page.RedrawChangedLine(third.FirstBar);
        Assert.Equal(before, Look(page.DrawWindow(0, Bars)[0]));
    }

    [Fact]
    public void TheFirstLineRedrawnAlone_KeepsItsBoxes()
    {
        var score = Song();
        Assert.True(AddBox(score, 0).Apply(score).Success);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        double height = page.DrawWindow(0, Bars)[0].Height;

        // A line drawn alone may differ by a few units; the row of boxes is far taller.
        Assert.InRange(page.RedrawChangedLine(0).Height, height - 10, height + 10);
    }

    [Fact]
    public void AChordName_LeavesTheTuningAndItsClickBox()
    {
        var score = Song();
        score.Tracks[0].Staves[0].AddChord("am", new Chord { Name = "Am", ShowDiagram = false });
        BeatOf(score, 0).ChordId = "am";
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);

        var first = page.DrawWindow(0, Bars)[0];

        var tuning = Assert.Single(first.Fields, field => field.Kind == FieldKind.Tuning);
        Assert.True(tuning.Box.Y >= 0 && tuning.Box.Y + tuning.Box.Height <= first.Height);
    }

    [Fact]
    public void AWindowInTheMiddleOfTheSong_LooksTheSameWithAndWithoutBoxes()
    {
        var plain = Song();
        var boxed = Song();
        Assert.True(AddBox(boxed, 0).Apply(boxed).Success);
        using var plainPage = new EditorPage(plain, [0], EditorLayout.Page, PageWidth);
        using var boxedPage = new EditorPage(boxed, [0], EditorLayout.Page, PageWidth);

        var plainLines = plainPage.DrawWindow(20, 10);
        var boxedLines = boxedPage.DrawWindow(20, 10);

        Assert.Equal(plainLines.Select(Look), boxedLines.Select(Look));
    }
}

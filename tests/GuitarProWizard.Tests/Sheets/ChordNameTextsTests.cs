using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A chord name never lies on a vibrato, 8va or palm mute sign of its beat: the names of such a staff are drawn as texts, which have a row of their own (SS-QB10-C04-C09).</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordNameTextsTests
{
    private const string LongText = "let it ring out softly and slowly";

    // Bar 1 has a name on a marked beat and one on a plain beat, bar 2 one more.
    private static Score Song(string mark, bool asTexts, string moreChords = "")
    {
        string Name(string name, string marks) => asTexts ? marks : $"{marks} ch \"{name}\"";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" "
            + $":4 (5.3 5.4){{{Name("A5", mark)}}} 6.3 (7.3 7.4){{{Name("B5", "")}}} 8.3 | (5.3 5.4){{{Name("E5", moreChords)}}} 6.3 7.3 8.3 | 5.3 6.3 7.3 8.3 |");
        if (asTexts)
        {
            Beat(score, 0, 0).Text = "A5";
            Beat(score, 0, 2).Text = "B5";
            Beat(score, 1, 0).Text = "E5";
        }

        return score;
    }

    private static Beat Beat(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static List<string> Sheet(Score score) => SheetPictures.Of(SheetPictures.Draw(score));

    private static List<string> Page(Score score)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        return [.. page.DrawWindow(0).Select(line => SheetPictures.Pixels(line.Picture))];
    }

    [Theory]
    [InlineData("v")]
    [InlineData("f")]
    [InlineData("ot 8va")]
    public void AStaffWithANameOnAMarkedBeat_DrawsAllItsNamesAsTexts_AndTheSongStays(string mark)
    {
        var score = Song(mark, asTexts: false);
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal(Page(Song(mark, asTexts: true)), Page(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(Sheet(Song(mark, asTexts: true)), Sheet(score));
        Assert.Equal("A5", Beat(score, 0, 0).Chord?.Name);
        Assert.Null(Beat(score, 0, 0).Text);
    }

    [Fact]
    public void ALongTextWithRoomBeforeTheNextName_IsBroken_AndTheNamesAreTexts()
    {
        Score WithText(bool asTexts, string text)
        {
            var score = Song("v", asTexts);
            Beat(score, 0, 2).ChordId = null;
            Beat(score, 0, 2).Text = null;
            Beat(score, 0, 0).Text = asTexts ? $"A5\n{text}" : text;
            return score;
        }

        // The sheet breaks the text into lines that end before the next name, so the same text in one line is drawn differently.
        Assert.Equal(Sheet(WithText(asTexts: true, LongText)), Sheet(WithText(asTexts: false, LongText)));
        Assert.True(SheetPictures.Draw(WithText(asTexts: false, LongText)).Pieces.Max(piece => piece.Height)
            > SheetPictures.Draw(WithText(asTexts: false, "let it")).Pieces.Max(piece => piece.Height));
    }

    [Fact]
    public void AStaffWithoutAMarkedName_IsDrawnAsBefore()
    {
        // Centred over the beat as alphaTab draws a chord name, not beginning at it.
        Assert.NotEqual(Page(Song("", asTexts: true)), Page(Song("", asTexts: false)));
        Assert.NotEqual(Sheet(Song("", asTexts: true)), Sheet(Song("", asTexts: false)));
    }

    [Fact]
    public void WithTheBoxesInTheScore_TheNamesStayChords()
    {
        Score WithBoxes(bool asTexts)
        {
            var score = Song("v", asTexts);
            score.Stylesheet.GlobalDisplayChordDiagramsInScore = true;
            return score;
        }

        Assert.NotEqual(Page(WithBoxes(asTexts: true)), Page(WithBoxes(asTexts: false)));
    }

    [Fact]
    public void ALongTextCloseToTheNextName_KeepsTheNamesInTheirOwnRow()
    {
        Score WithText(bool asTexts)
        {
            var score = Song("v", asTexts);
            Beat(score, 0, 1).Text = LongText;
            return score;
        }

        Assert.NotEqual(Page(WithText(asTexts: true)), Page(WithText(asTexts: false)));
        var score = WithText(asTexts: false);
        Sheet(score);
        Assert.Equal(LongText, Beat(score, 0, 1).Text);
        Assert.Equal("B5", Beat(score, 0, 2).Chord?.Name);
    }

    [Fact]
    public void ALineDrawnAlone_LooksLikeTheWindow()
    {
        var score = Song("v", asTexts: false);
        Beat(score, 0, 1).Text = LongText;
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        string drawn = SheetPictures.Pixels(page.DrawWindow(0)[0].Picture);

        page.MarkChanged(0);

        Assert.Equal(drawn, SheetPictures.Pixels(page.RedrawChangedLine(0).Picture));
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>Long texts, tempo marks close together and the song information that is not printed on a sheet.</summary>
[Collection(AlphaTabCollection.Name)]
public class SheetMarkRoomTests
{
    private static readonly string LongText = string.Join(" ", Enumerable.Repeat("playsoftly", 10));

    private static Score Song(int bars = 2) =>
        TestSongs.FromAlphaTex("\\title \"T\" . :4 " + string.Concat(Enumerable.Repeat("5.6 6.6 7.6 8.6 | ", bars)));

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static Score WithMarks(int bar, params (double Position, double Tempo)[] marks)
    {
        var score = Song(4);
        foreach (var (position, tempo) in marks)
        {
            score.MasterBars[bar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = position, Text = "" });
        }

        return score;
    }

    private static (double Position, double Tempo)[] NineMarks() => Enumerable.Range(0, 9).Select(mark => (0.5 + (mark * 0.05), 110.0 - mark)).ToArray();

    private static List<string> Look(Score score) => SheetPictures.Of(SheetPictures.Draw(score));

    [Fact]
    public void ALongTextOnTheLastBeatOfALine_EndsOnThePaper()
    {
        var score = Song(4);
        BeatOf(score, 1, 3).Text = LongText;

        var drawing = SheetPictures.Draw(score, new SheetSettings { BarsPerLine = 2 });

        using var page = SKBitmap.Decode(SheetPictures.FirstPage(drawing));
        bool edgeIsWhite = Enumerable.Range(page.Width - 6, 6).All(x => Enumerable.Range(0, page.Height).All(y => page.GetPixel(x, y) == SKColors.White));
        Assert.True(edgeIsWhite, "the text runs off the paper");
        Assert.Equal(LongText, BeatOf(score, 1, 3).Text);
    }

    [Fact]
    public void TwoLongTextsOnNeighbouringBars_AreBrokenIntoLines()
    {
        var oneLine = Song();
        BeatOf(oneLine, 0, 0).Text = "soft";
        BeatOf(oneLine, 1, 0).Text = "soft";
        var broken = Song();
        BeatOf(broken, 0, 0).Text = LongText;
        BeatOf(broken, 1, 0).Text = LongText;
        var sheet = new SheetSettings { BarsPerLine = 2 };

        static double LineHeight(SheetDrawing drawing) => drawing.Pieces.First(piece => piece.FirstBar == 0).Height;
        double shortHeight = LineHeight(SheetPictures.Draw(oneLine, sheet));
        double longHeight = LineHeight(SheetPictures.Draw(broken, sheet));

        Assert.True(longHeight > shortHeight + 15, $"{longHeight} against {shortHeight}");
    }

    [Fact]
    public void NineTempoMarksInABar_AreDrawnAsTheFirstAndTheLast_OnTheSheetAndInTheEditor()
    {
        var nine = NineMarks();
        var all = WithMarks(1, nine);
        var two = WithMarks(1, nine[0], nine[8]);

        Assert.Equal(Look(two), Look(all));
        Assert.All(all.MasterBars[1].TempoAutomations, mark => Assert.True(mark.IsVisible));
        using var allPage = new EditorPage(all, [0], EditorLayout.Page, 1200);
        using var twoPage = new EditorPage(two, [0], EditorLayout.Page, 1200);
        Assert.Equal(SheetPictures.Pixels(twoPage.DrawWindow(0, 4)[0].Picture), SheetPictures.Pixels(allPage.DrawWindow(0, 4)[0].Picture));
    }

    [Fact]
    public void TwoMarksAtTheFirstAndTheThirdQuarter_BothStay()
    {
        Assert.NotEqual(Look(WithMarks(1, (0.25, 100))), Look(WithMarks(1, (0.25, 100), (0.75, 90))));
    }

    [Fact]
    public void AMarkThatOnlyRepeatsTheTempo_IsLeftOffTheSheet_ButNotAtARepeatStart()
    {
        Score Repeated(bool atRepeatStart, bool isRepeated)
        {
            var score = WithMarks(0, (0, 100));
            if (isRepeated)
            {
                score.MasterBars[2].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 100, Text = "" });
            }

            score.MasterBars[2].IsRepeatStart = atRepeatStart;
            return score;
        }

        Assert.Equal(Look(Repeated(false, false)), Look(Repeated(false, true)));
        Assert.NotEqual(Look(Repeated(true, false)), Look(Repeated(true, true)));
    }

    [Fact]
    public void TheSubtitleAndTheInstructions_AreNotOnTheSheet_AndStayInTheSong()
    {
        var score = Song();
        score.SubTitle = "For Eleni";
        score.Instructions = "Play slowly";

        Assert.Equal(Look(Song()), Look(score));
        Assert.Equal("For Eleni", score.SubTitle);
        Assert.Equal("Play slowly", score.Instructions);
    }

    [Fact]
    public void TheTranscriberLine_IsNotOnTheSheet_AndTheStyleStays()
    {
        var score = Song();
        score.Tab = "Somebody";
        score.Style = new ScoreStyle();
        score.Style.HeaderAndFooter.Set(ScoreSubElement.Transcriber, new HeaderFooterStyle("Tabbed by %TABBER%", true, AlphaTab.Platform.TextAlign.Right));

        Assert.Equal(Look(Song()), Look(score));
        Assert.True(score.Style.HeaderAndFooter.Get(ScoreSubElement.Transcriber)!.IsVisible);
    }
}

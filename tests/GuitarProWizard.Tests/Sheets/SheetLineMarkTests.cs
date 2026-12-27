using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A line that leaves the first track out (Hide empty staves) keeps the marks of the song, on the sheet and on the Editor's page.</summary>
[Collection(AlphaTabCollection.Name)]
public class SheetLineMarkTests
{
    private const int Bars = 16;
    private const int BarsOfTheFirstTrack = 4;
    private const string Notes = ":4 3.6 3.6 3.6 3.6";

    private static string TrackText(string name, int playedBars) =>
        $"\\track \"{name}\" " + string.Join(" | ", Enumerable.Range(0, Bars).Select(bar => bar < playedBars ? Notes : "r.1")) + " ";

    /// <summary>Lead plays the first bars only, Rhythm all bars, Third the first bars only.</summary>
    private static Score Band(int leadBars = BarsOfTheFirstTrack) => TestSongs.FromAlphaTex(
        "\\title \"T\" . " + TrackText("Lead", leadBars) + TrackText("Rhythm", Bars) + TrackText("Third", BarsOfTheFirstTrack));

    private static Automation Tempo(double value, bool isVisible = true) =>
        new() { Type = AutomationType.Tempo, Value = value, RatioPosition = 0, Text = "", IsVisible = isVisible };

    private static Score Marked(int leadBars = BarsOfTheFirstTrack)
    {
        var score = Band(leadBars);
        score.MasterBars[8].AlternateEndings = 1;
        score.MasterBars[9].AddDirection(Direction.JumpDalSegnoAlCoda);
        score.MasterBars[12].TempoAutomations.Add(Tempo(90));
        for (int bar = 13; bar < Bars; bar++)
        {
            score.MasterBars[bar].TripletFeel = TripletFeel.Triplet8th;
        }

        score.Tracks[2].Staves[0].Bars[9].Voices[0].Beats[0].Text = "Clap";
        return score;
    }

    private static List<string> SheetMarks(Score score, bool hideEmptyStaves = true)
    {
        var sheet = new SheetSettings { BarsPerLine = 4, HideEmptyStaves = hideEmptyStaves, MultiBarRests = false };
        return SheetPictures.Draw(score, sheet).Pieces.SelectMany(piece => piece.Labels).Select(label => label.Text).ToList();
    }

    private static List<string> PageMarks(Score score, bool hideEmptyStaves = true)
    {
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, 1200, hideEmptyStaves: hideEmptyStaves);
        return page.DrawWindow(0, Bars).SelectMany(line => line.Labels).Select(label => label.Text).ToList();
    }

    /// <summary>A track's text without the name in front: the sheet and the page shorten names their own way.</summary>
    private static List<string> WithoutNames(List<string> marks) =>
        marks.Select(mark => mark.EndsWith(": Clap", StringComparison.Ordinal) ? "Clap" : mark).ToList();

    [Fact]
    public void ASheetLineWithoutTheFirstTrack_ShowsTheMarksOfItsBars()
    {
        var marks = WithoutNames(SheetMarks(Marked()));

        Assert.Equal(["1.", "D.S. al Coda", "Clap", "Tempo 90", "Triplet feel 8ths"], marks);
    }

    [Fact]
    public void ThePageLineWithoutTheFirstTrack_ShowsTheSameMarks()
    {
        var marks = WithoutNames(PageMarks(Marked()));

        Assert.Equal(["1.", "D.S. al Coda", "Clap", "Tempo 90", "Triplet feel 8ths"], marks);
    }

    [Fact]
    public void WithTheFirstTrackOnEveryLine_NothingIsAdded()
    {
        Assert.Empty(SheetMarks(Marked(leadBars: Bars)));
        Assert.Empty(PageMarks(Marked(leadBars: Bars)));
    }

    [Fact]
    public void WithHideEmptyStavesOff_NothingIsAdded()
    {
        Assert.Empty(SheetMarks(Marked(), hideEmptyStaves: false));
        Assert.Empty(PageMarks(Marked(), hideEmptyStaves: false));
    }

    [Fact]
    public void ASheetOfOneTrack_GetsNoMarks()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + TrackText("Lead", BarsOfTheFirstTrack));
        score.MasterBars[12].TempoAutomations.Add(Tempo(90));

        Assert.Empty(SheetMarks(score));
    }

    [Fact]
    public void AHiddenTempoMarkAndARepeatedOne_StayOut()
    {
        var score = Band();
        // A shown opening mark: without one the first mark below would be the sheet's first, which stays.
        double openingTempo = score.Tempo;
        score.MasterBars[0].TempoAutomations.Clear();
        score.MasterBars[0].TempoAutomations.Add(Tempo(openingTempo));

        score.MasterBars[8].TempoAutomations.Add(Tempo(score.Tempo));
        score.MasterBars[9].TempoAutomations.Add(Tempo(150, isVisible: false));
        score.MasterBars[12].TempoAutomations.Add(Tempo(90));

        Assert.Equal(["Tempo 90"], SheetMarks(score));
        Assert.Equal(["Tempo 90"], PageMarks(score));
    }
}

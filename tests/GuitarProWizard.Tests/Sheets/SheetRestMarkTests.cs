using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>
/// A bar of rests that shows something of its own (a new time signature or swing, a tempo, a text, chord name, lyrics or swell) is drawn on its own,
/// not inside a long rest. A bar with an empty section name is drawn alone too and shows nothing extra, so it says what the drawing must look like.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class SheetRestMarkTests
{
    private const string Notes = ":4 5.6 6.6 7.6 8.6 |";

    private static Score RestsThenNotes(int restBars, string start = "") =>
        TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {start}{string.Concat(Enumerable.Repeat("r.1 | ", restBars))}{Notes}");

    private static Score ThreeFourFromTheThirdBar() => TestSongs.FromAlphaTex(
        "\\title \"T\" . \\track \"G\" r.1 | r.1 | \\ts 3 4 r.4 r.4 r.4 | r.4 r.4 r.4 | r.4 r.4 r.4 | r.4 r.4 r.4 | :4 5.6 6.6 7.6 |");

    private static List<(int First, int Last)> Runs(Score score, int firstBar = 0) =>
        MultiBarRestRuns.Runs(score, [.. score.Tracks], firstBar, score.MasterBars.Count - 1);

    private static void AssertDrawnAlone(Func<Score> song, params int[] bars)
    {
        var alone = song();
        foreach (int bar in bars)
        {
            alone.MasterBars[bar].Section = new Section { Marker = "", Text = "" };
        }

        Assert.Equal(SheetPictures.Of(SheetPictures.Draw(alone)), SheetPictures.Of(SheetPictures.Draw(song())));
    }

    private static Automation Tempo(double value) => new() { Type = AutomationType.Tempo, Value = value, RatioPosition = 0, Text = "" };

    [Fact]
    public void ATimeChangeInTheOpeningRest_IsDrawn_AndTheSongStaysAsItWas()
    {
        var score = ThreeFourFromTheThirdBar();

        Assert.Equal([(0, 1), (3, 5)], Runs(score));
        AssertDrawnAlone(ThreeFourFromTheThirdBar, 2);
        SheetPictures.Draw(score);
        Assert.All(score.MasterBars, masterBar => Assert.False(masterBar.IsAnacrusis));
    }

    [Fact]
    public void AWindowThatStartsAtAChangedBar_HasTheSameRunsInTheModelAndInTheDrawing()
    {
        var score = ThreeFourFromTheThirdBar();
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200, openMultiBarRestAt: () => 6);

        var lines = page.DrawWindow(2, 5);

        Assert.Equal([(3, 5)], Runs(score, 2));
        Assert.Equal(3, lines.Sum(line => line.Bars.Count)); // bar 3 alone, the run of bars 4 to 6, the notes
        Assert.All(score.MasterBars, masterBar => Assert.False(masterBar.IsAnacrusis));
    }

    [Fact]
    public void TheTempoOfARestingStart_IsDrawn()
    {
        AssertDrawnAlone(() => RestsThenNotes(4, "\\tempo 90 "), 0);
    }

    [Fact]
    public void ATempoChangeInALaterRest_IsDrawn_AndARepeatedTempoCutsNothing()
    {
        Score Changed()
        {
            var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {Notes} r.1 | r.1 | r.1 | r.1 | r.1 | {Notes}");
            score.MasterBars[3].TempoAutomations.Add(Tempo(77));
            return score;
        }

        var repeated = RestsThenNotes(4, $"{Notes} ");
        repeated.MasterBars[3].TempoAutomations.Add(Tempo(repeated.Tempo));

        AssertDrawnAlone(Changed, 3);
        Assert.Equal([(1, 4)], Runs(repeated));
    }

    [Fact]
    public void ASwingSignOnTheFirstBar_IsDrawn()
    {
        AssertDrawnAlone(() => RestsThenNotes(4, "\\tf t8 "), 0);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("chord")]
    [InlineData("lyrics")]
    [InlineData("swell")]
    public void SomethingWrittenOnARest_IsDrawn(string what)
    {
        Score Song()
        {
            var score = RestsThenNotes(4, $"{Notes} ");
            var beat = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0];
            if (what == "text")
            {
                beat.Text = "Wait";
            }

            if (what == "chord")
            {
                score.Tracks[0].Staves[0].AddChord("am", new Chord { Name = "Am", ShowDiagram = false });
                beat.ChordId = "am";
            }

            if (what == "lyrics")
            {
                beat.Lyrics = new List<string> { "La" };
            }

            if (what == "swell")
            {
                beat.Fade = FadeType.VolumeSwell;
            }

            return score;
        }

        Assert.Equal([(3, 4)], Runs(Song()));
        AssertDrawnAlone(Song, 2);
    }

    [Fact]
    public void AHairpinOnARest_DoesNotStopTheDrawing()
    {
        var score = RestsThenNotes(4, $"{Notes} ");
        score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Crescendo = CrescendoType.Crescendo;
        score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Text = "Wait";

        Assert.Equal([(1, 4)], Runs(score));
        Assert.NotEmpty(SheetPictures.Draw(score).Pieces);
    }

    [Fact]
    public void AMarkThatHasNoRoomAndIsNotDrawn_CutsNoRestOnTheEditorsPage()
    {
        var score = RestsThenNotes(4, $"{Notes} ");
        var worded = Tempo(score.Tempo);
        worded.Text = "a tempo";
        var later = Tempo(score.Tempo);
        later.RatioPosition = 0.1;
        score.MasterBars[2].TempoAutomations.Add(worded);
        score.MasterBars[2].TempoAutomations.Add(later);
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200, openMultiBarRestAt: () => 0);

        var lines = page.DrawWindow(0, score.MasterBars.Count);

        Assert.Equal(3, lines.Sum(line => line.Bars.Count)); // the notes, the rest of four bars, the notes
        Assert.True(worded.IsVisible);
    }

    [Fact]
    public void FourPlainRestBars_AreStillOneRest()
    {
        Assert.Equal([(1, 4)], Runs(RestsThenNotes(4, $"{Notes} ")));
    }
}

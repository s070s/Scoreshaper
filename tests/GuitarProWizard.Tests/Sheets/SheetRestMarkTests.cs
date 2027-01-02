using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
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
        var drawn = Song();
        SheetPictures.Draw(drawn);
        Assert.All(drawn.MasterBars, masterBar => Assert.False(masterBar.IsAnacrusis));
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
    public void ATempoAndASwingSignBeforeMoreRests_DrawEveryMark_AndALaterRestStaysJoined()
    {
        // alphaTab cannot join rests behind two marks on the same line, so the rests right after them are drawn bar by bar.
        Score Song() => TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" \\tempo 90 \\tf t8 r.1 | r.1 | r.1 | {string.Concat(Enumerable.Repeat($"{Notes} ", 12))}r.1 | r.1 | r.1 | {Notes}");
        var score = Song();

        AssertDrawnAlone(Song, 0, 1, 2);
        SheetPictures.Draw(score);
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200, openMultiBarRestAt: () => 3);
        // Three bars as they are joined (the first rest, the two after it, the notes) are four bars of the song.
        var lines = page.DrawWindow(0, 3);

        Assert.Equal(4, lines.Sum(line => line.Bars.Count));
        Assert.All(score.MasterBars, masterBar => Assert.False(masterBar.IsAnacrusis));
    }

    [Theory]
    [InlineData("tempo and text")]
    [InlineData("text and chord")]
    [InlineData("palm mute and let ring")]
    [InlineData("marks on two bars")]
    public void TwoMarksOnTheNotesBeforeARest_OpenOnlyTheRestsOfThatLine(string marks)
    {
        // Bars 1 and 2 hold notes, bars 3 and 4 rest; after twelve bars of notes two more bars rest.
        Score Song()
        {
            string firstBar = marks == "palm mute and let ring" ? ":4 5.6{pm lr} 6.6 7.6 8.6 |" : Notes;
            var score = TestSongs.FromAlphaTex(
                $"\\title \"T\" . \\track \"G\" {firstBar} {Notes} r.1 | r.1 | {string.Concat(Enumerable.Repeat($"{Notes} ", 12))}r.1 | r.1 | {Notes}");
            var bars = score.Tracks[0].Staves[0].Bars;
            var first = bars[0].Voices[0].Beats[0];
            if (marks == "tempo and text")
            {
                score.MasterBars[0].TempoAutomations.Add(Tempo(90));
                first.Text = "Wait";
            }

            if (marks == "text and chord")
            {
                first.Text = "Wait";
                score.Tracks[0].Staves[0].AddChord("am", new Chord { Name = "Am", ShowDiagram = false });
                first.ChordId = "am";
            }

            if (marks == "marks on two bars")
            {
                first.Text = "Wait";
                bars[1].Voices[0].Beats[0].Text = "Go";
            }

            return score;
        }

        AssertDrawnAlone(Song, 2, 3);
        Assert.Equal([(2, 3), (16, 17)], Runs(Song()));
    }

    /// <summary>Ten times two bars with a text each and two bars of rests, then six bars of notes and a rest with no mark before it.</summary>
    private static Score TenRestsBehindMarks()
    {
        string marked = $"{Notes} {Notes} r.1 | r.1 | ";
        var score = TestSongs.FromAlphaTex(
            $"\\title \"T\" . \\track \"G\" {string.Concat(Enumerable.Repeat(marked, 10))}{string.Concat(Enumerable.Repeat($"{Notes} ", 6))}r.1 | r.1 | {Notes}");
        for (int place = 0; place < 10; place++)
        {
            score.Tracks[0].Staves[0].Bars[place * 4].Voices[0].Beats[0].Text = "Wait";
            score.Tracks[0].Staves[0].Bars[(place * 4) + 1].Voices[0].Beats[0].Text = "Go";
        }

        return score;
    }

    [Fact]
    public void TenRestsBehindMarks_NeedAtMostSixDraws_AndARestWithoutMarksStaysJoined()
    {
        var score = TenRestsBehindMarks();
        var apart = new List<MasterBar>();
        int draws = 0;
        int lineStart = 0;

        // Stands for alphaTab: the draw fails while a rest behind marks (the first forty bars) is still joined.
        MultiBarRestRuns.DrawApart(score, [.. score.Tracks], apart, 0, score.MasterBars.Count - 1, true, () => lineStart, () =>
        {
            draws++;
            var failing = Runs(score).Where(run => run.First < 40).ToList();
            if (failing.Count > 0)
            {
                lineStart = failing[0].First - 1;
                throw new InvalidDataException("This part could not be drawn.");
            }
        });

        Assert.InRange(draws, 1, 6);
        Assert.Equal([(46, 47)], Runs(score));
    }

    [Fact]
    public void ADrawingThatKeepsFailing_GivesUpWithinSixDraws_WithNoBarLeftApart()
    {
        var score = TenRestsBehindMarks();
        var apart = new List<MasterBar>();
        int draws = 0;

        Assert.Throws<InvalidDataException>(() =>
            MultiBarRestRuns.DrawApart(score, [.. score.Tracks], apart, 0, score.MasterBars.Count - 1, true, () => 0, () =>
            {
                draws++;
                throw new InvalidDataException("This part could not be drawn.");
            }));

        Assert.InRange(draws, 2, 6);
        Assert.All(score.MasterBars, masterBar => Assert.False(masterBar.IsAnacrusis));
    }

    /// <summary>Puts the one-bar sign on these bars of a track and loads the song as from a file.</summary>
    private static Score WithSigns(Score score, int track, bool holdsRests, params int[] bars)
    {
        foreach (int index in bars)
        {
            var bar = score.Tracks[track].Staves[0].Bars[index];
            bar.SimileMark = SimileMark.Simple;
            if (!holdsRests)
            {
                bar.Voices[0].Beats.Clear();
            }
        }

        return TestSongs.RoundTrip(score);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BarsThatRepeatNotesByASign_ArePrintedOneByOne(bool holdsRests)
    {
        Score Song() => WithSigns(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {Notes} r.1 | r.1 | r.1 | {Notes}"), 0, holdsRests, 1, 2, 3);

        var joining = SheetPictures.Draw(Song(), new SheetSettings { MultiBarRests = true });
        var plain = SheetPictures.Draw(Song(), new SheetSettings { MultiBarRests = false });

        Assert.Equal(SheetPictures.Of(plain), SheetPictures.Of(joining));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheStaffOfBarsThatRepeatNotesByASign_IsNotHidden(bool holdsRests)
    {
        string plays = string.Join(" ", Enumerable.Repeat(Notes, 8));
        string rests = $"{Notes} {Notes} {Notes} {Notes} r.1 | r.1 | r.1 | r.1 |";
        Score Song() => WithSigns(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" {plays} \\track \"B\" {rests}"), 1, holdsRests, 4, 5, 6, 7);

        var hiding = SheetPictures.Draw(Song(), new SheetSettings { BarsPerLine = 4, HideEmptyStaves = true, MultiBarRests = false });
        var showing = SheetPictures.Draw(Song(), new SheetSettings { BarsPerLine = 4, HideEmptyStaves = false, MultiBarRests = false });

        Assert.Equal(SheetPictures.Of(showing), SheetPictures.Of(hiding));
    }

    [Fact]
    public void TenRestsBehindMarks_AreDrawn()
    {
        Assert.NotEmpty(SheetPictures.Draw(TenRestsBehindMarks()).Pieces);
    }

    [Fact]
    public void FourPlainRestBars_AreStillOneRest()
    {
        Assert.Equal([(1, 4)], Runs(RestsThenNotes(4, $"{Notes} ")));
    }
}

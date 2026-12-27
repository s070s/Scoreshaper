using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-LAY-STAVES: track names (full, short, none, probe row LAY-040) and the tunings shown or hidden for the whole song (LAY-041, the kept part). A Guitar Pro file keeps
/// no tuning choice for one track and no brackets for single staves (LAY-041, LAY-042), and the automatic brace and bracket need no choice. Hiding empty staves is not built
/// (LAY-044: a file loses it; the Editor's View line and the sheets' setting were built before).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3StaffNamesTests
{
    private const string LeadName = "Lead Guitar Name";
    private const string LeadShort = "LdG";
    private const string TwoTracksInDropD = "\\title \"T\" \\tuning E4 B3 G3 D3 A2 D2 . \\track \"" + LeadName + "\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\track \"Second Part\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex(TwoTracksInDropD);
        score.Tracks[0].ShortName = LeadShort;
        return score;
    }

    private static List<string> EditorTexts(Score score) => Stage3Drawing.Texts(score, useEditorSettings: true);

    private static bool Shows(IEnumerable<string> texts, string name) => texts.Any(text => text.Contains(name, StringComparison.Ordinal));

    [Fact]
    public void AnUntouchedSong_HasNoChoice_AndPrintingItNeverMakesOne()
    {
        var score = Song();
        Assert.Null(StaffNames.Of(score));
        var before = StaffNameStyle.Of(score);

        Assert.NotEmpty(SheetRenderer.Draw(score, new SheetSettings(), 1200).Pieces);

        Assert.Equal(before, StaffNameStyle.Of(score));
        Assert.Null(StaffNames.Of(score));
    }

    [Theory]
    [InlineData(StaffNameChoice.Full, true, false)]
    [InlineData(StaffNameChoice.Short, false, true)]
    [InlineData(StaffNameChoice.None, false, false)]
    public void EachChoice_DrawsItsNames_InTheEditor_AndSavesAndReopens(StaffNameChoice choice, bool fullName, bool shortName)
    {
        var score = Song();
        // The tuning header lists the track names too, so it is hidden here to see the names at the start of the lines alone.
        Assert.True(new StaffNamesCommand(choice, false).Apply(score).Success);

        var texts = EditorTexts(score);
        Assert.Equal(fullName, Shows(texts, LeadName));
        Assert.Equal(shortName, Shows(texts, LeadShort));
        Assert.Equal(choice, StaffNames.Of(score));

        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(choice, StaffNames.Of(reopened));
        Assert.Equal(fullName, Shows(EditorTexts(reopened), LeadName));
    }

    [Fact]
    public void ThePrint_FollowsTheChoice_AndAnUnchosenSongPrintsAsBefore()
    {
        var chosen = Song();
        Assert.True(new StaffNamesCommand(StaffNameChoice.None, true).Apply(chosen).Success);
        SheetRenderer.Draw(chosen, new SheetSettings(), 1200);
        Assert.Equal(StaffNameChoice.None, StaffNames.Of(chosen));
        Assert.Equal(TrackNamePolicy.Hidden, chosen.Stylesheet.MultiTrackTrackNamePolicy);

        var untouched = Song();
        SheetRenderer.Draw(untouched, new SheetSettings(), 1200);
        Assert.Null(StaffNames.Of(untouched));
    }

    [Fact]
    public void Tunings_AreHiddenAndShownAgain_InTheEditor_AndSurviveASave()
    {
        var score = Song();
        var shownTexts = EditorTexts(score);
        Assert.True(new StaffNamesCommand(StaffNameChoice.Short, false).Apply(score).Success);
        var hiddenTexts = EditorTexts(score);

        Assert.True(hiddenTexts.Count < shownTexts.Count);
        Assert.False(TestSongs.RoundTrip(score).Stylesheet.GlobalDisplayTuning);

        Assert.True(new StaffNamesCommand(StaffNameChoice.Short, true).Apply(score).Success);
        Assert.Equal(shownTexts.Count, EditorTexts(score).Count);
    }

    // Two guitars in drop D in an old file; only the marked ones carry the file's "show the tuning".
    private static Score OldSong(bool marksFirst, bool marksSecond) => ScoreReader.Load(OldGuitarProFile.Make(true,
        new OldTrack("Lead", 1, 2, 25) { ShowsTuning = marksFirst, LowestString = 38 },
        new OldTrack("Second", 3, 4, 25) { ShowsTuning = marksSecond, LowestString = 38 }));

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnOldGuitarProSong_ShowsEveryTuning_AndTheSongsChoiceDecidesIt(bool marksFirst, bool marksSecond)
    {
        var score = OldSong(marksFirst, marksSecond);
        Assert.Null(score.Stylesheet.PerTrackDisplayTuning);
        Assert.Null(score.Stylesheet.PerTrackChordDiagramsOnTop);
        Assert.True(score.Stylesheet.GlobalDisplayTuning);
        int shown = EditorTexts(score).Count;
        // A save keeps the song's choice only, so the saved song draws what the opened one must draw.
        Assert.Equal(EditorTexts(TestSongs.RoundTrip(score)).Count, shown);

        Assert.True(new StaffNamesCommand(StaffNameChoice.Short, false).Apply(score).Success);
        var hidden = EditorTexts(score).Count;
        Assert.True(new StaffNamesCommand(StaffNameChoice.Short, true).Apply(score).Success);
        var shownAgain = EditorTexts(score).Count;
        Assert.True(hidden < shownAgain);

        Assert.True(new MoveTrackCommand(0, 1).Apply(score).Success);
        Assert.Equal(shownAgain, EditorTexts(score).Count);
    }

    [Fact]
    public void TheWindow_OpensOnTheSongsChoice_RefusesTheSameChoice_AndUndoGivesTheSongItsOldLookBack()
    {
        using var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.StaffNames)!;
        Assert.Equal([("names", "Keep as it is"), ("tunings", "Show")], tool.StartWith!(screen));
        var untouched = StaffNameStyle.Of(screen.Score);

        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        Assert.True(tool.Run(screen, values.With("names", "Full").With("tunings", "Hide")).Success);
        Assert.Equal([("names", "Full"), ("tunings", "Hide")], tool.StartWith!(screen));
        Assert.Equal("The track names and tunings are set like this already.", tool.Run(screen, values.With("names", "Full").With("tunings", "Hide")).Message);
        Assert.Equal("Choose full names, short names or no names.", tool.Run(screen, values.With("names", "Huge")).Message);

        Assert.Equal("Undo Set track names", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal(untouched, StaffNameStyle.Of(screen.Score));
        Assert.Null(StaffNames.Of(screen.Score));
    }

    [Theory]
    [InlineData(StaffNameChoice.Short, false)]
    [InlineData(StaffNameChoice.Full, true)]
    public void ThePrint_OfAChosenSong_HasTheUsersShortNames(StaffNameChoice choice, bool showsFullName)
    {
        // Bars enough for several lines: with Full, only the first line has the full name.
        string bars = string.Concat(Enumerable.Repeat(":4 0.6 2.6 3.6 5.6 | ", 24));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"{LeadName}\" {bars} \\track \"Second Part\" {bars}");
        score.Tracks[0].ShortName = LeadShort;
        score.Tracks[1].ShortName = "Sec";
        Assert.True(new StaffNamesCommand(choice, false).Apply(score).Success);

        SheetRenderer.Draw(score, new SheetSettings(), 1200);

        Assert.Equal([LeadShort, "Sec"], score.Tracks.Select(track => track.ShortName));
        var texts = Stage3Drawing.Texts(score);
        Assert.True(Shows(texts, LeadShort));
        Assert.Equal(showsFullName, Shows(texts, LeadName));
    }

    [Fact]
    public void HidingTheTunings_OfASongWithoutAChoice_LeavesTheNamesAlone()
    {
        string bars = ":4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
        var score = TestSongs.FromAlphaTex($"\\title \"T\" \\tuning E4 B3 G3 D3 A2 D2 . \\track \"{LeadName}\" {bars}");
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.StaffNames)!;
        var untouched = StaffNameStyle.Of(score);
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));

        Assert.Equal("The track names and tunings are set like this already.", tool.Run(screen, values).Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(tool.Run(screen, values.With("tunings", "Hide")).Success);

        Assert.Equal(untouched with { ShowTunings = false }, StaffNameStyle.Of(score));
        // Still without a choice, so a print of this one track leaves its name out, as before.
        Assert.Null(StaffNames.Of(score));
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class GridSelectTests
{
    // Every note is on string 6 (E2 = 40), so the fret is its name below.
    private const int OpenStringPitch = 40;

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex("\\title \"G\" . " + alphaTex), "", SongPlace.New, [], []));

    /// <summary>The found items as "bar:fret" (R for a rest), in song order.</summary>
    private static string[] Describe(EditorScreen screen, IEnumerable<SelectedItem> items) =>
        items.Select(item =>
        {
            var beat = screen.Score.Tracks[item.Position.Track].Staves[0].Bars[item.Position.Bar].Voices[0].Beats[item.Position.Beat];
            return $"{item.Position.Bar}:{(item.IsWholeBeat ? "R" : ((int)beat.Notes[0].RealValue - OpenStringPitch).ToString(System.Globalization.CultureInfo.InvariantCulture))}";
        }).ToArray();

    private static string[] Found(EditorScreen screen, GridUnit unit, GridParity parity, NoteFilterTarget target = NoteFilterTarget.Notes) =>
        Describe(screen, GridSelect.Find(screen.Score, screen.Selection, screen.ActiveTrack, unit, parity, target));

    // Bar 0 is 4/4: eight eighths with frets 0-7. Bar 1 is 6/8: six eighths with frets 0-5.
    private const string EighthBars = "\\ts 4 4 :8 0.6 1.6 2.6 3.6 4.6 5.6 6.6 7.6 | \\ts 6 8 :8 0.6 1.6 2.6 3.6 4.6 5.6 |";

    [Fact]
    public void BeatGrid_UsesTheBeatOfEachBarsTimeSignature_OddAndEven()
    {
        var screen = Open(EighthBars);

        // 4/4: the beat is a quarter, so the points are the frets 0, 2, 4, 6 (numbers 0-3). 6/8: the beat is an eighth, so every note is a point (numbers 0-5).
        Assert.Equal(["0:0", "0:4", "1:0", "1:2", "1:4"], Found(screen, GridUnit.Beat, GridParity.Odd));
        Assert.Equal(["0:2", "0:6", "1:1", "1:3", "1:5"], Found(screen, GridUnit.Beat, GridParity.Even));
    }

    [Fact]
    public void EighthAndSixteenthGrids_OddAndEven()
    {
        var screen = Open(EighthBars);

        Assert.Equal(["0:0", "0:2", "0:4", "0:6", "1:0", "1:2", "1:4"], Found(screen, GridUnit.Eighth, GridParity.Odd));
        Assert.Equal(["0:1", "0:3", "0:5", "0:7", "1:1", "1:3", "1:5"], Found(screen, GridUnit.Eighth, GridParity.Even));

        // On a sixteenth grid every eighth sits on an even-numbered point (0, 2, 4 ...), so all are odd and none is even.
        Assert.Equal(14, Found(screen, GridUnit.Sixteenth, GridParity.Odd).Length);
        Assert.Empty(Found(screen, GridUnit.Sixteenth, GridParity.Even));
    }

    [Fact]
    public void TripletGrid_PicksTheTripletPoints_AndLeavesTheBeatsBetween()
    {
        // 4/4: a triplet of eighths (frets 0-2, points 0-2 of 320 ticks), then quarters on 960, 1920 and 2880 (frets 3-5, points 3, 6 and 9).
        var screen = Open("\\ts 4 4 :8 0.6 {tu 3} 1.6 {tu 3} 2.6 {tu 3} :4 3.6 4.6 5.6 |");

        Assert.Equal(["0:0", "0:2", "0:4"], Found(screen, GridUnit.EighthTriplet, GridParity.Odd));
        Assert.Equal(["0:1", "0:3", "0:5"], Found(screen, GridUnit.EighthTriplet, GridParity.Even));

        // The triplet notes are not on the eighth grid (480): only fret 0 (point 0) and the quarters 3 (point 2), 4 (point 4) and 5 (point 6) are.
        Assert.Equal(["0:0", "0:3", "0:4", "0:5"], Found(screen, GridUnit.Eighth, GridParity.Odd));
        Assert.Empty(Found(screen, GridUnit.Eighth, GridParity.Even));
    }

    [Fact]
    public void Points_AreCountedFromEachBarStart()
    {
        // Two 3/4 bars: three beat points each. The first point of the second bar is odd again, though 3 points came before it.
        var screen = Open("\\ts 3 4 :4 0.6 1.6 2.6 | 3.6 4.6 5.6 |");

        Assert.Equal(["0:0", "0:2", "1:3", "1:5"], Found(screen, GridUnit.Beat, GridParity.Odd));
        Assert.Equal(["0:1", "1:4"], Found(screen, GridUnit.Beat, GridParity.Even));
    }

    [Fact]
    public void Range_IsTheSelection_OrTheActiveTrack_AndRestsCanBePicked()
    {
        var screen = Open("\\ts 4 4 :4 0.6 r 2.6 r | 4.6 5.6 6.6 7.6 | \\track \"B\" :4 0.6 1.6 2.6 3.6 |");

        // Nothing selected: the active track only (track 0), never track 1.
        Assert.Equal(["0:0", "0:2", "1:4", "1:6"], Found(screen, GridUnit.Beat, GridParity.Odd));
        Assert.Equal(["0:R", "0:R"], Found(screen, GridUnit.Beat, GridParity.Even, NoteFilterTarget.Rests));
        Assert.Equal(["1:5", "1:7"], Found(screen, GridUnit.Beat, GridParity.Even));

        // A selection: only inside it (bar 1).
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        Assert.Equal(["1:4", "1:6"], Found(screen, GridUnit.Beat, GridParity.Odd));
    }

    [Fact]
    public void Run_JoinsThePicksInTheMode_AndNothingFoundLeavesTheSelection()
    {
        var screen = Open("\\ts 4 4 :4 0.6 1.6 2.6 3.6 |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        // The selection is the range, so New keeps the odd points of it and Subtract takes them out.
        screen.Selection.Mode = SelectionMode.New;
        Assert.Equal("", GridSelect.Run(screen.Score, screen.Selection, 0, GridUnit.Beat, GridParity.Odd, NoteFilterTarget.Notes));
        Assert.Equal(["0:0", "0:2"], Describe(screen, screen.Selection.Items));

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        screen.Selection.Mode = SelectionMode.Subtract;
        Assert.Equal("", GridSelect.Run(screen.Score, screen.Selection, 0, GridUnit.Beat, GridParity.Odd, NoteFilterTarget.Notes));
        Assert.Equal(["0:1", "0:3"], Describe(screen, screen.Selection.Items));

        // A song with no rests: picking rests finds nothing, says why and keeps the selection.
        Assert.NotEqual("", GridSelect.Run(screen.Score, screen.Selection, 0, GridUnit.Beat, GridParity.Odd, NoteFilterTarget.Rests));
        Assert.Equal(["0:1", "0:3"], Describe(screen, screen.Selection.Items));
    }

    [Fact]
    public void ToolDialog_SettingsBecomeTheGrid_AndThePreviewCountsThePicks()
    {
        var screen = Open(EighthBars);
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectOddEven)!;
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.All(GridSelect.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.Equal("5 notes match.", tool.Preview!(screen, defaults));
        Assert.Equal("5 notes match.", tool.Preview!(screen, defaults.With("steps", "Even")));
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults.With("grid", "Eighth")));
        Assert.Equal("14 notes match.", tool.Preview!(screen, defaults.With("grid", "Sixteenth")));
        Assert.Equal("0 rests match.", tool.Preview!(screen, defaults.With("target", "Rests")));
    }

    [Fact]
    public void SelectOddEvenTool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftO_OkSelectsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("gridselect");
        var screen = Open(EighthBars);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("steps", "Even").With("grid", "Eighth"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Select Odd/Even Beats...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Select Odd/Even Beats...");

        Assert.Equal("Ctrl+Shift+O", barLine.KeyText);
        Assert.Equal(EditorAction.SelectOddEven, EditorKeys.Find("O", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+O", line.Shortcut);
        Assert.True(line.Run!().Success);
        Assert.Equal(["0:1", "0:3", "0:5", "0:7", "1:1", "1:3", "1:5"], Describe(screen, screen.Selection.Items));
        Assert.Equal(0, screen.History.UndoSteps);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        screen.Selection.Clear();
        Assert.True(cancelled.Run(tool(), screen).Success);
        Assert.Empty(screen.Selection.Items);

        static EditorTool tool() => EditorTools.Registry.ForAction(EditorAction.SelectOddEven)!;
    }

    private static string[] FoundEvery(EditorScreen screen, GridUnit unit, int every, NoteFilterTarget target = NoteFilterTarget.Notes) =>
        Describe(screen, GridSelect.FindEvery(screen.Score, screen.Selection, screen.ActiveTrack, unit, target, every));

    // Two 4/4 bars of eight eighths, frets 0-7 each.
    private const string TwoBars = "\\ts 4 4 :8 0.6 1.6 2.6 3.6 4.6 5.6 6.6 7.6 | 0.6 1.6 2.6 3.6 4.6 5.6 6.6 7.6 |";

    [Fact]
    public void Alternating_CountsAcrossBars_NotFromEachBarStart()
    {
        var screen = Open(TwoBars);

        // Points 0, 3, 6 ... of sixteen: bar 0 has 0, 3, 6; point 9 is fret 1 of bar 1.
        Assert.Equal(["0:0", "0:3", "0:6", "1:1", "1:4", "1:7"], FoundEvery(screen, GridUnit.Eighth, 3));
        Assert.Equal(16, FoundEvery(screen, GridUnit.Eighth, 1).Length);
    }

    [Fact]
    public void Alternating_StartsAtTheFirstPointOfTheSelection()
    {
        var screen = Open(TwoBars);
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        screen.Selection.SelectRange(bars[0].Voices[0].Beats[1], bars[1].Voices[0].Beats[3]);

        // The selection holds fret 1-7 of bar 0 and 0-3 of bar 1; the count starts at fret 1, so it takes 1, 3, 5, 7 and then 1, 3 (bar start counting would take the even frets).
        Assert.Equal(["0:1", "0:3", "0:5", "0:7", "1:1", "1:3"], FoundEvery(screen, GridUnit.Eighth, 2));
    }

    [Fact]
    public void Alternating_ChordNotesShareOnePoint_AndRestsCanBePicked()
    {
        var screen = Open("\\ts 4 4 :4 (0.6 0.5) r 2.6 r |");

        // Notes are counted among notes: the chord is point 0 (both notes, "0:0" twice because Describe names a beat by its first note), fret 2 is point 1.
        Assert.Equal(["0:0", "0:0", "0:2"], FoundEvery(screen, GridUnit.Beat, 1));
        Assert.Equal(["0:0", "0:0"], FoundEvery(screen, GridUnit.Beat, 2));
        Assert.Equal(["0:R"], FoundEvery(screen, GridUnit.Beat, 2, NoteFilterTarget.Rests));
    }

    [Fact]
    public void AlternatingRun_JoinsInTheMode_RefusesEveryBelowOne_AndNothingFoundKeepsTheSelection()
    {
        var screen = Open(TwoBars);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal("Every needs a number from 1 up.", GridSelect.RunEvery(screen.Score, screen.Selection, 0, GridUnit.Eighth, NoteFilterTarget.Notes, 0));
        Assert.Equal(8, screen.Selection.Items.Count);

        Assert.Equal("", GridSelect.RunEvery(screen.Score, screen.Selection, 0, GridUnit.Eighth, NoteFilterTarget.Notes, 4));
        Assert.Equal(["0:0", "0:4"], Describe(screen, screen.Selection.Items));

        // The song has no rests: nothing is found, the sentence says so and the selection stays.
        Assert.NotEqual("", GridSelect.RunEvery(screen.Score, screen.Selection, 0, GridUnit.Eighth, NoteFilterTarget.Rests, 2));
        Assert.Equal(["0:0", "0:4"], Describe(screen, screen.Selection.Items));
    }

    [Fact]
    public void SelectAlternatingTool_HasItsDialogPreviewMenuLinesAndCtrlShiftL_OkSelectsWithoutAnUndoStep()
    {
        using var folder = new TempFolder("gridalternating");
        var screen = Open(EighthBars);
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectAlternating)!;
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.All(GridSelect.AlternatingFields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.Equal("5 notes match.", tool.Preview!(screen, defaults));
        Assert.Equal("5 notes match.", tool.Preview!(screen, defaults.With("every", "3").With("grid", "Eighth")));
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults.With("grid", "Sixteenth")));

        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("every", "4").With("grid", "Eighth"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Select Alternating...");
        var line = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle)
            .Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Select Alternating...");

        Assert.Equal("Ctrl+Shift+L", barLine.KeyText);
        Assert.Equal(EditorAction.SelectAlternating, EditorKeys.Find("L", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+L", line.Shortcut);
        Assert.True(line.Run!().Success);
        Assert.Equal(["0:0", "0:4", "1:0", "1:4"], Describe(screen, screen.Selection.Items));
        Assert.Equal(0, screen.History.UndoSteps);
    }
}

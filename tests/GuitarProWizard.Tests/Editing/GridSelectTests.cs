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
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults.With("grid", "1/8")));
        Assert.Equal("14 notes match.", tool.Preview!(screen, defaults.With("grid", "1/16")));
        Assert.Equal("0 rests match.", tool.Preview!(screen, defaults.With("target", "Rests")));
    }

    [Fact]
    public void SelectOddEvenTool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftO_OkSelectsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("gridselect");
        var screen = Open(EighthBars);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("steps", "Even").With("grid", "1/8"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Select odd/even beats…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Select odd/even beats…");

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

    private static string[] FoundEvery(EditorScreen screen, GridUnit unit, int every, NoteFilterTarget target = NoteFilterTarget.Notes, int first = 0) =>
        Describe(screen, GridSelect.FindEvery(screen.Score, screen.Selection, screen.ActiveTrack, unit, target, every, first));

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

        // Points are counted by time: the chord is point 0 (both notes, "0:0" twice because Describe names a beat by its first note), the rests are points 1 and 3, fret 2 is point 2.
        Assert.Equal(["0:0", "0:0", "0:2"], FoundEvery(screen, GridUnit.Beat, 1));
        Assert.Equal(["0:0", "0:0", "0:2"], FoundEvery(screen, GridUnit.Beat, 2));
        Assert.Equal(["0:0", "0:0"], FoundEvery(screen, GridUnit.Beat, 3));
        Assert.Empty(FoundEvery(screen, GridUnit.Beat, 2, NoteFilterTarget.Rests));
    }

    [Fact]
    public void Alternating_CountsHeldNotesAndRestsAsBeats_SoEverySecondBeatPicksOnlyWhatStartsOnBeatsOneAndThree()
    {
        // A quarter, a half and a quarter note in 4/4: beats 1, 2-3 and 4.
        var screen = Open("\\ts 4 4 :4 0.6 :2 1.6 :4 2.6 |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        // Beat 3 lies inside the half note, so only the first note starts on a picked beat (counting notes would have picked the first and the last).
        Assert.Equal(["0:0"], FoundEvery(screen, GridUnit.Beat, 2));
        Assert.Equal(["0:1", "0:2"], FoundEvery(screen, GridUnit.Beat, 2, NoteFilterTarget.Notes, 1));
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
    public void OffsetPreview_SaysWhatTheRunSays_WhenTheOffsetIsLongerThanTheSelection()
    {
        var screen = Open(EighthBars);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectWithOffset)!;
        var values = ToolValues.Defaults(tool.Fields).With("offset", "9").With("offsetBy", "Beats");

        string preview = tool.Preview!(screen, values);

        Assert.Contains("longer than the selection", preview);
        Assert.Equal(preview, tool.Run(screen, values).Message);
        Assert.Equal("2 notes match.", tool.Preview!(screen, values.With("offset", "1")));
    }

    [Fact]
    public void BothGridTools_CallTheOddEvenRowPick()
    {
        Assert.Equal("Pick", GridSelect.Fields.Single(field => field.Key == "steps").Label);
        Assert.Equal("Pick", GridSelect.OffsetFields.Single(field => field.Key == "pattern").Label);
    }

    [Fact]
    public void CtrlShiftL_OpensSelectWithOffsetAsEveryNthWithNoOffset_AndSelectAlternatingIsOutOfTheMenus()
    {
        using var folder = new TempFolder("gridalternating");
        var screen = Open(EighthBars);
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectWithOffset)!;
        var started = GridSelect.EveryNthStart.Aggregate(ToolValues.Defaults(tool.Fields), (current, start) => current.With(start.Key, start.Text));

        Assert.Null(EditorTools.Registry.ForAction(EditorAction.SelectAlternating));
        Assert.Null(EditorTools.Registry.ForId("select-alternating"));
        Assert.Equal(EditorAction.SelectAlternating, EditorKeys.Find("L", true, true)!.Action);
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.SelectAlternating));
        Assert.Equal("Ctrl+Shift+L", EditorKeys.ShortcutOf(EditorAction.SelectAlternating));
        Assert.Contains("Ctrl+Shift+L  Select with offset: select every Nth beat", EditorTestParts.KeyListText());
        Assert.DoesNotContain(EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines, item => item.Label.StartsWith("Select Alternating", StringComparison.Ordinal));
        Assert.Equal("Every Nth", started.Text("pattern"));
        Assert.Equal(0, started.Int("offset"));

        // Every 2nd beat with no offset: the same five notes the old Select Alternating dialog found; every 3rd eighth is the same as Every 3 with Offset 0.
        Assert.Equal("5 notes match.", tool.Preview!(screen, started));
        Assert.Equal(FoundEvery(screen, GridUnit.Eighth, 3), FoundOffset(screen, GridUnit.Eighth, 3, 0, 0));

        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("every", "4").With("grid", "1/8"));
        runner.StartNextRunWith(GridSelect.EveryNthStart);
        Assert.True(runner.Run(tool, screen).Success);
        Assert.Equal(["0:0", "0:4", "1:0", "1:4"], Describe(screen, screen.Selection.Items));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private static string[] FoundOffset(EditorScreen screen, GridUnit unit, int every, int first, int offsetTicks) =>
        Describe(screen, GridSelect.FindEvery(screen.Score, screen.Selection, screen.ActiveTrack, unit, NoteFilterTarget.Notes, every, first, offsetTicks));

    [Fact]
    public void Offset_SkipsTheLeadingPoints_ThenCountsOddEvenAndEveryNthFromTheFirstOneLeft()
    {
        var screen = Open(TwoBars);

        // An offset of two eighths (960 ticks) leaves frets 2-7 of bar 0 and all of bar 1: odd = 2, 4, 6 then 0, 2, 4, 6; even = 3, 5, 7 then 1, 3, 5, 7; every 3rd = 2, 5, then 0 ... counted on.
        Assert.Equal(["0:2", "0:4", "0:6", "1:0", "1:2", "1:4", "1:6"], FoundOffset(screen, GridUnit.Eighth, 2, 0, 960));
        Assert.Equal(["0:3", "0:5", "0:7", "1:1", "1:3", "1:5", "1:7"], FoundOffset(screen, GridUnit.Eighth, 2, 1, 960));
        Assert.Equal(["0:2", "0:5", "1:0", "1:3", "1:6"], FoundOffset(screen, GridUnit.Eighth, 3, 0, 960));

        // No offset counts from the selection start, as Ctrl+Shift+L does.
        Assert.Equal(FoundEvery(screen, GridUnit.Eighth, 3), FoundOffset(screen, GridUnit.Eighth, 3, 0, 0));
    }

    [Fact]
    public void Offset_IsMeasuredFromTheSelectionStart()
    {
        var screen = Open(TwoBars);
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        screen.Selection.SelectRange(bars[0].Voices[0].Beats[3], bars[1].Voices[0].Beats[1]);

        // The selection starts at fret 3 of bar 0; one beat (a quarter, 960 ticks) later is fret 5, so the points left are 5, 6, 7, then 0, 1 of bar 1 and the odd ones are 5, 7 and 1.
        Assert.Equal(["0:5", "0:7", "1:1"], FoundOffset(screen, GridUnit.Eighth, 2, 0, 960));
    }

    [Fact]
    public void OffsetRun_RefusesAnOffsetLongerThanTheSelection_AndKeepsTheSelection()
    {
        var screen = Open(TwoBars);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        // The selection is one 4/4 bar (3840 ticks): an offset of one bar leaves no point.
        string message = GridSelect.RunEvery(screen.Score, screen.Selection, 0, GridUnit.Eighth, NoteFilterTarget.Notes, 2, 0, 3840);
        Assert.Contains("longer than the selection", message);
        Assert.Equal(8, screen.Selection.Items.Count);

        // One eighth less still leaves the last point.
        Assert.Equal("", GridSelect.RunEvery(screen.Score, screen.Selection, 0, GridUnit.Eighth, NoteFilterTarget.Notes, 2, 0, 3360));
        Assert.Equal(["0:7"], Describe(screen, screen.Selection.Items));
    }

    [Fact]
    public void SelectWithOffsetTool_OffsetCountsStepsBeatsOrASubdivision_AndHasMenuLinesAndCtrlShiftK()
    {
        using var folder = new TempFolder("gridoffset");
        var screen = Open(TwoBars);
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectWithOffset)!;
        var defaults = ToolValues.Defaults(tool.Fields).With("grid", "1/8");

        Assert.All(GridSelect.OffsetFields, field => Assert.Equal("", field.Problem(field.Default)));

        // Default: Odd, offset 1 grid step (an eighth) leaves 15 points, odd = 8.
        Assert.Equal("8 notes match.", tool.Preview!(screen, defaults));
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults.With("pattern", "Even")));

        // 2 beats (quarters) = 4 eighths leaves 12 points; Every Nth 4 = points 0, 4, 8 = 3. 3 sixteenths = 720 ticks leaves the points from 960: 14 points, odd = 7.
        Assert.Equal("3 notes match.", tool.Preview!(screen, defaults.With("pattern", "Every Nth").With("every", "4").With("offset", "2").With("offsetBy", "Beats")));
        Assert.Equal("7 notes match.", tool.Preview!(screen, defaults.With("offset", "3").With("offsetBy", "1/16")));

        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("offset", "15").With("grid", "1/8"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Select with offset…");
        var line = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle)
            .Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Select with offset…");

        Assert.Equal("Ctrl+Shift+K", barLine.KeyText);
        Assert.Equal(EditorAction.SelectWithOffset, EditorKeys.Find("K", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+K", line.Shortcut);

        // 15 eighths from the song start leaves only the last point (odd = it).
        Assert.True(line.Run!().Success);
        Assert.Equal(["1:7"], Describe(screen, screen.Selection.Items));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    // A pickup of one eighth (fret 0), then two 4/4 bars of quarters (frets 1-4 and 5-8).
    private const string PickupFromFile = "\\ac :8 0.6 | :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const string BeforeThePickupTool = ":8 0.6 r r r r r r r | :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";

    private static EditorScreen OpenWithPickup(bool madeWithTheTool)
    {
        var screen = Open(madeWithTheTool ? BeforeThePickupTool : PickupFromFile);
        if (madeWithTheTool)
        {
            Assert.True(screen.Apply(new PickupBarCommand(2)).Success);
        }

        return screen;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryNth_AfterAnEighthPickup_CountsEveryBarStartAsAPoint(bool madeWithTheTool)
    {
        var screen = OpenWithPickup(madeWithTheTool);

        Assert.Equal(["0:0", "1:2", "1:4", "2:6", "2:8"], FoundEvery(screen, GridUnit.Beat, 2));
        Assert.Equal(["1:1", "1:3", "2:5", "2:7"], FoundEvery(screen, GridUnit.Beat, 2, NoteFilterTarget.Notes, 1));
        Assert.Equal(["0:0", "1:4", "2:8"], FoundEvery(screen, GridUnit.Beat, 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryNth_OfASelectionAfterThePickup_StartsAtItsFirstBeat(bool madeWithTheTool)
    {
        var screen = OpenWithPickup(madeWithTheTool);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 2);

        Assert.Equal(["1:1", "1:3", "2:5", "2:7"], FoundEvery(screen, GridUnit.Beat, 2));
        Assert.Equal(["1:3", "1:4", "2:5", "2:6", "2:7", "2:8"], FoundOffset(screen, GridUnit.Beat, 1, 0, 1920));
    }

    [Fact]
    public void EveryNth_AfterABarOfTenAndAHalfTripletSteps_CountsTheNextBarFromAWholeNumber()
    {
        var screen = Open("\\ts 7 8 :8 0.6 1.6 2.6 3.6 4.6 5.6 6.6 | 0.6 1.6 2.6 3.6 4.6 5.6 6.6 |");

        // The even frets sit on the triplet grid: points 0, 3, 6, 9 and, after the eleven points of bar 1, 11, 14, 17, 20.
        Assert.Equal(["0:0", "0:4", "1:2", "1:6"], FoundEvery(screen, GridUnit.EighthTriplet, 2));
    }

    [Fact]
    public void EveryNth_AfterABarOfThreeAndAHalfEighths_CountsTheNextBarFromAWholeNumber()
    {
        var screen = Open("\\ts 7 16 :8 0.6 1.6 2.6 :16 3.6 | :8 4.6 5.6 6.6 :16 7.6 |");

        Assert.Equal(["0:0", "0:2", "1:4", "1:6"], FoundEvery(screen, GridUnit.Eighth, 2));
    }

    [Theory]
    [InlineData(":16", 7)]
    [InlineData(":32", 9)]
    [InlineData(":32", 11)]
    [InlineData(":32", 13)]
    public void BeatGrid_AfterAGroupOfSevenOrMore_StillPicksTheBeatsOfTheBar(string length, int notes)
    {
        string group = string.Concat(Enumerable.Repeat($"0.6 {{tu ({notes.ToString(System.Globalization.CultureInfo.InvariantCulture)} {(notes == 7 ? "4" : "8")})}} ", notes));
        var screen = Open($"\\ts 4 4 {length} {group}:4 1.6 2.6 3.6 |");

        // The group fills beat 1; its notes beside the grid are picked neither way.
        Assert.Equal(["0:0", "0:2"], Found(screen, GridUnit.Beat, GridParity.Odd));
        Assert.Equal(["0:1", "0:3"], Found(screen, GridUnit.Beat, GridParity.Even));
        var everySecond = GridSelect.FindEvery(screen.Score, screen.Selection, screen.ActiveTrack, GridUnit.Beat, NoteFilterTarget.Notes, 2);
        Assert.Equal(["0:0", "0:2"], Describe(screen, everySecond));
    }

    [Fact]
    public void BeatGrid_AfterAGraceNote_PicksTheBeatsAsBefore()
    {
        var screen = Open("\\ts 4 4 :4 0.6 9.6.8{gr} 1.6.4 2.6 3.6 |");

        Assert.Equal(["0:0", "0:2"], Found(screen, GridUnit.Beat, GridParity.Odd).Where(item => item != "0:9"));
    }
}

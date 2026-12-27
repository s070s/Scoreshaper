using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Tempo window, the Tempo ramp window and the Tempo changes window: all of them set tempos through the one Tempo command.</summary>
public class TempoToolTests
{
    private const string TwelveBars =
        "\\title \"T\" \\tempo 100 . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | " +
        "1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";

    private static EditorScreen Open(string song = TwelveBars) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool(string id) => EditorTools.Registry.ForId(id)!;

    private static ToolValues Values(string id, params (string Key, string Text)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(Tool(id).Fields), (values, change) => values.With(change.Key, change.Text));

    private static List<double?> StartTempos(Score score) =>
        score.MasterBars.Select(masterBar => masterBar.TempoAutomations.Where(mark => mark.RatioPosition <= 0).Select(mark => (double?)mark.Value).LastOrDefault()).ToList();

    private static Score Reopened(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private const string Bar = "0.6 0.6 0.6 0.6";

    private static Automation Mark(double tempo, double place, bool isGradual = false) =>
        new() { Type = AutomationType.Tempo, Value = tempo, RatioPosition = place, IsLinear = isGradual, IsVisible = true };

    // 110 at bar 1, gradually down to 70 at bar 3.
    private static EditorScreen Gliding()
    {
        var screen = Open($"\\title \"T\" \\tempo 110 . :4 {Bar} | {Bar} | {Bar} |");
        var bars = screen.Score.MasterBars;
        bars[0].TempoAutomations.Clear();
        bars[0].TempoAutomations.Add(Mark(110, 0, isGradual: true));
        bars[2].TempoAutomations.Add(Mark(70, 0));
        screen.Cursor.GoToBar(1);
        return screen;
    }

    [Fact]
    public void InAGradualChange_TheBoxTheCounterAndTheWindowSayTheTempoThatIsHeard()
    {
        var screen = Gliding();

        Assert.Equal(90, RollPlayLine.TempoAtStartOf(screen.Score, 1));
        Assert.Equal("80 BPM", EditorTransport.CounterOf(RollTimeMap.From(screen.Score), screen.Score, 3840 + 1920, 0, 100).Tempo);
        Assert.Equal("90", new EditorSidePanel(screen, new EditorToolbar(screen)).Value(PanelField.Tempo));
        Assert.Equal([("tempo", "90")], Tool("tempo").StartWith!(screen));
        // 50 milliseconds at 90 beats per minute are 72 ticks (shortened: a longer note would be cut at the next one).
        var first = new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), 1);
        var longer = RollOperations.LengthBy(screen.Score, RollModel.Build(screen.Score, 0, 0), [first], longer: false, LengthByUnit.Milliseconds, 50);
        Assert.Equal(960 - 72, Assert.Single(longer.Command!.Additions).SoundTicks);
    }

    [Fact]
    public void TheWorkedOutTempoOfAGradualChange_TakenOverUnchanged_WritesNoMark()
    {
        var screen = Gliding();

        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("tempo", "90"))).Success);
        Assert.True(new EditorSidePanel(screen, new EditorToolbar(screen)).Set(PanelField.Tempo, "90").Success);

        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TwoTemposInABar_AreMarkedAtTheirPlaces_AndTheBarStartsWithTheFirst()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 . :4 {Bar} | {Bar} |");
        score.MasterBars[0].TempoAutomations.Add(Mark(90, 0.5));

        Assert.Equal([0L, 1920L], RollRulerMarks.From(score).Tempos.Select(mark => mark.Tick));
        Assert.Equal(120, RollPlayLine.TempoAtStartOf(score, 0));
        Assert.Equal(90, RollPlayLine.TempoAtStartOf(score, 1));
        Assert.Equal(120, RollPlayLine.TempoAtTick(score, 1919));
        Assert.Equal(90, RollPlayLine.TempoAtTick(score, 1920));

        // The window opens with the start tempo, and OK changes nothing that is heard.
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        Assert.Equal([("tempo", "120")], Tool("tempo").StartWith!(screen));
        Assert.Equal("Bar 1 has this tempo already.", Tool("tempo").Run(screen, Values("tempo", ("tempo", "120"))).Message);
        Assert.Equal(120, RollPlayLine.TempoAtTick(screen.Score, 0));
        Assert.Equal(90, RollPlayLine.TempoAtTick(screen.Score, 1920));
    }

    private static double Wide(string text) => text.Length * 7;

    [Fact]
    public void TheRulerTexts_NeverOverlap_AndATempoAtTheStartStandsBehindTheTimeSignature()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 . :4 {string.Join(" | ", Enumerable.Repeat(Bar, 20))} |");
        for (int bar = 1; bar < 20; bar++)
        {
            score.MasterBars[bar].TempoAutomations.Add(Mark(120 + bar, 0));
        }

        var view = new RollViewport { Width = 800, Height = 400 };
        view.BeatWidth = 3;
        var texts = RollRulerMarks.From(score).PlaceTexts(view, RollTimeMap.From(score), Wide).OrderBy(text => text.X).ToList();

        Assert.Equal(["4/4", "120 BPM"], texts.Take(2).Select(text => text.Text));
        Assert.True(texts.Count > 2);
        Assert.All(texts.Zip(texts.Skip(1)), pair => Assert.True(pair.First.X + Wide(pair.First.Text) <= pair.Second.X));
    }

    [Fact]
    public void ARulerText_KeepsItsPlaceInTheMusic_WhenItsNeighbourScrollsOut()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 . :4 {Bar} | \\ts 3 4 0.6 0.6 0.6 | 0.6 0.6 0.6 | 0.6 0.6 0.6 |");
        score.MasterBars[1].TempoAutomations.Add(Mark(100, 0));
        var view = new RollViewport { Width = 800, Height = 400 };
        var time = RollTimeMap.From(score);
        var marks = RollRulerMarks.From(score);
        double PlaceInMusic() => marks.PlaceTexts(view, time, Wide).Single(text => text.Text == "100 BPM").X - view.XOf(0);
        double before = PlaceInMusic();

        // Just past the start of the time signature of bar 2.
        view.ScrollTick = 3840 + 40;

        Assert.Equal(before, PlaceInMusic(), 6);
    }

    [Fact]
    public void TempoWindow_IsTheBarMenuLineAndTheRightClickLine_WithCtrlM_AndOpensOnTheTempoThePlaceHasNow()
    {
        using var folder = new TempFolder("tempomenu");
        var screen = Open();
        screen.Cursor.GoToBar(3);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("tempo", "140"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var line = menu.Items(MenuTarget.Bar).Single(item => item.Label == "Tempo…");
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == "Bar").Lines.Single(item => item.Label == "Tempo…");

        Assert.Equal("Ctrl+M", line.Shortcut);
        Assert.Null(line.Opens);
        Assert.False(barLine.TakesKeyboard);
        Assert.Equal([("tempo", "100")], Tool("tempo").StartWith!(screen));
        Assert.True(line.Run!().Success);
        Assert.Equal(140, screen.Score.MasterBars[3].TempoAutomations.Single().Value);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    private static EditorScreen OpenAt(double tempo, int cursorBar = 0)
    {
        var screen = Open();
        var marks = screen.Score.MasterBars[0].TempoAutomations;
        marks.Clear();
        marks.Add(Mark(tempo, 0));
        screen.Cursor.GoToBar(cursorBar);
        return screen;
    }

    [Fact]
    public void TempoWindow_OpensWithTheDecimalsOfTheSong_AndOkKeepsThem()
    {
        var screen = OpenAt(92.5);
        var tool = Tool("tempo");

        Assert.Equal([("tempo", "92.5")], tool.StartWith!(screen));
        Assert.Equal("Bar 1: 92.5 beats per minute until the next tempo change.", tool.Preview!(screen, Values("tempo", ("tempo", "92.5"))));
        Assert.Equal("Bar 1 has this tempo already.", tool.Run(screen, Values("tempo", ("tempo", "92.5"))).Message);
        Assert.Equal(92.5, screen.Score.MasterBars[0].TempoAutomations.Single().Value);
        Assert.True(tool.Run(screen, Values("tempo", ("tempo", "101,25"))).Success);
        Assert.Equal(101.25, screen.Score.MasterBars[0].TempoAutomations.Single().Value);
    }

    [Theory]
    [InlineData(18, 0)]
    [InlineData(12, 2)]
    public void TempoWindow_ATempoOutsideTheLimits_IsShownAsItIs_AndOkWritesNothing(double tempo, int cursorBar)
    {
        var screen = OpenAt(tempo, cursorBar);
        var tool = Tool("tempo");
        string shown = tempo.ToString(System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal([("tempo", shown)], tool.StartWith!(screen));
        Assert.True(tool.Run(screen, Values("tempo", ("tempo", shown))).Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(tempo, screen.Score.MasterBars[0].TempoAutomations.Single().Value);
        Assert.Equal(cursorBar == 0 ? 1 : 0, screen.Score.MasterBars[cursorBar].TempoAutomations.Count);

        var refused = tool.Run(screen, Values("tempo", ("tempo", "19")));
        Assert.Equal("A tempo goes from 20 to 400 beats per minute.", refused.Message);
    }

    [Fact]
    public void TempoWindow_HasTheNumberAndSameAsTheBarBefore_WithNoKeyOfItsOwnBesideCtrlM()
    {
        var fields = Tool("tempo").Fields;

        Assert.Equal(["Tempo", "Same as the bar before"], fields.Select(field => field.Label));
        // A text box, so that a tempo with decimals can be typed; the Tempo command holds the limits.
        Assert.Equal(ToolFieldKind.Text, fields[0].Kind);
        Assert.All(fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.Equal("Ctrl+M", EditorKeys.ShortcutOf(EditorAction.Tempo));
        Assert.False(EditorKeys.HasKey(Tool("tempo-ramp").Key));
        Assert.False(EditorKeys.HasKey(Tool("tempo-changes").Key));
    }

    [Fact]
    public void TempoWindow_OkSetsTheTempo_SameAsTheBarBeforeTakesItOff_EachAsOneUndoStep()
    {
        var screen = Open();
        screen.Cursor.GoToBar(2);

        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("tempo", "75"))).Success);
        Assert.Equal(75, screen.Score.MasterBars[2].TempoAutomations.Single().Value);
        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("same", "true"))).Success);
        Assert.Empty(screen.Score.MasterBars[2].TempoAutomations);
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(75, screen.Score.MasterBars[2].TempoAutomations.Single().Value);
    }

    [Fact]
    public void TempoWindow_SameAsTheBarBeforeOnTheFirstBarIsRefusedInPlainWords_AndThePreviewSaysWhatHappens()
    {
        var screen = Open();
        var tool = Tool("tempo");

        var refused = tool.Run(screen, Values("tempo", ("same", "true")));
        Assert.False(refused.Success);
        Assert.Equal("The first bar needs a tempo: type another tempo to change it.", refused.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal("The first bar needs a tempo: untick Same as the bar before and type one.", tool.Preview!(screen, Values("tempo", ("same", "true"))));

        screen.Cursor.GoToBar(4);
        Assert.Equal("Bar 5: 90 beats per minute until the next tempo change.", tool.Preview!(screen, Values("tempo", ("tempo", "90"))));
        Assert.Equal("Bar 5: the tempo of the bar before, 100 beats per minute.", tool.Preview!(screen, Values("tempo", ("same", "true"))));
    }

    [Fact]
    public void TempoCommand_IsTheOneTheSidePanelAndTheTapTempoUse()
    {
        var screen = Open();
        screen.Cursor.GoToBar(1);
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));

        Assert.True(panel.Set(PanelField.Tempo, "90,5").Success);

        Assert.Equal(90.5, screen.Score.MasterBars[1].TempoAutomations.Single().Value);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("Undo Set tempo 90.5", screen.History.UndoText);
    }

    [Fact]
    public void Ramp_GivesOneTempoToEachBar_TheLastBarTheEndTempo_AndRitAboveTheFirstBar_AsOneUndoStep()
    {
        var screen = Open();
        screen.Cursor.GoToBar(2);
        var values = Values("tempo-ramp", ("start", "120"), ("end", "60"), ("bars", "4"), ("direction", "Slow down (rit.)"));
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Tool("tempo-ramp").Run(screen, values).Success);

        Assert.Equal([100.0, null, 120.0, 100.0, 80.0, 60.0, null, null, null, null, null, null], StartTempos(screen.Score));
        Assert.Equal("rit.", screen.Score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Text);
        Assert.Null(screen.Score.Tracks[0].Staves[0].Bars[3].Voices[0].Beats[0].Text);
        Assert.Null(screen.Score.Tracks[0].Staves[0].Bars[6].Voices[0].Beats[0].Text);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Ramp_SpeedUpWritesAccel_AndEveryBarCanBeSetFromTwoToSixtyFourBars()
    {
        Assert.Equal([60, 120], TempoRampCommand.TemposOf(2, 60, 120));
        Assert.Equal([60, 80, 100, 120], TempoRampCommand.TemposOf(4, 60, 120));
        var sixtyFour = TempoRampCommand.TemposOf(64, 20, 400);
        Assert.Equal((20, 400, 64), (sixtyFour[0], sixtyFour[^1], sixtyFour.Count));
        Assert.Equal(sixtyFour.Order(), sixtyFour);

        var screen = Open();
        Assert.True(Tool("tempo-ramp").Run(screen, Values("tempo-ramp", ("start", "60"), ("end", "120"), ("bars", "4"), ("direction", "Speed up (accel.)"))).Success);

        Assert.Equal("accel.", screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text);
        Assert.Equal([60.0, 80.0, 100.0, 120.0], StartTempos(screen.Score).Take(4));
    }

    [Theory]
    [InlineData("", "one tempo for each bar; rit. is written above bar 1.", "rit.", "")]
    [InlineData("accel.", "one tempo for each bar; rit. is written above bar 1.", "rit.", "")]
    [InlineData("Intro", "one tempo for each bar; your text above bar 1 stays, so rit. is not written.", "Intro", "Your text above bar 1 stays, so rit. is not written.")]
    public void Ramp_SaysWhetherItsWordIsWritten(string before, string lineEnd, string after, string message)
    {
        var screen = Open();
        var firstBeat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        firstBeat.Text = before;
        var values = Values("tempo-ramp", ("start", "120"), ("end", "60"));

        string line = Tool("tempo-ramp").Preview!(screen, values);
        var result = Tool("tempo-ramp").Run(screen, values);

        Assert.Contains(lineEnd, line);
        Assert.Equal(message, result.Message);
        Assert.Equal(after, firstBeat.Text);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(24, 20)]
    [InlineData(39, 40)]
    [InlineData(59, 40)]
    public void ChangesWindow_OpensOnTheTempoInForceAtTheCursor(int cursorBar, int expectedBar)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromBarFrets(new int[60]), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new TempoCommand(19, 90)).Success);
        Assert.True(screen.Apply(new TempoCommand(39, 100)).Success);
        screen.Cursor.GoToBar(cursorBar);

        Assert.Equal(expectedBar, new TempoChangesWindowState(screen).StartRow?.Bar);
    }

    [Fact]
    public void ChangesWindow_WithMoreMarksThanItLists_OpensOnTheLastListedRow()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromBarFrets(new int[410]), "", SongPlace.New, [], []));
        foreach (var masterBar in screen.Score.MasterBars.Skip(1))
        {
            masterBar.TempoAutomations.Add(Mark(90, 0));
        }

        screen.Cursor.GoToBar(405);

        Assert.Equal(TempoChangesWindowState.MostRows, new TempoChangesWindowState(screen).StartRow?.Bar);
    }

    [Fact]
    public void ChangesWindow_SaysWhatItDid()
    {
        var state = new TempoChangesWindowState(Open());

        Assert.StartsWith("Bar 5 now has tempo 130.", state.Edit(5, "130").Message);
        Assert.StartsWith("Took the tempo off bar 5.", state.Remove(5).Message);
    }

    [Fact]
    public void TheUndoTextAndTheTypedTempo_TakeAPointOnGreekWindows()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("el-GR");
        try
        {
            Assert.True(EditorSidePanel.TryReadTempo("120.5", out double pointed));
            Assert.True(EditorSidePanel.TryReadTempo("120,5", out double comma));
            var screen = Open();
            Assert.True(screen.Apply(new TempoCommand(0, pointed)).Success);

            Assert.Equal((120.5, 120.5), (pointed, comma));
            Assert.Equal("Undo Set tempo 120.5", screen.History.UndoText);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Ramp_ATextTheMusicianWroteAboveTheFirstBarStays_AndRitReplacesAnOldRit()
    {
        var screen = Open();
        var firstBeat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        firstBeat.Text = "Intro";

        Assert.True(Tool("tempo-ramp").Run(screen, Values("tempo-ramp", ("end", "60"), ("start", "120"))).Success);
        Assert.Equal("Intro", firstBeat.Text);
        Assert.True(screen.Undo().Success);
        Assert.Equal("Intro", firstBeat.Text);

        firstBeat.Text = "accel.";
        Assert.True(Tool("tempo-ramp").Run(screen, Values("tempo-ramp", ("end", "60"), ("start", "120"))).Success);
        Assert.Equal("rit.", firstBeat.Text);
        Assert.True(screen.Undo().Success);
        Assert.Equal("accel.", firstBeat.Text);
    }

    [Theory]
    [InlineData("120", "60", "4", "Speed up (accel.)", "Speed up needs an end tempo above the start tempo.")]
    [InlineData("60", "120", "4", "Slow down (rit.)", "Slow down needs an end tempo below the start tempo.")]
    [InlineData("90", "90", "4", "Slow down (rit.)", "The start and the end tempo are the same: there is nothing to ramp.")]
    [InlineData("120", "60", "13", "Slow down (rit.)", "The ramp does not fit: it needs bars 1 to 13, and the song ends at bar 12.")]
    [InlineData("120", "10", "4", "Slow down (rit.)", "A tempo goes from 20 to 400 beats per minute.")]
    [InlineData("120", "60", "1", "Slow down (rit.)", "A ramp is 2 to 64 bars long.")]
    [InlineData("120", "60", "65", "Slow down (rit.)", "A ramp is 2 to 64 bars long.")]
    public void Ramp_ARampThatCannotBeMadeIsRefusedInPlainWords_AndLeavesTheSongAlone(string start, string end, string bars, string direction, string sentence)
    {
        var screen = Open();
        var values = Values("tempo-ramp", ("start", start), ("end", end), ("bars", bars), ("direction", direction));
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Tool("tempo-ramp").Run(screen, values);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(sentence, Tool("tempo-ramp").Preview!(screen, values));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Ramp_IsKeptInGuitarProAndMidi_AndTheRollsTempoLineHasTheSameBarTempos()
    {
        var screen = Open();
        screen.Cursor.GoToBar(1);
        Assert.True(Tool("tempo-ramp").Run(screen, Values("tempo-ramp", ("start", "120"), ("end", "60"), ("bars", "4"))).Success);

        var reopened = Reopened(screen.Score);
        Assert.Equal([100.0, 120.0, 100.0, 80.0, 60.0], StartTempos(reopened).Take(5));
        Assert.Equal("rit.", reopened.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        // Bars at 100, 120, 100, 80 and 60 (2.4 + 2 + 2.4 + 3 + 4 seconds), then seven more bars at 60 (4 seconds each).
        byte[] midi = MidiWriter.ToBytes(screen.Score);
        Assert.Equal(2.4 + 2 + 2.4 + 3 + 4 + 7 * 4, MidiFile.Read(new MemoryStream(midi)).GetDuration<MetricTimeSpan>().TotalMicroseconds / 1_000_000.0, 1);

        var line = RollRulerMarks.From(screen.Score).TempoLine;
        Assert.Equal([100.0, 120.0, 100.0, 80.0, 60.0], line.Select(step => step.BeatsPerMinute));
        Assert.Equal(screen.Score.MasterBars.Take(5).Select(masterBar => (long)masterBar.Start), line.Select(step => step.Tick));
    }

    [Fact]
    public void ChangesWindow_ListsTheFirstBarAndEveryBarWithATempo_AndEditAndRemoveRunTheTempoCommand()
    {
        var screen = Open();
        Assert.True(screen.Apply(new TempoCommand(4, 80)).Success);
        Assert.True(screen.Apply(new TempoCommand(9, 140)).Success);
        var state = new TempoChangesWindowState(screen);

        Assert.Equal([(1, 100.0), (5, 80.0), (10, 140.0)], state.Rows.Select(row => (row.Bar, row.BeatsPerMinute)));
        Assert.Equal("The song has 3 tempo marks.", state.Heading);

        Assert.True(state.Edit(5, "90,5").Success);
        Assert.Equal(90.5, screen.Score.MasterBars[4].TempoAutomations.Single().Value);
        Assert.Equal("90.5", state.Rows[1].TempoText);
        Assert.True(state.Remove(10).Success);
        Assert.Equal([(1, 100.0), (5, 90.5)], state.Rows.Select(row => (row.Bar, row.BeatsPerMinute)));
        Assert.Equal(4, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([(1, 100.0), (5, 90.5), (10, 140.0)], new TempoChangesWindowState(screen).Rows.Select(row => (row.Bar, row.BeatsPerMinute)));
    }

    [Fact]
    public void ChangesWindow_AfterARemove_ChoosesTheNextRow_AndTheOneBeforeAfterTheLast()
    {
        var screen = Open();
        Assert.True(screen.Apply(new TempoCommand(4, 80)).Success);
        Assert.True(screen.Apply(new TempoCommand(9, 140)).Success);
        var state = new TempoChangesWindowState(screen);
        var middle = state.Rows[1];
        var last = state.Rows[2];

        Assert.True(state.Remove(5).Success);
        Assert.Equal(10, state.RowToPick(middle)!.Bar);
        Assert.True(state.Remove(10).Success);
        Assert.Equal(1, state.RowToPick(last)!.Bar);
        Assert.Equal(1, state.RowToPick(null)!.Bar);
    }

    [Fact]
    public void ChangesWindow_RefusesWhatTheTempoCommandRefuses_AndSaysWhyInPlainWords()
    {
        var screen = Open();
        var state = new TempoChangesWindowState(screen);

        Assert.Equal("The first bar needs a tempo: type another tempo to change it.", state.Remove(1).Message);
        Assert.Equal("A tempo goes from 20 to 400 beats per minute.", state.Edit(1, "500").Message);
        Assert.Equal("Type a tempo in beats per minute, for example 120 or 92.5.", state.Edit(1, "fast").Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal("The song has 1 tempo mark.", state.Heading);
    }

    [Fact]
    public void ChangesWindow_ShowsAtMostFourHundredRows_AndSaysItShowsTheFirstFourHundred()
    {
        string bars = string.Join(" | ", Enumerable.Repeat(":1 r", 450)) + " |";
        var screen = Open("\\title \"T\" \\tempo 100 . " + bars);
        for (int bar = 1; bar < 450; bar++)
        {
            screen.Score.MasterBars[bar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 100 + bar % 100, RatioPosition = 0, IsVisible = true });
        }

        var state = new TempoChangesWindowState(screen);

        Assert.Equal(400, state.Rows.Count);
        Assert.Equal(450, state.Total);
        Assert.Equal(400, state.Rows[^1].Bar);
        Assert.Equal("The song has 450 tempo marks; showing the first 400.", state.Heading);
    }

    [Fact]
    public void ChangesWindow_IsATool_ThatTheRunnerShowsWithoutATryAndThatDrawsTheMusicAgain()
    {
        using var folder = new TempFolder("tempochanges");
        var screen = Open();
        TempoChangesWindowState? shown = null;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values) { ShowTempoChanges = state => shown = state };

        var result = runner.Run(Tool("tempo-changes"), screen);

        Assert.True(result.Success);
        Assert.Empty(result.ChangedBars);
        Assert.NotNull(shown);
        Assert.True(Tool("tempo-changes").NoTrial);
        Assert.Equal("Tempo changes…", Tool("tempo-changes").MenuLabel);
    }

    private static List<(int Bar, double Tempo, double Place)> AllMarks(Score score) =>
        score.MasterBars.SelectMany((masterBar, bar) => masterBar.TempoAutomations.Select(mark => (bar + 1, mark.Value, mark.RatioPosition))).ToList();

    // A change to 120 in the middle of bar 2 (inside the ramp), of bar 4 (its last) and of bar 6 (behind it).
    private static EditorScreen WithMarksInsideBars()
    {
        var screen = Open();
        foreach (int bar in new[] { 1, 3, 5 })
        {
            screen.Score.MasterBars[bar].TempoAutomations.Add(Mark(120, 0.5));
        }

        return screen;
    }

    [Fact]
    public void Ramp_TakesOutTheTempoChangesInsideItsBars_SaysHowMany_AndUndoBringsThemBack()
    {
        var screen = WithMarksInsideBars();
        var before = AllMarks(screen.Score);

        var result = screen.Apply(new TempoRampCommand(0, 0, 4, 120, 80, true));

        Assert.True(result.Success, result.Message);
        Assert.Equal("2 tempo changes inside these bars were taken out.", result.Message);
        Assert.Equal([(1, 120.0, 0.0), (2, 107.0, 0.0), (3, 93.0, 0.0), (4, 80.0, 0.0), (6, 120.0, 0.5)], AllMarks(screen.Score));
        Assert.Equal(80, RollPlayLine.TempoAtStartOf(screen.Score, 4));
        var after = AllMarks(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, AllMarks(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(after, AllMarks(screen.Score));
    }

    [Fact]
    public void Ramp_OverBarsWithoutAChangeInside_SaysNothingAboutOne()
    {
        var screen = Open();

        var result = screen.Apply(new TempoRampCommand(0, 0, 4, 120, 80, true));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("tempo change", result.Message);
    }

    // Bar 4 goes to 120 in its middle and to 90 on its beat 4.
    private static EditorScreen WithTwoMarksInBarFour()
    {
        var screen = Open();
        screen.Score.MasterBars[3].TempoAutomations.Add(Mark(120, 0.5));
        screen.Score.MasterBars[3].TempoAutomations.Add(Mark(90, 0.75));
        screen.Cursor.GoToBar(3);
        return screen;
    }

    private static List<double> SavedMidiTempos(Score score) =>
        [.. MidiFileReader.Read(MidiWriter.ToBytes(score)).Tempos.Select(tempo => Math.Round(tempo.BeatsPerMinute))];

    [Fact]
    public void ChangesWindow_ListsAChangeInsideABarWithItsBeat_AlsoBetweenTwoBeats()
    {
        var screen = WithTwoMarksInBarFour();
        screen.Score.MasterBars[4].TempoAutomations.Add(Mark(80, 0.625));

        var state = new TempoChangesWindowState(screen);

        Assert.Equal(
            ["Bar 1, tempo 100", "Bar 4, beat 3, tempo 120", "Bar 4, beat 4, tempo 90", "Bar 5, after beat 3, tempo 80"],
            state.Rows.Select(row => row.ToString()));
        Assert.Equal(["1", "3", "4", "after 3"], state.Rows.Select(row => row.BeatText));
        Assert.Equal("The song has 4 tempo marks.", state.Heading);
    }

    [Fact]
    public void ChangesWindow_ChangeAndRemove_WorkOnTheMarkAtThePlaceOfTheRow_AndUndoBringsItBack()
    {
        var screen = WithTwoMarksInBarFour();
        var before = AllMarks(screen.Score);
        var state = new TempoChangesWindowState(screen);
        var middle = state.Rows[1];
        var last = state.Rows[2];

        // The same number as the other mark of the bar: the two are told apart by their places.
        Assert.True(state.Edit(middle.Bar, "90", middle.RatioPosition).Success);
        Assert.Equal([(1, 100.0, 0.0), (4, 90.0, 0.5), (4, 90.0, 0.75)], AllMarks(screen.Score));
        Assert.True(state.Remove(last.Bar, last.RatioPosition).Success);
        Assert.Equal([(1, 100.0, 0.0), (4, 90.0, 0.5)], AllMarks(screen.Score));
        Assert.True(state.Edit(middle.Bar, "110", middle.RatioPosition).Success);
        Assert.True(state.Remove(middle.Bar, middle.RatioPosition).Success);
        Assert.Equal([(1, 100.0, 0.0)], AllMarks(screen.Score));
        Assert.Equal([100.0], SavedMidiTempos(screen.Score));
        Assert.Equal([(1, 100.0, 0.0)], AllMarks(Reopened(screen.Score)));

        for (int step = 0; step < 4; step++)
        {
            Assert.True(screen.Undo().Success);
        }

        Assert.Equal(before, AllMarks(screen.Score));
    }

    [Fact]
    public void ChangesWindow_TheFirstBar_KeepsItsStartTempo_ButLosesOneInsideIt()
    {
        var screen = Open();
        screen.Score.MasterBars[0].TempoAutomations.Add(Mark(120, 0.5));
        var state = new TempoChangesWindowState(screen);

        Assert.Equal("The first bar needs a tempo: type another tempo to change it.", state.Remove(1).Message);
        Assert.True(state.Remove(1, state.Rows[1].RatioPosition).Success);

        Assert.Equal([(1, 100.0, 0.0)], AllMarks(screen.Score));
    }

    [Fact]
    public void ChangesWindow_AMarkThatABeatCarriesToo_IsGoneFromTheSavedSongs()
    {
        var screen = Open("\\title \"T\" \\tempo 100 . :4 0.6 0.6 0.6{tempo 80} 0.6 | 0.6 0.6 0.6 0.6 |");
        var state = new TempoChangesWindowState(screen);

        var inside = state.Rows.Single(row => row.RatioPosition > 0);
        Assert.True(state.Remove(inside.Bar, inside.RatioPosition).Success);

        Assert.Equal([100.0], SavedMidiTempos(screen.Score));
        Assert.Equal([(1, 100.0, 0.0)], AllMarks(Reopened(screen.Score)));
    }

    [Fact]
    public void ChangesWindow_APlaceWithoutAMark_GetsNone()
    {
        var screen = Open();
        var state = new TempoChangesWindowState(screen);

        Assert.Equal("Bar 4 has no tempo change at that place.", state.Edit(4, "90", 0.5).Message);
        Assert.Equal("Bar 4 has no tempo change at that place.", state.Remove(4, 0.5).Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TempoWindow_OnABarWithChangesInsideOnly_SaysWhereToTakeThemOff_AndThatTheTempoStillChanges()
    {
        var screen = WithTwoMarksInBarFour();

        var same = Tool("tempo").Run(screen, Values("tempo", ("same", "true")));
        var typed = Tool("tempo").Run(screen, Values("tempo", ("tempo", "70")));
        var sameAgain = Tool("tempo").Run(screen, Values("tempo", ("same", "true")));

        Assert.Equal("Bar 4 changes its tempo inside the bar. Use Tools > Tempo changes\u2026 to change or remove it.", same.Message);
        Assert.True(typed.Success, typed.Message);
        Assert.Equal("The tempo still changes inside bar 4.", typed.Message);
        Assert.True(sameAgain.Success, sameAgain.Message);
        Assert.Equal([(1, 100.0, 0.0), (4, 120.0, 0.5), (4, 90.0, 0.75)], AllMarks(screen.Score));
    }

    [Fact]
    public void ChangesWindow_ShowsTheBeat_AndRunsChangeAndRemoveOnThePlaceOfTheRow()
    {
        string window = AppSource.File("TempoChangesWindow.xaml");
        string code = AppSource.File("TempoChangesWindow.xaml.cs");

        Assert.Contains("Binding=\"{Binding BeatText, Mode=OneWay}\"", window);
        Assert.Contains("state.Edit(row.Bar, TempoBox.Text, row.RatioPosition)", code);
        Assert.Contains("state.Remove(row.Bar, row.RatioPosition)", code);
    }

    private static Score WithWords()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 . :4 {Bar} | {Bar} | {Bar} |");
        for (int index = 0; index < 3; index++)
        {
            var mark = Mark(120, 0);
            mark.Text = index == 0 ? "Allegro" : "Vivace";
            score.MasterBars[index].TempoAutomations.Clear();
            score.MasterBars[index].TempoAutomations.Add(mark);
        }

        return score;
    }

    private static List<string> Words(Score score) =>
        [.. score.MasterBars.SelectMany(masterBar => masterBar.TempoAutomations).Select(mark => mark.Text ?? "").Where(word => word.Length > 0)];

    [Fact]
    public void ANewTempoNumber_KeepsTheWordBesideIt_AlsoAfterASave()
    {
        var score = WithWords();

        Assert.True(new TempoCommand(0, 124).Apply(score).Success);

        Assert.Equal(124, score.MasterBars[0].TempoAutomations[0].Value);
        Assert.Equal("Allegro", Reopened(score).MasterBars[0].TempoAutomations[0].Text);
        EditTestHelper.AssertUndoRestoresBytes(WithWords(), new TempoCommand(0, 124));
    }

    [Fact]
    public void ATempoRamp_HasTheWordOfItsFirstBarOnce()
    {
        var score = WithWords();

        Assert.True(new TempoRampCommand(0, 0, 3, 120, 90, slowsDown: true).Apply(score).Success);

        Assert.Equal(["Allegro"], Words(score));
        EditTestHelper.AssertUndoRestoresBytes(WithWords(), new TempoRampCommand(0, 0, 3, 120, 90, slowsDown: true));
    }

    [Fact]
    public void ANewNumberInsideABar_KeepsTheWordBesideIt()
    {
        var score = TestSongs.FromAlphaTex(":4 0.6 2.6 3.6 5.6 |");
        var marks = score.MasterBars[0].TempoAutomations;
        marks.Add(new Automation { Type = AutomationType.Tempo, Value = 90, RatioPosition = 0.5, IsVisible = true, Text = "Allegro" });
        var command = new TempoCommand(0, 140, 0.5);

        Assert.True(command.Apply(score).Success);

        var changed = Assert.Single(marks, mark => mark.RatioPosition > 0);
        Assert.Equal((140.0, "Allegro"), (changed.Value, changed.Text));
        command.Undo(score);
        Assert.Equal(90, Assert.Single(marks, mark => mark.RatioPosition > 0).Value);
    }

    private static (string Key, string Text)[] RampStart(EditorScreen screen) => [.. Tool("tempo-ramp").StartWith!(screen)];

    private static (string Key, string Text)[] SlowingFrom(string start, string end) =>
        [("start", start), ("end", end), ("direction", "Slow down (rit.)")];

    [Theory]
    [InlineData("60", "40")]
    [InlineData("90", "60")]
    [InlineData("120", "80")]
    [InlineData("127", "85")]
    public void TempoRamp_OpensWithTheTempoOfTheSong_SlowingToTwoThirds(string tempo, string end)
    {
        var screen = Open($"\\title \"T\" \\tempo {tempo} . :4 {Bar} | {Bar} |");

        Assert.Equal(SlowingFrom(tempo, end), RampStart(screen));
        Assert.Equal(["start", "end", "direction"], Tool("tempo-ramp").ForgottenKeys);
    }

    [Fact]
    public void TempoRamp_OpensWithTheTempoAtTheStartOfTheCursorsBar()
    {
        var screen = Open();
        screen.Score.MasterBars[0].TempoAutomations.Add(Mark(50, 0.5));
        screen.Score.MasterBars[3].TempoAutomations.Add(Mark(90, 0));

        Assert.Equal(SlowingFrom("100", "67"), RampStart(screen));
        screen.Cursor.GoToBar(5);
        Assert.Equal(SlowingFrom("90", "60"), RampStart(screen));
        Assert.Equal(SlowingFrom("120", "80"), RampStart(Open("\\title \"T\" . r |")));
    }

    [Fact]
    public void TempoRamp_AtTheLowestTempo_OpensAndSaysThatBothTemposAreTheSame()
    {
        var screen = Open($"\\title \"T\" \\tempo 20 . :4 {Bar} | {Bar} | {Bar} | {Bar} |");

        Assert.Equal(SlowingFrom("20", "20"), RampStart(screen));
        var values = Values("tempo-ramp", RampStart(screen));
        string problem = TempoRampCommand.Check(screen.Score, 0, 4, 20, 20, true);
        Assert.NotEqual("", problem);
        Assert.Equal(problem, Tool("tempo-ramp").Preview!(screen, values));
    }

    // ----- Songs that write the same tempo in every bar (SS-QB16-C06-C01) -----

    private static EditorScreen Repeating(int barCount, params int[] barsWithMark)
    {
        var screen = Open($"\\title \"T\" \\tempo 210 . :4 {string.Join(" | ", Enumerable.Repeat(Bar, barCount))} |");
        foreach (int bar in barsWithMark)
        {
            screen.Score.MasterBars[bar].TempoAutomations.Clear();
            screen.Score.MasterBars[bar].TempoAutomations.Add(Mark(210, 0));
        }

        screen.Cursor.GoToBar(2);
        return screen;
    }

    private static EditorScreen EveryBar() => Repeating(8, 0, 1, 2, 3, 4, 5, 6, 7);

    [Fact]
    public void ANewTempo_HoldsOverTheBarsThatOnlyRepeatTheOldOne_AndOneUndoBringsThemBack()
    {
        var screen = EveryBar();
        var before = StartTempos(screen.Score);

        Assert.Equal(
            "Bar 3: 150 beats per minute until the next tempo change. Bars 4 to 8 only repeat 210. They will follow bar 3.",
            Tool("tempo").Preview!(screen, Values("tempo", ("tempo", "150"))));
        var result = Tool("tempo").Run(screen, Values("tempo", ("tempo", "150")));

        Assert.Equal("Bars 4 to 8 only repeat 210. They will follow bar 3.", result.Message);
        Assert.Equal([210, 210, 150, null, null, null, null, null], StartTempos(screen.Score));
        screen.Undo();
        Assert.Equal(before, StartTempos(screen.Score));
    }

    [Fact]
    public void ARealChangeFurtherOn_StaysAndEndsTheNewTempo()
    {
        var screen = EveryBar();
        screen.Score.MasterBars[5].TempoAutomations[0].Value = 180;

        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("tempo", "150"))).Success);

        Assert.Equal([210, 210, 150, null, null, 180, 210, 210], StartTempos(screen.Score));
    }

    [Theory]
    [InlineData("repeat")]
    [InlineData("ending")]
    [InlineData("segno")]
    [InlineData("coda")]
    [InlineData("word")]
    [InlineData("inside")]
    public void TheBarWithASignAWordOrAChangeInside_KeepsItsMark(string what)
    {
        var screen = EveryBar();
        var sixth = screen.Score.MasterBars[5];
        sixth.IsRepeatStart = what == "repeat";
        sixth.AlternateEndings = what == "ending" ? 1 : 0;
        if (what is "segno" or "coda")
        {
            sixth.AddDirection(what == "segno" ? Direction.TargetSegno : Direction.TargetCoda);
        }

        if (what == "word")
        {
            sixth.TempoAutomations[0].Text = "Allegro";
        }

        if (what == "inside")
        {
            sixth.TempoAutomations.Add(Mark(90, 0.5));
        }

        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("tempo", "150"))).Success);

        Assert.Equal([210, 210, 150, null, null, 210, 210, 210], StartTempos(screen.Score));
    }

    [Fact]
    public void OneRepeatedMarkStays_AndTheWindowNamesItsBar()
    {
        var screen = Repeating(6, 3);

        Assert.Equal(
            "Bar 3: 150 beats per minute until bar 4, which sets 210 again.",
            Tool("tempo").Preview!(screen, Values("tempo", ("tempo", "150"))));
        var result = Tool("tempo").Run(screen, Values("tempo", ("tempo", "150")));

        Assert.Equal("The new tempo lasts until bar 4, which sets 210 again.", result.Message);
        Assert.Equal(210, StartTempos(screen.Score)[3]);
    }

    [Fact]
    public void ATempoSetAndSetBack_LeavesALaterRealChange()
    {
        var screen = Open($"\\title \"T\" \\tempo 120 . :4 {string.Join(" | ", Enumerable.Repeat(Bar, 10))} |");
        screen.Score.MasterBars[8].TempoAutomations.Add(Mark(150, 0));
        screen.Cursor.GoToBar(4);

        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("tempo", "150"))).Success);
        Assert.True(Tool("tempo").Run(screen, Values("tempo", ("tempo", "120"))).Success);

        Assert.Equal(150, StartTempos(screen.Score)[8]);
    }

    [Fact]
    public void ARamp_GoesOnAtItsEndTempo_OverTheRepeatedMarks()
    {
        var screen = EveryBar();
        var values = Values("tempo-ramp", ("start", "200"), ("end", "140"), ("bars", "2"), ("direction", "Slow down (rit.)"));

        Assert.EndsWith("Bars 5 to 8 only repeat 210. They will follow bar 4.", Tool("tempo-ramp").Preview!(screen, values), StringComparison.Ordinal);
        var result = Tool("tempo-ramp").Run(screen, values);

        Assert.Equal("Bars 5 to 8 only repeat 210. They will follow bar 4.", result.Message);
        Assert.Equal([210, 210, 200, 140, null, null, null, null], StartTempos(screen.Score));
        screen.Undo();
        Assert.Equal([210, 210, 210, 210, 210, 210, 210, 210], StartTempos(screen.Score));
    }

    [Fact]
    public void TheDetailsBoxAndTheTap_ChangeOneBar_AndSayWhereTheOldTempoReturns()
    {
        var typed = EveryBar();
        var tapped = EveryBar();

        var box = new EditorSidePanel(typed, new EditorToolbar(typed)).Set(PanelField.Tempo, "150");
        var tap = TempoAlready.Unless(tapped.Score, 2, 150, command => tapped.Apply(command));

        Assert.Equal("The old tempo, 210, comes back in bar 4.", box.Message);
        Assert.Equal("The old tempo, 210, comes back in bar 4.", tap.Message);
        Assert.Equal([210, 210, 150, 210, 210, 210, 210, 210], StartTempos(typed.Score));
        Assert.Equal([210, 210, 150, 210, 210, 210, 210, 210], StartTempos(tapped.Score));
    }

    [Fact]
    public void TheTempoChangesWindow_ChangesItsRowOnly()
    {
        var screen = EveryBar();

        Assert.True(new TempoChangesWindowState(screen).Edit(3, "150").Success);

        Assert.Equal([210, 210, 150, 210, 210, 210, 210, 210], StartTempos(screen.Score));
    }
}

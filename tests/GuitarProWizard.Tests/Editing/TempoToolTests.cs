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

    [Fact]
    public void TempoWindow_HasTheNumberAndSameAsTheBarBefore_WithNoKeyOfItsOwnBesideCtrlM()
    {
        var fields = Tool("tempo").Fields;

        Assert.Equal(["Tempo", "Same as the bar before"], fields.Select(field => field.Label));
        Assert.Equal((20, 400), (fields[0].Min, fields[0].Max));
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
        Assert.Equal("The song has 3 tempo changes.", state.Heading);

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
    public void ChangesWindow_RefusesWhatTheTempoCommandRefuses_AndSaysWhyInPlainWords()
    {
        var screen = Open();
        var state = new TempoChangesWindowState(screen);

        Assert.Equal("The first bar needs a tempo: type another tempo to change it.", state.Remove(1).Message);
        Assert.Equal("A tempo goes from 20 to 400 beats per minute.", state.Edit(1, "500").Message);
        Assert.Equal("Type a tempo in beats per minute, for example 120 or 92.5.", state.Edit(1, "fast").Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal("The song has 1 tempo.", state.Heading);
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
        Assert.Equal("The song has 450 tempo changes; showing the first 400.", state.Heading);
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
}

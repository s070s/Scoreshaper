using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class PitchSelectTests
{
    // Standard tuning, so strings 6 to 1 at fret 0 sound 40, 45, 50, 55, 59, 64.
    // Track 0, bar 0: 40 45 50 55. Bar 1: 59 64 and a two-note chord (40 64) and a rest. Track 1: four 40s, then four 64s.
    private const string TwoTracks =
        "\\title \"Pitch\" . \\track \"A\" :4 0.6 0.5 0.4 0.3 | 0.2 0.1 (0.6 0.1) r | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 0.1 0.1 0.1 0.1 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(TwoTracks), "", SongPlace.New, [], []));

    private static Beat BeatAt(EditorScreen screen, int track, int bar, int beat) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>The selected notes as "track.bar.beat:pitch", in the order of the selection.</summary>
    private static string[] Picked(EditorScreen screen) =>
        screen.Selection.Items.Select(item => $"{item.Position.Track}.{item.Position.Bar}.{item.Position.Beat}:{(int)BeatNote(screen, item).RealValue}").Order().ToArray();

    private static Note BeatNote(EditorScreen screen, SelectedItem item) =>
        BeatAt(screen, item.Position.Track, item.Position.Bar, item.Position.Beat).Notes.First(note => (int)note.String == item.NoteKey);

    private static string Select(
        EditorScreen screen, PitchSelectKind kind, int first, int second = 0, bool isInclusive = true, PitchSelectScope scope = PitchSelectScope.ActiveTrack) =>
        PitchSelect.Run(screen.Score, screen.Selection, screen.ActiveTrack, kind, first, second, isInclusive, scope);

    [Fact]
    public void Above_PicksTheNotesOverThePitch_AndTheInclusiveSwitchDecidesAboutTheNoteOnIt()
    {
        var screen = Open();

        Select(screen, PitchSelectKind.Above, 55, isInclusive: false);
        Assert.Equal(["0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));

        Select(screen, PitchSelectKind.Above, 55, isInclusive: true);
        Assert.Equal(["0.0.3:55", "0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));
    }

    [Fact]
    public void Below_PicksTheNotesUnderThePitch_AndTheInclusiveSwitchDecidesAboutTheNoteOnIt()
    {
        var screen = Open();

        Select(screen, PitchSelectKind.Below, 45, isInclusive: false);
        Assert.Equal(["0.0.0:40", "0.1.2:40"], Picked(screen));

        Select(screen, PitchSelectKind.Below, 45, isInclusive: true);
        Assert.Equal(["0.0.0:40", "0.0.1:45", "0.1.2:40"], Picked(screen));
    }

    [Fact]
    public void Between_PicksTheNotesBetweenTwoPitchesInEitherOrder_WithOrWithoutTheEnds()
    {
        var screen = Open();

        Select(screen, PitchSelectKind.Between, 59, 45, isInclusive: true);
        Assert.Equal(["0.0.1:45", "0.0.2:50", "0.0.3:55", "0.1.0:59"], Picked(screen));

        Select(screen, PitchSelectKind.Between, 45, 59, isInclusive: false);
        Assert.Equal(["0.0.2:50", "0.0.3:55"], Picked(screen));
    }

    [Fact]
    public void Between_TwoEqualPitchesWithoutTheEnds_MatchesNothingAndLeavesTheSelection()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 0, 0, 0));

        string message = Select(screen, PitchSelectKind.Between, 50, 50, isInclusive: false);

        Assert.NotEqual("", message);
        Assert.Single(screen.Selection.Items);
    }

    [Fact]
    public void ActiveTrackScope_LooksOnlyInTheActiveTrack_WhateverIsSelected()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 1, 1, 0));
        screen.ActiveTrack = 1;
        screen.Selection.SelectBeat(BeatAt(screen, 1, 0, 0));

        Select(screen, PitchSelectKind.Above, 60, scope: PitchSelectScope.ActiveTrack);

        Assert.Equal(["1.1.0:64", "1.1.1:64", "1.1.2:64", "1.1.3:64"], Picked(screen));
    }

    [Fact]
    public void SelectionScope_LooksOnlyInTheSelectedBeats_AndWithNothingSelectedInTheActiveTrack()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 1, 1, 1);

        Select(screen, PitchSelectKind.Above, 45, isInclusive: false, scope: PitchSelectScope.Selection);
        Assert.Equal(["0.1.0:59", "0.1.1:64", "0.1.2:64", "1.1.0:64", "1.1.1:64", "1.1.2:64", "1.1.3:64"], Picked(screen));

        screen.Selection.Clear();
        Select(screen, PitchSelectKind.Above, 45, isInclusive: false, scope: PitchSelectScope.Selection);
        Assert.Equal(["0.0.2:50", "0.0.3:55", "0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));
    }

    [Fact]
    public void SelectedNoteInsideTheSelection_IsThatNoteOnly()
    {
        var screen = Open();
        screen.Selection.SelectNote(BeatAt(screen, 0, 1, 2).Notes.First(note => (int)note.RealValue == 64));

        Select(screen, PitchSelectKind.Above, 40, isInclusive: true, scope: PitchSelectScope.Selection);

        Assert.Equal(["0.1.2:64"], Picked(screen));
    }

    [Fact]
    public void TheModeSwitch_DecidesHowTheResultJoinsTheOldSelection()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 0, 0, 0));

        screen.Selection.Mode = SelectionMode.Add;
        Select(screen, PitchSelectKind.Above, 59, isInclusive: false);
        Assert.Equal(["0.0.0:40", "0.1.1:64", "0.1.2:64"], Picked(screen));

        screen.Selection.Mode = SelectionMode.Subtract;
        Select(screen, PitchSelectKind.Above, 59, isInclusive: false);
        Assert.Equal(["0.0.0:40"], Picked(screen));

        screen.Selection.Mode = SelectionMode.New;
        Select(screen, PitchSelectKind.Below, 41);
        Assert.Equal(["0.0.0:40", "0.1.2:40"], Picked(screen));
    }

    [Fact]
    public void ToolDialogFields_TypedPitchesNeedANoteName_AndSuitTheirDefaults()
    {
        var typed = PitchSelect.Fields.Single(field => field.Key == "first");

        Assert.Equal("", typed.Problem("E3"));
        Assert.Equal("", typed.Problem("c#4"));
        Assert.NotEqual("", typed.Problem("H3"));
        Assert.NotEqual("", typed.Problem(""));
        Assert.All(PitchSelect.Fields, field => Assert.Equal("", field.Problem(field.Default)));
    }

    [Fact]
    public void SelectByPitchTool_RunsWithTypedPitchesOrTheSelectedNote_AndSaysHowManyNotesMatch()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.SelectByPitch)!;
        var typed = ToolValues.Defaults(tool.Fields).With("kind", "Between").With("first", "D3").With("second", "G3");

        Assert.Equal("2 notes match.", tool.Preview!(screen, typed));
        Assert.True(tool.Run(screen, typed).Success);
        Assert.Equal(["0.0.2:50", "0.0.3:55"], Picked(screen));

        // The selected note sounds 55 (G3): it is the reference instead of the typed pitch; not inclusive, so only the notes above it.
        screen.Selection.SelectNote(BeatAt(screen, 0, 0, 3).Notes[0]);
        var fromSelected = ToolValues.Defaults(tool.Fields).With("fromSelected", "true").With("inclusive", "false");
        Assert.True(tool.Run(screen, fromSelected).Success);
        Assert.Equal(["0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));

        screen.Selection.Clear();
        Assert.False(tool.Run(screen, fromSelected).Success);
    }

    [Fact]
    public void SelectByPitchTool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftP_OkSelectsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("pitchselect");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("kind", "Above").With("first", "G3"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Select by pitch…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Select by pitch…");

        Assert.Equal("Ctrl+Shift+P", barLine.KeyText);
        Assert.Equal(EditorAction.SelectByPitch, EditorKeys.Find("P", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+P", line.Shortcut);
        Assert.True(line.Run!().Success);
        Assert.Equal(["0.0.3:55", "0.1.0:59", "0.1.1:64", "0.1.2:64"], Picked(screen));
        Assert.Equal(0, screen.History.UndoSteps);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        screen.Selection.Clear();
        Assert.True(cancelled.Run(EditorTools.Registry.ForAction(EditorAction.SelectByPitch)!, screen).Success);
        Assert.Empty(screen.Selection.Items);
    }

    [Fact]
    public void SelectedNotePitch_IsTheFirstSelectedNote_TheHighestOfAChord_AndNullWithNoNote()
    {
        var screen = Open();
        Assert.Null(PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        screen.Selection.SelectBeat(BeatAt(screen, 0, 1, 3));
        Assert.Null(PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        screen.Selection.SelectBeat(BeatAt(screen, 0, 1, 2));
        Assert.Equal(64, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        screen.Selection.SelectNote(BeatAt(screen, 0, 0, 1).Notes[0]);
        Assert.Equal(45, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));
    }

    [Fact]
    public void SelectedNotePitch_TakesTheNoteThatStartsFirst_AlsoInALowerTrack()
    {
        var screen = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 0, 0, 3));
        screen.Selection.Toggle(BeatAt(screen, 1, 0, 0));

        Assert.Equal(40, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));
    }

    [Fact]
    public void SelectedNotePitch_TakesTheNoteThatStartsFirst_AlsoInAVoiceWithShorterBeats()
    {
        const string twoVoices = "\\title \"Voices\" . :2 1.6 3.6 | 1.6 3.6 | \\voice :4 5.5 7.5 8.5 10.5 | r r r r |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(twoVoices), "", SongPlace.New, [], []));
        var voices = screen.Score.Tracks[0].Staves[0].Bars[0].Voices;
        var halfwayThrough = voices[0].Beats[1];
        var secondQuarter = voices[1].Beats[1];
        screen.Selection.SelectBeat(halfwayThrough);
        screen.Selection.Toggle(secondQuarter);

        Assert.Equal((int)secondQuarter.Notes[0].RealValue, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));
    }
}

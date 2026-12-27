using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SelectionInvertTests
{
    // Track 0, bar 0: a two-note chord, a single note, a rest, a single note. Bar 1: four notes. Track 1: two bars of four notes.
    private const string TwoTracks =
        "\\title \"Invert\" . \\track \"A\" :4 (0.6 2.5) 3.4 r 5.3 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |";

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(TwoTracks), "", SongPlace.New, [], []));

    private static Beat BeatAt(EditorScreen screen, int track, int bar, int beat) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static EditResult Invert(EditorScreen screen) => EditorTools.Registry.ForAction(EditorAction.InvertSelection)!.Run(screen, new ToolValues());

    /// <summary>The selected notes as "track.bar.beat.string", in the order of the selection.</summary>
    private static string[] Notes(EditorScreen screen) =>
        screen.Selection.Items.Select(item => $"{item.Position.Track}.{item.Position.Bar}.{item.Position.Beat}.{item.NoteKey}").ToArray();

    private static void SelectNotes(EditorScreen screen, int track, int bar, params int[] beats)
    {
        screen.Selection.Clear();
        foreach (var beat in beats.Select(index => BeatAt(screen, track, bar, index)))
        {
            screen.Selection.Toggle(beat, beat.Notes[0]);
        }
    }

    [Fact]
    public void Invert_SelectsTheOtherNotesBetweenTheFirstAndLastSelected_ByNote()
    {
        var screen = Open();
        SelectNotes(screen, 0, 1, 0, 3);

        Assert.True(Invert(screen).Success);

        Assert.Equal(["0.1.1.1", "0.1.2.1"], Notes(screen).Order().ToArray());
    }

    [Fact]
    public void Invert_OfOneNoteOfAChord_SelectsTheOtherNoteOfThatChord_AndOfWholeBeatsTheNotesBetweenButNoRests()
    {
        var screen = Open();
        var chord = BeatAt(screen, 0, 0, 0);
        screen.Selection.SelectNote(chord.Notes.First(note => note.String == 1));

        Invert(screen);
        Assert.Equal(["0.0.0.2"], Notes(screen));

        screen.Selection.SelectBeat(chord);
        screen.Selection.Toggle(BeatAt(screen, 0, 0, 3));
        Invert(screen);
        Assert.Equal(["0.0.1.3"], Notes(screen));
    }

    [Fact]
    public void Invert_WhenEveryNoteOfTheRangeIsSelected_KeepsTheSelectionAndSaysWhy()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        var before = Notes(screen);

        var result = Invert(screen);

        Assert.False(result.Success);
        Assert.Equal("Every note of the selected range is selected, so there is nothing to invert. Select some of its notes first.", result.Message);
        Assert.Equal(before, Notes(screen));
    }

    [Fact]
    public void FirstSelectedNote_IsTheEarliestInTime_WhateverOrderItWasPicked_AndAChordGivesItsHighestNote()
    {
        var screen = Open();
        var later = BeatAt(screen, 0, 1, 0);
        var earlier = BeatAt(screen, 0, 0, 1);
        screen.Selection.Clear();
        screen.Selection.Toggle(later, later.Notes[0]);
        screen.Selection.Toggle(earlier, earlier.Notes[0]);

        Assert.Equal((int)earlier.Notes[0].RealValue, PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));

        var chord = BeatAt(screen, 0, 0, 0);
        screen.Selection.SelectBeat(chord);
        screen.Selection.Toggle(later);
        Assert.Equal(chord.Notes.Max(note => (int)note.RealValue), PitchSelect.SelectedNotePitch(screen.Score, screen.Selection));
    }

    [Fact]
    public void Invert_WithNothingSelected_SelectsEveryNoteOfTheActiveTrackOnly()
    {
        var screen = Open();
        screen.ActiveTrack = 1;

        Invert(screen);

        Assert.Equal(8, screen.Selection.Items.Count);
        Assert.All(screen.Selection.Items, item => Assert.Equal(1, item.Position.Track));
        Assert.All(screen.Selection.Items, item => Assert.False(item.IsWholeBeat));
    }

    [Fact]
    public void Invert_Twice_GivesTheFirstSelectionBack_AndTheSongIsNeverChanged()
    {
        var screen = Open();
        SelectNotes(screen, 0, 1, 0, 3);
        var saved = EditTestHelper.SavedContent(screen.Score);
        var first = Notes(screen).Order().ToArray();

        Invert(screen);
        Invert(screen);

        Assert.Equal(first, Notes(screen).Order().ToArray());
        Assert.True(saved.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void InvertSelection_IsInTheToolsMenuOfTheBarAndOfTheRightClickWithCtrlI_AndRunsWithoutASelection()
    {
        using var folder = new TempFolder("invert");
        var screen = Open();
        var toolbar = new EditorToolbar(screen);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Invert selection");
        var noSelection = new EditorMenuState(true, true, true, true, false, false, false, false, true);
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Selection").Children!.Single(item => item.Label == "Invert selection");

        Assert.Equal("Ctrl+I", barLine.KeyText);
        Assert.True(EditorMenuBar.IsEnabled(barLine, noSelection));
        Assert.Equal(("Invert selection", "Ctrl+I"), (line.Label, line.Shortcut));
        Assert.True(line.Run!().Success);
        Assert.Equal(8, screen.Selection.Items.Count);
    }

    [Fact]
    public void Invert_BehindAGroupOfSeven_TakesTheNoteOfThatTrackToo()
    {
        string quarters = ":4 1.6 2.6 3.6 4.6 | ";
        string group = ":16 " + string.Concat(Enumerable.Repeat("5.6{tu 7} ", 7)) + ":4 6.6 7.6 8.6 | ";
        var screen = new EditorScreen(new EditorSong(
            TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" {quarters}\\track \"B\" {group}\\track \"C\" {quarters}"), "", SongPlace.New, [], []));
        screen.Selection.Toggle(BeatAt(screen, 0, 0, 1), BeatAt(screen, 0, 0, 1).Notes[0]);
        screen.Selection.Toggle(BeatAt(screen, 2, 0, 3), BeatAt(screen, 2, 0, 3).Notes[0]);

        Assert.True(Invert(screen).Success);

        // Beat 2 of the group's track is its eighth beat, after the seven notes.
        Assert.Contains("1.0.7.1", Notes(screen));
        Assert.Contains("1.0.9.1", Notes(screen));
    }
}

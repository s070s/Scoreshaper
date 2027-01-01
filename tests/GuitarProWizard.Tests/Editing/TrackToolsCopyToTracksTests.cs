using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Move to track… with Copy instead of move and tick boxes for several tracks (SS-ED4-MOVE-TRACK): the notes keep their sounding pitch, one undo step, a note that cannot be
/// played refuses the whole copy, drum tracks are refused, and the line is in the Edit menu and the right-click menu.
/// </summary>
public class TrackToolsCopyToTracksTests
{
    private const string Header = "\\title \"T\" . ";
    private const string ThreeGuitars = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | \\track \"B\" :4 r r r r | r r r r | \\track \"C\" :4 r r r r | r r r r |";
    private const string TuningsAndDrums = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | " +
        "\\track \"DropD\" \\tuning E4 B3 G3 D3 A2 D2 :4 r r r r | r r r r | " +
        "\\track \"Ukulele\" \\tuning A4 E4 C4 G4 :4 r r r r | r r r r | " +
        "\\track \"Drums\" \\instrument percussion :4 r r r r | r r r r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId("move-to-track")!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static List<Beat> Beats(EditorScreen screen, int track, int bar = 0) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.ToList();

    private static void SelectFirstBar(EditorScreen screen) => screen.Selection.SelectNotes(Beats(screen, 0).Select(beat => beat.Notes[0]));

    private static List<int> Pitches(EditorScreen screen, int track, int bar = 0) => [.. Beats(screen, track, bar).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    private static Dictionary<string, string> Content(EditorScreen screen) => EditTestHelper.SavedContent(screen.Score);

    [Fact]
    public void Copy_PutsTheNotesInEveryTickedTrack_AtTheSamePitch_AsOneUndoStep_AndLeavesTheSource()
    {
        var screen = Open(ThreeGuitars);
        var before = Content(screen);
        var sourcePitches = Pitches(screen, 0);
        SelectFirstBar(screen);

        var result = Run(screen, ("copy", "true"), ("tracks", "2 3"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(sourcePitches, Pitches(screen, 0));
        Assert.Equal(sourcePitches, Pitches(screen, 1));
        Assert.Equal(sourcePitches, Pitches(screen, 2));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.True(screen.Redo().Success);
        Assert.Equal(sourcePitches, Pitches(screen, 2));
    }

    [Fact]
    public void Copy_ToATrackWithAnotherTuning_KeepsEveryPitchOnAPlayableString()
    {
        var screen = Open(TuningsAndDrums);
        var sourcePitches = Pitches(screen, 0);
        SelectFirstBar(screen);

        var result = Run(screen, ("copy", "true"), ("tracks", "2"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(sourcePitches, Pitches(screen, 1));
        Assert.Equal(6, (int)Beats(screen, 1)[0].Notes[0].String + 5);
    }

    [Fact]
    public void Copy_RefusesTheWholeCopy_WhenOneNoteCannotBePlayedOnATickedTrack_AndChangesNothing()
    {
        var screen = Open(TuningsAndDrums);
        SelectFirstBar(screen);
        var before = Content(screen);

        var result = Run(screen, ("copy", "true"), ("tracks", "2 3"));

        Assert.False(result.Success);
        Assert.StartsWith("Ukulele: ", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Copy_ToADrumTrackTheSameTrackNoTrackOrFromDrums_IsRefusedWithASentence_AndChangesNothing()
    {
        var screen = Open(TuningsAndDrums);
        SelectFirstBar(screen);
        var before = Content(screen);

        var toDrums = Run(screen, ("copy", "true"), ("tracks", "4"));
        var toSameTrack = Run(screen, ("copy", "true"), ("tracks", "1"));
        var noneTicked = Run(screen, ("copy", "true"), ("tracks", ""));
        var noSuchTrack = Run(screen, ("copy", "true"), ("tracks", "9"));

        Assert.Contains("Drum notes", toDrums.Message, StringComparison.Ordinal);
        Assert.Contains("already", toSameTrack.Message, StringComparison.Ordinal);
        Assert.Equal("Tick the tracks the notes are copied to.", noneTicked.Message);
        Assert.Contains("no track 9", noSuchTrack.Message, StringComparison.Ordinal);
        Assert.All(new[] { toDrums, toSameTrack, noneTicked, noSuchTrack }, result => Assert.False(result.Success));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, Content(screen));

        var fromDrums = Open(TuningsAndDrums);
        fromDrums.Cursor.GoToTrack(3);
        Assert.False(Run(fromDrums, ("copy", "true"), ("tracks", "1")).Success);
    }

    [Fact]
    public void Copy_LeavesEmptySpaceOfTheTargetTrackAsItWas()
    {
        var screen = Open(ThreeGuitars);
        Assert.True(screen.Apply(DeleteBeatsCommand.LeaveSpace([new BeatPosition(1, 0, 1, 0, 0), new BeatPosition(1, 0, 1, 0, 1)])).Success);
        var spaceBefore = Beats(screen, 1, 1).Select(beat => beat.IsEmpty).ToList();
        SelectFirstBar(screen);

        Assert.True(Run(screen, ("copy", "true"), ("tracks", "2")).Success);

        Assert.Equal(spaceBefore, Beats(screen, 1, 1).Select(beat => beat.IsEmpty).ToList());
        Assert.Contains(true, spaceBefore);
    }

    [Fact]
    public void Move_StillWorksWithTheDropDown_AndTheTickBoxesShowOnlyWithCopy()
    {
        var screen = Open(ThreeGuitars);
        var tool = EditorTools.Registry.ForId("move-to-track")!;
        var values = ToolValues.Defaults(tool.Fields);
        var drop = tool.Fields.Single(field => field.Key == "track");
        var ticks = tool.Fields.Single(field => field.Key == "tracks");

        Assert.True(drop.IsShown(values));
        Assert.False(ticks.IsShown(values));
        Assert.False(drop.IsShown(values.With("copy", "true")));
        Assert.True(ticks.IsShown(values.With("copy", "true")));
        Assert.Equal(ToolFieldKind.SongTicks, ticks.Kind);
        Assert.Equal(["2: B", "3: C"], tool.SongChoices!(screen)["tracks"]);

        SelectFirstBar(screen);
        Assert.True(Run(screen, ("track", "2: B")).Success);
        Assert.Empty(Pitches(screen, 0));
        Assert.Equal(4, Pitches(screen, 1).Count);
    }

    [Fact]
    public void Preview_NamesTheCountAndTheNumberOfTracks()
    {
        var screen = Open(ThreeGuitars);
        SelectFirstBar(screen);
        var tool = EditorTools.Registry.ForId("move-to-track")!;
        var values = ToolValues.Defaults(tool.Fields).With("copy", "true");

        Assert.Equal("Tick the tracks the notes are copied to.", tool.Preview!(screen, values));
        Assert.Equal("4 notes are copied to track 2 (B) and track 3 (C).", tool.Preview!(screen, values.With("tracks", "2 3")));
    }

    [Fact]
    public void TheEditMenuAndTheRightClickMenu_HaveMoveToTrack_WithNoKey()
    {
        using var folder = new TempFolder("move-to-track");
        var edit = EditorMenuBar.Menus.Single(menu => menu.Title == "Edit");
        var screen = Open(ThreeGuitars);
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values));

        Assert.Contains(EditorMenuBar.MoveToTrackLine, edit.Lines.Select(line => line.Label));
        Assert.Equal("", EditorKeys.ShortcutOf(EditorAction.MoveToTrack));
        Assert.Contains(menu.Items(MenuTarget.Note), entry => entry.Label == EditorMenuBar.MoveToTrackLine && entry.Action == EditorAction.MoveToTrack);
    }

    private static string Guitars(params string[] names) =>
        Header + string.Join(" ", names.Select((name, index) =>
            $"\\track \"{name}\" :4 {(index == 0 ? "0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6" : "r r r r | r r r r")} |"));

    private static ToolRunner Runner(TempFolder folder, params (string Key, string Text)[] answers) =>
        new(new ToolSettingsStore(folder.Path), request => answers.Aggregate(request.Values, (current, answer) => current.With(answer.Key, answer.Text)));

    private static EditorTool MoveTool() => EditorTools.Registry.ForId("move-to-track")!;

    [Fact]
    public void RepeatLast_AfterMoveToTrack_FindsTheTrackByItsName_OrSaysThereIsNone()
    {
        using var folder = new TempFolder("repeat-move");
        var runner = Runner(folder, ("track", "2: Bass"));
        var first = Open(Guitars("Guitar", "Bass"));
        SelectFirstBar(first);
        Assert.True(runner.Run(MoveTool(), first).Success);

        var atPlaceThree = Open(Guitars("Guitar", "Piano", "Bass"));
        SelectFirstBar(atPlaceThree);
        var found = runner.RepeatLast(atPlaceThree, EditorTools.Registry);

        Assert.True(found.Success, found.Message);
        Assert.Empty(Pitches(atPlaceThree, 1));
        Assert.Equal(4, Pitches(atPlaceThree, 2).Count);

        var without = Open(Guitars("Guitar", "Piano"));
        SelectFirstBar(without);
        var before = Content(without);
        var refused = runner.RepeatLast(without, EditorTools.Registry);

        Assert.Equal("This song has no track 3 (Bass). Use Move to track to choose one.", refused.Message);
        Assert.Equal(before, Content(without));
    }

    [Fact]
    public void RepeatLast_InTheSameSong_GoesToTheSameTrack_AlsoWhenItWasRenamed()
    {
        using var folder = new TempFolder("repeat-renamed");
        var runner = Runner(folder, ("track", "2: Bass"));
        var screen = Open(Guitars("Guitar", "Bass"));
        SelectFirstBar(screen);
        Assert.True(runner.Run(MoveTool(), screen).Success);
        screen.Score.Tracks[1].Name = "Low";
        screen.Selection.SelectNotes(Beats(screen, 0, 1).Select(beat => beat.Notes[0]));

        var repeated = runner.RepeatLast(screen, EditorTools.Registry);

        Assert.True(repeated.Success, repeated.Message);
        Assert.Equal(4, Pitches(screen, 1, 1).Count);
    }

    [Fact]
    public void RepeatLast_AfterCopyToTracks_FindsEveryTickedTrackByName_AndTheWindowOpensWithNoTick()
    {
        using var folder = new TempFolder("repeat-copy");
        var runner = Runner(folder, ("copy", "true"), ("tracks", "2 3"));
        var first = Open(Guitars("Guitar", "Bass", "Piano"));
        SelectFirstBar(first);
        Assert.True(runner.Run(MoveTool(), first).Success);

        var otherOrder = Open(Guitars("Guitar", "Drone", "Piano", "Bass"));
        SelectFirstBar(otherOrder);
        var repeated = runner.RepeatLast(otherOrder, EditorTools.Registry);

        Assert.True(repeated.Success, repeated.Message);
        Assert.Empty(Pitches(otherOrder, 1));
        Assert.Equal(4, Pitches(otherOrder, 2).Count);
        Assert.Equal(4, Pitches(otherOrder, 3).Count);
        var opened = runner.SavedValues(MoveTool());
        Assert.Equal("", opened.Text("tracks"));
        Assert.True(opened.Flag("copy"));
        Assert.Equal("4 notes are copied to track 3 (Piano) and track 4 (Bass).", MoveTool().Preview!(otherOrder, opened.With("tracks", "3 4")));
    }
}

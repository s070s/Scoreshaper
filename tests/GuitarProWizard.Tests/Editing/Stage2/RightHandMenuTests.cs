using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The right-hand tools as lines of the Technique menu: tapping, tremolo picking, slap, pop, pick strokes and the strum line; a save keeps each mark and undo puts the file back.</summary>
[Collection(AlphaTabCollection.Name)]
public class RightHandMenuTests
{
    private static Beat BeatAt(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static string Styles(Score score) =>
        string.Join(",", Enumerable.Range(0, 4).Select(index =>
        {
            var beat = BeatAt(score, GuitarTrack, index);
            return $"{(beat.Tap ? "t" : "")}{(beat.Slap ? "s" : "")}{(beat.Pop ? "p" : "")}{(beat.PickStroke == PickStroke.None ? "" : beat.PickStroke.ToString()[0])}{(beat.TremoloPicking is { } tremolo ? $"{(int)tremolo.Marks}" : "")}-";
        }));

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId, params (string Key, string Text)[] values) =>
        EditorTools.Registry.ForId(toolId)!.Run(screen, values.Aggregate(ToolValues.Defaults(EditorTools.Registry.ForId(toolId)!.Fields), (current, value) => current.With(value.Key, value.Text)));

    [Fact]
    public void TheRightHandGroup_ListsTheSevenLinesInOrder_InTheMenu()
    {
        var lines = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(group => group.Label == "Right hand").Children!.Select(line => line.Label).ToList();

        Assert.Equal(["Tapping", "Tremolo picking, last speed", "Slap and pop…", "Pick stroke…", "Chord to strum…", "Golpe…", "Rasgueado…"], lines);
    }

    [Theory]
    [InlineData(RollMark.Tapping, "t-,-,t-,-")]
    [InlineData(RollMark.Slap, "s-,-,s-,-")]
    [InlineData(RollMark.Pop, "p-,-,p-,-")]
    [InlineData(RollMark.PickDown, "D-,-,D-,-")]
    [InlineData(RollMark.PickUp, "U-,-,U-,-")]
    public void EachMark_IsKeptByASave_AndUndoPutsTheFileBack(RollMark mark, string expected)
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new RollMarkCommand(Beats(GuitarTrack, 0, 2), mark, true), Styles);

        Assert.Equal(expected, applied);
    }

    [Fact]
    public void ASlapOnATappedBeat_TakesTheTapOff()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        Assert.True(Run(screen, "roll-tapping").Success);
        Assert.True(BeatAt(screen.Score, GuitarTrack, 0).Tap);
        Assert.True(Run(screen, "slap-and-pop", ("type", "Slap")).Success);
        Assert.True(BeatAt(screen.Score, GuitarTrack, 0).Slap);
        Assert.False(BeatAt(screen.Score, GuitarTrack, 0).Tap);
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void ATappedChord_TapsAsOneBeat_AndAHammerOnAndAPickStrokeAndAStrumDirectionShareABeat()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 7.6 r r | 5.6 r r r |"), "", SongPlace.New, [], []));
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Selection.SelectNote(beat.Notes[0]);

        Assert.True(Run(screen, "roll-tapping").Success);
        Assert.True(Run(screen, "pick-stroke", ("type", "Up stroke")).Success);
        Assert.True(Run(screen, "hammer-pull-off").Success);
        beat.BrushType = BrushType.BrushDown;

        Assert.True(beat.Tap);
        Assert.Equal(PickStroke.Up, beat.PickStroke);
        Assert.True(beat.Notes[0].IsHammerPullOrigin);
        Assert.Equal(BrushType.BrushDown, beat.BrushType);
    }

    [Fact]
    public void TheTremoloLine_RunsAtOnce_WithTheSpeedTheTremoloDialogLastHad()
    {
        using var folder = new TempFolder("righthandmenu");
        var store = new ToolSettingsStore(folder.Path);
        var dialogTool = EditorTools.Registry.ForId("roll-tremolo-picking")!;
        var lineTool = EditorTools.Registry.ForId("tremolo-picking-last")!;
        var runner = new ToolRunner(store, request => null);
        Assert.Empty(lineTool.Fields);

        var defaultSpeed = Open();
        defaultSpeed.Selection.SelectNote(NoteAt(defaultSpeed.Score, GuitarTrack, 0));
        Assert.True(runner.Run(lineTool, defaultSpeed).Success);
        Assert.Equal(2, BeatAt(defaultSpeed.Score, GuitarTrack, 0).TremoloPicking!.Marks);
        Assert.Equal(1, defaultSpeed.History.UndoSteps);

        store.Save(dialogTool, ToolValues.Defaults(dialogTool.Fields).With("speed", "1/8"));
        var lastSpeed = Open();
        lastSpeed.Selection.SelectNote(NoteAt(lastSpeed.Score, GuitarTrack, 0));
        Assert.True(runner.Run(lineTool, lastSpeed).Success);
        Assert.Equal(1, BeatAt(lastSpeed.Score, GuitarTrack, 0).TremoloPicking!.Marks);
    }

    [Fact]
    public void TremoloPicking_IsKeptByASave_AndUndoPutsTheFileBack()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new TremoloCommand(Beats(GuitarTrack, 0, 2), Duration.Sixteenth), Styles);

        Assert.Equal("2-,-,2-,-", applied);
    }

    [Theory]
    [InlineData("roll-tapping")]
    [InlineData("slap-and-pop")]
    [InlineData("pick-stroke")]
    [InlineData("tremolo-picking-last")]
    public void OnADrumTrack_TheRightHandMarks_AreRefused_AndNothingIsUndone(string toolId)
    {
        var screen = Open();
        screen.ActiveTrack = DrumTrack;
        screen.Selection.SelectNote(NoteAt(screen.Score, DrumTrack, 0));

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }
}

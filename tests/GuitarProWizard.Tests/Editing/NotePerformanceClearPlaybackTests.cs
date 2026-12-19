using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Clear exact playback (SS-ED4-CLEAR-PLAYBACK): timing and velocity of the selected notes go back to the grid values in one undo step, wheel points and keyswitches stay,
/// notes outside the selection keep their values, and a run that changes nothing is refused.
/// </summary>
public class NotePerformanceClearPlaybackTests
{
    private static readonly NotePerformance Values = new(
        Velocity: 90,
        OffsetTicks: -30,
        LengthTicks: 2000,
        PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 4096)],
        Keyswitch: 24);

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));

    private static List<Note> Notes(EditorScreen screen) => [.. screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)];

    private static EditResult Run(EditorScreen screen) => EditorTools.Registry.ForId("clear-playback")!.Run(screen, new ToolValues());

    [Fact]
    public void Clear_PutsTimingAndVelocityBackOnTheGrid_AfterHumanize_AsOneUndoStep()
    {
        var screen = Open();
        var notes = Notes(screen);
        var gridVelocities = notes.Select(NoteFilter.VelocityOf).ToList();
        screen.Selection.SelectNotes(notes);
        var humanize = EditorTools.Registry.ForId("humanize")!;
        Assert.True(humanize.Run(screen, ToolValues.Defaults(humanize.Fields)).Success);
        var humanized = notes.Select(NotePerformances.Get).ToList();
        Assert.Contains(humanized, values => values is not null && (values.OffsetTicks != 0 || values.Velocity is not null));
        int stepsBefore = screen.History.UndoSteps;

        var result = Run(screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal(stepsBefore + 1, screen.History.UndoSteps);
        Assert.All(notes, note => Assert.Null(NotePerformances.Get(note)));
        Assert.Equal(gridVelocities, notes.Select(NoteFilter.VelocityOf).ToList());

        Assert.True(screen.Undo().Success);
        Assert.Equal(humanized, notes.Select(NotePerformances.Get).ToList());
        Assert.True(screen.Redo().Success);
        Assert.All(notes, note => Assert.Null(NotePerformances.Get(note)));
    }

    [Fact]
    public void Clear_KeepsPitchWheelAndKeyswitch_AndLeavesTheNotesThatAreNotSelected()
    {
        var screen = Open();
        var notes = Notes(screen);
        notes.ForEach(note => NotePerformances.Set(note, Values));
        screen.Selection.SelectNotes(notes.Take(2));

        var result = Run(screen);

        Assert.True(result.Success, result.Message);
        var cleared = NotePerformances.Get(notes[0])!;
        Assert.Null(cleared.Velocity);
        Assert.Equal(0, cleared.OffsetTicks);
        Assert.Null(cleared.LengthTicks);
        Assert.Equal(Values.Wheel, cleared.Wheel);
        Assert.Equal(Values.Keyswitch, cleared.Keyswitch);
        Assert.Equal(Values, NotePerformances.Get(notes[2]));

        Assert.True(screen.Undo().Success);
        Assert.Equal(Values, NotePerformances.Get(notes[0]));
    }

    [Fact]
    public void Clear_IsRefused_WhenNothingIsSelected_OrNoSelectedNoteHasValues_AndTheSongIsAsItWas()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var nothing = Run(screen);
        screen.Selection.SelectNotes(Notes(screen));
        var noValues = Run(screen);

        Assert.False(nothing.Success);
        Assert.False(noValues.Success);
        Assert.Contains("no exact playback values", noValues.Message, StringComparison.Ordinal);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TheTool_IsInTheTimingGroup_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId("clear-playback")!;

        Assert.Equal("Clear exact playback", tool.Label);
        Assert.Equal(QuantizeTool.Group, tool.Group);
        Assert.Equal("Timing", tool.Group);
        Assert.Equal("", EditorKeys.ShortcutOf(tool.Action));
    }
}

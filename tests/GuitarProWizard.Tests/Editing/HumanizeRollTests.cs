using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Humanize in the piano roll: a line of the roll's note menu that opens the same window and works on the roll's selected notes, as one undo step.</summary>
public sealed class HumanizeRollTests
{
    private const string Song = "\\title \"Roll\" . :4 0.6 2.6 3.6 5.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectNotes(Notes(screen).Skip(1).Take(2));
        return screen;
    }

    private static List<Note> Notes(EditorScreen screen) => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    [Fact]
    public void Humanize_IsALineOfTheRollsNoteMenu_AndOpensTheSameWindow()
    {
        using var folder = new TempFolder("humanizeroll");
        var screen = Open();
        var asked = new List<EditorTool>();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            asked.Add(request.Tool);
            return request.Values;
        });
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner);

        Assert.Contains(EditorAction.Humanize, RollNoteTools.NoteMenuActions);
        var line = menu.EntryFor(EditorAction.Humanize)!;

        Assert.True(line.Run!().Success);
        Assert.Same(EditorTools.Registry.ForAction(EditorAction.Humanize), asked.Single());
    }

    [Fact]
    public void Humanize_FromTheRollChangesTheSelectedNotesOnly_AsOneUndoStep()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Humanize)!;
        var values = ToolValues.Defaults(tool.Fields).With("velocity", "30").With("starts", "50").With("ends", "50");
        var notes = Notes(screen);

        Assert.True(tool.Run(screen, values).Success);

        Assert.False(NotePerformances.Has(notes[0]));
        Assert.False(NotePerformances.Has(notes[3]));
        Assert.True(NotePerformances.Has(notes[1]) || NotePerformances.Has(notes[2]));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.DoesNotContain(notes, NotePerformances.Has);
    }

    [Fact]
    public void Humanize_WithNothingSelected_SaysSelectNotesFirst_AndChangesNothing()
    {
        var screen = Open();
        screen.Selection.Clear();
        var tool = EditorTools.Registry.ForAction(EditorAction.Humanize)!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.False(result.Success);
        Assert.Equal("Select notes first.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.DoesNotContain(Notes(screen), NotePerformances.Has);
    }
}

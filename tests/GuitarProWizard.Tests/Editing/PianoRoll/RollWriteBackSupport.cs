using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>What the tests of writing changed notes back into the written music share: the roll's model, items by pitch and a text of a bar with its ties.</summary>
internal static class RollWriteBackSupport
{
    public static readonly RollKeyContext Keys = new(0, 0, 0, false, 240, default);

    public static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    public static List<SelectedItem> AllItems(EditorScreen screen) => [.. RollKeyEdits.SelectAll(ModelOf(screen))];

    public static SelectedItem ItemOf(EditorScreen screen, int pitch, int bar = 0) =>
        ModelOf(screen).NotesInBar(bar).First(note => note.Pitch == pitch).Item;

    /// <summary>Applies the edit, checks that one Undo gives the song back exactly, and applies it again.</summary>
    public static void ApplyAndCheckUndo(EditorScreen screen, IEditCommand? command)
    {
        Assert.NotNull(command);
        var before = EditTestHelper.SavedContent(screen.Score);
        var done = screen.Apply(command);
        Assert.True(done.Success, done.Message);
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        screen.Redo();
    }

    /// <summary>The bar's beats as "start+length:pitches" (r = rest, ~ = tied from the note before), notes by pitch.</summary>
    public static string Ties(Score score, int bar = 0)
    {
        var parts = new List<string>();
        double cursor = 0;
        foreach (var beat in score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats)
        {
            var notes = beat.Notes.OrderBy(note => note.RealValue).Select(note => (note.IsTieDestination ? "~" : "") + (int)note.RealValue);
            parts.Add($"{Math.Round(cursor)}+{Math.Round(beat.DisplayDuration)}:{(beat.Notes.Count == 0 ? "r" : string.Join(",", notes))}");
            cursor += beat.DisplayDuration;
        }

        return string.Join(" ", parts);
    }
}

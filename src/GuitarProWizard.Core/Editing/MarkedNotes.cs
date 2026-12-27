using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which piece of a tie stands for a selected tied note: the first (most marks), the last (a hammer-on leaves from there) or the selected one itself (a mark of the whole beat).</summary>
internal enum TiePiece
{
    First,
    Last,
    Selected,
}

/// <summary>The kind of staff a mark can go on.</summary>
internal enum MarkStaff
{
    Any,
    Pitched,
    Stringed,
}

/// <summary>
/// The notes a mark that changes no timing works on: every selected note, whatever its voice, staff or track (the roll's tools that move, cut or retime
/// notes pick from the roll's model instead). Notes on a staff that cannot take the mark are left out and named; when none can, <see cref="Refusal"/> says why.
/// </summary>
internal sealed record MarkedNotes(IReadOnlyList<Note> Notes, string Refusal, string Skipped)
{
    private const string NoStrings = "This track has no strings.";

    public static MarkedNotes Of(EditorScreen screen, TiePiece piece, MarkStaff needs, string drumRefusal = RollMarkTools.DrumRefusal, IReadOnlyList<SelectedItem>? items = null)
    {
        var score = screen.Score;
        var selected = Selection.Atoms(score, items ?? screen.Selection.Items)
            .Where(item => item.NoteKey is not null)
            .Select(item => Selection.NoteByKey(Selection.Find(score, item.Position)!, item.NoteKey!.Value)!)
            .Select(note => PieceOf(note, piece))
            .Distinct()
            .ToList();
        var notes = selected.Where(note => WhyNot(note.Beat.Voice.Bar.Staff, needs) is null).ToList();
        var skipped = new SkipReport();
        var left = selected.Except(notes).Select(note => note.Beat).Distinct().ToList();
        left.ForEach(beat => skipped.Add(beat, WhyNot(beat.Voice.Bar.Staff, needs)!.Value));
        if (notes.Count > 0)
        {
            return new MarkedNotes(notes, "", skipped.Sentence());
        }

        // With no note selected the cursor's staff says why it cannot take the mark.
        var reasons = left.Count > 0
            ? left.Select(beat => WhyNot(beat.Voice.Bar.Staff, needs)).ToList()
            : [WhyNot(screen.Cursor.CurrentStaff, needs)];
        string refusal = reasons.Contains(SkipReason.NoStrings) ? NoStrings
            : reasons.Contains(SkipReason.Drum) ? drumRefusal
            : RollOperationSupport.NoneSelected;
        return new MarkedNotes([], refusal, "");
    }

    /// <summary>The notes as the items a command takes.</summary>
    public static List<SelectedItem> ItemsOf(IEnumerable<Note> notes) =>
        [.. notes.Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note)))];

    /// <summary>Applies the command as one undo step; the notes that were left out are named after it.</summary>
    public EditResult Apply(EditorScreen screen, IEditCommand command)
    {
        var result = screen.Apply(command);
        if (!result.Success || Skipped.Length == 0)
        {
            return result;
        }

        return result with { Message = string.Join(" ", new[] { result.Message, Skipped }.Where(sentence => sentence.Length > 0)) };
    }

    private static Note PieceOf(Note note, TiePiece piece) => piece switch
    {
        TiePiece.First => SkipRules.FirstOfTie(note),
        TiePiece.Last => SkipRules.TieOf(note)[^1],
        _ => note,
    };

    private static SkipReason? WhyNot(Staff staff, MarkStaff needs)
    {
        if (needs == MarkStaff.Any)
        {
            return null;
        }

        if (staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        return needs == MarkStaff.Stringed && !staff.IsStringed ? SkipReason.NoStrings : null;
    }
}

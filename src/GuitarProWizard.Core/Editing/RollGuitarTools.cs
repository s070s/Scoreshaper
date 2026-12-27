using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's guitar and bass operations as score tools (<see cref="EditorTools"/>): change string, move to a string, set a fret, the playing
/// techniques, slides and ties (FR-Q03, Q04, Q09, Q10, Q12, Q13, Q14, Q29, Q30). The string, fret and tie tools work like <see cref="RollNoteTools"/> on the
/// selected notes the roll edits; the technique marks work on every selected note (<see cref="MarkedNotes"/>). Each is one undo step. The rules are in <see cref="RollStrings"/>, <see cref="RollTechniqueCommand"/>
/// and <see cref="RollTies"/>. The track's own fret limit (FR-Q35) is not stored by the Editor, so the song's own highest fret rules.
/// </summary>
public static class RollGuitarTools
{
    private const string StringKey = "string";
    private const string FretKey = "fret";
    private const int DefaultStringNumber = 1;

    /// <summary>The setting of Move to string: the string as Guitar Pro numbers it (1 is the highest string).</summary>
    public static IReadOnlyList<ToolField> StringFields { get; } = [ToolField.Number(StringKey, "String", DefaultStringNumber, 1, Tunings.HighestStringNumber)];

    /// <summary>The setting of Set fret: the fret to put the selected notes on.</summary>
    public static IReadOnlyList<ToolField> FretFields { get; } = [ToolField.Number(FretKey, "Fret", 0, 0, MusicLimits.HighestFret)];

    public static EditResult ChangeStringUp(EditorScreen screen, ToolValues values) => ChangeString(screen, 1);

    public static EditResult ChangeStringDown(EditorScreen screen, ToolValues values) => ChangeString(screen, -1);

    public static EditResult MoveToString(EditorScreen screen, ToolValues values)
    {
        int displayNumber = values.Int(StringKey);
        return RunStringEdit(screen, (model, strings, selection, context) =>
        {
            if (strings is not null && displayNumber > strings.StringCount)
            {
                return RollKeyEdit.Refused($"This track has only {strings.StringCount} strings.");
            }

            // Guitar Pro counts the highest string as 1, alphaTab the lowest.
            int stringNumber = strings is null ? displayNumber : strings.StringCount - displayNumber + 1;
            return RollStrings.MoveToString(model, strings, selection, context, stringNumber);
        });
    }

    public static EditResult SetFret(EditorScreen screen, ToolValues values)
    {
        int fret = values.Int(FretKey);
        return RunStringEdit(screen, (model, strings, selection, context) => RollStrings.SetFret(model, strings, selection, context, fret));
    }

    public static EditResult HammerPullOff(EditorScreen screen, ToolValues values) => Toggle(screen, RollTechnique.HammerOnPullOff);

    public static EditResult PalmMute(EditorScreen screen, ToolValues values) => Toggle(screen, RollTechnique.PalmMute);

    public static EditResult LetRing(EditorScreen screen, ToolValues values) => Toggle(screen, RollTechnique.LetRing);

    public static EditResult DeadNote(EditorScreen screen, ToolValues values) => Toggle(screen, RollTechnique.DeadNote);

    public static EditResult TieToNext(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        // Find a tool can start it on a drum track, where the menu line is greyed out.
        if (RollDrumRows.IsDrumView(screen.Score.Tracks[model.TrackIndex].Staves[model.StaffIndex]))
        {
            return EditResult.Refused("Drum hits do not tie.");
        }

        return Apply(screen, RollTies.TieToNext(screen.Score, model, RollNoteTools.SelectedItems(screen, model)));
    }

    public static EditResult Untie(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        return Apply(screen, RollTies.Untie(screen.Score, model, RollNoteTools.SelectedItems(screen, model)));
    }

    private static EditResult ChangeString(EditorScreen screen, int direction) =>
        RunStringEdit(screen, (model, strings, selection, context) => RollStrings.ChangeString(model, strings, selection, context, direction));

    /// <summary>Turns the technique off when every selected note has it, else on (the roll's menu line is one toggle).</summary>
    private static EditResult Toggle(EditorScreen screen, RollTechnique technique)
    {
        var (marked, notes, isOn) = ChooseToggle(screen, technique, screen.Selection.Items);
        return marked.Refusal.Length > 0
            ? EditResult.Refused(marked.Refusal)
            : marked.Apply(screen, new RollTechniqueCommand(MarkedNotes.ItemsOf(notes), technique, isOn));
    }

    /// <summary>Whether the line of this technique would take it off: the menu then says Remove.</summary>
    public static bool HasAlready(EditorScreen screen, IReadOnlyList<SelectedItem> items, RollTechnique technique)
    {
        var (marked, _, isOn) = ChooseToggle(screen, technique, items);
        return marked.Refusal.Length == 0 && !isOn;
    }

    private static (MarkedNotes Marked, IReadOnlyList<Note> Notes, bool IsOn) ChooseToggle(EditorScreen screen, RollTechnique technique, IReadOnlyList<SelectedItem> items)
    {
        bool isHammerOn = technique == RollTechnique.HammerOnPullOff;
        var marked = MarkedNotes.Of(screen, isHammerOn ? TiePiece.Last : TiePiece.First, MarkStaff.Stringed, items: items);
        var notes = isHammerOn ? NotesWithANextSelectedOneOnTheirString(marked.Notes) : marked.Notes;
        // A note whose next one is too far on never gets a hammer-on, so it does not keep the second press from taking the marks off.
        var takers = notes.Where(note => !isHammerOn || HasOnTie(note, technique) || CanGetHammerOn(note)).ToList();
        bool isOn = takers.Count == 0 || !takers.All(note => HasOnTie(note, technique));
        return (marked, notes, isOn);
    }

    private static bool CanGetHammerOn(Note note)
    {
        var next = Note.NextNoteOnSameLine(note);
        return GuitarProLinks.Keeps(note, next) && !HammerFrets.GoesToSameFret(note, next);
    }

    /// <summary>
    /// Several selected notes in a row on one string link to each other (5h7p5): the last of each run gets no mark, so it is left out and the on/off test
    /// looks at the others only. A string with one selected note keeps it, so that note links to the next note of the song as before.
    /// </summary>
    private static List<Note> NotesWithANextSelectedOneOnTheirString(IReadOnlyList<Note> notes) =>
    [
        .. notes.GroupBy(note => (note.Beat.Voice.Bar.Staff, note.Beat.Voice.Index, note.String)).SelectMany(onOneString =>
        {
            var inTimeOrder = onOneString.OrderBy(note => note.Beat.Voice.Bar.Index).ThenBy(note => note.Beat.Index).ToList();
            return inTimeOrder.Count == 1 ? inTimeOrder : inTimeOrder[..^1];
        }),
    ];

    /// <summary>
    /// A tied note has a mark only when each of its written parts has it, so a half marked one gets it everywhere first. A hammer-on is on one part
    /// only (the last, in old files often the first), so any part counts.
    /// </summary>
    private static bool HasOnTie(Note note, RollTechnique technique) => technique == RollTechnique.HammerOnPullOff
        ? SkipRules.TieOf(note).Any(part => Has(part, technique))
        : SkipRules.TieOf(note).All(part => Has(part, technique));

    private static bool Has(Note note, RollTechnique technique) => technique switch
    {
        RollTechnique.HammerOnPullOff => note.IsHammerPullOrigin,
        RollTechnique.PalmMute => note.IsPalmMute,
        RollTechnique.LetRing => note.IsLetRing,
        _ => note.IsDead,
    };

    private static EditResult Apply(EditorScreen screen, RollInPlaceEdit edit) =>
        edit.Command is { } command ? screen.Apply(command) : EditResult.Refused(edit.Message);

    /// <summary>Builds a string edit of <see cref="RollStrings"/> for the selected notes and applies it as one undo step; its message (a fret cut back) shows with the success.</summary>
    private static EditResult RunStringEdit(
        EditorScreen screen, Func<RollModel, RollStringView?, IReadOnlyCollection<SelectedItem>, RollKeyContext, RollKeyEdit> build)
    {
        var staff = screen.Cursor.CurrentStaff;
        var strings = RollStrings.ViewOf(staff);
        var context = new RollKeyContext(screen.ActiveTrack, screen.Cursor.StaffIndex, screen.Cursor.ActiveVoice, staff.IsPercussion, screen.RollGridChoice.Ticks, screen.RollGridChoice.Tuplet);
        return RollNoteTools.Run(screen, (model, selection) =>
        {
            var edit = build(model, strings, selection, context);
            return new RollOperationResult(edit.Command, edit.Message, edit.Command is null ? "" : edit.Message);
        });
    }
}

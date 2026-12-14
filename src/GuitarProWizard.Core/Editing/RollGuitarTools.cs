using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's guitar and bass operations as score tools (<see cref="EditorTools"/>): change string, move to a string, set a fret, the playing
/// techniques, slides and ties (FR-Q03, Q04, Q09, Q10, Q12, Q13, Q14, Q29, Q30). Like <see cref="RollNoteTools"/> each works on the selected notes of the
/// active track as the roll edits it (staff 0, voice 0) and is one undo step. The rules are in <see cref="RollStrings"/>, <see cref="RollTechniqueCommand"/>
/// and <see cref="RollTies"/>. The track's own fret limit (FR-Q35) is not stored by the Editor, so the song's own highest fret rules.
/// </summary>
public static class RollGuitarTools
{
    private const string StringKey = "string";
    private const string FretKey = "fret";
    private const int DefaultStringNumber = 1;
    private const int MostStrings = 12;
    private const int RollStaff = 0;
    private const int RollVoice = 0;
    private const string NoStrings = "This track has no strings.";

    /// <summary>The setting of Move to string: the string as Guitar Pro numbers it (1 is the highest string).</summary>
    public static IReadOnlyList<ToolField> StringFields { get; } = [ToolField.Number(StringKey, "String", DefaultStringNumber, 1, MostStrings)];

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
        var staff = StaffOf(screen);
        if (staff.IsPercussion)
        {
            return EditResult.Refused(RollMarkTools.DrumRefusal);
        }

        if (!staff.IsStringed)
        {
            return EditResult.Refused(NoStrings);
        }

        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        if (technique == RollTechnique.HammerOnPullOff)
        {
            notes = NotesWithANextSelectedOneOnTheirString(notes);
        }

        bool isOn = !notes.All(note => Has(note, technique));
        return screen.Apply(new RollTechniqueCommand(notes.Select(note => note.Item).ToList(), technique, isOn));
    }

    /// <summary>
    /// Several selected notes in a row on one string link to each other (5h7p5): the last of each run gets no mark, so it is left out and the on/off test
    /// looks at the others only. A string with one selected note keeps it, so that note links to the next note of the song as before.
    /// </summary>
    private static List<RollNote> NotesWithANextSelectedOneOnTheirString(IReadOnlyList<RollNote> notes) =>
    [
        .. notes.GroupBy(note => (note.Voice, note.StringNumber)).SelectMany(onOneString =>
        {
            var inTimeOrder = onOneString.OrderBy(note => note.Start).ToList();
            return inTimeOrder.Count == 1 ? inTimeOrder : inTimeOrder[..^1];
        }),
    ];

    private static bool Has(RollNote note, RollTechnique technique) => technique switch
    {
        RollTechnique.HammerOnPullOff => note.IsHammerPullOrigin,
        RollTechnique.PalmMute => note.IsPalmMute,
        RollTechnique.LetRing => note.IsLetRing,
        _ => note.IsDead,
    };

    private static EditResult Apply(EditorScreen screen, RollInPlaceEdit edit) =>
        edit.Command is { } command ? screen.Apply(command) : EditResult.Refused(edit.Message);

    private static Staff StaffOf(EditorScreen screen) => screen.Score.Tracks[screen.ActiveTrack].Staves[RollStaff];

    /// <summary>Builds a string edit of <see cref="RollStrings"/> for the selected notes and applies it as one undo step; its message (a fret cut back) shows with the success.</summary>
    private static EditResult RunStringEdit(
        EditorScreen screen, Func<RollModel, RollStringView?, IReadOnlyCollection<SelectedItem>, RollKeyContext, RollKeyEdit> build)
    {
        var staff = StaffOf(screen);
        var strings = RollStrings.ViewOf(staff);
        var context = new RollKeyContext(screen.ActiveTrack, RollStaff, RollVoice, staff.IsPercussion, screen.RollGridChoice.Ticks, screen.RollGridChoice.IsTriplet);
        return RollNoteTools.Run(screen, (model, selection) =>
        {
            var edit = build(model, strings, selection, context);
            return new RollOperationResult(edit.Command, edit.Message, edit.Command is null ? "" : edit.Message);
        });
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's drum tools (FR-R08 Fill drum row, FR-R10 Flam, FR-R11 Drum roll) as score tools (<see cref="EditorTools"/>). Like
/// <see cref="RollNoteTools"/> each works on the active track as the roll edits it and is one undo step. Fill adds hits (the new hits are the selection
/// afterwards); Flam and Drum roll are toggles on the selected hits (off when every selected hit has it, else on), as Palm mute is.
/// </summary>
public static class RollDrumTools
{
    private const string DrumKey = "drum";
    private const string EveryKey = "every";
    private const string SelectedRowChoice = "The row of the selected hit";
    private const int DefaultEvery = 2;
    private const string NoHitSelected = "Select a hit first, or choose a drum in the settings.";

    /// <summary>The settings of Fill a drum row: which drum (the row of the selected hit to begin with) and how many grid steps between the hits.</summary>
    public static IReadOnlyList<ToolField> FillFields { get; } =
    [
        ToolField.Choice(DrumKey, "Drum", SelectedRowChoice, [SelectedRowChoice, .. EuclidTool.DrumSounds.Select(drum => drum.Words)]).WithKeys(["selected-row", .. EuclidTool.DrumKeys]),
        ToolField.Number(EveryKey, "Every (grid steps)", DefaultEvery, RollOperations.FewestFillSteps, RollOperations.MostFillSteps),
    ];

    /// <summary>The settings of Drum roll: the speed of the strokes, the same choice as Convert to tremolo.</summary>
    public static IReadOnlyList<ToolField> RollFields => TremoloTool.Fields;

    /// <summary>Fills the drum row every N grid steps, in the time selection or the whole song, as one undo step; the new hits are the selection afterwards.</summary>
    public static EditResult FillDrumRow(EditorScreen screen, ToolValues values)
    {
        int? sound = SoundOf(screen, values);
        if (sound is null)
        {
            return EditResult.Refused(NoHitSelected);
        }

        return RollNoteTools.Run(screen, (model, _) => RollOperations.FillDrumRow(
            screen.Score, model, sound.Value, values.Int(EveryKey), screen.RollGridChoice.Ticks, screen.RollView?.TimeSelection, screen.RollGridChoice.IsTriplet));
    }

    /// <summary>The sentence under the Fill settings: which drum, every how many steps, and where.</summary>
    public static string PreviewFill(EditorScreen screen, ToolValues values)
    {
        int? sound = SoundOf(screen, values);
        if (sound is null)
        {
            return NoHitSelected;
        }

        string where = screen.RollView?.TimeSelection is { IsEmpty: false } ? "in the time selection" : "in the whole song";
        return $"A {RollDrumRows.NameOf(sound.Value).ToLowerInvariant()} hit on every {values.Int(EveryKey)} grid steps {where}.";
    }

    /// <summary>Flam: a grace hit before each selected hit, or taken away when every selected hit has one already.</summary>
    public static EditResult Flam(EditorScreen screen, ToolValues values)
    {
        var notes = SelectedNotes(screen, out string problem);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // A selected grace hit is a flam already; with only those selected the tool takes them away.
        bool isOn = notes.Any(note => note.Beat.GraceType == GraceType.None && !FlamCommand.HasFlam(note.Beat));
        var command = new FlamCommand(Items(screen), isOn);
        var result = screen.Apply(command);
        if (!result.Success)
        {
            return result;
        }

        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, command.Placed, SelectionCombine.Add);
        return result;
    }

    /// <summary>Drum roll: the selected hits get a roll at the chosen speed, or lose it when every selected hit has one.</summary>
    public static EditResult DrumRoll(EditorScreen screen, ToolValues values)
    {
        var notes = SelectedNotes(screen, out string problem);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool isOn = notes.Any(note => note.Beat.TremoloPicking is null);
        return screen.Apply(new DrumRollCommand(Items(screen), TremoloTool.Read(values), isOn));
    }

    /// <summary>Hi-hat state: each selected hi-hat hit goes to the next state (closed, half open, open, closed).</summary>
    public static EditResult HiHatState(EditorScreen screen, ToolValues values)
    {
        var notes = SelectedNotes(screen, out string problem);
        return problem.Length > 0 ? EditResult.Refused(problem) : ApplyKeepingSelection(screen, new HiHatStateCommand(Items(screen)), notes);
    }

    /// <summary>Rim shot: the selected snare hits become rim shots, or plain snare hits again when every selected snare hit is a rim shot.</summary>
    public static EditResult RimShot(EditorScreen screen, ToolValues values)
    {
        var notes = SelectedNotes(screen, out string problem);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool isOn = notes.Any(note => RimShots.IsSnareHit(note) && !RimShots.IsRimShotHit(note));
        return ApplyKeepingSelection(screen, new RimShotCommand(Items(screen), isOn), notes);
    }

    /// <summary>
    /// Applies a command that points hits at another drum of the list. A selected note is named by its drum (<see cref="Selection.NoteKey"/>), so the notes
    /// that were selected one by one are selected again under their new drum; a selection of whole beats stays as it is.
    /// </summary>
    private static EditResult ApplyKeepingSelection(EditorScreen screen, IEditCommand command, List<Note> notes)
    {
        bool hasSingleNotes = screen.Selection.Items.Any(item => item.NoteKey is not null);
        var result = screen.Apply(command);
        if (!result.Success || !hasSingleNotes)
        {
            return result;
        }

        var again = notes.Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))).ToList();
        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, again, SelectionCombine.Add);
        return result;
    }

    private static List<SelectedItem> Items(EditorScreen screen) => RollNoteTools.SelectedItems(screen, RollNoteTools.ModelOf(screen));

    private static List<Note> SelectedNotes(EditorScreen screen, out string problem)
    {
        var items = Items(screen);
        if (items.Count == 0)
        {
            problem = RollOperationSupport.NoneSelected;
            return [];
        }

        problem = VelocityNotes.Collect(screen.Score, items, out var notes);
        return notes;
    }

    /// <summary>The drum Fill works on: the one the settings name, or the row of the first selected hit.</summary>
    private static int? SoundOf(EditorScreen screen, ToolValues values)
    {
        string chosen = values.Text(DrumKey);
        if (chosen != SelectedRowChoice)
        {
            return Array.Find(EuclidTool.DrumSounds, drum => drum.Words == chosen).Sound;
        }

        var model = RollNoteTools.ModelOf(screen);
        var selected = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        return selected.Count == 0 ? null : selected[0].Pitch;
    }
}

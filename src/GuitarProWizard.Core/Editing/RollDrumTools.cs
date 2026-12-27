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
        // The window lists the drums of the song's kit (SongChoices); these words are what a saved choice is read with.
        ToolField.Choice(DrumKey, "Drum", SelectedRowChoice, [SelectedRowChoice, .. EuclidTool.DrumSounds.Select(drum => drum.Words)]).WithKeys(["selected-row", .. EuclidTool.DrumKeys])
            with { ChoicesFromSong = true },
        ToolField.Number(EveryKey, "Every (grid steps)", DefaultEvery, RollOperations.FewestFillSteps, RollOperations.MostFillSteps),
    ];

    /// <summary>The drums Fill a drum row offers: those of the kit on the cursor's drum track, two of one name told apart by their number.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> SongChoices(EditorScreen screen)
    {
        var pieces = DrumKit.PiecesOf(StaffOf(screen));
        var choices = new Dictionary<string, IReadOnlyList<string>>();
        if (pieces.Count > 0)
        {
            choices[DrumKey] = [SelectedRowChoice, .. DrumKit.ChoiceWords(pieces)];
        }

        return choices;
    }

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
            screen.Score, model, sound.Value, values.Int(EveryKey), screen.RollGridChoice.Ticks, screen.RollView?.TimeSelection, screen.RollGridChoice.Tuplet));
    }

    /// <summary>The sentence under the Fill settings: which drum, every how many steps, and where.</summary>
    public static string PreviewFill(EditorScreen screen, ToolValues values)
    {
        int? sound = SoundOf(screen, values);
        if (sound is null)
        {
            return NoHitSelected;
        }

        var range = screen.RollView?.TimeSelection is { IsEmpty: false } selected ? selected.Normalized() : null;
        if (range is not null && HasNoFillStep(screen, values.Int(EveryKey), range))
        {
            return RollOperations.NoStepToFill;
        }

        string where = range is not null ? "in the time selection" : "in the whole song";
        string hit = RollOperationSupport.WithArticle(DrumKit.NameOf(StaffOf(screen), sound.Value).ToLowerInvariant());
        return $"{char.ToUpperInvariant(hit[0])}{hit[1..]} hit on {RollOperations.EveryGridSteps(values.Int(EveryKey))} {where}.";
    }

    // A number or a grid that the run refuses has its own sentence there, so the preview does not ask about steps then.
    private static bool HasNoFillStep(EditorScreen screen, int everySteps, RollTimeRange range)
    {
        var grid = screen.RollGridChoice;
        if (everySteps < RollOperations.FewestFillSteps || grid.Ticks <= 0)
        {
            return false;
        }

        return !RollOperations.HasFillStepIn(RollTimeMap.From(screen.Score), everySteps, grid.Tuplet.ExactStepTicks(grid.Ticks), range);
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
        bool isOn = notes.Any(note => note.Beat.GraceType == GraceType.None && !FlamCommand.HasFlam(note));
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

    /// <summary>Drum roll: the selected hits get a roll at the chosen speed, or lose it when every hit that can take that speed has it already.</summary>
    public static EditResult DrumRoll(EditorScreen screen, ToolValues values)
    {
        var notes = SelectedNotes(screen, out string problem);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var speed = TremoloTool.Read(values);
        return screen.Apply(new DrumRollCommand(Items(screen), speed, IsRollSwitchedOn(notes, speed)));
    }

    /// <summary>The sentence under the Drum roll settings: how many hits get a roll at this speed, or lose theirs.</summary>
    public static string PreviewDrumRoll(EditorScreen screen, ToolValues values)
    {
        var notes = SelectedNotes(screen, out string problem);
        if (problem.Length > 0)
        {
            return problem;
        }

        var speed = TremoloTool.Read(values);
        var drumBeats = notes.Select(note => note.Beat).Distinct().Where(beat => beat.Voice.Bar.Staff.IsPercussion).ToList();
        if (!IsRollSwitchedOn(notes, speed))
        {
            int losing = drumBeats.Count(beat => beat.TremoloPicking is not null);
            return losing == 1 ? "1 hit loses its roll." : $"{losing} hits lose their roll.";
        }

        int getting = drumBeats.Count(beat => CanRoll(beat, speed));
        string count = getting switch
        {
            0 => $"No selected hit is long enough for a roll of 1/{(int)speed}.",
            1 => $"1 hit gets a roll of 1/{(int)speed}.",
            _ => $"{getting} hits get a roll of 1/{(int)speed}.",
        };
        string others = UnchosenNotes.RollSentence(RollingToo(drumBeats, notes, speed));
        return others.Length == 0 ? count : $"{count} {others}";
    }

    /// <summary>The hits that were not chosen on the beats that get a new roll or a new speed.</summary>
    private static List<Note> RollingToo(List<Beat> drumBeats, List<Note> chosen, Duration speed)
    {
        var changing = drumBeats.Where(beat => CanRoll(beat, speed) && beat.TremoloPicking?.Marks != TremoloCommand.MarksFor(beat, speed));
        return changing.SelectMany(beat => UnchosenNotes.Of(beat, chosen)).ToList();
    }

    /// <summary>Off only when some selected hit can take this speed and all that can have it already; else the roll goes on (or changes its speed).</summary>
    private static bool IsRollSwitchedOn(List<Note> notes, Duration speed)
    {
        var able = notes.Select(note => note.Beat).Distinct().Where(beat => CanRoll(beat, speed)).ToList();
        return able.Count == 0 || able.Any(beat => beat.TremoloPicking?.Marks != TremoloCommand.MarksFor(beat, speed));
    }

    private static bool CanRoll(Beat beat, Duration speed) =>
        beat.Voice.Bar.Staff.IsPercussion && beat.GraceType == GraceType.None && TremoloCommand.MarksFor(beat, speed) is not null;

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
            return SoundOfWords(StaffOf(screen), chosen);
        }

        var model = RollNoteTools.ModelOf(screen);
        var selected = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        return selected.Count == 0 ? null : selected[0].Pitch;
    }

    /// <summary>The drum behind the words of a choice: by its place in the kit's list, else (a saved word of the common kit) by that word.</summary>
    private static int? SoundOfWords(Staff staff, string words)
    {
        var pieces = DrumKit.PiecesOf(staff);
        var listed = DrumKit.ChoiceWords(pieces).ToList();
        int place = listed.IndexOf(words);
        return place >= 0 ? pieces[place].Sound : EuclidTool.DrumSounds.Where(drum => drum.Words == words).Select(drum => (int?)drum.Sound).FirstOrDefault();
    }

    private static Staff StaffOf(EditorScreen screen) => screen.Score.Tracks[screen.ActiveTrack].Staves[screen.Cursor.StaffIndex];
}

using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's note operations as score tools (<see cref="EditorTools"/>), so the menus, Find a tool, Repeat last tool and the key list cover them.
/// Each tool builds the roll's model of the active track (staff 0, voice 0 as the roll edits it) for the selected notes, lets the builder in
/// <see cref="RollOperations"/> make one <see cref="RollChangeCommand"/> (one undo step) or say why not, and applies it. A selected whole beat stands
/// for each note of that beat, as in the roll. After a change the changed or new notes are the selection (D-after). A refusal is the builder's sentence
/// ("Select notes first" with nothing selected, D-none); notes the builder left (tuplets, grace notes) are named in the message of a success (D-skip).
/// </summary>
public static class RollNoteTools
{
    public const string TimingGroup = "Roll rhythm";
    public const string PitchGroup = "Pitch";
    public const string EditGroup = "Edit";
    public const string SelectionGroup = "Selection";
    public const string TechniqueGroup = "Guitar techniques";
    public const string CurveGroup = BendTool.Group;

    /// <summary>
    /// The groups of the Tools menu that the note menu shows as submenus of their own, in this order; the note tools of any other group are lines of the
    /// note menu itself.
    /// </summary>
    public static readonly IReadOnlyList<string> NoteMenuSubmenuGroups = [TimingGroup, PitchGroup, CurveGroup];

    /// <summary>The guitar tools in the order the note menu's "Guitar" submenu lists them (it shows only on a track with strings; Accent and Staccato work on any track and stay lines of the note menu).</summary>
    public static readonly IReadOnlyList<EditorAction> GuitarMenuActions =
    [
        EditorAction.ChangeStringUp, EditorAction.ChangeStringDown, EditorAction.MoveToString, EditorAction.SetFret,
        EditorAction.HammerPullOff, EditorAction.PalmMute, EditorAction.LetRing, EditorAction.DeadNote,
        EditorAction.NaturalHarmonic, EditorAction.OtherHarmonics, EditorAction.RollTapping, EditorAction.RollTremoloPicking, EditorAction.RollTrill,
        EditorAction.PickStroke, EditorAction.SlapAndPop,
        EditorAction.RollSlide, EditorAction.TieToNext, EditorAction.Untie,
    ];

    /// <summary>The roll's note tools that the note menu lists as lines of their own, as well as in the Tools submenu (the guitar tools are in <see cref="GuitarMenuActions"/>).</summary>
    public static readonly IReadOnlyList<EditorAction> NoteMenuActions =
    [
        EditorAction.DuplicateAfter, EditorAction.JoinRollNotes, EditorAction.SetPitch, EditorAction.SetLength, EditorAction.SplitAtGrid,
        EditorAction.Legato, EditorAction.ShortenOverlaps, EditorAction.RemoveDuplicates, EditorAction.SelectUnderneath,
        EditorAction.SetVelocity, EditorAction.IncreaseVelocity, EditorAction.DecreaseVelocity, EditorAction.VelocityBy, EditorAction.Humanize, EditorAction.BuildChord, EditorAction.ChordProgression, EditorAction.Harmonize,
        EditorAction.DuplicateBefore, EditorAction.DuplicateIntoTimeSelection, EditorAction.FlipUpsideDown, EditorAction.FlipBackToFront,
        EditorAction.StretchToTempo, EditorAction.ExactTimingNudge, EditorAction.FixedLengthPercent, EditorAction.RollShortenBy, EditorAction.RollLengthenBy,
        EditorAction.ChopNotes, EditorAction.GrooveAndSwing, EditorAction.AddGraceNote,
        EditorAction.RemoveBends, EditorAction.BentToPlain, EditorAction.CopyCurve, EditorAction.RampNote, EditorAction.ApplyBendPreset,
        EditorAction.TensionCurve, EditorAction.VibratoQuick, EditorAction.VibratoSettings, EditorAction.DeleteVibrato,
        EditorAction.RollAccent, EditorAction.RollStaccato, EditorAction.ShowOnlyTechnique,
        EditorAction.HearStampChord, EditorAction.ArpeggioLast, EditorAction.RecordWhilePlaying,
    ];

    private const int RollStaff = 0;
    private const int RollVoice = 0;
    private const string PitchKey = "pitch";
    private const string LengthKey = "length";
    private const string DefaultPitch = "C4";
    private const string GridStepChoice = "The grid step";
    private const string PitchNotUnderstood = "Type a note name such as C4 or F#3.";
    private const string ChordKey = "chord";
    private const string InversionKey = "inversion";
    private const string VoicingKey = "voicing";
    private const string NothingUnderneath = "No other note lies under this one.";

    private static readonly string[] LengthChoices = [GridStepChoice, .. RollGrid.Steps.Select(step => step.Name)];

    /// <summary>The settings of Set pitch: the pitch as a note name (middle C is C4).</summary>
    public static IReadOnlyList<ToolField> PitchFields { get; } = [ToolField.Pitch(PitchKey, "Pitch", DefaultPitch)];

    /// <summary>The settings of Stamp: build a chord on a selected note (FR-B22): the chord type, its inversion and its voicing.</summary>
    public static IReadOnlyList<ToolField> ChordFields { get; } =
    [
        ToolField.Choice(ChordKey, "Chord", RollChordStamp.DefaultType.Name, RollStampChoices.AllTypes.Select(type => type.Name).ToArray()).NamesAreData(),
        ToolField.Choice(InversionKey, "Inversion", RollStampChoices.InversionNames[0], RollStampChoices.InversionNames.ToArray()).NamesAreData(),
        ToolField.Choice(VoicingKey, "Voicing", RollStampChoices.NameOf(ChordVoicing.GuitarShape), RollStampChoices.Voicings.Select(entry => entry.Name).ToArray()).NamesAreData(),
    ];

    /// <summary>The settings of Set length: the roll's grid step, or one of the grid steps by name.</summary>
    public static IReadOnlyList<ToolField> LengthFields { get; } = [ToolField.Choice(LengthKey, "Length", GridStepChoice, LengthChoices).WithKeysThenNames("grid-step")];

    public static EditResult DuplicateAfter(EditorScreen screen, ToolValues values) =>
        Run(screen, (model, selection) => RollOperations.DuplicateAfter(screen.Score, model, selection, screen.RollGridChoice.Ticks, screen.RollGridChoice.IsTriplet));

    public static EditResult Join(EditorScreen screen, ToolValues values) =>
        Run(screen, (model, selection) => RollOperations.Join(screen.Score, model, selection));

    public static EditResult SplitAtGrid(EditorScreen screen, ToolValues values) =>
        Run(screen, (model, selection) => RollOperations.SplitAtGrid(screen.Score, model, selection, screen.RollGridChoice.Ticks, screen.RollGridChoice.IsTriplet));

    public static EditResult Legato(EditorScreen screen, ToolValues values) =>
        Run(screen, (model, selection) => RollOperations.Legato(screen.Score, model, selection));

    public static EditResult ShortenOverlaps(EditorScreen screen, ToolValues values) =>
        Run(screen, (model, selection) => RollOperations.ShortenOverlaps(screen.Score, model, selection));

    public static EditResult RemoveDuplicates(EditorScreen screen, ToolValues values) =>
        Run(screen, (model, selection) => RollOperations.RemoveDuplicates(screen.Score, model, selection));

    public static EditResult SetLength(EditorScreen screen, ToolValues values)
    {
        var step = LengthStep(screen, values);
        return Run(screen, (model, selection) => RollOperations.SetLength(screen.Score, model, selection, step.Ticks, step.IsTriplet));
    }

    public static EditResult SetPitch(EditorScreen screen, ToolValues values)
    {
        if (!NoteNames.TryParse(values.Text(PitchKey), out int pitch))
        {
            return EditResult.Refused(PitchNotUnderstood);
        }

        return Run(screen, (model, selection) => RollOperations.SetPitch(screen.Score, model, selection, pitch));
    }

    /// <summary>Stamp: build a chord on a selected note (FR-B22): each selected note becomes the root of the chosen chord.</summary>
    public static EditResult BuildChord(EditorScreen screen, ToolValues values)
    {
        var type = RollStampChoices.TypeNamed(values.Text(ChordKey));
        int inversion = RollStampChoices.InversionNamed(values.Text(InversionKey));
        var voicing = RollStampChoices.VoicingNamed(values.Text(VoicingKey));
        return Run(screen, (model, selection) =>
            RollChordStamp.BuildChordOn(screen.Score, model, selection, type, inversion, voicing, screen.RollGridChoice.Ticks, screen.RollGridChoice.IsTriplet));
    }

    /// <summary>The sentence under the chord settings: how many notes become the root of which chord.</summary>
    public static string PreviewChord(EditorScreen screen, ToolValues values)
    {
        int count = SelectedNoteCount(screen);
        return count == 0 ? RollOperationSupport.NoneSelected : $"{RollOperationSupport.Plural(count, "note", "becomes", "become")} the root of {RollOperationSupport.WithArticle(values.Text(ChordKey))} chord.";
    }

    /// <summary>Select note underneath (FR-C16): the next note down a stack of notes on top of each other becomes the selection. Only the selection changes.</summary>
    public static EditResult SelectUnderneath(EditorScreen screen, ToolValues values)
    {
        var model = ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        var underneath = RollOperations.NoteUnderneath(model, notes[0].Item);
        if (underneath is null)
        {
            return EditResult.Refused(NothingUnderneath);
        }

        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, [underneath], SelectionCombine.Add);
        return EditResult.Done([]);
    }

    /// <summary>The sentence under the Set pitch settings: how many notes get which pitch.</summary>
    public static string PreviewPitch(EditorScreen screen, ToolValues values)
    {
        if (!NoteNames.TryParse(values.Text(PitchKey), out int pitch))
        {
            return PitchNotUnderstood;
        }

        int count = SelectedNoteCount(screen);
        return count == 0 ? RollOperationSupport.NoneSelected : $"{RollOperationSupport.Plural(count, "note", "gets", "get")} the pitch {NoteNames.ToName(pitch)}.";
    }

    /// <summary>The sentence under the Set length settings: how many notes get which length.</summary>
    public static string PreviewLength(EditorScreen screen, ToolValues values)
    {
        int count = SelectedNoteCount(screen);
        string length = values.Text(LengthKey) == GridStepChoice ? $"the grid step ({screen.RollGridChoice.Name})" : values.Text(LengthKey);
        return count == 0 ? RollOperationSupport.NoneSelected : $"{RollOperationSupport.Plural(count, "note", "gets", "get")} the length {length}.";
    }

    internal static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, screen.ActiveTrack, RollStaff, RollVoice);

    private static RollGridStep LengthStep(EditorScreen screen, ToolValues values) =>
        RollGrid.Steps.FirstOrDefault(candidate => candidate.Name == values.Text(LengthKey)) ?? screen.RollGridChoice;

    internal static int SelectedNoteCount(EditorScreen screen)
    {
        var model = ModelOf(screen);
        return RollOperationSupport.SelectedNotes(screen.Score, model, SelectedItems(screen, model)).Count;
    }

    /// <summary>The selection with each whole beat of the roll's staff replaced by its notes; notes of other tracks stay and are ignored by the builders.</summary>
    internal static List<SelectedItem> SelectedItems(EditorScreen screen, RollModel model)
    {
        var items = new List<SelectedItem>();
        foreach (var item in screen.Selection.Items)
        {
            var position = item.Position;
            bool isWholeBeatOfRoll = item.NoteKey is null && position.Track == model.TrackIndex && position.Staff == model.StaffIndex
                && position.Bar >= 0 && position.Bar < model.Time.BarCount;
            if (!isWholeBeatOfRoll)
            {
                items.Add(item);
                continue;
            }

            items.AddRange(model.NotesInBar(position.Bar).Where(note => note.Position == position).Select(note => note.Item));
        }

        return items;
    }

    /// <summary>Builds the change for the selected notes and applies it as one undo step; the new or changed notes become the selection.</summary>
    internal static EditResult Run(EditorScreen screen, Func<RollModel, IReadOnlyCollection<SelectedItem>, RollOperationResult> build)
    {
        var model = ModelOf(screen);
        var made = build(model, SelectedItems(screen, model));
        if (made.Command is not { } command)
        {
            return EditResult.Refused(made.Refusal);
        }

        var result = screen.Apply(command);
        if (!result.Success)
        {
            return result;
        }

        if (command.Placed.Count > 0)
        {
            screen.Selection.Clear();
            screen.Selection.Combine(screen.Score, command.Placed, SelectionCombine.Add);
        }

        // The sentence of a success: what was left (D-skip), then the techniques the change dropped (FR-Q33, BR-GB46).
        string message = string.Join(" ", new[] { made.Skipped, command.Notice }.Where(sentence => sentence.Length > 0));
        return message.Length > 0 ? result with { Message = message } : result;
    }
}

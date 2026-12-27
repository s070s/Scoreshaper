using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's pitch-curve commands as score tools (<see cref="EditorTools"/>), so the menus, Find a tool, Repeat last tool and the key list cover them:
/// remove bends, turn a bent note into a plain one, copy and paste a curve, ramp into or out of a note, apply a saved bend preset, the tension curve between two
/// notes, and vibrato (quick key, settings, delete). The tension curve works like <see cref="RollNoteTools"/> on the notes the roll edits (it joins two of them);
/// the others change no timing and work on every selected note (<see cref="MarkedNotes"/>). Each is one undo step, and says "Select notes first" with nothing selected. All of them are refused on a drum staff, which has no pitch curve.
/// The commands are in <see cref="RollCurveCommand"/>, <see cref="RollCurveClearCommand"/> and <see cref="RollTension"/>.
/// </summary>
public static class RollCurveTools
{
    /// <summary>The id of the tool whose saved settings the vibrato quick key uses.</summary>
    public const string VibratoSettingsId = "vibrato-settings";

    /// <summary>Said under the Ramp note window: the pitch wheel only goes below the note, which a Guitar Pro save cannot hold (<see cref="NotePerformanceRounding"/>).</summary>
    public const string CurveBelowNoteSentence = "A curve that only goes below the note (a ramp, a slide down) is kept by a .mid save; a .gp save drops it.";

    private const string WhereKey = "where";
    private const string ShapeKey = "shape";
    private const string ActionKey = "action";
    private const string PresetKey = "presetName";
    private const string DepthKey = "depth";
    private const string SpeedKey = "speed";
    private const string FadeKey = "fade";

    private const string StartChoice = "Start of the note";
    private const string EndChoice = "End of the note";
    private const string StraightChoice = "Straight";
    private const string SlowStartChoice = "Slow start";
    private const string FastStartChoice = "Fast start";
    private const string CopyChoice = "Copy the curve of the selected note";
    private const string PasteChoice = "Paste the curve onto the selected notes";
    private const string NoFadeChoice = "No fade";
    private const string FadeInChoice = "Fade in";
    private const string FadeOutChoice = "Fade out";

    private static readonly (string Words, int Cents)[] Depths =
    [
        ("Eighth tone", 25),
        ("Quarter tone", 50),
        ("Semitone", 100),
        ("Whole tone", 200),
    ];

    private static readonly (string Words, BendShape Shape)[] VibratoShapes =
    [
        ("Sine", BendShape.Sine),
        ("Triangle", BendShape.Triangle),
        ("Square", BendShape.Square),
        ("Saw", BendShape.Saw),
    ];

    /// <summary>The settings of Ramp note (FR-F17): which end of the note, and the shape of the glide.</summary>
    public static IReadOnlyList<ToolField> RampFields { get; } =
    [
        ToolField.Choice(WhereKey, "Where", StartChoice, StartChoice, EndChoice).WithKeys("start", "end"),
        ToolField.Choice(ShapeKey, "Shape", StraightChoice, StraightChoice, SlowStartChoice, FastStartChoice).WithKeys("straight", "slow-start", "fast-start"),
    ];

    /// <summary>The setting of Copy curve (FR-F15): copy the curve of one note, or paste it onto the selected notes.</summary>
    public static IReadOnlyList<ToolField> CopyPasteFields { get; } = [ToolField.Choice(ActionKey, "What to do", CopyChoice, CopyChoice, PasteChoice).WithKeys("copy", "paste")];

    /// <summary>The setting of Bend preset (FR-F19): the name of a preset saved with the Bend and vibrato tool.</summary>
    public static IReadOnlyList<ToolField> PresetFields { get; } = [ToolField.LiveChoice(PresetKey, "Preset name", () => BendTool.Store.Names)];

    /// <summary>The settings of the vibrato (FR-G03): shape, depth, speed and fade. The defaults are a sine, a quarter tone and 4 swings in a beat.</summary>
    public static IReadOnlyList<ToolField> VibratoFields { get; } =
    [
        ToolField.Choice(ShapeKey, "Shape", VibratoShapes[0].Words, [.. VibratoShapes.Select(entry => entry.Words)]).WithKeys("sine", "triangle", "square", "saw"),
        ToolField.Choice(DepthKey, "Depth", Depths[1].Words, [.. Depths.Select(entry => entry.Words)]).WithKeys("eighth-tone", "quarter-tone", "semitone", "whole-tone"),
        ToolField.Number(SpeedKey, "Speed", RollVibratoSettings.Default.CyclesPerBeat, RollVibratoSettings.FewestCyclesPerBeat, RollVibratoSettings.MostCyclesPerBeat).Explained("How many swings fit in a beat."),
        ToolField.Choice(FadeKey, "Fade", NoFadeChoice, NoFadeChoice, FadeInChoice, FadeOutChoice).WithKeys("none", "in", "out"),
    ];

    public static EditResult RemoveBends(EditorScreen screen, ToolValues values) =>
        Apply(screen, items => new RollCurveClearCommand(items, RollCurveClear.Bends));

    public static EditResult BentToPlain(EditorScreen screen, ToolValues values) =>
        Apply(screen, items => new RollCurveClearCommand(items, RollCurveClear.All));

    public static EditResult DeleteVibrato(EditorScreen screen, ToolValues values) =>
        Apply(screen, items => new RollCurveClearCommand(items, RollCurveClear.Vibrato));

    public static EditResult RampNote(EditorScreen screen, ToolValues values)
    {
        var end = values.Text(WhereKey) == EndChoice ? RollRampEnd.End : RollRampEnd.Start;
        return Apply(screen, items => new RollCurveRampCommand(items, end, ShapeOf(values), RollBendLimits.OfActiveTrack(screen)));
    }

    /// <summary>Bend preset: the preset saved under the typed name goes on the selected notes.</summary>
    public static EditResult ApplyPreset(EditorScreen screen, ToolValues values)
    {
        string name = values.Text(PresetKey);
        if (BendTool.Store.Find(name) is not { } preset)
        {
            return EditResult.Refused(NoPresetSentence(name));
        }

        return Apply(screen, items => new RollBendPresetCommand(items, preset, RollBendLimits.OfActiveTrack(screen)));
    }

    /// <summary>Why Bend preset refuses a name that no preset is saved under; the line under its setting says the same.</summary>
    private static string NoPresetSentence(string name) => name.Trim().Length == 0 ? "Choose a saved bend preset." : $"There is no saved preset called {name.Trim()}.";

    /// <summary>Vibrato settings and the vibrato quick key: the selected notes get the vibrato of the settings.</summary>
    public static EditResult Vibrato(EditorScreen screen, ToolValues values) =>
        Apply(screen, items => new RollVibratoCommand(items, VibratoOf(values), RollBendLimits.OfActiveTrack(screen)));

    public static EditResult CopyOrPasteCurve(EditorScreen screen, ToolValues values) =>
        values.Text(ActionKey) == PasteChoice ? PasteCurve(screen) : CopyCurve(screen);

    /// <summary>The tension curve between two neighbouring notes: they become one sliding note, which is the selection afterwards.</summary>
    public static EditResult TensionCurve(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var made = RollTension.Make(screen.Score, model, RollNoteTools.SelectedItems(screen, model), RollBendLimits.OfActiveTrack(screen));
        if (made.Command is not { } command)
        {
            return EditResult.Refused(made.Refusal);
        }

        var result = screen.Apply(command);
        if (result.Success && command.Placed.Count > 0)
        {
            screen.Selection.Clear();
            screen.Selection.Combine(screen.Score, command.Placed, SelectionCombine.Add);
        }

        return result;
    }

    /// <summary>The sentence under the Ramp settings: how many notes get a glide at which end.</summary>
    public static string PreviewRamp(EditorScreen screen, ToolValues values)
    {
        int count = SelectedCount(screen);
        string where = values.Text(WhereKey) == EndChoice ? "out of the note" : "into the note";
        return count == 0 ? RollOperationSupport.NoneSelected : $"{RollOperationSupport.Plural(count, "note", "gets", "get")} a {Hyphenated(values.Text(ShapeKey))} glide {where}. {CurveBelowNoteSentence}";
    }

    /// <summary>The words of a choice as one adjective: "Slow start" is "slow-start".</summary>
    private static string Hyphenated(string words) => words.ToLowerInvariant().Replace(' ', '-');

    /// <summary>The sentence under the Copy and paste settings: what copying or pasting does with the selection.</summary>
    public static string PreviewCopyPaste(EditorScreen screen, ToolValues values)
    {
        bool isPaste = values.Text(ActionKey) == PasteChoice;
        string refusal = CopyPasteRefusal(screen, isPaste);
        if (refusal.Length > 0)
        {
            return refusal;
        }

        if (!isPaste)
        {
            return "The curve of this note is copied.";
        }

        int count = SelectedCount(screen);
        string problem = RollCurveClipboard.Held is { } copied ? RollCurvePasteCommand.LimitProblem(copied, RollBendLimits.OfActiveTrack(screen)) : "";
        return problem.Length > 0 ? problem : $"{RollOperationSupport.Plural(count, "note", "gets", "get")} the copied curve.";
    }

    /// <summary>The sentence under the preset name: how many notes get it, and the saved presets.</summary>
    public static string PreviewPreset(EditorScreen screen, ToolValues values)
    {
        string presets = BendTool.Store.Names.Count == 0 ? "No bend preset is saved yet." : $"Saved presets: {string.Join(", ", BendTool.Store.Names)}.";
        int count = SelectedCount(screen);
        if (BendTool.Store.Find(values.Text(PresetKey)) is not { } chosen)
        {
            return $"{NoPresetSentence(values.Text(PresetKey))} {presets}";
        }

        string problem = RollBendPresetCommand.LimitProblem(chosen, RollBendLimits.OfActiveTrack(screen));
        if (count > 0 && problem.Length > 0)
        {
            return problem;
        }

        return count == 0 ? $"{RollOperationSupport.NoneSelected} {presets}" : $"{RollOperationSupport.Plural(count, "note", "gets", "get")} the preset. {presets}";
    }

    /// <summary>The sentence under the Vibrato settings: how many notes get which vibrato.</summary>
    public static string PreviewVibrato(EditorScreen screen, ToolValues values)
    {
        var settings = VibratoOf(values);
        int count = SelectedCount(screen);
        return count == 0
            ? RollOperationSupport.NoneSelected
            : $"{RollOperationSupport.Plural(count, "note", "gets", "get")} {Counts.WithArticle(Hyphenated(values.Text(DepthKey)))} {values.Text(ShapeKey).ToLowerInvariant()} vibrato, {settings.CyclesPerBeat} {(settings.CyclesPerBeat == 1 ? "swing" : "swings")} in a beat.{CapSentence(settings, RollBendLimits.OfActiveTrack(screen))}";
    }

    /// <summary>The sentence that says the swing is cut by the track's bend limit (a swing goes as far down as up), or "" when the limit does not reach it.</summary>
    private static string CapSentence(RollVibratoSettings settings, RollCurveLimit limit)
    {
        int mostCents = Math.Min(limit.UpSemitones, limit.DownSemitones) * BendSettings.CentsPerSemitone;
        return settings.DepthCents > mostCents ? $" The swing is cut at the bend limit of this track ({RollCurves.Semitones(limit.UpSemitones)} up, {RollCurves.Semitones(limit.DownSemitones)} down)." : "";
    }

    /// <summary>Why Copy or Paste cannot run ("" when it can): the sentence under the settings and the run ask the same.</summary>
    private static string CopyPasteRefusal(EditorScreen screen, bool isPaste)
    {
        if (isPaste && RollCurveClipboard.Held is null)
        {
            return "Copy the curve of a note first.";
        }

        var marked = Pick(screen);
        if (marked.Refusal.Length > 0 || isPaste)
        {
            return marked.Refusal;
        }

        string problem = VelocityNotes.Collect(screen.Score, MarkedNotes.ItemsOf(marked.Notes), out var notes);
        if (problem.Length > 0)
        {
            return problem;
        }

        if (notes.Count != 1)
        {
            return "Select one note to copy its curve.";
        }

        if (RollCurves.Of(notes[0]) is not null)
        {
            return "";
        }

        return notes[0].Beat.Voice.Bar.Staff.IsPercussion ? RollCurveCommand.DrumRefusal : "That note has no pitch curve to copy.";
    }

    private static EditResult CopyCurve(EditorScreen screen)
    {
        string refusal = CopyPasteRefusal(screen, isPaste: false);
        if (refusal.Length > 0)
        {
            return EditResult.Refused(refusal);
        }

        VelocityNotes.Collect(screen.Score, SelectedItems(screen), out var notes);
        var curve = RollCurves.Of(notes[0])!;
        RollCurveClipboard.Hold(curve.Points, RollCurves.CurveTicks(notes[0], NotePerformances.Get(notes[0])));
        return EditResult.Done([]) with { Message = "The curve is copied." };
    }

    private static EditResult PasteCurve(EditorScreen screen)
    {
        string refusal = CopyPasteRefusal(screen, isPaste: true);
        if (refusal.Length > 0)
        {
            return EditResult.Refused(refusal);
        }

        var copied = RollCurveClipboard.Held!;
        return Apply(screen, items => new RollCurvePasteCommand(items, copied, RollBendLimits.OfActiveTrack(screen)));
    }

    /// <summary>The selected pitched notes, as the items a command takes (the sentences under the settings count them).</summary>
    private static List<SelectedItem> SelectedItems(EditorScreen screen) => MarkedNotes.ItemsOf(Pick(screen).Notes);

    private static MarkedNotes Pick(EditorScreen screen) => MarkedNotes.Of(screen, TiePiece.First, MarkStaff.Pitched, RollCurveCommand.DrumRefusal);

    private static int SelectedCount(EditorScreen screen) => SelectedItems(screen).Count;

    private static EditResult Apply(EditorScreen screen, Func<IReadOnlyList<SelectedItem>, IEditCommand> make)
    {
        var marked = Pick(screen);
        return marked.Refusal.Length > 0 ? EditResult.Refused(marked.Refusal) : marked.Apply(screen, make(MarkedNotes.ItemsOf(marked.Notes)));
    }

    private static RampCurve ShapeOf(ToolValues values) => values.Text(ShapeKey) switch
    {
        SlowStartChoice => RampCurve.SlowStart,
        FastStartChoice => RampCurve.FastStart,
        _ => RampCurve.Straight,
    };

    /// <summary>The vibrato the Vibrato settings (or their saved values) stand for: shape, depth, speed and fade.</summary>
    public static RollVibratoSettings VibratoOf(ToolValues values) => new(
        Array.Find(VibratoShapes, entry => entry.Words == values.Text(ShapeKey)).Shape,
        Array.Find(Depths, entry => entry.Words == values.Text(DepthKey)).Cents,
        values.Int(SpeedKey),
        values.Text(FadeKey) switch
        {
            FadeInChoice => VibratoFade.In,
            FadeOutChoice => VibratoFade.Out,
            _ => VibratoFade.None,
        });
}

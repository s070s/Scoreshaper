using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>How a vibrato's swing grows or dies away over the note (FR-G03).</summary>
public enum VibratoFade
{
    /// <summary>The swing is the same all along the note.</summary>
    None,

    /// <summary>The swing grows from nothing to its full depth.</summary>
    In,

    /// <summary>The swing shrinks from its full depth to nothing.</summary>
    Out,
}

/// <summary>
/// The settings of a drawn vibrato (FR-G03): the shape of one swing, how deep it goes (cents, 100 = a semitone, up and down from the note's pitch), how fast it
/// is (swings in a beat, a beat being a quarter note) and how it fades. The defaults are those of the requirement: a sine, a quarter tone, 4 swings in a beat, no fade.
/// </summary>
public sealed record RollVibratoSettings(BendShape Shape = BendShape.Sine, int DepthCents = 50, int CyclesPerBeat = 4, VibratoFade Fade = VibratoFade.None)
{
    public const int FewestCyclesPerBeat = 1;
    public const int MostCyclesPerBeat = 16;

    /// <summary>The ticks of a beat (a quarter note); a swing lasts a beat divided by the speed.</summary>
    public const int BeatTicks = 960;

    private const int WholeNoteCents = 200;
    private const int WholeFade = 1;

    public static RollVibratoSettings Default { get; } = new();

    /// <summary>"" when every value is in range, else the sentence that names the first one that is not.</summary>
    public string Problem()
    {
        if (DepthCents is < 1 or > WholeNoteCents)
        {
            return $"The vibrato depth is 1 to {WholeNoteCents} cents.";
        }

        return CyclesPerBeat is < FewestCyclesPerBeat or > MostCyclesPerBeat ? $"The vibrato speed is {FewestCyclesPerBeat} to {MostCyclesPerBeat} swings in a beat." : "";
    }

    /// <summary>The wheel points of the vibrato over a note <paramref name="noteTicks"/> long; empty when the note is too short to swing at all.</summary>
    public IReadOnlyList<PitchWheelPoint> Wave(int noteTicks)
    {
        int range = Math.Max(BendSettings.LowestRange, (int)Math.Ceiling((double)DepthCents / BendSettings.CentsPerSemitone));
        var swing = new BendSettings(BendDirection.Both, range, DepthCents, Shape, BeatTicks / CyclesPerBeat);
        var points = BendCurve.Points(swing, noteTicks).Select(point => point with { Value = (int)Math.Round(point.Value * FadeAt(point.Tick, noteTicks)) }).ToList();
        return points.All(point => point.Value == 0) ? [] : points;
    }

    /// <summary>How much of the depth the swing has at a tick of the note (0 to 1).</summary>
    private double FadeAt(int tick, int noteTicks)
    {
        double along = Math.Clamp((double)tick / Math.Max(1, noteTicks), 0, WholeFade);
        return Fade switch
        {
            VibratoFade.In => along,
            VibratoFade.Out => WholeFade - along,
            _ => WholeFade,
        };
    }
}

/// <summary>
/// Add vibrato to the selected notes (FR-G01, G02, G03): each note gets a vibrato curve of the settings over its own length, written as its exact MIDI wheel; a Guitar
/// Pro save rounds it to a slight or a wide vibrato mark and warns once. A note too short to swing is left alone, and so is a drum hit (it is refused).
/// The swing is added to the bend the note has, point by point, and kept inside the bend limit (FR-F12); an earlier swing is replaced, not added to.
/// </summary>
public sealed class RollVibratoCommand(IReadOnlyList<SelectedItem> items, RollVibratoSettings settings, RollCurveLimit limit) : RollCurveCommand(items)
{
    public override string Description => "Add vibrato";

    protected override string NothingChangesSentence => "The selected notes are too short for a vibrato, or have this vibrato already.";

    protected override string SettingsProblem => settings.Problem();

    // A curve that already swings has an earlier vibrato on top of its bend.
    protected override IReadOnlyList<PitchWheelPoint>? BendUnder(IReadOnlyList<PitchWheelPoint> current) =>
        RollCurves.KindOf(current) == RollCurveKind.Vibrato ? BendUnderSwing(current) : current;

    protected override IReadOnlyList<PitchWheelPoint>? CurveFor(Note note, int curveTicks, IReadOnlyList<PitchWheelPoint> current)
    {
        var wave = settings.Wave(curveTicks);
        if (wave.Count == 0)
        {
            return null;
        }

        // The bend under an earlier swing stays, the new swing replaces the old one.
        var bend = BendUnder(current)!;
        var ticks = bend.Select(point => point.Tick).Concat(wave.Select(point => point.Tick)).Distinct().Order();
        return [.. ticks.Select(tick => new PitchWheelPoint(tick, limit.Clamp(RollCurves.ValueAt(bend, tick) + RollCurves.ValueAt(wave, tick))))];
    }

    /// <summary>
    /// The bend under a swing: a swing goes as far above the bend as below it, so the bend is the middle of each neighbouring peak and trough. It starts
    /// where the curve starts (a swing starts on the bend) and ends at the middle of the last pair. Empty when the curve has fewer than two turning points.
    /// </summary>
    internal static List<PitchWheelPoint> BendUnderSwing(IReadOnlyList<PitchWheelPoint> swing)
    {
        var turns = new List<PitchWheelPoint>();
        for (int index = 1; index < swing.Count - 1; index++)
        {
            long before = swing[index].Value - swing[index - 1].Value;
            long after = swing[index + 1].Value - swing[index].Value;
            if (before * after < 0)
            {
                turns.Add(swing[index]);
            }
        }

        var bend = new List<PitchWheelPoint>();
        for (int index = 1; index < turns.Count; index++)
        {
            bend.Add(new PitchWheelPoint((turns[index - 1].Tick + turns[index].Tick) / 2, (turns[index - 1].Value + turns[index].Value) / 2));
        }

        if (bend.Count == 0)
        {
            return [];
        }

        bend.Insert(0, swing[0]);
        bend.Add(new PitchWheelPoint(swing[^1].Tick, bend[^1].Value));
        return bend;
    }
}

/// <summary>What <see cref="RollCurveClearCommand"/> takes off the selected notes.</summary>
public enum RollCurveClear
{
    /// <summary>Every bend (an exact curve, a Guitar Pro bend, a whammy-bar dip); a vibrato stays (FR-E28).</summary>
    Bends,

    /// <summary>Every pitch curve of any kind, a vibrato too: the note is a plain one (FR-E31).</summary>
    All,

    /// <summary>Only the vibrato: a Guitar Pro vibrato mark and a vibrato drawn as an exact curve (FR-G12).</summary>
    Vibrato,
}

/// <summary>
/// Takes pitch curves off the selected notes (FR-E28, E31, G12): the exact MIDI wheel, the Guitar Pro bend or whammy-bar dip, the Guitar Pro vibrato mark, as
/// <see cref="RollCurveClear"/> says. The notes keep their pitch, string and rhythm. A tied note counts as the first note of its tie, and the bend of the notes
/// tied to it goes too. A note without such a curve is left; a drum hit is refused. Undo puts the beats back as they were.
/// </summary>
public sealed class RollCurveClearCommand(IReadOnlyList<SelectedItem> items, RollCurveClear what) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public string Description => what switch
    {
        RollCurveClear.Bends => "Remove bends",
        RollCurveClear.All => "Make note plain",
        _ => "Delete vibrato",
    };

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (notes.Any(note => note.Beat.Voice.Bar.Staff.IsPercussion))
        {
            return EditResult.Refused(RollCurveCommand.DrumRefusal);
        }

        var clearing = notes.Where(HasWhatToClear).ToList();
        if (clearing.Count == 0)
        {
            return EditResult.Refused(NothingToClear);
        }

        snapshot = BeatSnapshot.Take(clearing.SelectMany(TieChain).Select(note => note.Beat).Distinct());
        foreach (var note in clearing)
        {
            Clear(note);
        }

        return BarRules.FinishAndCheck(snapshot);
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    private string NothingToClear => what switch
    {
        RollCurveClear.Bends => "The selected notes have no bend.",
        RollCurveClear.All => "The selected notes have no pitch curve.",
        _ => "The selected notes have no vibrato.",
    };

    private bool HasWhatToClear(Note note) => what switch
    {
        RollCurveClear.Bends => TieChain(note).Any(BendSlideExclusion.HasGuitarProBend) || RollCurves.Of(note) is { Kind: not RollCurveKind.Vibrato },
        RollCurveClear.All => RollCurves.Of(note) is not null,
        _ => HasVibratoMark(note) || RollCurves.Of(note) is { Kind: RollCurveKind.Vibrato },
    };

    private static bool HasVibratoMark(Note note) => note.Vibrato != VibratoType.None || note.Beat.Vibrato != VibratoType.None;

    /// <summary>The note and the notes tied after it, which carry the link to its bend.</summary>
    private static IEnumerable<Note> TieChain(Note first)
    {
        for (var note = first; note is not null; note = note.TieDestination)
        {
            yield return note;
        }
    }

    private void Clear(Note note)
    {
        if (what != RollCurveClear.Vibrato)
        {
            ClearBend(note);
        }

        if (what != RollCurveClear.Bends)
        {
            ClearVibrato(note);
        }
    }

    internal static void ClearBend(Note first)
    {
        SetWheel(first, null);
        foreach (var note in TieChain(first))
        {
            note.BendType = BendType.None;
            note.BendStyle = BendStyle.Default;
            note.BendPoints?.Clear();
            note.MaxBendPoint = null;
            note.BendOrigin = null;
            note.IsContinuedBend = false;
        }

        var beat = first.Beat;
        beat.WhammyBarType = WhammyType.None;
        beat.WhammyBarPoints?.Clear();
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        beat.IsContinuedWhammy = false;
    }

    /// <summary>The vibrato marks of the note and its beat go, and an exact wheel that swings (a vibrato) goes; a bend wheel stays.</summary>
    internal static void ClearVibrato(Note note)
    {
        bool isVibratoWheel = RollCurves.Of(note) is { Source: RollCurveSource.Wheel, Kind: RollCurveKind.Vibrato };
        note.Vibrato = VibratoType.None;
        note.Beat.Vibrato = VibratoType.None;
        if (isVibratoWheel)
        {
            SetWheel(note, null);
        }
    }

    private static void SetWheel(Note note, IReadOnlyList<PitchWheelPoint>? wheel)
    {
        if (NotePerformances.Get(note) is { } now)
        {
            NotePerformances.Set(note, now with { PitchWheel = wheel });
        }
    }
}

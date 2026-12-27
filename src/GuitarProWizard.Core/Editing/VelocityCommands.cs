using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the velocity tools share: the group of the Tools menus, the selected notes in time order, and the 1-127 limit.</summary>
public static class VelocityNotes
{
    /// <summary>The group of the velocity tools in the Tools menus.</summary>
    public const string Group = "Velocity";

    /// <summary>
    /// The velocity the note is heard with: the exact MIDI value, else the one its dynamics give with its ghost, accent and hammer-on signs; a held part
    /// has that of the first note of its tie.
    /// </summary>
    public static int Of(Note note)
    {
        var first = SkipRules.FirstOfTie(note);
        return NotePerformances.Get(first)?.Velocity ?? NotePerformanceRounding.VelocityOf(first.Dynamics, first);
    }

    /// <summary>Keeps a velocity inside the MIDI range 1 to 127 (0 would make the note silent).</summary>
    public static int Clamp(int velocity) => Math.Clamp(velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);

    /// <summary>The song position of the note's beat in ticks: the start of its bar plus the beat's place in the bar.</summary>
    public static double StartOf(Note note) => note.Beat.Voice.Bar.MasterBar.Start + note.Beat.PlaybackStart;

    /// <summary>How far along a ramp (0 to 1) a note is that is <paramref name="position"/> (0 to 1) along the time of the selection (shared by the velocity and the pitch bend ramps).</summary>
    public static double Shape(RampCurve curve, double position) => curve switch
    {
        RampCurve.SlowStart => position * position,
        RampCurve.FastStart => 1 - ((1 - position) * (1 - position)),
        _ => position,
    };

    /// <summary>The selected notes in time order (a chord low to high); a tied note counts as the first note of its tie, the one that sounds. "" or the refusal sentence.</summary>
    public static string Collect(Score score, IReadOnlyList<SelectedItem> items, out List<Note> notes)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        notes = [.. notesByBeat.Values.SelectMany(beatNotes => beatNotes).Select(SkipRules.FirstOfTie).Distinct().OrderBy(StartOf).ThenBy(note => note.RealValue)];
        return problem;
    }

    /// <summary>
    /// <see cref="Collect"/> for the pitch wheel tools: a wheel works on a whole channel, and all drums share one, so drum hits are left out.
    /// <paramref name="skipped"/> names their beats; a selection of drum hits only is refused.
    /// </summary>
    public static string CollectPitched(Score score, IReadOnlyList<SelectedItem> items, out List<Note> notes, out string skipped)
    {
        string problem = Collect(score, items, out var all);
        notes = [.. all.Where(note => !note.Beat.Voice.Bar.Staff.IsPercussion)];
        var report = new SkipReport();
        foreach (var beat in all.Except(notes).Select(note => note.Beat).Distinct())
        {
            report.Add(beat, SkipReason.MarkNotOnDrums);
        }

        skipped = report.Sentence();
        return problem.Length == 0 && notes.Count == 0 ? PianoRoll.RollCurveCommand.DrumRefusal : problem;
    }
}

/// <summary>
/// What the commands that give the selected notes new velocities share. The new velocities come from the subclass (worked out from the
/// velocities before anything changes, one per note in time order), are kept to 1-127 and are written as the note's exact MIDI velocity
/// (<see cref="NotePerformances"/>); a note whose velocity does not change is left alone. Pitch, string and rhythm are never touched, so
/// no beat can be skipped. Undo puts every note's earlier values back.
/// </summary>
public abstract class VelocityCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private readonly List<(Note Note, NotePerformance? Before)> changed = [];

    public abstract string Description { get; }

    /// <summary>The sentence for a run that changes no note.</summary>
    protected abstract string NothingChangesSentence { get; }

    /// <summary>The new velocity of each of these notes (time order, same order back), from the velocities they have now.</summary>
    protected abstract IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes);

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var velocities = NewVelocities(notes);
        changed.Clear();
        for (int index = 0; index < notes.Count; index++)
        {
            int velocity = VelocityNotes.Clamp(velocities[index]);
            if (velocity == VelocityNotes.Of(notes[index]))
            {
                continue;
            }

            var before = NotePerformances.Get(notes[index]);
            changed.Add((notes[index], before));
            NotePerformances.Set(notes[index], (before ?? new NotePerformance()) with { Velocity = velocity });
        }

        return changed.Count == 0
            ? EditResult.Refused(NothingChangesSentence)
            : EditResult.Done([.. changed.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order()]);
    }

    public void Undo(Score score)
    {
        foreach (var (note, before) in changed)
        {
            NotePerformances.Set(note, before);
        }
    }
}

/// <summary>Gives every selected note the same velocity.</summary>
public sealed class SetVelocityCommand(IReadOnlyList<SelectedItem> items, int velocity) : VelocityCommand(items)
{
    public override string Description => "Set velocity";

    protected override string NothingChangesSentence => "Every selected note already has this velocity.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes) => notes.Select(_ => velocity).ToList();
}

/// <summary>
/// Gives each listed note its own exact velocity in one undo step (the piano roll's velocity lane and typed velocity). A note the
/// list does not name keeps its velocity; tied notes are addressed by the first note of the tie, as everywhere else.
/// </summary>
public sealed class SetVelocitiesCommand(IReadOnlyList<(SelectedItem Item, int Velocity)> entries) : VelocityCommand([.. entries.Select(entry => entry.Item)])
{
    public override string Description => "Set velocities";

    protected override string NothingChangesSentence => "Every note already has this velocity.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes)
    {
        var velocityByItem = new Dictionary<SelectedItem, int>();
        foreach (var (item, velocity) in entries)
        {
            velocityByItem[item] = velocity;
        }

        return notes.Select(note =>
        {
            // An item without a note key addresses every note of its beat.
            var position = BeatPosition.Of(note.Beat);
            bool isListed = velocityByItem.TryGetValue(new SelectedItem(position, Selection.NoteKey(note)), out int velocity)
                || velocityByItem.TryGetValue(new SelectedItem(position, null), out velocity);
            return isListed ? velocity : VelocityNotes.Of(note);
        }).ToList();
    }
}

/// <summary>Adds points to the selected velocities, or scales them by a percentage (100 = unchanged).</summary>
public sealed class ChangeVelocityCommand(IReadOnlyList<SelectedItem> items, int amount, bool isPercent) : VelocityCommand(items)
{
    private const int PercentBase = 100;

    public override string Description => "Change velocity";

    protected override string NothingChangesSentence => "No selected note changes with this amount.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes) =>
        notes.Select(note => isPercent ? (int)Math.Round((double)VelocityNotes.Of(note) * amount / PercentBase, MidpointRounding.AwayFromZero) : VelocityNotes.Of(note) + amount).ToList();
}

/// <summary>How a velocity ramp runs from its start value to its end value.</summary>
public enum RampCurve
{
    /// <summary>An even rise or fall.</summary>
    Straight,

    /// <summary>Slow at first, then faster (a crescendo that builds late).</summary>
    SlowStart,

    /// <summary>Fast at first, then slower (a crescendo that arrives early).</summary>
    FastStart,
}

/// <summary>
/// A velocity ramp over the selected notes: the first note (in time) gets the start velocity and the last the end velocity, and the notes
/// between follow the curve by their place in time, so a chord shares one value. Influence (0-100 percent) blends the ramp with the
/// velocities the notes have now: 0 leaves them, 100 gives the pure ramp, 50 the mean of the two.
/// </summary>
public sealed class RampVelocityCommand(IReadOnlyList<SelectedItem> items, int startVelocity, int endVelocity, RampCurve curve, int influencePercent) : VelocityCommand(items)
{
    private const int PercentBase = 100;

    public override string Description => "Velocity ramp";

    protected override string NothingChangesSentence => "No selected note changes with this ramp.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes)
    {
        double first = VelocityNotes.StartOf(notes[0]);
        double span = VelocityNotes.StartOf(notes[^1]) - first;
        return notes.Select(note =>
        {
            double position = span > 0 ? (VelocityNotes.StartOf(note) - first) / span : 0;
            double ramp = startVelocity + ((endVelocity - startVelocity) * VelocityNotes.Shape(curve, position));
            // One division: a second one, between whole numbers, would cut the half off.
            double blended = ((ramp * influencePercent) + (VelocityNotes.Of(note) * (PercentBase - influencePercent))) / PercentBase;
            return (int)Math.Round(blended, MidpointRounding.AwayFromZero);
        }).ToList();
    }
}

/// <summary>
/// Squeezes or widens the selected velocities around a centre: each velocity moves to the centre plus its distance from the centre times
/// the ratio (percent: below 100 compresses, above 100 expands, 100 changes nothing). The centre is the average of the selected velocities
/// or a chosen velocity.
/// </summary>
public sealed class CompressVelocityCommand(IReadOnlyList<SelectedItem> items, int? chosenCentre, int ratioPercent) : VelocityCommand(items)
{
    private const int PercentBase = 100;

    public override string Description => "Compress/expand velocity";

    protected override string NothingChangesSentence => "No selected note changes with this ratio.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes)
    {
        double centre = chosenCentre ?? notes.Average(VelocityNotes.Of);
        return notes.Select(note => (int)Math.Round(centre + ((VelocityNotes.Of(note) - centre) * ratioPercent / PercentBase), MidpointRounding.AwayFromZero)).ToList();
    }
}

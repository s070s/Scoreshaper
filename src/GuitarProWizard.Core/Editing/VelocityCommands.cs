using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the velocity tools share: the group of the Tools menus, the selected notes in time order, and the 1-127 limit.</summary>
public static class VelocityNotes
{
    /// <summary>The group of the velocity tools in the Tools menus.</summary>
    public const string Group = "Velocity";

    /// <summary>The note's velocity now: its exact MIDI value, else the one its dynamics give.</summary>
    public static int Of(Note note) => NoteFilter.VelocityOf(note);

    /// <summary>Keeps a velocity inside the MIDI range 1 to 127 (0 would make the note silent).</summary>
    public static int Clamp(int velocity) => Math.Clamp(velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);

    /// <summary>The song position of the note's beat in ticks: the start of its bar plus the beat's place in the bar.</summary>
    public static double StartOf(Note note) => note.Beat.Voice.Bar.MasterBar.Start + note.Beat.PlaybackStart;

    /// <summary>The selected notes in time order (a chord low to high). "" or the refusal sentence.</summary>
    public static string Collect(Score score, IReadOnlyList<SelectedItem> items, out List<Note> notes)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        notes = [.. notesByBeat.Values.SelectMany(beatNotes => beatNotes).OrderBy(StartOf).ThenBy(note => note.RealValue)];
        return problem;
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

/// <summary>Adds points to the selected velocities, or scales them by a percentage (100 = unchanged).</summary>
public sealed class ChangeVelocityCommand(IReadOnlyList<SelectedItem> items, int amount, bool isPercent) : VelocityCommand(items)
{
    private const int PercentBase = 100;

    public override string Description => "Change velocity";

    protected override string NothingChangesSentence => "No selected note changes with this amount.";

    protected override IReadOnlyList<int> NewVelocities(IReadOnlyList<Note> notes) =>
        notes.Select(note => isPercent ? (int)Math.Round((double)VelocityNotes.Of(note) * amount / PercentBase, MidpointRounding.AwayFromZero) : VelocityNotes.Of(note) + amount).ToList();
}

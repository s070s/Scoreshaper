using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Change Note Durations: sets the sound length of each selected note to a length in ticks, or scales its current sound length by a percentage. Only
/// the note's exact MIDI sound length changes (<see cref="NotePerformances"/>); the written notation stays as it is, and a length equal to the
/// written one is stored as none. Choices where the task left room:
/// - Without overlap the sound is cut at the start of the next note of the staff in any voice, so it never rings past it; a note with no note after it keeps the length asked for.
/// - With overlap the sound runs as long as asked, even past the next note (a Guitar Pro save turns a sound longer than the written note into let ring and warns once).
/// - A note tied from another note is left (its origin carries the whole sound); a chord's notes are each changed.
/// - The percentage is taken of the sound length the note has now (its MIDI sound length, else its written length), at least 1 tick.
/// Undo puts every note's earlier values back.
/// </summary>
public sealed class ChangeDurationCommand(IReadOnlyList<SelectedItem> items, bool isPercent, int amount, bool allowOverlap) : IEditCommand
{
    private const int PercentBase = 100;

    private readonly PerformanceChanges changes = new();

    public string Description => "Change note durations";

    public EditResult Apply(Score score)
    {
        if (amount < 1)
        {
            return EditResult.Refused(isPercent ? "Give a percentage of 1 or more." : "Give a length of 1 tick or more (960 = one beat).");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changes.Clear();
        var onsets = new NoteOnsets();
        // A percentage only shapes a length, so it leaves one a mark decides; a length asked for in ticks is set.
        foreach (var note in notes.Where(NoteLength.StartsSound).Where(note => !isPercent || !NoteLength.SoundsByItsMarks(note)))
        {
            int wanted = isPercent ? (int)Math.Round((double)NoteLength.SoundTicks(note) * amount / PercentBase, MidpointRounding.AwayFromZero) : amount;
            wanted = Math.Max(1, wanted);
            if (!allowOverlap && onsets.TicksToNext(note) is { } room)
            {
                wanted = Math.Min(wanted, room);
            }

            var now = NotePerformances.Get(note) ?? new NotePerformance();
            changes.Write(note, now with { LengthTicks = NoteLength.StoredTicks(note, wanted) });
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("No selected note changes with these settings.");
    }

    public void Undo(Score score) => changes.Undo();
}

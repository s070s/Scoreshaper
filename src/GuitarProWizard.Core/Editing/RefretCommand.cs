using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Refret selected notes: every selected note keeps its sounding pitch and gets a new string and fret inside a string range (string numbers as Guitar Pro
/// shows them, 1 = the highest string) and a fret area. The strings come from TabPlanner (<see cref="StaffPitch.ChooseStrings"/>), so a chord keeps
/// its notes on different strings near one hand position. A beat moves only when every one of its selected notes fits the range and the area; else its
/// notes stay where they are, as do tied notes, harmonics and notes of a track without strings, and the message says how many stayed. Every moved note is
/// checked to sound exactly as before (<see cref="MovePlanner.Write"/>). Refused with a sentence when no note can move.
/// </summary>
public sealed class RefretCommand(IReadOnlyList<SelectedItem> selected, int highestString, int lowestString, int lowestFret, int highestFret) : IEditCommand
{
    // The selection follows the notes to their new strings, so the command keeps the notes as they were chosen for a redo.
    private readonly List<SelectedItem> items = [.. selected];
    private BeatSnapshot? snapshot;

    public string Description => "Refret notes";

    public EditResult Apply(Score score)
    {
        if (highestString > lowestString)
        {
            return EditResult.Refused("The highest string must have a lower number than the lowest string (string 1 is the highest).");
        }

        if (lowestFret > highestFret)
        {
            return EditResult.Refused("The lowest fret must not be above the highest fret.");
        }

        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var plan = new List<(Beat Beat, List<NoteMove> Moves)>();
        int stayed = PlanBeats(notesByBeat, plan);
        int moved = plan.Sum(entry => entry.Moves.Count);
        if (moved == 0)
        {
            return EditResult.Refused(NothingMoved(stayed));
        }

        var result = MovePlanner.Write(plan, out snapshot);
        return result.Success ? result with { Message = Sentence(moved, stayed) } : result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>Plans the beats that can move whole; the number of selected notes that stay is returned.</summary>
    private int PlanBeats(Dictionary<Beat, List<Note>> notesByBeat, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        int stayed = 0;
        foreach (var (beat, notes) in notesByBeat)
        {
            var movable = notes.Where(note => MovePlanner.CheckMovable(note).Length == 0).ToList();
            stayed += notes.Count - movable.Count;
            if (movable.Count == 0)
            {
                continue;
            }

            var moves = PlanBeat(beat, movable);
            if (moves is null)
            {
                stayed += movable.Count;
                continue;
            }

            var changes = moves.Where(move => move.String != (int)move.Note.String || move.Fret != (int)move.Note.Fret).ToList();
            if (changes.Count > 0)
            {
                plan.Add((beat, changes));
            }
        }

        return stayed;
    }

    /// <summary>The new place of each note of the beat, or null when one of them has none inside the range and the area.</summary>
    private List<NoteMove>? PlanBeat(Beat beat, List<Note> movable)
    {
        var staff = beat.Voice.Bar.Staff;
        var taken = beat.Notes.Except(movable).Select(note => (int)note.String).ToHashSet();
        for (int stringNumber = 1; stringNumber <= staff.Tuning.Count; stringNumber++)
        {
            int label = StaffPitch.Label(staff, stringNumber);
            if (label < highestString || label > lowestString)
            {
                taken.Add(stringNumber);
            }
        }

        var pitches = movable.Select(note => (int)note.RealValue).ToList();

        // TabPlanner knows the strings but not the fret area (it likes open strings): a string that gave a fret outside the area is left out and the beat is planned again.
        while (true)
        {
            var strings = StaffPitch.ChooseStrings(staff, pitches, taken, HandPosition(beat));
            if (strings.Any(chosen => chosen is null))
            {
                return null;
            }

            var moves = movable.Select((note, index) => new NoteMove(note, pitches[index], strings[index]!.Value, StaffPitch.FretFor(staff, strings[index]!.Value, pitches[index]))).ToList();
            var outside = moves.Where(move => move.Fret < lowestFret || move.Fret > highestFret).ToList();
            if (outside.Count == 0)
            {
                return moves;
            }

            taken.UnionWith(outside.Select(move => move.String));
        }
    }

    /// <summary>The middle of the fret area when one is given, else where the hand was before this beat.</summary>
    private int HandPosition(Beat beat) =>
        lowestFret > 0 || highestFret < MusicLimits.HighestFret ? (lowestFret + highestFret) / 2 : StaffPitch.HandPositionBefore(beat);

    private static string Sentence(int moved, int stayed)
    {
        string movedWords = $"{moved} {(moved == 1 ? "note" : "notes")} moved to another string or fret and keep their pitch.";
        return stayed == 0 ? movedWords : $"{movedWords} {stayed} {(stayed == 1 ? "note" : "notes")} could not move and stayed where they were.";
    }

    private static string NothingMoved(int stayed)
    {
        if (stayed == 0)
        {
            return "The selected notes are already as the string range and fret area ask, so nothing was changed.";
        }

        return "No note could move inside that string range and fret area, so nothing was changed.";
    }
}

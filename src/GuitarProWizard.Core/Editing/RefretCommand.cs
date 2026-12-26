using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Refret selected notes: every selected note keeps its sounding pitch and gets a new string and fret inside a string range (string numbers as Guitar Pro
/// shows them, 1 = the highest string) and a fret area. The strings come from TabPlanner (<see cref="StaffPitch.ChooseStrings"/>), so a chord keeps
/// its notes on different strings near one hand position. Notes joined by a hammer-on, pull-off or slide get one string (<see cref="JoinedNotes"/>). A beat moves only when every one of its selected notes fits the range and the area; else its
/// notes stay where they are, as do tied notes, harmonics and notes of a track without strings, and the message says how many stayed. Every moved note is
/// checked to sound exactly as before (<see cref="MovePlanner.Write"/>). A dead note (x) has no pitch: it stays on its string inside the range, else goes to a free one on
/// fret 0, and never holds its beat back. Refused with a sentence when no note can move.
/// </summary>
public sealed class RefretCommand(IReadOnlyList<SelectedItem> selected, int highestString, int lowestString, int lowestFret, int highestFret) : IEditCommand, ICarriesMarks
{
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
        string problem = MovePlanner.CollectNotes(score, selected, notesByBeat);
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
        return result.Success ? result with { Message = $"{Sentence(moved, stayed)} {result.Message}".TrimEnd() } : result;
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
        var movableByBeat = notesByBeat.ToDictionary(entry => entry.Key, entry => entry.Value.Where(note => !MovePlanner.IsDeadNote(note) && MovePlanner.CheckMovable(note).Length == 0).ToList());
        var deadByBeat = notesByBeat.ToDictionary(entry => entry.Key, entry => entry.Value.Where(IsFreeDeadNote).ToList());
        var pitches = movableByBeat.Values.SelectMany(notes => notes).ToDictionary(note => note, note => (int)note.RealValue);
        var oneString = JoinedNotes.OneStringFor(pitches, IsInArea, IsInRange, AreaMiddle);
        var groups = JoinedNotes.GroupsOf(pitches.Keys);
        var stuck = groups.Where(group => group.Any(note => pitches.ContainsKey(note) && !oneString.ContainsKey(note)))
            .SelectMany(group => group.Select(note => note.Beat)).ToHashSet();
        // A beat that cannot move holds the beats joined with it back, so the planning starts again until no more beats are held.
        while (true)
        {
            plan.Clear();
            var placed = new Dictionary<Note, int>();
            var failed = movableByBeat.Keys.Where(beat => !stuck.Contains(beat) && !TryPlan(beat, movableByBeat[beat], deadByBeat[beat], oneString, placed, plan)).ToList();
            var held = groups.Where(group => group.Any(note => failed.Contains(note.Beat))).SelectMany(group => group.Select(note => note.Beat)).ToList();
            stuck.UnionWith(failed);
            int before = stuck.Count;
            stuck.UnionWith(held);
            if (stuck.Count == before)
            {
                break;
            }
        }

        int unmovable = notesByBeat.Values.Sum(notes => notes.Count(note => !MovePlanner.IsDeadNote(note))) - pitches.Count;
        return unmovable + movableByBeat.Where(entry => stuck.Contains(entry.Key)).Sum(entry => entry.Value.Count);
    }

    private static bool IsFreeDeadNote(Note note) => note.IsDead && note.Beat.Voice.Bar.Staff.IsStringed && ChordWriting.IsRemovable(note);

    /// <summary>Adds the beat's changes to the plan; false when one of its notes has no place.</summary>
    private bool TryPlan(
        Beat beat, List<Note> movable, List<Note> dead, Dictionary<Note, int> oneString, Dictionary<Note, int> placed, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        if (movable.Count == 0 && dead.Count == 0)
        {
            return true;
        }

        var moves = PlanBeat(beat, movable, dead, oneString, MovePlanner.StringsOfOtherVoices(beat, movable, placed));
        if (moves is null)
        {
            return false;
        }

        moves.ForEach(move => placed[move.Note] = move.String);

        var changes = moves.Where(move => move.String != (int)move.Note.String || move.Fret != (int)move.Note.Fret).ToList();
        if (changes.Count > 0)
        {
            plan.Add((beat, changes));
        }

        return true;
    }

    /// <summary>The new places of the beat's notes, or null when a sounding one has none inside the range and the area. The sounding notes are placed first.</summary>
    private List<NoteMove>? PlanBeat(Beat beat, List<Note> movable, List<Note> dead, Dictionary<Note, int> oneString, List<int> otherVoices)
    {
        var moves = PlaceSounding(beat, movable, [], oneString, otherVoices);
        bool isInTheWay = moves is null || moves.Any(move => dead.Any(note => (int)note.String == move.String));
        if (dead.Count > 0 && isInTheWay)
        {
            moves = PlaceSounding(beat, movable, dead, oneString, otherVoices);
        }

        return moves is not null && TryPlaceDeadNotes(beat, dead, moves) ? moves : null;
    }

    /// <summary>A dead note inside the string range stays; else it takes a free string of the range on fret 0; false when a sounding note has its string and there is none.</summary>
    private bool TryPlaceDeadNotes(Beat beat, List<Note> dead, List<NoteMove> moves)
    {
        var staff = beat.Voice.Bar.Staff;
        var used = beat.Notes.Except(dead).Except(moves.Select(move => move.Note)).Select(note => (int)note.String)
            .Concat(moves.Select(move => move.String)).ToHashSet();
        var homeless = dead.Where(note => used.Contains((int)note.String) || !IsInRange(staff, (int)note.String)).ToList();
        used.UnionWith(dead.Except(homeless).Select(note => (int)note.String));
        foreach (var note in homeless)
        {
            int free = Enumerable.Range(1, staff.Tuning.Count).FirstOrDefault(number => IsInRange(staff, number) && !used.Contains(number));
            if (free == 0 && used.Contains((int)note.String))
            {
                return false;
            }

            used.Add(free == 0 ? (int)note.String : free);
            if (free != 0)
            {
                moves.Add(new NoteMove(note, (int)note.RealValueWithoutHarmonic, free, 0));
            }
        }

        return true;
    }

    /// <summary>The new place of each sounding note, the strings of <paramref name="freed"/> counting as free; null when one of them has none.</summary>
    private List<NoteMove>? PlaceSounding(Beat beat, List<Note> movable, List<Note> freed, Dictionary<Note, int> oneString, List<int> otherVoices)
    {
        var staff = beat.Voice.Bar.Staff;
        var moves = movable.Where(oneString.ContainsKey)
            .Select(note => new NoteMove(note, (int)note.RealValue, oneString[note], StaffPitch.FretFor(staff, oneString[note], (int)note.RealValue))).ToList();
        var free = movable.Where(note => !oneString.ContainsKey(note)).ToList();
        var taken = beat.Notes.Except(movable).Except(freed).Select(note => (int)note.String).Concat(moves.Select(move => move.String)).ToHashSet();
        taken.UnionWith(Enumerable.Range(1, staff.Tuning.Count).Where(number => !IsInRange(staff, number)));
        taken.UnionWith(otherVoices);

        var pitches = free.Select(note => (int)note.RealValue).ToList();
        bool TrillFits(int index, int number) => StaffPitch.TrillFits(free[index], staff, StaffPitch.FretFor(staff, number, pitches[index]));
        var strings = StaffPitch.ChooseStrings(staff, pitches, taken, HandPosition(beat), TrillFits, lowestFret, highestFret);
        if (strings.Any(chosen => chosen is null))
        {
            return null;
        }

        moves.AddRange(free.Select((note, index) => new NoteMove(note, pitches[index], strings[index]!.Value, StaffPitch.FretFor(staff, strings[index]!.Value, pitches[index]))));
        return moves;
    }

    private bool IsInArea(int fret) => fret >= lowestFret && fret <= highestFret;

    private bool IsInRange(Staff staff, int stringNumber)
    {
        int label = StaffPitch.Label(staff, stringNumber);
        return label >= highestString && label <= lowestString;
    }

    private int? AreaMiddle => lowestFret > 0 || highestFret < MusicLimits.HighestFret ? (lowestFret + highestFret) / 2 : null;

    /// <summary>The middle of the fret area when one is given, else where the hand was before this beat.</summary>
    private int HandPosition(Beat beat) =>
        AreaMiddle ?? StaffPitch.HandPositionBefore(beat);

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

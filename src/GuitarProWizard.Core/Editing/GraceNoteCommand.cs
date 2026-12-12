using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Add a grace note (FR-Q20): a grace beat (a short note before the beat, Guitar Pro's "grace before the beat"; on the beat for the first beat of a bar) with one
/// note a semitone below each selected note is put in front of the beat of the selected notes. The grace beat takes no written time, so the bar keeps its length. A note on a string gets the grace
/// note on the same string one fret lower, or on a string chosen near the hand when the note is an open string; a track without strings gets the written pitch.
/// A tied note gets its grace note before the first note of its tie. A selected grace note, a drum track and a note with no pitch a semitone below it are left
/// and named; refused when no note can take one. Undo takes the grace beats out and puts the beats of the voice back as they were.
/// </summary>
public sealed class GraceNoteCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const int SemitonesBelow = 1;
    private const Duration GraceDuration = Duration.ThirtySecond;

    private BeatSnapshot? snapshot;
    private List<Voice> voices = [];
    private List<Bar> bars = [];
    private readonly List<Beat> added = [];

    public string Description => "Add grace note";

    /// <summary>The new grace notes (valid after Apply), for the selection that follows the change.</summary>
    public IReadOnlyList<SelectedItem> Placed { get; private set; } = [];

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (notes.Any(note => note.Beat.Voice.Bar.Staff.IsPercussion))
        {
            return EditResult.Refused("A drum track has no grace notes.");
        }

        var byBeat = notes.GroupBy(note => note.Beat).ToList();
        var skipped = new List<string>();
        var plans = new List<(Beat Main, List<(int String, int Fret, int Pitch)> Places)>();
        foreach (var group in byBeat)
        {
            var places = PlacesFor(group.Key, group.ToList());
            if (places.Count == 0)
            {
                skipped.Add(SkipSentence(group.Key));
                continue;
            }

            plans.Add((group.Key, places));
            int leftNotes = group.Count() - places.Count;
            if (leftNotes > 0)
            {
                skipped.Add($"Left {leftNotes} {(leftNotes == 1 ? "note" : "notes")} in bar {(int)group.Key.Voice.Bar.Index + 1} with no pitch a semitone below on the strings.");
            }
        }

        if (plans.Count == 0)
        {
            return EditResult.Refused(string.Join(" ", skipped));
        }

        Write(plans);
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        NoteCommand.RefreshBars(bars);
        Placed = [.. added.SelectMany(grace => grace.Notes.Select(note => new SelectedItem(BeatPosition.Of(grace), Selection.NoteKey(note))))];
        var result = EditResult.Done([.. bars.Select(bar => (int)bar.Index)]);
        return skipped.Count > 0 ? result with { Message = string.Join(" ", skipped) } : result;
    }

    public void Undo(Score score)
    {
        foreach (var grace in added)
        {
            grace.Voice.Beats.Remove(grace);
        }

        snapshot!.Restore();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    /// <summary>Where the grace notes of one beat go: a place for each selected note that has a note a semitone below it.</summary>
    private static List<(int String, int Fret, int Pitch)> PlacesFor(Beat main, List<Note> selected)
    {
        var places = new List<(int String, int Fret, int Pitch)>();
        var staff = main.Voice.Bar.Staff;
        if (main.GraceType != GraceType.None)
        {
            return places;
        }

        var taken = new HashSet<int>();
        foreach (var note in selected)
        {
            int pitch = MusicReader.SoundingPitch(note) - SemitonesBelow;
            if (pitch < MusicLimits.LowestMidiNumber)
            {
                continue;
            }

            int stringNumber = staff.IsStringed ? StringFor(staff, main, note, pitch, taken) : 0;
            if (staff.IsStringed && stringNumber == 0)
            {
                continue;
            }

            taken.Add(stringNumber);
            int fret = staff.IsStringed ? StaffPitch.FretFor(staff, stringNumber, pitch) : 0;
            places.Add((stringNumber, fret, pitch));
        }

        return places;
    }

    /// <summary>The string of a grace note: the note's own string one fret lower, else a string chosen near the hand; 0 when no string plays the pitch.</summary>
    private static int StringFor(Staff staff, Beat main, Note note, int pitch, HashSet<int> taken)
    {
        int ownString = (int)note.String;
        bool isLowerOnOwnString = StaffPitch.FretFor(staff, ownString, pitch) >= 0 && StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, ownString, pitch));
        if (isLowerOnOwnString && !taken.Contains(ownString))
        {
            return ownString;
        }

        return StaffPitch.ChooseStrings(staff, [pitch], taken, StaffPitch.HandPositionBefore(main))[0] ?? 0;
    }

    private void Write(List<(Beat Main, List<(int String, int Fret, int Pitch)> Places)> plans)
    {
        voices = [.. plans.Select(plan => plan.Main.Voice).Distinct()];
        bars = [.. voices.Select(voice => voice.Bar).Distinct()];
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats));
        added.Clear();
        double nextBeatId = RhythmCommand.NextBeatId(plans[0].Main.Voice);
        double nextNoteId = NoteCommand.NextNoteId(plans[0].Main);
        foreach (var (main, places) in plans)
        {
            var grace = new Beat { Voice = main.Voice, Id = nextBeatId++, Duration = GraceDuration, GraceType = GraceTypeBefore(main), Dynamics = main.Dynamics };
            foreach (var (stringNumber, fret, pitch) in places)
            {
                AddGraceNote(grace, stringNumber, fret, pitch, nextNoteId++);
            }

            main.Voice.Beats.Insert(main.Voice.Beats.IndexOf(main), grace);
            added.Add(grace);
        }

        foreach (var voice in voices)
        {
            RhythmCommand.Renumber(voice, 0);
        }
    }

    /// <summary>
    /// A grace note before the beat borrows its time from the beat before it; the first beat of a bar has none in its bar, so there it would make the bar
    /// longer. That beat gets a grace note on the beat (it takes its time from the main note) instead.
    /// </summary>
    private static GraceType GraceTypeBefore(Beat main) => main.Index == 0 ? GraceType.OnBeat : GraceType.BeforeBeat;

    private static void AddGraceNote(Beat grace, int stringNumber, int fret, int pitch, double noteId)
    {
        var staff = grace.Voice.Bar.Staff;
        var note = new Note { Id = noteId };
        if (staff.IsStringed)
        {
            note.String = stringNumber;
            note.Fret = fret;
        }
        else
        {
            StaffPitch.SetWrittenPitch(note, staff, pitch);
        }

        grace.IsEmpty = false;
        grace.AddNote(note);
        NoteCommand.NumberNotes(grace);
    }

    private static string SkipSentence(Beat beat) =>
        beat.GraceType != GraceType.None
            ? "A grace note cannot have a grace note of its own."
            : $"No grace note a semitone below fits in bar {(int)beat.Voice.Bar.Index + 1}.";
}

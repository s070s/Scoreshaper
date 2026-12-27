using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Add grace note (FR-Q20): a grace beat (a short note before the beat, Guitar Pro's "grace before the beat"; on the beat for the first beat of a bar) with one
/// note a semitone below each selected note is put in front of the beat of the selected notes. The grace beat takes no written time, so the bar keeps its length. A note on a string gets the grace
/// note on the same string one fret lower, or on a string chosen near the hand when the note is an open string; a track without strings gets the written pitch.
/// A tied note gets its grace note before the first note of its tie. A selected grace note, a drum track and a note with no pitch a semitone below it are left
/// and named; refused when no note can take one. Undo takes the grace beats out and puts the beats of the voice back as they were.
/// With <see cref="GraceSettings"/> (the Grace notes dialog) each selected note gets one grace beat per chosen step, in order, of the chosen kind;
/// a drum hit gets grace hits on the same drum, as a flam does.
/// </summary>
public sealed class GraceNoteCommand(IReadOnlyList<SelectedItem> items, GraceSettings? settings = null) : IEditCommand
{
    // alphaTab sets the length of a grace beat itself when the song is finished (1/8 for one grace note on a beat, 1/16 for two, 1/32 for three or four),
    // so the length written here is only a start value and a length cannot be chosen.
    private const Duration GraceDuration = Duration.ThirtySecond;

    private readonly GraceSettings chosen = settings ?? GraceSettings.Default;

    private BeatSnapshot? snapshot;
    private List<Voice> voices = [];
    private List<Bar> bars = [];
    private readonly List<Beat> added = [];
    private HeldChanges? heldChanges;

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

        if (settings is null && notes.Any(note => note.Beat.Voice.Bar.Staff.IsPercussion))
        {
            return EditResult.Refused("A drum track has no grace notes.");
        }

        var byBeat = notes.GroupBy(note => note.Beat).ToList();
        var skipped = new List<string>();
        var plans = new List<(Beat Main, List<List<GracePlace>> Graces)>();
        foreach (var group in byBeat)
        {
            var perStep = chosen.Steps.Select(step => (Step: step, Places: PlacesFor(group.Key, group.ToList(), step))).ToList();
            var graces = perStep.Select(entry => entry.Places).Where(places => places.Count > 0).ToList();
            if (graces.Count == 0)
            {
                skipped.Add(SkipSentence(group.Key));
                continue;
            }

            plans.Add((group.Key, graces));
            if (settings is not null && GraceTypeFor(group.Key) != chosen.Kind.GraceType)
            {
                skipped.Add($"Bar {(int)group.Key.Voice.Bar.Index + 1} starts with this beat, which has no earlier beat to borrow time from, so its grace notes are on the beat.");
            }

            int barNumber = (int)group.Key.Voice.Bar.Index + 1;
            if (settings is not null)
            {
                skipped.AddRange(perStep.Where(entry => entry.Places.Count < group.Count())
                    .Select(entry => MissingSentence(barNumber, group.Count() - entry.Places.Count, entry.Step)));
                continue;
            }

            int leftNotes = group.Count() - graces.Min(places => places.Count);
            if (leftNotes > 0)
            {
                skipped.Add($"Left {leftNotes} {(leftNotes == 1 ? "note" : "notes")} in bar {barNumber} with no pitch a semitone below on the strings.");
            }
        }

        if (plans.Count == 0)
        {
            return EditResult.Refused(string.Join(" ", skipped));
        }

        Write(plans);
        // A sound change on the first beat of a bar moves to the grace note now in front of it.
        heldChanges!.Place(isBehindLongNotes: false);
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars, before: snapshot!.Faults);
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
        heldChanges?.Undo();
        heldChanges = null;
        foreach (var grace in added)
        {
            grace.Voice.Beats.Remove(grace);
        }

        snapshot!.Restore();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    /// <summary>Where one grace beat of a beat goes: a place for each selected note that has a note <paramref name="step"/> semitones from it (a drum hit: the same drum).</summary>
    private static List<GracePlace> PlacesFor(Beat main, List<Note> selected, int step)
    {
        var places = new List<GracePlace>();
        var staff = main.Voice.Bar.Staff;
        if (main.GraceType != GraceType.None)
        {
            return places;
        }

        if (staff.IsPercussion)
        {
            return [.. selected.Select(hit => new GracePlace(hit, 0, 0, 0))];
        }

        // A held note keeps its string: a grace note there would give it the grace note's fret.
        var taken = main.Notes.Where(note => note.IsTieDestination).Select(note => (int)note.String).ToHashSet();
        foreach (var note in selected)
        {
            int pitch = MusicReader.SoundingPitch(note) + step;
            if (pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber)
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
            places.Add(new GracePlace(note, stringNumber, fret, pitch));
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

    private void Write(List<(Beat Main, List<List<GracePlace>> Graces)> plans)
    {
        voices = [.. plans.Select(plan => plan.Main.Voice).Distinct()];
        bars = [.. voices.Select(voice => voice.Bar).Distinct()];
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats));
        heldChanges = HeldChanges.Take(bars);
        added.Clear();
        double nextBeatId = RhythmCommand.NextBeatId(plans[0].Main.Voice);
        double nextNoteId = NoteCommand.NextNoteId(plans[0].Main);
        foreach (var (main, graces) in plans)
        {
            // Each grace beat goes right before the main beat, so the first one chosen ends up first.
            foreach (var places in graces)
            {
                var grace = new Beat { Voice = main.Voice, Id = nextBeatId++, Duration = GraceDuration, GraceType = GraceTypeFor(main), Dynamics = main.Dynamics };
                foreach (var place in places)
                {
                    AddGraceNote(grace, place, nextNoteId++);
                }

                // A beat that was never finished has no play length, and a note held from further back would be let go at it.
                grace.UpdateDurations();
                main.Voice.Beats.Insert(main.Voice.Beats.IndexOf(main), grace);
                RhythmCommand.GiveRunningMarks(grace);
                added.Add(grace);
            }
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
    private GraceType GraceTypeFor(Beat main) => chosen.Kind.GraceType == GraceType.BeforeBeat && main.Index == 0 ? GraceType.OnBeat : chosen.Kind.GraceType;

    private static void AddGraceNote(Beat grace, GracePlace place, double noteId)
    {
        var staff = grace.Voice.Bar.Staff;
        var note = new Note { Id = noteId };
        if (staff.IsPercussion)
        {
            note.PercussionArticulation = place.Source.PercussionArticulation;
        }
        else if (staff.IsStringed)
        {
            note.String = place.String;
            note.Fret = place.Fret;
        }
        else
        {
            StaffPitch.SetWrittenPitch(note, staff, place.Pitch);
        }

        NoteCommand.CopySmallNoteSound(place.Source, note);
        grace.IsEmpty = false;
        grace.AddNote(note);
        NoteCommand.NumberNotes(grace);
    }

    private static string MissingSentence(int barNumber, int missing, int step)
    {
        string notes = missing == 1 ? "grace note" : "grace notes";
        string semitones = Math.Abs(step) == 1 ? "semitone" : "semitones";
        string has = missing == 1 ? "has" : "have";
        return string.Create(CultureInfo.InvariantCulture, $"Bar {barNumber}: {missing} {notes} of {step} {semitones} {has} no place on the strings.");
    }

    private string SkipSentence(Beat beat) =>
        beat.GraceType != GraceType.None
            ? "A grace note cannot have a grace note of its own."
            : $"No grace note {(settings is null ? "a semitone below" : "of that pitch")} fits in bar {(int)beat.Voice.Bar.Index + 1}.";
}

/// <summary>The kind of a grace note: an acciaccatura sounds before the beat (it borrows time from the beat before), an appoggiatura on the beat (it takes its time from the main note).</summary>
public sealed record GraceKind(string Name, GraceType GraceType)
{
    public static readonly GraceKind Acciaccatura = new("Acciaccatura (before the beat)", GraceType.BeforeBeat);

    public static readonly GraceKind Appoggiatura = new("Appoggiatura (on the beat)", GraceType.OnBeat);

    public static readonly IReadOnlyList<GraceKind> All = [Acciaccatura, Appoggiatura];
}

/// <summary>What the Grace notes dialog asks: the kind and the steps in semitones from the main note, one grace beat per step in order.</summary>
public sealed record GraceSettings(GraceKind Kind, IReadOnlyList<int> Steps)
{
    public const int MostGraceNotes = 4;

    /// <summary>What Add grace note does: one grace note a semitone below, before the beat.</summary>
    public static readonly GraceSettings Default = new(GraceKind.Acciaccatura, [-1]);
}

/// <summary>Where one note of a grace beat goes: the selected note it comes from, and its string, fret and pitch.</summary>
internal sealed record GracePlace(Note Source, int String, int Fret, int Pitch);

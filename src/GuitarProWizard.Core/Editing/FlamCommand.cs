using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Flam (FR-R10): a flam is a short grace hit on the same drum just before the main hit, as Guitar Pro writes it. Turned on, a grace beat (before the
/// beat; on the beat for the first beat of a bar, which has no earlier beat in its bar to borrow time from) with the same drums as the selected hits is put in
/// front of each selected beat (a grace beat that stands there already gets the drums); the grace beat takes no written time, so the bar keeps its
/// length. A flam is a grace hit of the same drum among the grace beats right before the hit. Turned off, the grace hits of the selected drums go, and a
/// grace beat that is empty then (a selected grace hit itself goes too). A hit that already has a flam is left when turning on; a beat that is not on a
/// drum track or is itself a grace beat is skipped and named. Undo puts the voices back as they were.
/// </summary>
public sealed class FlamCommand(IReadOnlyList<SelectedItem> items, bool isOn) : IEditCommand
{
    private const Duration FlamDuration = Duration.ThirtySecond;

    private BeatSnapshot? snapshot;
    private List<Bar> bars = [];
    private readonly List<Beat> added = [];
    private readonly List<Note> addedHits = [];
    private readonly List<(Voice Voice, int Index, Beat Beat)> removed = [];

    public string Description => isOn ? "Add flam" : "Remove flam";

    /// <summary>The new grace hits (valid after turning on), for the selection that follows the change.</summary>
    public IReadOnlyList<SelectedItem> Placed { get; private set; } = [];

    /// <summary>True when a grace beat right before the hit's beat holds the same drum: a flam.</summary>
    public static bool HasFlam(Note hit) => FlamBefore(hit).Count > 0;

    public EditResult Apply(Score score)
    {
        added.Clear();
        addedHits.Clear();
        removed.Clear();
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        return isOn ? TurnOn(score, notes) : TurnOff(score, notes);
    }

    public void Undo(Score score)
    {
        foreach (var grace in added)
        {
            grace.Voice.Beats.Remove(grace);
        }

        // Taken-out grace beats go back first, so every voice has its old length again; the snapshot then puts every beat as it was.
        foreach (var (voice, index, beat) in removed.OrderBy(entry => entry.Index))
        {
            voice.Beats.Insert(index, beat);
        }

        snapshot!.Restore();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    private EditResult TurnOn(Score score, List<Note> notes)
    {
        var skipped = new SkipReport();
        var plans = new List<(Beat Main, List<Note> Hits)>();
        foreach (var group in notes.GroupBy(note => note.Beat))
        {
            var beat = group.Key;
            if (!beat.Voice.Bar.Staff.IsPercussion)
            {
                skipped.Add(beat, SkipReason.NotDrum);
            }
            else if (beat.GraceType != GraceType.None)
            {
                skipped.Add(beat, SkipReason.Grace);
            }
            else if (group.Where(note => !HasFlam(note)).ToList() is { Count: > 0 } lacking)
            {
                plans.Add((beat, lacking));
            }
        }

        if (plans.Count == 0)
        {
            return EditResult.Refused(skipped.IsEmpty ? "The selected hits have a flam already." : skipped.Sentence());
        }

        Take(plans.Select(plan => plan.Main));
        WriteGraceBeats(plans);
        return Finish(score, skipped);
    }

    private EditResult TurnOff(Score score, List<Note> notes)
    {
        var skipped = new SkipReport();
        var graceHits = new List<Note>();
        foreach (var note in notes)
        {
            var beat = note.Beat;
            if (!beat.Voice.Bar.Staff.IsPercussion)
            {
                skipped.Add(beat, SkipReason.NotDrum);
                continue;
            }

            graceHits.AddRange(beat.GraceType != GraceType.None ? [note] : FlamBefore(note));
        }

        if (graceHits.Count == 0)
        {
            return EditResult.Refused(skipped.IsEmpty ? "The selected hits have no flam." : skipped.Sentence());
        }

        graceHits = [.. graceHits.Distinct()];
        var graces = graceHits.Select(note => note.Beat).Distinct().ToList();
        Take(graces);
        foreach (var note in graceHits)
        {
            note.Beat.RemoveNote(note);
        }

        var emptied = graces.Where(EmptyGraceBeats.IsOne).ToList();
        removed.AddRange(emptied.Select(grace => (grace.Voice, (int)grace.Index, grace)));
        // A text or a sound change on a grace beat that goes moves to the beat behind it.
        EmptyGraceBeats.Drop(emptied);
        return Finish(score, skipped);
    }

    /// <summary>Saves every beat of the voices the change touches, and remembers their bars.</summary>
    private void Take(IEnumerable<Beat> touched)
    {
        var voices = touched.Select(beat => beat.Voice).Distinct().ToList();
        bars = [.. voices.Select(voice => voice.Bar).Distinct()];
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats));
    }

    private EditResult Finish(Score score, SkipReport skipped)
    {
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars, before: snapshot!.Faults);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        NoteCommand.RefreshBars(bars);
        Placed = [.. addedHits.Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note)))];
        var result = EditResult.Done([.. bars.Select(bar => (int)bar.Index)]);
        return skipped.IsEmpty ? result : result with { Message = skipped.Sentence() };
    }

    private void WriteGraceBeats(List<(Beat Main, List<Note> Hits)> plans)
    {
        double nextBeatId = RhythmCommand.NextBeatId(plans[0].Main.Voice);
        double nextNoteId = NoteCommand.NextNoteId(plans[0].Main);
        foreach (var (main, hits) in plans)
        {
            var standing = main.Index > 0 && main.Voice.Beats[(int)main.Index - 1] is { GraceType: not GraceType.None } before ? before : null;
            var grace = standing ?? new Beat { Voice = main.Voice, Id = nextBeatId++, Duration = FlamDuration, GraceType = GraceTypeBefore(main), Dynamics = main.Dynamics };
            foreach (var hit in hits)
            {
                grace.IsEmpty = false;
                var small = new Note { Id = nextNoteId++, PercussionArticulation = hit.PercussionArticulation };
                NoteCommand.CopySmallNoteSound(hit, small);
                grace.AddNote(small);
                addedHits.Add(small);
            }

            NoteCommand.NumberNotes(grace);
            if (standing is not null)
            {
                continue;
            }

            main.Voice.Beats.Insert(main.Voice.Beats.IndexOf(main), grace);
            RhythmCommand.GiveRunningMarks(grace);
            added.Add(grace);
        }

        foreach (var voice in plans.Select(plan => plan.Main.Voice).Distinct())
        {
            RhythmCommand.Renumber(voice, 0);
        }
    }

    /// <summary>The grace hits of the hit's drum in the grace beats right before its beat, on a drum staff.</summary>
    private static List<Note> FlamBefore(Note hit)
    {
        var beat = hit.Beat;
        var found = new List<Note>();
        bool isDrumHit = beat.Voice.Bar.Staff.IsPercussion && beat.GraceType == GraceType.None;
        for (int index = (int)beat.Index - 1; isDrumHit && index >= 0 && beat.Voice.Beats[index].GraceType != GraceType.None; index--)
        {
            found.AddRange(beat.Voice.Beats[index].Notes.Where(note => note.PercussionArticulation == hit.PercussionArticulation));
        }

        return found;
    }

    /// <summary>The same rule as the grace notes of pitched tracks: the first beat of a bar has no earlier beat in its bar to borrow time from.</summary>
    private static GraceType GraceTypeBefore(Beat main) => main.Index == 0 ? GraceType.OnBeat : GraceType.BeforeBeat;
}

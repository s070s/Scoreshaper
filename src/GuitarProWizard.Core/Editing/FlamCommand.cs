using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Flam (FR-R10): a flam is a short grace hit on the same drum just before the main hit, as Guitar Pro writes it. Turned on, a grace beat (before the
/// beat; on the beat for the first beat of a bar, which has no earlier beat in its bar to borrow time from) with the same drums as the selected hits is put in
/// front of each selected beat; the grace beat takes no written time, so the bar keeps its length. Turned off, the grace beat in front of each selected
/// hit is taken out (a selected grace hit itself is taken out too). A hit that already has a flam is left when turning on; a beat that is not on a
/// drum track or is itself a grace beat is skipped and named. Undo puts the voices back as they were.
/// </summary>
public sealed class FlamCommand(IReadOnlyList<SelectedItem> items, bool isOn) : IEditCommand
{
    private const Duration FlamDuration = Duration.ThirtySecond;

    private BeatSnapshot? snapshot;
    private List<Bar> bars = [];
    private readonly List<Beat> added = [];
    private readonly List<(Voice Voice, int Index, Beat Beat)> removed = [];

    public string Description => isOn ? "Add flam" : "Remove flam";

    /// <summary>The new grace hits (valid after turning on), for the selection that follows the change.</summary>
    public IReadOnlyList<SelectedItem> Placed { get; private set; } = [];

    /// <summary>True when the hit's beat has a grace beat right before it: a flam.</summary>
    public static bool HasFlam(Beat beat) => FlamBefore(beat) is not null;

    public EditResult Apply(Score score)
    {
        added.Clear();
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
            else if (!HasFlam(beat))
            {
                plans.Add((beat, [.. group]));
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
        var graces = new List<Beat>();
        foreach (var beat in notes.Select(note => note.Beat).Distinct())
        {
            if (!beat.Voice.Bar.Staff.IsPercussion)
            {
                skipped.Add(beat, SkipReason.NotDrum);
                continue;
            }

            var grace = beat.GraceType != GraceType.None ? beat : FlamBefore(beat);
            if (grace is not null && !graces.Contains(grace))
            {
                graces.Add(grace);
            }
        }

        if (graces.Count == 0)
        {
            return EditResult.Refused(skipped.IsEmpty ? "The selected hits have no flam." : skipped.Sentence());
        }

        Take(graces);
        removed.AddRange(graces.Select(grace => (grace.Voice, (int)grace.Index, grace)));
        foreach (var grace in graces)
        {
            grace.Voice.Beats.Remove(grace);
        }

        foreach (var voice in graces.Select(grace => grace.Voice).Distinct())
        {
            RhythmCommand.Renumber(voice, 0);
        }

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
        Placed = [.. added.SelectMany(grace => grace.Notes.Select(note => new SelectedItem(BeatPosition.Of(grace), Selection.NoteKey(note))))];
        var result = EditResult.Done([.. bars.Select(bar => (int)bar.Index)]);
        return skipped.IsEmpty ? result : result with { Message = skipped.Sentence() };
    }

    private void WriteGraceBeats(List<(Beat Main, List<Note> Hits)> plans)
    {
        double nextBeatId = RhythmCommand.NextBeatId(plans[0].Main.Voice);
        double nextNoteId = NoteCommand.NextNoteId(plans[0].Main);
        foreach (var (main, hits) in plans)
        {
            var grace = new Beat { Voice = main.Voice, Id = nextBeatId++, Duration = FlamDuration, GraceType = GraceTypeBefore(main), Dynamics = main.Dynamics };
            foreach (var hit in hits)
            {
                grace.IsEmpty = false;
                var small = new Note { Id = nextNoteId++, PercussionArticulation = hit.PercussionArticulation };
                NoteCommand.CopySmallNoteSound(hit, small);
                grace.AddNote(small);
            }

            NoteCommand.NumberNotes(grace);
            main.Voice.Beats.Insert(main.Voice.Beats.IndexOf(main), grace);
            RhythmCommand.GiveRunningMarks(grace);
            added.Add(grace);
        }

        foreach (var voice in plans.Select(plan => plan.Main.Voice).Distinct())
        {
            RhythmCommand.Renumber(voice, 0);
        }
    }

    /// <summary>The grace beat right before the beat on a drum staff; null when there is none.</summary>
    private static Beat? FlamBefore(Beat beat)
    {
        int index = (int)beat.Index;
        bool isDrum = beat.Voice.Bar.Staff.IsPercussion;
        var before = isDrum && beat.GraceType == GraceType.None && index > 0 ? beat.Voice.Beats[index - 1] : null;
        return before is { GraceType: not GraceType.None } ? before : null;
    }

    /// <summary>The same rule as the grace notes of pitched tracks: the first beat of a bar has no earlier beat in its bar to borrow time from.</summary>
    private static GraceType GraceTypeBefore(Beat main) => main.Index == 0 ? GraceType.OnBeat : GraceType.BeforeBeat;
}

using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A slur over the selected notes, or the slur taken off. Each voice of the selection gets its own slur from its first to its last selected note (two or more notes are
/// needed). A Guitar Pro file keeps a slur as a mark on each beat from its start up to the beat before its end (alphaTab's "legato"), so the ends are always notes: a
/// slur whose end note is tied goes on to the end of the tie, and one that starts on a tied note starts at the start of the tie. The effect slur over three notes of
/// the format is not built: a Guitar Pro save loses it (probe EXP-013). One undo step.
/// </summary>
public sealed class SlurCommand(IReadOnlyList<SelectedItem> items, bool remove) : IEditCommand
{
    public const string TooFewSentence = "A slur needs at least two selected notes.";

    private readonly List<(BeatPosition Position, bool Before)> changed = [];
    private readonly FilledRestVoices restVoices = new();

    public string Description => remove ? "Remove slur" : "Add slur";

    public EditResult Apply(Score score)
    {
        string problem = Slurs(score, items, out var slurs);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (!remove)
        {
            slurs = HairpinCommand.WithRestsInUnusedBars(slurs, restVoices);
        }

        changed.Clear();
        foreach (var beat in slurs.SelectMany(slur => slur.Take(slur.Count - 1)).Where(beat => beat.IsLegatoOrigin == remove))
        {
            changed.Add((BeatPosition.Of(beat), beat.IsLegatoOrigin));
            beat.IsLegatoOrigin = !remove;
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(remove ? "The selected notes have no slur." : "The selected notes have this slur already.");
        }

        var bars = changed.Select(entry => Selection.Find(score, entry.Position)!.Voice.Bar).Distinct().ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
        return EditResult.Done([.. bars.Select(bar => (int)bar.Index).Order()]);
    }

    public void Undo(Score score)
    {
        var bars = new List<Bar>();
        foreach (var (position, before) in changed)
        {
            var beat = Selection.Find(score, position)!;
            beat.IsLegatoOrigin = before;
            bars.Add(beat.Voice.Bar);
        }

        BarRules.Finish(bars.Distinct().ToList());
        NoteCommand.RefreshBars(bars.Distinct().ToList());
        restVoices.Undo();
    }

    /// <summary>
    /// The beats of each slur the selection makes, first to last (the last one has no mark of its own): per voice, from the first to the last selected note, widened to
    /// whole ties. "" or the sentence that says why not.
    /// </summary>
    public static string Slurs(Score score, IReadOnlyList<SelectedItem> items, out List<List<Beat>> slurs)
    {
        slurs = [];
        string problem = HairpinCommand.Ranges(score, items, out var ranges, TooFewSentence);
        if (problem.Length > 0)
        {
            return problem;
        }

        foreach (var range in ranges)
        {
            var first = range[0];
            while (first.PreviousBeat is { } before && first.Notes.Any(note => note.IsTieDestination))
            {
                first = before;
            }

            var last = range[^1];
            while (last.NextBeat is { } after && last.Notes.Any(note => note.IsTieOrigin))
            {
                last = after;
            }

            slurs.Add(HairpinCommand.BeatsFromTo(first, last));
        }

        return "";
    }

    /// <summary>
    /// The range widened to the whole of its held notes, for a mark that a note keeps as long as it sounds: it goes on while every note of the next
    /// beat is held, and back while every note of the first beat is held.
    /// </summary>
    internal static List<Beat> OverHeldBeats(List<Beat> range)
    {
        var first = range[0];
        while (IsAllHeld(first) && first.PreviousBeat is { } before)
        {
            first = before;
        }

        var last = range[^1];
        while (last.NextBeat is { } after && IsAllHeld(after))
        {
            last = after;
        }

        return HairpinCommand.BeatsFromTo(first, last);
    }

    private static bool IsAllHeld(Beat beat) => beat.Notes.Count > 0 && beat.Notes.All(note => note.IsTieDestination);

    /// <summary>Whether every beat of every slur already has its mark (the line then takes the slur off).</summary>
    public static bool HaveAll(IEnumerable<List<Beat>> slurs) =>
        slurs.All(slur => slur.Take(slur.Count - 1).Where(beat => !BarRebuild.IsUnused(beat.Voice)).All(beat => beat.IsLegatoOrigin));
}

/// <summary>
/// Keeps slurs pointing at notes when notes are deleted: after a delete, a slur that now starts or ends on a rest is shortened to its nearest notes, and one left with
/// fewer than two notes is taken off. It only looks at the voices the delete touched. It records what it changed, so Undo puts the marks back.
/// </summary>
public sealed class SlurFollowsDelete
{
    private readonly List<(BeatPosition Position, bool Before)> changed = [];

    /// <summary>Moves the slur ends of the voices of the given beats; returns the 0-based indexes of the bars it changed.</summary>
    public IReadOnlyList<int> Apply(Score score, IEnumerable<BeatPosition> touched)
    {
        changed.Clear();
        var voices = touched.Select(position => (position.Track, position.Staff, position.Voice)).Distinct();
        foreach (var (track, staff, voice) in voices)
        {
            var bars = score.Tracks[track].Staves[staff].Bars;
            var firstBeat = bars.Select(bar => bar.Voices[voice]).SelectMany(voiceOfBar => voiceOfBar.Beats).FirstOrDefault();
            RepairVoice(firstBeat);
        }

        return FinishChangedBars(score);
    }

    /// <summary>
    /// The same repair for the slurs that touch one of the changed bars or the bar before it, in every voice. A bar number after the last one stands for the
    /// last bar. Returns the bars it changed.
    /// </summary>
    public IReadOnlyList<int> ApplyNear(Score score, IReadOnlyList<int> changedBars)
    {
        changed.Clear();
        int lastBar = score.MasterBars.Count - 1;
        if (changedBars.Count == 0 || lastBar < 0)
        {
            return [];
        }

        var near = changedBars.SelectMany(bar => new[] { bar - 1, bar }).Select(bar => Math.Clamp(bar, 0, lastBar)).Distinct().Order().ToList();
        var seen = new HashSet<Beat>();
        foreach (var staff in BarLayout.StavesOf(score))
        {
            var beats = near.Select(index => staff.Bars[index]).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
            foreach (var beat in beats.Where(beat => beat.IsLegatoOrigin))
            {
                RepairSlurAround(beat, seen);
            }
        }

        return changed.Count == 0 ? [] : FinishChangedBars(score);
    }

    private List<int> FinishChangedBars(Score score)
    {
        var barIndexes = changed.Select(entry => entry.Position.Bar).Distinct().Order().ToList();
        var barsToFinish = changed.Select(entry => Selection.Find(score, entry.Position)!.Voice.Bar).Distinct().ToList();
        BarRules.Finish(barsToFinish);
        NoteCommand.RefreshBars(barsToFinish);
        return barIndexes;
    }

    public void Undo(Score score)
    {
        var bars = new List<Bar>();
        foreach (var (position, before) in Enumerable.Reverse(changed))
        {
            var beat = Selection.Find(score, position)!;
            beat.IsLegatoOrigin = before;
            bars.Add(beat.Voice.Bar);
        }

        BarRules.Finish(bars.Distinct().ToList());
        NoteCommand.RefreshBars(bars.Distinct().ToList());
        changed.Clear();
    }

    private void RepairVoice(Beat? firstBeat)
    {
        for (var beat = firstBeat; beat is not null; beat = beat.NextBeat)
        {
            if (!beat.IsLegatoOrigin)
            {
                continue;
            }

            var slur = SlurFrom(beat, current => current.NextBeat);
            Repair(slur);
            beat = slur[^1];
        }
    }

    /// <summary>Repairs the whole slur the marked beat belongs to, once.</summary>
    private void RepairSlurAround(Beat beat, HashSet<Beat> seen)
    {
        if (seen.Contains(beat) || !beat.IsLegatoOrigin)
        {
            return;
        }

        var start = beat;
        while (BarRules.BeatBefore(start) is { IsLegatoOrigin: true } before)
        {
            start = before;
        }

        var slur = SlurFrom(start, BarRules.BeatAfter);
        seen.UnionWith(slur);
        Repair(slur);
    }

    /// <summary>A slur: the beats with the mark from <paramref name="first"/> on and the beat after the last of them, which ends it.</summary>
    private List<Beat> SlurFrom(Beat first, Func<Beat, Beat?> after)
    {
        var slur = new List<Beat>();
        var current = first;
        while (current is not null && current.IsLegatoOrigin)
        {
            slur.Add(current);
            current = after(current);
        }

        if (current is null)
        {
            // The marked beats run to the end of the song: no beat is left to end the slur, so the last marked beat has to be its end.
            Clear(slur[^1]);
        }
        else
        {
            slur.Add(current);
        }

        return slur;
    }

    /// <summary>Takes the marks off the rests at the start of the slur and moves its end back to the last note; a slur that ends where it started is gone.</summary>
    private void Repair(List<Beat> slur)
    {
        while (slur.Count > 1 && slur[0].Notes.Count == 0)
        {
            Clear(slur[0]);
            slur.RemoveAt(0);
        }

        while (slur.Count > 1 && slur[^1].Notes.Count == 0)
        {
            slur.RemoveAt(slur.Count - 1);
            Clear(slur[^1]);
        }

        if (slur.Count == 1)
        {
            Clear(slur[0]);
        }
    }

    private void Clear(Beat beat)
    {
        if (!beat.IsLegatoOrigin)
        {
            return;
        }

        changed.Add((BeatPosition.Of(beat), true));
        beat.IsLegatoOrigin = false;
    }
}

/// <summary>The slur line of the Technique menu and the slur as a mark the shared stage 3 rules know (hover tip, copy, Guitar Pro save check).</summary>
public static class SlurTool
{
    /// <summary>A beat that starts a slur to the next beat, as the hover tip and the save check read it.</summary>
    public static Stage3Mark Slur { get; } = new(
        "slur",
        beat => beat.IsLegatoOrigin ? "to the next note" : null,
        (beat, _) => beat.IsLegatoOrigin = true,
        beat => beat.IsLegatoOrigin = false);

    /// <summary>The line slurs the selected notes of each voice, or takes the slur off when every one of them has it already (the toggle rule of the other marks).</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string problem = SlurCommand.Slurs(screen.Score, screen.Selection.Items, out var slurs);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        return screen.Apply(new SlurCommand(screen.Selection.Items, SlurCommand.HaveAll(slurs)));
    }
}

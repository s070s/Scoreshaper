using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Swing belongs to a place in the bar, but each note carries its own delay, so a command that moves or adds notes would turn the swing round. Take before
/// the change notes which bars swing; Settle after the bars are finished takes the delay off the notes that left the off-beats and gives it to the ones
/// that came onto the off-beats of a bar that swung. A straight bar stays straight under music that is pushed into it; pasted notes, and notes that come into a
/// bar without notes, keep their swing on an off-beat. Only the swing part of a note's start changes.
/// </summary>
internal sealed class KeptSwing
{
    private static readonly int[] Units = [SwingMarks.EighthTicks, SwingMarks.SixteenthTicks];

    /// <summary>
    /// How one voice of one bar swung: the delay of each unit of <see cref="Units"/> (0 = none), whether it held no swung note at all, and whether it
    /// held no struck note at all.
    /// </summary>
    private sealed record BarSwing(int[] Delays, bool IsStraight, bool IsEmpty);

    private Dictionary<(Staff Staff, int Voice, int Bar), BarSwing> swings = [];
    private Dictionary<(Staff Staff, int Voice, int Bar, int Unit), int> answers = [];
    private Dictionary<Note, int> unitsOfNotes = [];

    // Swung notes that were off the off-beats already (moved by hand in the piano roll): they keep their delay while they stay where they are.
    private Dictionary<Note, (int Bar, int Start)> offPlace = [];
    private readonly PerformanceChanges changes = new();

    /// <summary>Notes the swing of these bars. Call it before the bars change.</summary>
    public static KeptSwing Take(IEnumerable<Bar> bars)
    {
        var kept = new KeptSwing();
        foreach (var bar in bars.Distinct())
        {
            for (int voice = 0; voice < bar.Voices.Count; voice++)
            {
                kept.TakeVoice(bar, voice);
            }
        }

        return kept;
    }

    /// <summary>The unit a swung note of the beat stands on the off-beat of; 0 when none does.</summary>
    public static int SwungUnitOf(Beat beat) =>
        Units.FirstOrDefault(unit => beat.Notes.Any(note => SwingOf(note) != 0 && SwingMarks.IsOffBeat(note, unit)));

    /// <summary>
    /// Puts the swing of these finished bars right. A note of <paramref name="leftAlone"/> keeps what it has. <paramref name="pasted"/> holds the beats
    /// that were put in as they were copied, each with the unit it swung with (0 = not known). Call it once: what was noted before is dropped at the end.
    /// </summary>
    public void Settle(IEnumerable<Bar> bars, IReadOnlySet<Note>? leftAlone = null, IReadOnlyDictionary<Beat, int>? pasted = null)
    {
        foreach (var bar in bars.Distinct())
        {
            foreach (var voice in bar.Voices)
            {
                var swing = SwingBefore(bar, (int)voice.Index);
                SettleVoice(voice, swing, leftAlone, pasted);
            }
        }

        ForgetWhatWasTaken();
    }

    /// <summary>Undo needs only the changes. A command stays in the undo list, so what was noted of the bars before would fill the memory in a long session.</summary>
    private void ForgetWhatWasTaken()
    {
        swings = [];
        answers = [];
        unitsOfNotes = [];
        offPlace = [];
    }

    public void Undo() => changes.Undo();

    private void TakeVoice(Bar bar, int voice)
    {
        int[] delays = [.. Units.Select(unit => DelayAt(bar.Staff, voice, (int)bar.Index, unit))];
        var notes = StruckNotes(bar.Voices[voice]).ToList();
        foreach (var note in notes.Where(note => SwingOf(note) != 0))
        {
            int own = Units.FirstOrDefault(unit => SwingMarks.IsOffBeat(note, unit));
            if (own == 0)
            {
                offPlace[note] = PlaceOf(note);
            }
            else
            {
                unitsOfNotes[note] = own;
            }
        }

        bool isStraight = delays.All(delay => delay == 0) && notes.All(note => SwingOf(note) == 0);
        swings[(bar.Staff, voice, (int)bar.Index)] = new BarSwing(delays, isStraight, notes.Count == 0);
    }

    /// <summary>
    /// The delay all struck off-beat notes of the unit carry in this bar, or in the nearest bar before it that has such notes; 0 when they differ or are straight.
    /// </summary>
    private int DelayAt(Staff staff, int voice, int barIndex, int unit)
    {
        int delay = 0;
        var walked = new List<(Staff, int, int, int)>();
        for (int index = barIndex; index >= 0; index--)
        {
            if (answers.TryGetValue((staff, voice, index, unit), out delay))
            {
                break;
            }

            walked.Add((staff, voice, index, unit));
            var found = OffBeatDelays(staff.Bars[index], voice, unit);
            if (found.Count > 0)
            {
                delay = found.All(other => other == found[0]) ? found[0] : 0;
                break;
            }
        }

        walked.ForEach(key => answers[key] = delay);
        return delay;
    }

    private static List<int> OffBeatDelays(Bar bar, int voice, int unit) => voice < bar.Voices.Count
        ? [.. StruckNotes(bar.Voices[voice]).Where(note => SwingMarks.IsOffBeat(note, unit)).Select(SwingOf)]
        : [];

    /// <summary>How the bar swung; a bar the command added takes the answer of the bar before it.</summary>
    private BarSwing SwingBefore(Bar bar, int voice)
    {
        for (int index = (int)bar.Index; index >= 0; index--)
        {
            if (swings.TryGetValue((bar.Staff, voice, index), out var swing))
            {
                return index == bar.Index ? swing : swing with { IsEmpty = true };
            }
        }

        return new BarSwing(new int[Units.Length], true, true);
    }

    private void SettleVoice(Voice voice, BarSwing swing, IReadOnlySet<Note>? leftAlone, IReadOnlyDictionary<Beat, int>? pasted)
    {
        foreach (var beat in voice.Beats.Where(beat => beat.GraceType == GraceType.None))
        {
            var notes = beat.Notes.Where(note => !note.IsTieDestination && leftAlone?.Contains(note) != true).ToList();
            int? pastedUnit = pasted is not null && pasted.TryGetValue(beat, out int unit) ? unit : null;
            SettleBeat(notes, swing, pastedUnit);
        }
    }

    /// <summary>Settles the notes of one beat. Its grace notes move by as much as the first changed note, so they keep their distance.</summary>
    private void SettleBeat(List<Note> notes, BarSwing swing, int? pastedUnit)
    {
        var changed = notes.Select(note => (Note: note, Delay: NewDelay(note, swing, pastedUnit))).Where(entry => entry.Delay is not null).ToList();
        if (changed.Count == 0)
        {
            return;
        }

        int before = OffsetOf(changed[0].Note);
        foreach (var (note, delay) in changed)
        {
            changes.Write(note, SwingMarks.WithSwing(NotePerformances.Get(note) ?? new NotePerformance(), delay!.Value));
        }

        int moved = OffsetOf(changed[0].Note) - before;
        foreach (var grace in GraceNotesBefore.Of(changed.Select(entry => entry.Note)))
        {
            var now = NotePerformances.Get(grace) ?? new NotePerformance();
            changes.Write(grace, now with { OffsetTicks = now.OffsetTicks + moved, SwingTicks = changed[0].Delay!.Value });
        }
    }

    /// <summary>The swing delay the note gets now; null when it stays as it is.</summary>
    private int? NewDelay(Note note, BarSwing swing, int? pastedUnit)
    {
        if (SwingOf(note) != 0)
        {
            bool isKept = pastedUnit is { } unit ? IsOnOffBeat(note, unit) : KeepsSwing(note, swing);
            return isKept ? null : 0;
        }

        for (int index = 0; index < Units.Length; index++)
        {
            if (swing.Delays[index] != 0 && SwingMarks.IsOffBeat(note, Units[index]))
            {
                return swing.Delays[index];
            }
        }

        return null;
    }

    private bool KeepsSwing(Note note, BarSwing swing)
    {
        if (offPlace.TryGetValue(note, out var place) && place == PlaceOf(note))
        {
            return true;
        }

        // A bar without a struck note was not a straight bar to keep straight.
        if (swing.IsStraight && !swing.IsEmpty)
        {
            return false;
        }

        if (unitsOfNotes.TryGetValue(note, out int own) || swing.IsEmpty)
        {
            return IsOnOffBeat(note, own);
        }

        // A copy or a piece of a note: the units the bar swings, or any unit in a bar swung only in part.
        var swung = Units.Where((_, index) => swing.Delays[index] != 0).ToList();
        return (swung.Count > 0 ? swung : [.. Units]).Any(unit => SwingMarks.IsOffBeat(note, unit));
    }

    /// <summary>True on an off-beat of the unit; of any unit when it is not known (0).</summary>
    private static bool IsOnOffBeat(Note note, int unit) =>
        unit != 0 ? SwingMarks.IsOffBeat(note, unit) : Units.Any(any => SwingMarks.IsOffBeat(note, any));

    private static IEnumerable<Note> StruckNotes(Voice voice) => voice.Beats.Where(beat => beat.GraceType == GraceType.None)
        .SelectMany(beat => beat.Notes).Where(note => !note.IsTieDestination);

    private static (int Bar, int Start) PlaceOf(Note note) => ((int)note.Beat.Voice.Bar.Index, (int)Math.Round(TupletTime.StartInMeasure(note.Beat)));

    private static int SwingOf(Note note) => NotePerformances.Get(note)?.SwingTicks ?? 0;

    private static int OffsetOf(Note note) => NotePerformances.Get(note)?.OffsetTicks ?? 0;
}

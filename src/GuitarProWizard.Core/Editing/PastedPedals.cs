using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The sustain pedal of one copied keyboard staff: the stretches with the pedal down, in ticks from the start of the first copied bar.</summary>
internal sealed record ClipPedals(int TrackOffset, int Staff, List<(long Start, long End)> Stretches);

/// <summary>
/// The sustain pedal that goes along with bars copied whole. Pasted bar to bar on a keyboard track it replaces the pedal of that time, as a recorded take
/// does: the old pedal ends where the pasted time starts and goes on after it.
/// </summary>
internal sealed class PastedPedals
{
    private readonly List<SustainPedalCommand> applied = [];

    /// <summary>The pedal stretches of the copied bars of every selected keyboard staff, cut at the start and the end of the copy.</summary>
    public static List<ClipPedals> Read(Score score, IEnumerable<Bar> selectedBars, int firstTrack, int firstBar, int barCount)
    {
        var staves = selectedBars.Select(bar => bar.Staff).Where(staff => RollSustainPedals.IsKeyboard(staff.Track)).Distinct().ToList();
        if (staves.Count == 0)
        {
            return [];
        }

        var time = RollTimeMap.From(score);
        long from = time.BarStart(firstBar);
        long to = time.BarEnd(firstBar + barCount - 1);
        return
        [
            .. staves.Select(staff => new ClipPedals((int)staff.Track.Index - firstTrack, (int)staff.Index,
                RollSustainPedals.SpansOf(score, (int)staff.Track.Index, (int)staff.Index, time)
                    .Select(span => (Start: Math.Max(span.Start, from) - from, End: Math.Min(span.EndOrSongEnd(time.SongEnd), to) - from))
                    .Where(stretch => stretch.End > stretch.Start)
                    .ToList())),
        ];
    }

    /// <summary>Writes the copied pedal into the bars the paste wrote; <paramref name="written"/> are its voices. Returns the changed bars.</summary>
    public List<int> Write(Score score, ClipboardContent content, BeatPosition cursor, List<Voice> written)
    {
        var changed = new HashSet<int>();
        foreach (var pedals in content.Pedals)
        {
            var staff = score.Tracks.ElementAtOrDefault(cursor.Track + pedals.TrackOffset)?.Staves
                .ElementAtOrDefault(content.TargetStaff(pedals.TrackOffset, pedals.Staff, cursor));
            if (staff is null || !RollSustainPedals.IsKeyboard(staff.Track))
            {
                continue;
            }

            // The marks belong to the whole staff: without a press to bring, music of another voice keeps its pedal.
            var others = staff.Bars.Skip(cursor.Bar).Take(content.PedalBars).SelectMany(bar => bar.Voices).Where(voice => !written.Contains(voice));
            if (pedals.Stretches.Count == 0 && others.Any(voice => voice.Beats.Any(beat => beat.Notes.Count > 0)))
            {
                continue;
            }

            var time = RollTimeMap.From(score);
            long from = time.BarStart(cursor.Bar);
            long to = time.BarEnd(cursor.Bar + content.PedalBars - 1);
            Clear(score, staff, from, to, changed);
            foreach (var (start, end) in pedals.Stretches)
            {
                Press(score, staff, from + start, Math.Min(from + end, to), changed);
            }
        }

        return [.. changed];
    }

    public void Undo(Score score)
    {
        for (int index = applied.Count - 1; index >= 0; index--)
        {
            applied[index].Undo(score);
        }

        applied.Clear();
    }

    /// <summary>Lifts the pedal for the stretch: a press that began before it is cut at its start, one that goes on after it begins again at its end.</summary>
    private void Clear(Score score, Staff staff, long from, long to, HashSet<int> changed)
    {
        var time = RollTimeMap.From(score);
        var overlapping = RollSustainPedals.SpansOf(score, (int)staff.Track.Index, (int)staff.Index, time)
            .Where(old => old.Start < to && old.EndOrSongEnd(time.SongEnd) > from).ToList();
        if (overlapping.Count == 0)
        {
            return;
        }

        Run(score, new SustainPedalCommand((int)staff.Track.Index, (int)staff.Index, from, to, isOn: false), changed);
        Press(score, staff, overlapping[0].Start, from, changed);
        Press(score, staff, to, overlapping[^1].EndOrSongEnd(time.SongEnd), changed);
    }

    /// <summary>One press from start to end, not joined with one that only touches it; nothing when the stretch has no time.</summary>
    private void Press(Score score, Staff staff, long start, long end, HashSet<int> changed)
    {
        if (end > start)
        {
            Run(score, new SustainPedalCommand((int)staff.Track.Index, (int)staff.Index, start, end, isOn: true, joinsTouching: false), changed);
        }
    }

    private void Run(Score score, SustainPedalCommand command, HashSet<int> changed)
    {
        var result = command.Apply(score);
        if (!result.Success)
        {
            return;
        }

        applied.Add(command);
        changed.UnionWith(result.ChangedBars);
    }
}

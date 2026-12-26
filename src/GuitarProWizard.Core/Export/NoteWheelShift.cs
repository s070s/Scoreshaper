using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Moves the wheel events alphaTab made for a beat (bend, slide, whammy bar, vibrato) along with its notes when their playing start is moved. Each event
/// moves at most once and never reaches into the next note.
/// </summary>
internal static class NoteWheelShift
{
    /// <summary>A note the values move: its beat, where that beat is written in this pass, its note-on (not moved yet) and by how much it moves.</summary>
    public sealed record MovedNote(Beat Beat, double BeatStart, NoteOnEvent On, int Offset);

    /// <summary>One track's events before any note moves.</summary>
    private sealed record Written(NotePerformanceMidi.TrackIndex Index, PairedNotesHandler Handler, Dictionary<NoteOnEvent, int> Offsets,
        Dictionary<double, List<NoteOnEvent>> Writers, HashSet<MidiEvent> Removed);

    /// <summary>A wheel event to move by <c>Shift</c>, or to leave out when it would then reach <c>Limit</c>.</summary>
    private sealed record Move(PitchBendEvent Bend, double Shift, double Limit);

    /// <summary>Call this while the notes of the track are still where alphaTab wrote them.</summary>
    public static void Apply(IReadOnlyList<MovedNote> moved, NotePerformanceMidi.TrackIndex index, PairedNotesHandler handler, HashSet<MidiEvent> removed)
    {
        var offsets = moved.ToDictionary(note => note.On, note => note.Offset);
        var written = new Written(index, handler, offsets, NotesThatSetTheWheel(index, handler), removed);
        var decided = new HashSet<PitchBendEvent>();
        var moves = BeatsToLookAt(moved).SelectMany(beat => MovesOf(beat.Beat, beat.Start, written)).Where(move => decided.Add(move.Bend)).ToList();

        // Only now, as the lists above are searched by the old ticks.
        foreach (var (bend, shift, limit) in moves)
        {
            double tick = Math.Max(0, bend.Tick + shift);
            if (tick >= limit)
            {
                removed.Add(bend);
                continue;
            }

            bend.Tick = tick;
        }
    }

    /// <summary>The moved beats, and before a note that starts earlier also the beat before it, whose line must end there.</summary>
    private static IEnumerable<(Beat Beat, double Start)> BeatsToLookAt(IReadOnlyList<MovedNote> moved)
    {
        foreach (var note in moved.Where(note => note.Offset != 0))
        {
            yield return (note.Beat, note.BeatStart);
            if (note.Offset < 0 && note.Beat.PreviousBeat is { } before)
            {
                yield return (before, note.BeatStart - before.PlaybackDuration);
            }
        }
    }

    /// <summary>By channel, in time order: the notes that set the wheel at their own start.</summary>
    private static Dictionary<double, List<NoteOnEvent>> NotesThatSetTheWheel(NotePerformanceMidi.TrackIndex index, PairedNotesHandler handler)
    {
        var atTick = index.WheelByChannel.Values.SelectMany(bends => bends).ToLookup(bend => ((double)bend.Channel, bend.Tick));
        return index.AllOn
            .Where(on => atTick[(on.Channel, on.Tick)].Any(bend => IsFor(bend, [on.NoteKey], handler)))
            .GroupBy(on => (double)on.Channel)
            .ToDictionary(group => group.Key, group => group.ToList());
    }

    private static bool IsFor(PitchBendEvent bend, HashSet<double> keys, PairedNotesHandler handler) =>
        handler.ChannelBends.Contains(bend) || (handler.WheelKeys.TryGetValue(bend, out double key) && keys.Contains(key));

    /// <summary>All wheel events of the beat on one channel move together, by the shift of the beat's note on that channel that sounds first.</summary>
    private static IEnumerable<Move> MovesOf(Beat beat, double beatStart, Written written)
    {
        double window = Math.Max(beat.PlaybackDuration, 1);
        double end = beatStart + beat.PlaybackDuration;
        var keys = beat.Notes.Select(NotePerformanceMidi.KeyOf).ToHashSet();
        var ons = beat.Notes.Where(NoteEvents.HasOwnStart)
            .Select(note => NotePerformanceMidi.Nearest(written.Index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(note)) ?? [], beatStart, window, []))
            .OfType<NoteOnEvent>();
        foreach (var channel in ons.GroupBy(on => (double)on.Channel))
        {
            var first = channel.MinBy(on => on.Tick + written.Offsets.GetValueOrDefault(on))!;
            int shift = written.Offsets.GetValueOrDefault(first);
            double limit = FollowingStart(channel.Key, end, window, written);
            foreach (var bend in WheelOfBeat(channel.Key, channel.Min(on => on.Tick), end, keys, written))
            {
                yield return new Move(bend, shift, limit);
            }
        }
    }

    private static IEnumerable<PitchBendEvent> WheelOfBeat(double channel, double from, double end, HashSet<double> keys, Written written)
    {
        var wheel = written.Index.WheelByChannel.GetValueOrDefault(channel) ?? [];
        var keysAtEnd = written.Index.AllOn.Skip(NotePerformanceMidi.FirstAtOrAfter(written.Index.AllOn, end))
            .TakeWhile(on => on.Tick == end).Where(on => on.Channel == channel).Select(on => (double)on.NoteKey).ToHashSet();
        return wheel.Skip(NotePerformanceMidi.FirstAtOrAfter(wheel, from))
            .TakeWhile(bend => bend.Tick <= end)
            .Where(bend => bend.Tick < end || IsEndOfOwnGlide(bend, keysAtEnd, written.Handler))
            .Where(bend => !written.Removed.Contains(bend) && IsFor(bend, keys, written.Handler));
    }

    /// <summary>Whether an event at the beat's end is the end of its own glide and not the value a note that starts there sets.</summary>
    private static bool IsEndOfOwnGlide(PitchBendEvent bend, HashSet<double> keysAtEnd, PairedNotesHandler handler) =>
        keysAtEnd.Count == 0 || (handler.WheelKeys.TryGetValue(bend, out double key) && !keysAtEnd.Contains(key));

    /// <summary>Where the next note that sets the wheel starts after its own move; the largest number when none comes soon.</summary>
    private static double FollowingStart(double channel, double end, double window, Written written)
    {
        var writers = written.Writers.GetValueOrDefault(channel) ?? [];
        return writers.Skip(NotePerformanceMidi.FirstAtOrAfter(writers, end))
            .TakeWhile(on => on.Tick < end + window)
            .Select(on => (double)Math.Max(0, on.Tick + written.Offsets.GetValueOrDefault(on)))
            .DefaultIfEmpty(double.MaxValue)
            .Min();
    }
}

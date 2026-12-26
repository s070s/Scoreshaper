using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab spreads an arpeggio over the strings of a chord only, so the notes of a piano or another part without strings start together. Their note-ons are
/// moved apart in the MIDI it generated: from the lowest to the highest note, or the other way round for the other direction. Tied notes are left alone.
/// </summary>
internal static class ArpeggioSpread
{
    private sealed record Start(NoteOnEvent On, double Tick);

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var beats = ScoreFacts.AllBeats(score).Where(IsArpeggio).ToList();
        if (beats.Count == 0)
        {
            return;
        }

        var passes = new PlayedPasses(lookup);
        var indexes = new Dictionary<int, NotePerformanceMidi.TrackIndex>();
        var claimed = new HashSet<MidiEvent>();
        var starts = new List<Start>();
        foreach (var beat in beats)
        {
            int trackIndex = (int)beat.Voice.Bar.Staff.Track.Index;
            if (trackIndex >= midiFile.Tracks.Count)
            {
                continue;
            }

            if (!indexes.TryGetValue(trackIndex, out var index))
            {
                index = indexes[trackIndex] = new NotePerformanceMidi.TrackIndex(midiFile.Tracks[trackIndex]);
            }

            foreach (var pass in passes.Of(beat.Voice.Bar))
            {
                double start = pass.Start + OpeningGraces.HeardStart(beat, pass.Start) + tickShift;
                starts.AddRange(Spread(beat, start, index, claimed));
            }
        }

        // Moved only now: the search above needs the events in time order.
        foreach (var (on, tick) in starts)
        {
            on.Tick = tick;
            if (pairs.TryGetValue(on, out var off))
            {
                off.Tick = Math.Max(off.Tick, tick + 1);
            }
        }

        foreach (int trackIndex in indexes.Keys)
        {
            NotePerformanceMidi.Rewrite(midiFile.Tracks[trackIndex], midiFile.Tracks[trackIndex].Events);
        }
    }

    private static bool IsArpeggio(Beat beat) =>
        beat.BrushType is BrushType.ArpeggioUp or BrushType.ArpeggioDown && beat.BrushDuration > 0 && beat.Notes.Count > 1;

    /// <summary>The new places of the note-ons of one chord as it is played once.</summary>
    private static List<Start> Spread(Beat beat, double start, NotePerformanceMidi.TrackIndex index, HashSet<MidiEvent> claimed)
    {
        var notes = beat.Notes.Where(note => !note.IsStringed && !note.IsPercussion && NoteEvents.HasOwnStart(note) && !NoteStrokes.IsPlayedInStrokes(note));
        var ordered = beat.BrushType == BrushType.ArpeggioUp
            ? notes.OrderByDescending(NotePerformanceMidi.KeyOf).ToList()
            : notes.OrderBy(NotePerformanceMidi.KeyOf).ToList();
        var found = new List<NoteOnEvent>();
        foreach (var note in ordered)
        {
            var candidates = index.OnByKey.GetValueOrDefault(NotePerformanceMidi.KeyOf(note)) ?? [];
            if (NotePerformanceMidi.Nearest(candidates, start, 1, claimed) is { } on)
            {
                claimed.Add(on);
                found.Add(on);
            }
        }

        // The last note starts within the chord's own length.
        double room = Math.Max(0, Math.Min(beat.BrushDuration, beat.PlaybackDuration / 2));
        double step = found.Count < 2 ? 0 : room / (found.Count - 1);
        return [.. found.Select((on, position) => new Start(on, start + Math.Floor(position * step)))];
    }
}

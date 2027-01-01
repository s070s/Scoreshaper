using System.Runtime.CompilerServices;
using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes playing hold the time of a fermata. alphaTab draws a fermata but plays it at the normal speed, so the tempo is slowed over the fermata's beat in the MIDI that
/// alphaTab generated: from the fermata to the next struck note the clock runs (1 + the fermata's length) times as slow, and the tempo of the song is back there. The ticks of the notes do not
/// move, so every place in the song stays where it was; only the clock runs slower there. A repeat holds each time its bar is played. A song without fermatas is not touched.
/// </summary>
internal static class FermataHold
{
    private const double DefaultBeatsPerMinute = 120;

    private sealed record Span(double Start, double End, double Slowdown);

    /// <summary>The fermata lengths of a bar as worked out while all tracks were there, by place in the bar (see <see cref="KeepLengths(Score)"/>).</summary>
    private static readonly ConditionalWeakTable<MasterBar, Dictionary<double, double>> KeptLengths = new();

    /// <summary>
    /// Works out every fermata's length on a song that still holds all its tracks and keeps it with the bar, so a part made from these bars waits as long
    /// as the whole band does.
    /// </summary>
    public static void KeepLengths(Score score)
    {
        for (int index = 0; index < score.MasterBars.Count; index++)
        {
            KeepLengths(score, index);
        }
    }

    /// <summary>The same for one bar.</summary>
    public static void KeepLengths(Score score, int masterBarIndex)
    {
        var masterBar = score.MasterBars[masterBarIndex];
        if (masterBar.Fermata is not { } fermatas)
        {
            return;
        }

        var lengths = new Dictionary<double, double>();
        foreach (double offset in fermatas.Keys())
        {
            lengths[offset] = WorkedOutDuration(score, masterBarIndex, offset);
        }

        KeptLengths.AddOrUpdate(masterBar, lengths);
    }

    /// <summary>A bar that is made as a copy of another one keeps its lengths.</summary>
    public static void Carry(MasterBar from, MasterBar to)
    {
        if (KeptLengths.TryGetValue(from, out var lengths))
        {
            KeptLengths.AddOrUpdate(to, lengths);
        }
    }

    /// <summary>
    /// How many times slower the clock runs under this beat because a fermata starts with it and holds it to its end; 1 else.
    /// Tremolo picking and trills strike that many times as often, so they keep their speed and go on for longer.
    /// </summary>
    public static double SlowdownOf(Beat beat)
    {
        var masterBar = beat.Voice.Bar.MasterBar;
        if (masterBar.Fermata is not { } fermatas)
        {
            return 1;
        }

        foreach (double offset in fermatas.Keys())
        {
            if (beat.DisplayStart != offset && beat.PlaybackStart != offset)
            {
                continue;
            }

            bool isHeld = beat.DisplayDuration <= DurationAt(beat.Voice.Bar.Staff.Track.Score, (int)masterBar.Index, offset);
            return isHeld ? SlowdownBy(fermatas.Get(offset)!) : 1;
        }

        return 1;
    }

    private static double SlowdownBy(Fermata fermata) => 1 + fermata.Length;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var spans = SpansOf(score, lookup, tickShift);
        if (spans.Count == 0 || midiFile.Tracks.Count == 0)
        {
            return;
        }

        var originals = midiFile.Tracks.SelectMany(track => track.Events).OfType<TempoChangeEvent>().OrderBy(tempo => tempo.Tick).ToList();
        var tempoTrack = midiFile.Tracks.FirstOrDefault(track => track.Events.OfType<TempoChangeEvent>().Any()) ?? midiFile.Tracks[0];
        foreach (var span in spans)
        {
            // A step of a gradual change can lie inside a long beat: it is slowed like the rest of the beat.
            SlowInside(tempoTrack, originals, span);
            // The tempo of the song is set again at the end of the beat, unless a change of the song is already there.
            tempoTrack.AddEvent(new TempoChangeEvent(span.Start, SlowedMicroseconds(TempoAt(originals, span.Start), span.Slowdown)));
            if (!originals.Any(tempo => tempo.Tick == span.End))
            {
                tempoTrack.AddEvent(new TempoChangeEvent(span.End, 60000000.0 / TempoAt(originals, span.End)));
            }
        }
    }

    private static void SlowInside(MidiTrack tempoTrack, List<TempoChangeEvent> originals, Span span)
    {
        foreach (var inside in originals.Where(tempo => tempo.Tick > span.Start && tempo.Tick < span.End))
        {
            tempoTrack.Events.Remove(inside);
            tempoTrack.AddEvent(new TempoChangeEvent(inside.Tick, SlowedMicroseconds(inside.BeatsPerMinute, span.Slowdown)));
        }
    }

    /// <summary>The length of a quarter note at the slowed tempo, never longer than a MIDI file can hold.</summary>
    private static double SlowedMicroseconds(double beatsPerMinute, double slowdown) =>
        60000000.0 / Math.Max(Building.TempoScaler.LowestMidiTempo, beatsPerMinute / slowdown);

    /// <summary>The tempo of the song in force at a tick (before any slowing).</summary>
    private static double TempoAt(List<TempoChangeEvent> originals, double tick) =>
        originals.LastOrDefault(tempo => tempo.Tick <= tick)?.BeatsPerMinute ?? DefaultBeatsPerMinute;

    /// <summary>The beats that hold, in the order they are played: where they start (with the lead-in shift) and end in ticks, and how many times slower the clock runs.</summary>
    private static List<Span> SpansOf(Score score, MidiTickLookup lookup, double tickShift)
    {
        var spans = new List<Span>();
        foreach (var pass in lookup.MasterBars)
        {
            if (pass.MasterBar.Fermata is not { } fermatas)
            {
                continue;
            }

            foreach (double offset in fermatas.Keys().OrderBy(key => key))
            {
                double duration = DurationAt(score, (int)pass.MasterBar.Index, offset);
                if (duration > 0)
                {
                    double start = pass.Start + offset + tickShift;
                    spans.Add(new Span(start, start + duration, SlowdownBy(fermatas.Get(offset)!)));
                }
            }
        }

        return spans;
    }

    /// <summary>The kept length of the fermata at this place, else the one worked out from the tracks of the score.</summary>
    private static double DurationAt(Score score, int masterBarIndex, double offset) =>
        KeptLengths.TryGetValue(score.MasterBars[masterBarIndex], out var kept) && kept.TryGetValue(offset, out double length)
            ? length
            : WorkedOutDuration(score, masterBarIndex, offset);

    /// <summary>
    /// The ticks the fermata at this place of the bar holds (0 when no beat starts there): up to the next struck note of any track, but no longer than the
    /// longest note that starts at the fermata. Measured on the written places; grace notes do not count. An empty beat (an unused voice, a new bar) has no
    /// notes, so it counts as a rest: alone at its place it is held up to the next struck note or the end of the bar.
    /// </summary>
    private static double WorkedOutDuration(Score score, int masterBarIndex, double offset)
    {
        var beats = score.Tracks.SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars[masterBarIndex].Voices)
            .SelectMany(voice => voice.Beats)
            .Where(beat => beat.GraceType == GraceType.None)
            .ToList();
        // A song saved earlier can have the fermata at the sounding start of its beat.
        var atFermata = beats.Where(beat => beat.DisplayStart == offset || beat.PlaybackStart == offset).ToList();
        if (atFermata.Count == 0)
        {
            return 0;
        }

        double barEnd = score.MasterBars[masterBarIndex].CalculateDuration();
        double end = beats.Where(beat => beat.DisplayStart > offset && beat.Notes.Any(note => !note.IsTieDestination))
            .Select(beat => beat.DisplayStart)
            .DefaultIfEmpty(barEnd)
            .Min();
        var notes = atFermata.Where(beat => beat.Notes.Count > 0).ToList();
        return notes.Count == 0 ? end - offset : Math.Min(end - offset, notes.Max(beat => beat.DisplayDuration));
    }
}

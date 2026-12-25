using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes playing hold the time of a fermata. alphaTab draws a fermata but plays it at the normal speed, so the tempo is slowed over the fermata's beat in the MIDI that
/// alphaTab generated: the beat lasts (1 + the fermata's length) times as long, and the tempo of the song is back at the end of the beat. The ticks of the notes do not
/// move, so every place in the song stays where it was; only the clock runs slower there. A repeat holds each time its bar is played. A song without fermatas is not touched.
/// </summary>
internal static class FermataHold
{
    private const double DefaultBeatsPerMinute = 120;

    private sealed record Span(double Start, double End, double Slowdown);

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
            tempoTrack.AddEvent(new TempoChangeEvent(span.Start, 60000000.0 / (TempoAt(originals, span.Start) / span.Slowdown)));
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
            tempoTrack.AddEvent(new TempoChangeEvent(inside.Tick, 60000000.0 / (inside.BeatsPerMinute / span.Slowdown)));
        }
    }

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
                    spans.Add(new Span(start, start + duration, 1 + fermatas.Get(offset)!.Length));
                }
            }
        }

        return spans;
    }

    /// <summary>The longest beat that starts at the time in any track, in ticks (0 when none does).</summary>
    private static double DurationAt(Score score, int masterBarIndex, double offset) =>
        score.Tracks.SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars[masterBarIndex].Voices)
            .SelectMany(voice => voice.Beats)
            .Where(beat => beat.PlaybackStart == offset)
            .Select(beat => beat.PlaybackDuration)
            .DefaultIfEmpty(0)
            .Max();
}

using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes playing follow a gradual tempo change. alphaTab reads and keeps such a mark but writes one tempo per mark, so the tempo would jump at the next
/// one; the steps of <see cref="TempoCurve"/> are added to the MIDI that alphaTab generated, each time a bar is played. The song is not changed, so a
/// Guitar Pro save keeps the gradual mark. A song without one is not touched.
/// </summary>
internal static class GradualTempo
{
    private const double MicrosecondsPerMinute = 60000000.0;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var curve = new TempoCurve(score);
        if (!curve.HasGradualChange || midiFile.Tracks.Count == 0)
        {
            return;
        }

        var tempoTrack = midiFile.Tracks.FirstOrDefault(track => track.Events.OfType<TempoChangeEvent>().Any()) ?? midiFile.Tracks[0];
        // One tempo at a tick: the ones alphaTab wrote for the marks stay.
        var taken = tempoTrack.Events.OfType<TempoChangeEvent>().Select(tempo => Math.Round(tempo.Tick)).ToHashSet();
        foreach (var pass in lookup.MasterBars)
        {
            double barStart = curve.BarStart((int)pass.MasterBar.Index);
            double barEnd = curve.BarStart((int)pass.MasterBar.Index + 1);
            foreach (var change in curve.ChangesIn(barStart, barEnd))
            {
                double tick = pass.Start + (change.Tick - barStart) + tickShift;
                if (taken.Add(Math.Round(tick)))
                {
                    tempoTrack.AddEvent(new TempoChangeEvent(tick, MicrosecondsPerMinute / change.BeatsPerMinute));
                }
            }
        }
    }
}

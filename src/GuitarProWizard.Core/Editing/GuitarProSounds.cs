using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The sounds a Guitar Pro save cannot keep: the file writer (alphaTab) stores a track's sound through its own table of Guitar Pro sounds, so some General MIDI programs
/// come back as another one (program 29, overdriven guitar, as 25, steel guitar). A MIDI file keeps every program. The save compares the song it wrote with the one it reads
/// back and names each sound that changed, as one more part of the save's rounding warning (<see cref="NotePerformanceRounding"/>).
/// </summary>
internal static class GuitarProSounds
{
    /// <summary>The parts of the warning: each track's sound, and each sound change at a later bar, that the written song has as another sound (or not at all) when it is read back.</summary>
    public static List<string> ChangedParts(Score written, Score reopened)
    {
        var parts = new List<string>();
        for (int index = 0; index < written.Tracks.Count && index < reopened.Tracks.Count; index++)
        {
            var track = written.Tracks[index];
            if (track.IsPercussion)
            {
                continue;
            }

            int before = (int)track.PlaybackInfo.Program;
            int after = (int)reopened.Tracks[index].PlaybackInfo.Program;
            if (before != after)
            {
                parts.Add($"the sound of the track {track.Name} ({InstrumentFamilies.SoundName(before)}) became {InstrumentFamilies.SoundName(after)}");
            }

            parts.AddRange(ChangedBarParts(track, reopened.Tracks[index]));
        }

        return parts;
    }

    private static IEnumerable<string> ChangedBarParts(Track written, Track reopened)
    {
        var writtenBars = written.Staves[0].Bars;
        var reopenedBars = reopened.Staves[0].Bars;
        // The first bar's first beat holds the track's own sound, which is checked above.
        for (int bar = 1; bar < writtenBars.Count && bar < reopenedBars.Count; bar++)
        {
            var change = writtenBars[bar].Voices[0].Beats.FirstOrDefault()?.Automations.FirstOrDefault(IsSoundChange);
            if (change is null)
            {
                continue;
            }

            var back = reopenedBars[bar].Voices[0].Beats.FirstOrDefault()?.Automations.Where(IsSoundChange).Select(automation => (int)automation.Value).ToList() ?? [];
            int before = (int)change.Value;
            if (back.Contains(before))
            {
                continue;
            }

            string name = $"the sound change at bar {bar + 1} of the track {written.Name} ({InstrumentFamilies.SoundName(before)})";
            yield return back.Count == 0 ? $"{name} was dropped" : $"{name} became {InstrumentFamilies.SoundName(back[0])}";
        }
    }

    private static bool IsSoundChange(Automation automation) => automation.Type == AutomationType.Instrument && !SoundCarrier.IsEmptyInstrumentChange(automation);
}

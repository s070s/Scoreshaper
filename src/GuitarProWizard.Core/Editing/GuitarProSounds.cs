using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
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

            int before = SetInstrumentCommand.StartingSound(track);
            int after = SetInstrumentCommand.StartingSound(reopened.Tracks[index]);
            if (before != after)
            {
                parts.Add($"the sound of the track {track.Name} ({InstrumentFamilies.SoundName(before)}) became {InstrumentFamilies.SoundName(after)}");
            }

            parts.AddRange(ChangedBarParts(track, reopened.Tracks[index]));
        }

        parts.AddRange(LostLevelParts(written));
        return parts;
    }

    /// <summary>
    /// The part of the warning for the volume and pan changes inside the song: the file writer leaves all of them out. A change on the song's first beat is
    /// not counted, as the file gets it as the track's own value (<see cref="GpifStartLevels"/>).
    /// </summary>
    public static IEnumerable<string> LostLevelParts(Score written)
    {
        int tracks = written.Tracks.Count(HasLaterLevelChange);
        if (tracks > 0)
        {
            yield return $"the volume and pan changes inside the song are left out ({tracks} {(tracks == 1 ? "track" : "tracks")})";
        }
    }

    private static bool HasLaterLevelChange(Track track) => track.Staves.SelectMany(staff => staff.Bars)
        .SelectMany(bar => bar.Voices.SelectMany(voice => voice.Beats).Where(beat => bar.Index > 0 || beat.Index > 0))
        .Any(beat => beat.Automations.Any(change => change.Type is AutomationType.Volume or AutomationType.Balance));

    private static IEnumerable<string> ChangedBarParts(Track written, Track reopened)
    {
        var writtenBars = written.Staves[0].Bars;
        var reopenedBars = reopened.Staves[0].Bars;
        for (int bar = 0; bar < writtenBars.Count && bar < reopenedBars.Count; bar++)
        {
            var back = ChangesOf(reopenedBars[bar]);
            foreach (int before in ChangesOf(writtenBars[bar]).Where(program => !back.Contains(program)))
            {
                string name = $"the sound change at bar {bar + 1} of the track {written.Name} ({InstrumentFamilies.SoundName(before)})";
                yield return back.Count == 0 ? $"{name} was dropped" : $"{name} became {InstrumentFamilies.SoundName(back[0])}";
            }
        }
    }

    /// <summary>The programs the bar changes to, in time order; a save keeps the first change of each beat.</summary>
    private static List<int> ChangesOf(Bar bar) =>
        [.. bar.Voices.SelectMany(voice => voice.Beats)
            // The first bar's first beat holds the track's own sound, which is checked above.
            .Where(beat => bar.Index > 0 || beat.Index > 0)
            .OrderBy(beat => beat.PlaybackStart)
            .SelectMany(beat => beat.Automations.Where(IsSoundChange).Take(1))
            .Select(change => (int)change.Value)];

    private static bool IsSoundChange(Automation automation) => automation.Type == AutomationType.Instrument && !SoundCarrier.IsEmptyInstrumentChange(automation);
}

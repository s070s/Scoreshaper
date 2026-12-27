using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Playback;

/// <summary>The instrument, volume and pan a track sounds with at one place of the song.</summary>
public readonly record struct HeardSound(int Program, TrackLevels Levels);

/// <summary>
/// The sound a track has at a place, for the short previews and the live keyboard: the last change at or before it, else the sound the track starts with and
/// its own volume and pan. A later volume or pan change follows the Editor's mixer, as in the song.
/// </summary>
public static class SoundInForce
{
    // The MIDI file gives a level of 0 to 16 as 8 times that.
    private const double MidiPerLevel = 8;

    /// <summary>The sound of the track at the tick (written ticks, a quarter note is 960). A drum track keeps its instrument.</summary>
    public static HeardSound At(Track track, double tick)
    {
        int program = SetInstrumentCommand.StartingSound(track);
        var levels = TrackLevels.Of(track);
        bool isDrums = track.Staves.Count > 0 && track.Staves[0].IsPercussion;
        foreach (var change in ChangesUpTo(track, tick))
        {
            switch (change.Type)
            {
                case AutomationType.Instrument when !isDrums && !SoundCarrier.IsEmptyInstrumentChange(change):
                    program = (int)change.Value;
                    break;
                case AutomationType.Volume:
                    levels = levels with { Volume = Math.Round(MixerChanges.VolumeMessage(track, change.Value) / MidiPerLevel) };
                    break;
                case AutomationType.Balance:
                    levels = levels with { Balance = Math.Round(MixerChanges.PanMessage(track, change.Value) / MidiPerLevel) };
                    break;
            }
        }

        return new HeardSound(program, levels);
    }

    /// <summary>The tick of a beat of the bar, or of the bar's start when there is no beat (the cursor behind the last one).</summary>
    public static double TickAt(Score score, int bar, Beat? beat)
    {
        if (beat is not null)
        {
            return beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart;
        }

        return score.MasterBars.Count == 0 ? 0 : score.MasterBars[Math.Clamp(bar, 0, score.MasterBars.Count - 1)].Start;
    }

    // The changes stand on the beats of the first staff, in any voice.
    private static IEnumerable<Automation> ChangesUpTo(Track track, double tick)
    {
        if (track.Staves.Count == 0)
        {
            return [];
        }

        return track.Staves[0].Bars
            .TakeWhile(bar => bar.MasterBar.Start <= tick)
            .SelectMany(bar => bar.Voices.SelectMany(voice => voice.Beats)
                .Where(beat => bar.MasterBar.Start + beat.PlaybackStart <= tick)
                .OrderBy(beat => beat.PlaybackStart)
                .SelectMany(beat => beat.Automations));
    }
}

using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab writes a fade out or volume swell as volume steps down to 0 and never gives the track its volume back, so every later note of the track would be silent.
/// The volume in force without the fade is set again where the next note of the track starts (not earlier: the faded note still dies away), each time the bar is played.
/// A song without such fades is not touched.
/// </summary>
internal static class FadeVolumeReset
{
    // alphaTab writes a volume of the song (0 to 16) as this many controller units each.
    private const double ControllerUnitsPerVolume = 8;

    internal sealed record PlayedBeat(double Start, Beat Beat)
    {
        public double End => Start + Beat.PlaybackDuration;
    }

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            if (!ScoreFacts.AllBeats(track).Any(EndsSilent))
            {
                continue;
            }

            var played = PlayedBeatsOf(track, lookup, tickShift);
            var midiTrack = midiFile.Tracks[(int)track.Index];
            var events = midiTrack.Events.ToList();
            var doneTicks = new HashSet<double>();
            foreach (var fade in played.Where(beat => EndsSilent(beat.Beat)))
            {
                Restore(track, fade, played, events, doneTicks);
            }

            NotePerformanceMidi.Rewrite(midiTrack, events);
        }
    }

    private static bool EndsSilent(Beat beat) => beat.Fade is FadeType.FadeOut or FadeType.VolumeSwell;

    /// <summary>Every beat of the track as often as it is played, in time order.</summary>
    internal static List<PlayedBeat> PlayedBeatsOf(Track track, MidiTickLookup lookup, double tickShift)
    {
        var played = new List<PlayedBeat>();
        foreach (var staff in track.Staves)
        {
            // A "repeat the previous bar" mark plays the notes of another bar.
            int[] playedBars = SimileWriter.FindPlayedBars(staff);
            foreach (var pass in lookup.MasterBars)
            {
                var bar = staff.Bars[playedBars[(int)pass.MasterBar.Index]];
                var beats = bar.Voices.Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats);
                played.AddRange(beats.Select(beat => new PlayedBeat(pass.Start + beat.PlaybackStart + tickShift, beat)));
            }
        }

        return played.OrderBy(beat => beat.Start).ToList();
    }

    /// <summary>A beat that strikes a note; a rest and a note that is only held by a tie do not.</summary>
    private static bool Strikes(Beat beat) => beat.Notes.Any(note => !note.IsTieDestination || NoteStrokes.IsPlayedInStrokes(note));

    private static void Restore(Track track, PlayedBeat fade, List<PlayedBeat> played, List<MidiEvent> events, HashSet<double> doneTicks)
    {
        var next = played.Find(beat => beat.Start >= fade.End - BarRules.TickTolerance && Strikes(beat.Beat));
        // A next beat with a fade of its own writes its own volume from its start.
        if (next is null || next.Beat.Fade != FadeType.None)
        {
            return;
        }

        // A note that was moved to start early needs the volume early too.
        int earliestOffset = next.Beat.Notes.Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0).Append(0).Min();
        double tick = Math.Max(0, next.Start + earliestOffset);
        if (!doneTicks.Add(tick))
        {
            return;
        }

        double volume = VolumeMessageAt(track, played, next.Start);
        var playback = track.PlaybackInfo;
        // A note that starts before the fade has ended ends the fade there.
        events.RemoveAll(midiEvent => midiEvent is ControlChangeEvent { Controller: ControllerType.VolumeCoarse } && midiEvent.Tick > tick && midiEvent.Tick <= fade.End);
        events.Add(new ControlChangeEvent(track.Index, tick, playback.PrimaryChannel, ControllerType.VolumeCoarse, volume));
        events.Add(new ControlChangeEvent(track.Index, tick, playback.SecondaryChannel, ControllerType.VolumeCoarse, volume));
    }

    /// <summary>The volume message in force at a tick: of the track's own volume, or of the last volume change up to there.</summary>
    private static double VolumeMessageAt(Track track, List<PlayedBeat> played, double tick)
    {
        var change = played.Where(beat => beat.Start <= tick)
            .SelectMany(beat => beat.Beat.Automations)
            .LastOrDefault(automation => automation.Type == AutomationType.Volume);
        return change is null ? track.PlaybackInfo.Volume * ControllerUnitsPerVolume : MixerChanges.VolumeMessage(track, change.Value);
    }
}

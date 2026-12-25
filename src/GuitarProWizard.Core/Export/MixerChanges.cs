using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes the volume and pan changes inside a song follow the Editor's mixer. The mixer sets the track's first volume and pan only; here each later
/// change in the generated MIDI is scaled by the volume's share of the track's own one and moved by the pan's difference from it
/// (<see cref="TrackOwnLevels"/>). The changes in the song stay as they are, and a track the mixer has not changed is not touched.
/// </summary>
internal static class MixerChanges
{
    private const double MidiPerLevel = 8;
    private const double LoudestLevel = 16;
    private const double HighestMidiValue = 127;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count && IsChanged(track)))
        {
            // Read before any value changes, so each change is found by what the song says.
            var events = midiFile.Tracks[(int)track.Index].Events.OfType<ControlChangeEvent>()
                .ToLookup(change => (change.Channel, change.Controller, Value: Clamped(change.Value)));
            var claimed = new HashSet<ControlChangeEvent>();
            foreach (var played in FadeVolumeReset.PlayedBeatsOf(track, lookup, tickShift))
            {
                foreach (var automation in played.Beat.Automations)
                {
                    Change(track, automation, played, events, claimed);
                }
            }
        }
    }

    /// <summary>The volume message (controller 7) a volume change of the song gives, as the mixer has the track.</summary>
    public static double VolumeMessage(Track track, double songLevel)
    {
        double now = track.PlaybackInfo.Volume;
        double own = OwnOf(track).Volume;
        if (now == own)
        {
            return Clamped(songLevel * MidiPerLevel);
        }

        // A track that was silent counts the loudest level as its own, as the mixer's percent does.
        double share = now / (own > 0 ? own : LoudestLevel);
        return Clamped(Math.Round(songLevel * MidiPerLevel * share, MidpointRounding.AwayFromZero));
    }

    /// <summary>The pan message (controller 10) a pan change of the song gives, as the mixer has the track.</summary>
    public static double PanMessage(Track track, double songLevel)
    {
        double moved = track.PlaybackInfo.Balance - OwnOf(track).Balance;
        return Clamped((songLevel + moved) * MidiPerLevel);
    }

    public static TrackLevels OwnOf(Track track) =>
        TrackOwnLevels.Known(track) ?? new TrackLevels(track.PlaybackInfo.Volume, track.PlaybackInfo.Balance);

    private static bool IsChanged(Track track) => OwnOf(track) != new TrackLevels(track.PlaybackInfo.Volume, track.PlaybackInfo.Balance);

    private static double Clamped(double value) => Math.Clamp(value, 0, HighestMidiValue);

    /// <summary>Changes the two messages (one per channel of the track) the MIDI writer made of one change on a beat.</summary>
    private static void Change(Track track, Automation automation, FadeVolumeReset.PlayedBeat played,
        ILookup<(double Channel, ControllerType Controller, double Value), ControlChangeEvent> events, HashSet<ControlChangeEvent> claimed)
    {
        bool isVolume = automation.Type == AutomationType.Volume;
        if (!isVolume && automation.Type != AutomationType.Balance)
        {
            return;
        }

        var controller = isVolume ? ControllerType.VolumeCoarse : ControllerType.PanCoarse;
        double written = Clamped(automation.Value * MidiPerLevel);
        double value = isVolume ? VolumeMessage(track, automation.Value) : PanMessage(track, automation.Value);
        double window = Math.Max(played.Beat.PlaybackDuration, 1);
        var channels = new[] { track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel }.Distinct();
        foreach (double channel in channels)
        {
            // The track's own settings come first at a tick, so of two equally near ones the later one is the change.
            var found = events[(channel, controller, written)]
                .Where(change => !claimed.Contains(change) && Math.Abs(change.Tick - played.Start) <= window)
                .Reverse()
                .MinBy(change => Math.Abs(change.Tick - played.Start));
            if (found is not null)
            {
                claimed.Add(found);
                found.Value = value;
            }
        }
    }
}

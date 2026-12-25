using System.Runtime.CompilerServices;
using AlphaTab.Midi;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Where a volume change at the very start of a song replaces a track's own volume but cannot become that volume (a master fade-in, see
/// <see cref="Loading.MixChangeFixer"/>), alphaTab writes both at tick 0. The track's own one is taken out, so the tick has one value.
/// </summary>
internal static class ReplacedStartVolume
{
    private static readonly ConditionalWeakTable<Track, object> Replaced = [];

    public static void Remember(Track track) => Replaced.AddOrUpdate(track, new object());

    public static void Apply(Score score, MidiFile midiFile)
    {
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count && Replaced.TryGetValue(track, out _)))
        {
            var events = midiFile.Tracks[(int)track.Index].Events;
            foreach (double channel in new[] { track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel }.Distinct())
            {
                var atStart = TrackEvents.Between(midiFile.Tracks[(int)track.Index], 0, 1).OfType<ControlChangeEvent>()
                    .Where(change => change.Channel == channel && change.Controller == ControllerType.VolumeCoarse)
                    .ToList();
                if (atStart.Count > 1)
                {
                    events.Remove(atStart[0]);
                }
            }
        }
    }
}

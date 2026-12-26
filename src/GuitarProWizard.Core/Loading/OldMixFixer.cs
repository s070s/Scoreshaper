using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab passes over two values of a volume or pan change of a Guitar Pro 3 to 5 file: how long it takes (in quarter notes) and that it counts for all tracks.
/// A track that such a change reaches gets its changes anew: the change for all on the first beat at or after its time, and a slow one as one step on each beat.
/// </summary>
internal static class OldMixFixer
{
    private const int VolumeForAllTracks = 0x01;
    private const int PanForAllTracks = 0x02;
    private const double TicksPerQuarter = 960;

    // A place inside a tuplet is a rounded number.
    private const double TupletSlackTicks = 5;

    private sealed record Change(Track Track, double Tick, int Value, int Length, bool IsForAll);

    public static void Fix(Score score, OldFileSong? song)
    {
        if (song is null)
        {
            return;
        }

        var volumes = ChangesOf(song, mix => mix.Volume, mix => mix.VolumeLength, VolumeForAllTracks);
        var pans = ChangesOf(song, mix => mix.Pan, mix => mix.PanLength, PanForAllTracks);
        var noMaster = new MixChangeFixer.Curve([], 1);
        foreach (var track in score.Tracks)
        {
            Give(track, volumes, AutomationType.Volume, track.PlaybackInfo.Volume, (slots, curve) => MixChangeFixer.GiveVolumes(track, slots, curve, noMaster));
            Give(track, pans, AutomationType.Balance, track.PlaybackInfo.Balance, (slots, curve) => MixChangeFixer.GivePans(track, slots, curve));
        }
    }

    private static List<Change> ChangesOf(OldFileSong song, Func<OldFileMix, int?> valueOf, Func<OldFileMix, int> lengthOf, int forAllBit) =>
    [
        .. song.Beats.Where(beat => beat.Mix is not null && valueOf(beat.Mix) is not null)
            .Select(beat =>
            {
                var bar = beat.Beat.Voice.Bar;
                double tick = bar.MasterBar.Start + beat.Beat.PlaybackStart;
                bool isForAll = (beat.Mix!.AllTracks & forAllBit) != 0;
                return new Change(bar.Staff.Track, tick, valueOf(beat.Mix)!.Value, lengthOf(beat.Mix), isForAll);
            }),
    ];

    /// <summary>Puts the changes that reach the track on its beats, unless alphaTab has read all of them right.</summary>
    private static void Give(Track track, List<Change> changes, AutomationType type, double own, Action<List<MixChangeFixer.Slot>, MixChangeFixer.Curve> put)
    {
        // At one time the track's own change comes last, so it is the one that stays.
        var reaching = changes.Where(change => change.IsForAll || change.Track == track)
            .OrderBy(change => change.Tick).ThenBy(change => change.Track == track)
            .ToList();
        if (!reaching.Exists(change => change.Length > 0 || change.Track != track))
        {
            return;
        }

        // A slot that ends just after its start takes a change at or before it, never one that comes later in the beat.
        var slots = MixChangeFixer.SlotsOf(track.Staves[0]).Select(slot => slot with { End = slot.Start + TupletSlackTicks }).ToList();
        if (slots.Count == 0)
        {
            return;
        }

        RemoveMarks(track.Staves[0], type);
        put(slots, CurveOf(reaching, own));
    }

    private static void RemoveMarks(Staff staff, AutomationType type)
    {
        foreach (var beat in staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats))
        {
            var marks = beat.Automations.Where(mark => mark.Type == type).ToList();
            marks.ForEach(mark => beat.Automations.Remove(mark));
        }
    }

    /// <summary>A change with a length glides from the value in force to its own, or as far as it came when the next change takes over.</summary>
    private static MixChangeFixer.Curve CurveOf(List<Change> changes, double own)
    {
        var points = new List<MixChangeFixer.Point>();
        double inForce = own;
        for (int index = 0; index < changes.Count; index++)
        {
            var change = changes[index];
            if (change.Length == 0)
            {
                inForce = change.Value;
                points.Add(new MixChangeFixer.Point(change.Tick, inForce, Glides: false));
                continue;
            }

            points.Add(new MixChangeFixer.Point(change.Tick, inForce, Glides: true));
            double end = change.Tick + (change.Length * TicksPerQuarter);
            double next = index + 1 < changes.Count ? changes[index + 1].Tick : double.MaxValue;
            double stop = Math.Min(end, next);
            inForce += (change.Value - inForce) * (stop - change.Tick) / (end - change.Tick);
            points.Add(new MixChangeFixer.Point(stop, inForce, Glides: false));
        }

        return new MixChangeFixer.Curve(points, own);
    }
}

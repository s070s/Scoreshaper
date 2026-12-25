using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Instrument, volume and pan changes are stored on beats, so a part that starts after such a change would play the
/// track's first sound. The change in effect is repeated on the first beat where the part starts or jumps.
/// </summary>
public static class SoundCarrier
{
    private static readonly AutomationType[] CarriedTypes = [AutomationType.Instrument, AutomationType.Volume, AutomationType.Balance];

    /// <summary>For each bar, the changes in effect when it starts (a kind never changed so far is missing).</summary>
    public static Dictionary<AutomationType, double>[] ReadSoundsAtBarStarts(Track track)
    {
        int barCount = track.Score.MasterBars.Count;
        var sounds = new Dictionary<AutomationType, double>[barCount];
        var current = new Dictionary<AutomationType, double>();
        for (int barIndex = 0; barIndex < barCount; barIndex++)
        {
            sounds[barIndex] = new Dictionary<AutomationType, double>(current);
            ApplyChanges(FirstStaffBar(track, barIndex), current);
        }

        return sounds;
    }

    /// <summary>Call for every part bar in order; partSounds tracks what is in effect in the part so far.</summary>
    public static void CarryIntoBar(
        Track partTrack, int position, bool startsAfterGap, Dictionary<AutomationType, double> sourceSounds,
        Dictionary<AutomationType, double> partSounds)
    {
        var bar = FirstStaffBar(partTrack, position);
        if (startsAfterGap)
        {
            AddMissingChanges(bar, WithOwnSounds(sourceSounds, partSounds.Keys, partTrack), partSounds);
        }

        ApplyChanges(bar, partSounds);
    }

    /// <summary>
    /// The sounds in force, with the track's own sound for each of the given kinds that was never changed up to there: after a change of it, the own one has
    /// to be set again.
    /// </summary>
    public static Dictionary<AutomationType, double> WithOwnSounds(
        Dictionary<AutomationType, double> inForce, IEnumerable<AutomationType> kinds, Track track)
    {
        var sounds = new Dictionary<AutomationType, double>(inForce);
        foreach (var kind in kinds)
        {
            sounds.TryAdd(kind, OwnSoundOf(track, kind));
        }

        return sounds;
    }

    /// <summary>The track's own instrument, volume or pan; the levels are the song's, not the mixer's.</summary>
    private static double OwnSoundOf(Track track, AutomationType type)
    {
        var levels = TrackOwnLevels.Known(track) ?? new TrackLevels(track.PlaybackInfo.Volume, track.PlaybackInfo.Balance);
        return type switch
        {
            AutomationType.Instrument => track.PlaybackInfo.Program,
            AutomationType.Volume => levels.Volume,
            _ => levels.Balance,
        };
    }

    private static void AddMissingChanges(
        Bar? bar, Dictionary<AutomationType, double> sourceSounds, Dictionary<AutomationType, double> partSounds)
    {
        var firstBeat = bar?.Voices.FirstOrDefault()?.Beats.FirstOrDefault();
        if (firstBeat == null)
        {
            return;
        }

        foreach (var (type, value) in sourceSounds)
        {
            bool alreadyInEffect = partSounds.TryGetValue(type, out double partValue) && partValue == value;
            bool setByBeat = firstBeat.Automations.Any(automation => automation.Type == type);
            if (alreadyInEffect || setByBeat)
            {
                continue;
            }

            firstBeat.Automations.Add(new Automation { Type = type, Value = value, RatioPosition = 0, IsLinear = false });
        }
    }

    private static void ApplyChanges(Bar? bar, Dictionary<AutomationType, double> current)
    {
        if (bar == null)
        {
            return;
        }

        var beatsInTimeOrder = bar.Voices.SelectMany(voice => voice.Beats).OrderBy(beat => beat.PlaybackStart);
        foreach (var automation in beatsInTimeOrder.SelectMany(beat => beat.Automations))
        {
            if (CarriedTypes.Contains(automation.Type) && !IsEmptyInstrumentChange(automation))
            {
                current[automation.Type] = automation.Value;
            }
        }
    }

    /// <summary>Guitar Pro 3-5 files store instrument -1 for "keep the instrument".</summary>
    public static bool IsEmptyInstrumentChange(Automation automation) =>
        automation.Type == AutomationType.Instrument && (automation.Value < Music.MusicLimits.LowestMidiNumber || automation.Value > Music.MusicLimits.HighestMidiNumber);

    private static Bar? FirstStaffBar(Track track, int barIndex)
    {
        bool hasBar = track.Staves.Count > 0 && barIndex < track.Staves[0].Bars.Count;
        return hasBar ? track.Staves[0].Bars[barIndex] : null;
    }
}

using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The Editor's mixer. Mute and Solo start as the song file has them and are for this session only: nothing is saved in the song or the settings. A track keeps its
/// state when the track list changes (moved, deleted and put back by undo). While any track is soloed only soloed tracks are heard;
/// otherwise every track that is not muted is heard. Volume and pan are in the song's track (its Guitar Pro volume and balance, which
/// the .gp and the .mid files hold): the volume is a percent of the volume the track had when the mixer first saw it (100 = the
/// song's own; above 100 up to Guitar Pro's loudest level, and for a track that was silent the loudest level counts as 100), the pan
/// runs from Left 100 (-100) over Centre (0) to Right 100 (100). Both are kept in whole Guitar Pro levels (0 to 16), the steps the .gp
/// file holds, so what plays is what is saved. Mute keeps the volume. Volume and pan changes later in the song follow in the MIDI
/// (<see cref="MixerChanges"/>).
/// </summary>
public sealed class TrackMixer
{
    public const int OwnVolumePercent = 100;
    public const int LeftPan = -100;
    public const int CentrePan = 0;
    public const int RightPan = 100;

    // alphaTab keeps a track's volume and balance from 0 to 16 (balance 8 is the centre) and writes them to MIDI on the 0 to 127 scale.
    private const double MostGuitarProLevel = 16;
    private const double CentreBalance = 8;
    private const double GuitarProLevelsPerPan = CentreBalance / RightPan;
    private const double MidiPerGuitarProLevel = 8;
    private const int MostMidiValue = 127;
    private const int VolumeController = 7;
    private const int PanController = 10;

    private readonly Score score;
    private readonly HashSet<Track> muted;
    private readonly HashSet<Track> soloed;

    public TrackMixer(Score score)
    {
        this.score = score;
        muted = [.. score.Tracks.Where(track => track.PlaybackInfo.IsMute)];
        soloed = [.. score.Tracks.Where(track => track.PlaybackInfo.IsSolo)];
    }

    /// <summary>Raised after a Mute or Solo changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised with the track's index after its volume or pan changed (by a drag, a command, an undo or a reset): playing sounds it at once.</summary>
    public event Action<int>? LevelsChanged;

    /// <summary>The highest volume percent of the track: the one that reaches Guitar Pro's loudest level.</summary>
    public int MaximumVolumePercent(int track) => TrackAt(track) is { } found ? HighestPercentOf(TrackOwnLevels.Of(found).Volume) : OwnVolumePercent;

    /// <summary>The volume of the track in percent of the song's own volume (0 to <see cref="MaximumVolumePercent"/>).</summary>
    public int VolumePercent(int track)
    {
        if (TrackAt(track) is not { } found)
        {
            return OwnVolumePercent;
        }

        double ownVolume = TrackOwnLevels.Of(found).Volume;
        int percent = (int)Math.Round(found.PlaybackInfo.Volume / FullVolumeOf(ownVolume) * OwnVolumePercent);
        return Math.Clamp(percent, 0, HighestPercentOf(ownVolume));
    }

    /// <summary>The pan of the track: -100 (Left 100) to 100 (Right 100), 0 is the centre.</summary>
    public int Pan(int track) =>
        TrackAt(track) is { } found ? Math.Clamp((int)Math.Round((found.PlaybackInfo.Balance - CentreBalance) / GuitarProLevelsPerPan), LeftPan, RightPan) : CentrePan;

    /// <summary>Sets the track's volume (percent of the song's own, 0 to <see cref="MaximumVolumePercent"/>; a value outside is cut to the range). No undo step: the commands make those.</summary>
    public void SetVolume(int track, int volumePercent)
    {
        if (TrackAt(track) is not { } found)
        {
            return;
        }

        double ownVolume = TrackOwnLevels.Of(found).Volume;
        int percent = Math.Clamp(volumePercent, 0, HighestPercentOf(ownVolume));
        // 100 gives back the song's own value exactly; a silent track has none to give back.
        bool isOwnVolume = percent == OwnVolumePercent && ownVolume > 0;
        found.PlaybackInfo.Volume = isOwnVolume ? ownVolume : VolumeLevelOf(ownVolume, percent);
        LevelsChanged?.Invoke(track);
    }

    /// <summary>Sets the track's pan (-100 Left 100, 0 Centre, 100 Right 100; a value outside is cut to the range). No undo step: the commands make those.</summary>
    public void SetPan(int track, int pan)
    {
        if (TrackAt(track) is not { } found)
        {
            return;
        }

        // Remembered before the change, as in SetVolume: the song's later pan changes move from it.
        TrackOwnLevels.Of(found);
        found.PlaybackInfo.Balance = BalanceLevelOf(pan);
        LevelsChanged?.Invoke(track);
    }

    /// <summary>The volume percent one Guitar Pro level above (<paramref name="direction"/> 1) or below (-1) the track's; at an end, that end.</summary>
    public int NextVolume(int track, int direction)
    {
        if (TrackAt(track) is not { } found)
        {
            return OwnVolumePercent;
        }

        double ownVolume = TrackOwnLevels.Of(found).Volume;
        double level = Math.Clamp(Math.Round(found.PlaybackInfo.Volume) + direction, 0, MostGuitarProLevel);
        int percent = (int)Math.Round(level / FullVolumeOf(ownVolume) * OwnVolumePercent);
        return Math.Clamp(percent, 0, HighestPercentOf(ownVolume));
    }

    /// <summary>The pan one Guitar Pro level to the right (<paramref name="direction"/> 1) or left (-1) of the track's; at an end, that end.</summary>
    public int NextPan(int track, int direction)
    {
        double balance = TrackAt(track)?.PlaybackInfo.Balance ?? CentreBalance;
        double level = Math.Clamp(Math.Round(balance) + direction, 0, MostGuitarProLevel);
        return (int)Math.Round((level - CentreBalance) / GuitarProLevelsPerPan);
    }

    /// <summary>
    /// What a key step on the volume slider asks for: the wanted percent, or the next level that way when the wanted one rounds back to the
    /// level the track has already (the step of a slider is smaller than a level).
    /// </summary>
    public int KeyStepVolume(int track, int wanted)
    {
        if (TrackAt(track) is not { } found || VolumeLevelOf(TrackOwnLevels.Of(found).Volume, wanted) != found.PlaybackInfo.Volume)
        {
            return wanted;
        }

        return NextVolume(track, Math.Sign(wanted - VolumePercent(track)));
    }

    /// <summary>What a key step on the pan slider asks for, as <see cref="KeyStepVolume"/>.</summary>
    public int KeyStepPan(int track, int wanted)
    {
        if (TrackAt(track) is not { } found || BalanceLevelOf(wanted) != found.PlaybackInfo.Balance)
        {
            return wanted;
        }

        return NextPan(track, Math.Sign(wanted - Pan(track)));
    }

    /// <summary>The track's volume and balance exactly as the song holds them now (an undo step keeps them, so it puts back exactly what was there).</summary>
    public TrackLevels LevelsOf(int track) =>
        TrackAt(track) is { } found ? new TrackLevels(found.PlaybackInfo.Volume, found.PlaybackInfo.Balance) : new TrackLevels(0, CentreBalance);

    /// <summary>The volume and balance the song had when the mixer first saw the track: what Reset goes back to.</summary>
    public TrackLevels OwnLevels(int track) =>
        TrackAt(track) is { } found ? TrackOwnLevels.Of(found) : new TrackLevels(0, CentreBalance);

    /// <summary>Puts back levels taken with <see cref="LevelsOf"/> or <see cref="OwnLevels"/>.</summary>
    public void Restore(int track, TrackLevels levels)
    {
        if (TrackAt(track) is not { } found)
        {
            return;
        }

        // Remembered before the change, so the levels put back never count as the song's own.
        TrackOwnLevels.Of(found);
        found.PlaybackInfo.Volume = levels.Volume;
        found.PlaybackInfo.Balance = levels.Balance;
        LevelsChanged?.Invoke(track);
    }

    /// <summary>
    /// The controller messages that give the track's channels (both the track's MIDI channels) its volume (7) and pan (10) as the MIDI file holds them,
    /// for the sound that is playing now.
    /// </summary>
    public IReadOnlyList<SoundEvent> LiveMessages(int track)
    {
        if (TrackAt(track) is not { } found)
        {
            return [];
        }

        var info = found.PlaybackInfo;
        int volume = ControllerValue(info.Volume);
        int pan = ControllerValue(info.Balance);
        var channels = new[] { (int)info.PrimaryChannel, (int)info.SecondaryChannel }.Distinct();
        // The MIDI track too: drum tracks share their channel, and each keeps its own volume (DrumMix).
        int chunk = PlaybackMix.ChunkOf(track);
        return [.. channels.SelectMany(channel => new[]
        {
            SoundEvent.Of(0, chunk, SoundEvent.ControllerKind, channel, VolumeController, volume),
            SoundEvent.Of(0, chunk, SoundEvent.ControllerKind, channel, PanController, pan),
        })];
    }

    private static double VolumeLevelOf(double ownVolume, int percent) =>
        Math.Round(FullVolumeOf(ownVolume) * percent / OwnVolumePercent, MidpointRounding.AwayFromZero);

    private static double BalanceLevelOf(int pan) =>
        Math.Round(CentreBalance + (Math.Clamp(pan, LeftPan, RightPan) * GuitarProLevelsPerPan), MidpointRounding.AwayFromZero);

    /// <summary>The level that counts as 100 percent: the song's own, or the loudest one for a track that was silent (nothing is a percent of 0).</summary>
    private static double FullVolumeOf(double ownVolume) => ownVolume > 0 ? ownVolume : MostGuitarProLevel;

    private static int HighestPercentOf(double ownVolume) =>
        Math.Max(OwnVolumePercent, (int)Math.Round(MostGuitarProLevel * OwnVolumePercent / FullVolumeOf(ownVolume)));

    /// <summary>The value on the 0 to 127 scale alphaTab's MIDI writer gives a Guitar Pro level (0 to 16): eight times the level, 127 at the most.</summary>
    private static int ControllerValue(double level) => Math.Clamp((int)(Math.Clamp(level, 0, MostGuitarProLevel) * MidiPerGuitarProLevel), 0, MostMidiValue);

    public bool IsMuted(int track) => TrackAt(track) is { } found && muted.Contains(found);

    public bool IsSoloed(int track) => TrackAt(track) is { } found && soloed.Contains(found);

    /// <summary>The track sounds when the song plays.</summary>
    public bool IsHeard(int track)
    {
        bool anySoloed = score.Tracks.Any(soloed.Contains);
        return anySoloed ? IsSoloed(track) : !IsMuted(track);
    }

    /// <summary>The tracks (by index) that do not sound.</summary>
    public IReadOnlyList<int> SilentTracks() => [.. Enumerable.Range(0, score.Tracks.Count).Where(track => !IsHeard(track))];

    public void SetMuted(int track, bool isMuted) => Set(muted, track, isMuted);

    public void SetSoloed(int track, bool isSoloed) => Set(soloed, track, isSoloed);

    private void Set(HashSet<Track> tracks, int track, bool isOn)
    {
        if (TrackAt(track) is not { } found)
        {
            return;
        }

        bool changed = isOn ? tracks.Add(found) : tracks.Remove(found);
        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private Track? TrackAt(int track) => track >= 0 && track < score.Tracks.Count ? score.Tracks[track] : null;
}

/// <summary>A track's volume and balance as the song holds them (Guitar Pro levels, 0 to 16; balance 8 is the centre).</summary>
public readonly record struct TrackLevels(double Volume, double Balance)
{
    /// <summary>The loudness of a channel that was never given one: what a silent track is heard at while notes are entered and keys are tried.</summary>
    public const int StandardChannelVolume = 100;

    // The MIDI file gives a level of 0 to 16 as 8 times that, on the scale of 0 to 127.
    private const int MidiStep = 8;
    private const int MostMidi = 127;

    /// <summary>The levels kept with the track now.</summary>
    public static TrackLevels Of(Track track) => new(track.PlaybackInfo.Volume, track.PlaybackInfo.Balance);

    /// <summary>The channel volume (controller 7) the song's MIDI gives these levels.</summary>
    public int ChannelVolume => Math.Clamp((int)Volume * MidiStep, 0, MostMidi);

    /// <summary>The channel pan (controller 10) the song's MIDI gives these levels.</summary>
    public int ChannelPan => Math.Clamp((int)Balance * MidiStep, 0, MostMidi);
}

/// <summary>
/// The own volume and balance of each track: what it had before the mixer first changed it. Kept beside the track, so the mixer and the MIDI writer
/// (the song's later volume and pan changes, see <see cref="MixerChanges"/>) read the same ones.
/// </summary>
internal static class TrackOwnLevels
{
    private static readonly ConditionalWeakTable<Track, StrongBox<TrackLevels>> Table = [];

    /// <summary>The track's own levels; a track not seen before has the ones it has now, and they are remembered.</summary>
    public static TrackLevels Of(Track track) =>
        Table.GetValue(track, seen => new StrongBox<TrackLevels>(new TrackLevels(seen.PlaybackInfo.Volume, seen.PlaybackInfo.Balance))).Value;

    /// <summary>The remembered levels, or null for a track the mixer has never seen.</summary>
    public static TrackLevels? Known(Track track) => Table.TryGetValue(track, out var levels) ? levels.Value : null;

    /// <summary>A copy of a track takes over its own levels, so both stand at the same percent.</summary>
    public static void HandOver(Track source, Track copy)
    {
        if (Known(source) is { } levels)
        {
            Table.AddOrUpdate(copy, new StrongBox<TrackLevels>(levels));
        }
    }
}

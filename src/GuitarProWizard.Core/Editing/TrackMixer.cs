using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Mute and Solo of the Editor's tracks, for this session only: nothing is saved in the song or the settings. A track keeps its
/// state when the track list changes (moved, deleted and put back by undo). While any track is soloed only soloed tracks are heard;
/// otherwise every track that is not muted is heard.
/// </summary>
public sealed class TrackMixer(Score score)
{
    private readonly HashSet<Track> muted = [];
    private readonly HashSet<Track> soloed = [];

    /// <summary>Raised after a Mute or Solo changed.</summary>
    public event EventHandler? Changed;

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

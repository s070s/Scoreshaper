namespace GuitarProWizard.Core.Tracks;

/// <summary>A track operation could not be done safely; the file fails with this message (never silent loss).</summary>
public sealed class TrackOperationException(string message, bool leavesNoTracks = false) : Exception(message)
{
    /// <summary>True when the change would leave the song empty: there is simply nothing to save, so the song is skipped.</summary>
    public bool LeavesNoTracks { get; } = leavesNoTracks;
}

/// <summary>One output file's tracks. Name is "" for "All output tracks together", else the track or family name.</summary>
public sealed record TrackGroup(string Name, IReadOnlyList<int> TrackIndexes);

/// <summary>A pitch range for Split by pitch. High = null means open-ended ("C5-").</summary>
public sealed record PitchRange(string Label, int Low, int? High);

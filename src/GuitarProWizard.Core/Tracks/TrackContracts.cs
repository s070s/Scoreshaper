namespace GuitarProWizard.Core.Tracks;

/// <summary>A track operation could not be done safely; the file fails with this message (never silent loss).</summary>
public sealed class TrackOperationException(string message) : Exception(message);

/// <summary>One output file's tracks. Name is "" for "All output tracks together", else the track or family name.</summary>
public sealed record TrackGroup(string Name, IReadOnlyList<int> TrackIndexes);

/// <summary>A pitch range for Split by pitch. High = null means open-ended ("C5-").</summary>
public sealed record PitchRange(string Label, int Low, int? High);

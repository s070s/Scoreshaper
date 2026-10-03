using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Building;

public sealed class BuildResult
{
    public required Score Score { get; init; }
    public List<string> Warnings { get; } = [];
}

/// <summary>Builds a new score from a source bar list and a track list (main session owns this).</summary>
public static class ScoreBuilder
{
    /// <summary>
    /// bars = source bar indexes (0-based) in output order (gaps allowed); trackIndexes = source tracks to keep.
    /// Applies the per-part fix-ups (tempo/time/key carry-over, ties across gaps, repeat closing, pickup bar) and
    /// drops optional content per KeepSettings.
    /// </summary>
    public static BuildResult Build(ScoreSource source, IReadOnlyList<int> bars, IReadOnlyList<int> trackIndexes, KeepSettings keep) =>
        throw new NotImplementedException();
}

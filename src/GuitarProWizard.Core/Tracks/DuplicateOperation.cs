using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Duplicate: each matching track gets exact copies named "&lt;name&gt; (copy)" right after it ("(copy 1)", "(copy 2)"
/// when there are several). Tracks that share a name are numbered first, so every track keeps its own name.
/// </summary>
internal sealed class DuplicateOperation : ITrackOperation
{
    private const int MinimumCopies = 1;
    private const int MaximumCopies = 10;

    public string Validate(TrackOperationSettings settings)
    {
        if (settings.Copies < MinimumCopies || settings.Copies > MaximumCopies)
        {
            return $"Copies must be from {MinimumCopies} to {MaximumCopies}.";
        }

        return TrackListEditor.RuleProblem(settings.Rule);
    }

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        if (selected.Count == 0)
        {
            return;
        }

        // alphaTab has no clone, so each copy comes from its own full-score copy.
        var copiedScores = new List<Score>();
        for (int copyNumber = 0; copyNumber < settings.Copies; copyNumber++)
        {
            copiedScores.Add(ScoreCopier.DeepCopy(score));
        }

        var baseNames = TrackListEditor.BaseNames(score, selected, settings.Kind, warnings);
        var tracks = new List<Track>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            tracks.Add(score.Tracks[index]);
            if (selected.Contains(index))
            {
                score.Tracks[index].Name = baseNames[index];
                tracks.AddRange(CopiesOf(copiedScores, index, baseNames[index]));
            }
        }

        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    private static IEnumerable<Track> CopiesOf(List<Score> copiedScores, int trackIndex, string baseName)
    {
        for (int copyIndex = 0; copyIndex < copiedScores.Count; copyIndex++)
        {
            var copy = copiedScores[copyIndex].Tracks[trackIndex];
            copy.Name = copiedScores.Count > 1 ? $"{baseName} (copy {copyIndex + 1})" : $"{baseName} (copy)";
            yield return copy;
        }
    }
}

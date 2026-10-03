using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>Duplicate: each matching track gets exact copies named "&lt;name&gt; (copy)" right after it.</summary>
internal sealed class DuplicateOperation : ITrackOperation
{
    private const int MinimumCopies = 1;
    private const int MaximumCopies = 10;
    private const string CopySuffix = " (copy)";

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

        var tracks = new List<Track>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            tracks.Add(score.Tracks[index]);
            if (selected.Contains(index))
            {
                tracks.AddRange(CopiesOf(copiedScores, index));
            }
        }

        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    private static IEnumerable<Track> CopiesOf(List<Score> copiedScores, int trackIndex)
    {
        foreach (var copiedScore in copiedScores)
        {
            var copy = copiedScore.Tracks[trackIndex];
            copy.Name = (copy.Name ?? "") + CopySuffix;
            yield return copy;
        }
    }
}

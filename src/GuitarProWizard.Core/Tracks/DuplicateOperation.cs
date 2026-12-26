using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Duplicate: each matching track gets exact copies named "&lt;name&gt; (copy)" right after it ("(copy 1)", "(copy 2)"
/// when there are several). Tracks that share a name are numbered first, so every track keeps its own name.
/// </summary>
internal sealed class DuplicateOperation : ITrackOperation
{
    /// <summary>A number no "#N" rule can name, so a copy in a part is reached by its name only.</summary>
    private const int NoSongNumber = 0;

    public const int MinimumCopies = 1;
    public const int MaximumCopies = 10;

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
        var copies = new List<Track>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            var track = score.Tracks[index];
            tracks.Add(track);
            if (!selected.Contains(index))
            {
                continue;
            }

            // The original is renamed only when it had to be numbered; else it keeps its own short name.
            if (track.Name != baseNames[index])
            {
                TrackLayout.SetName(track, baseNames[index]);
            }

            var copiesOfTrack = CopiesOf(copiedScores, track, index, baseNames[index]).ToList();
            tracks.AddRange(copiesOfTrack);
            copies.AddRange(copiesOfTrack);
        }

        TrackLayout.TellShortNamesApart(copies, tracks);
        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    private static IEnumerable<Track> CopiesOf(List<Score> copiedScores, Track original, int trackIndex, string baseName)
    {
        for (int copyIndex = 0; copyIndex < copiedScores.Count; copyIndex++)
        {
            var copy = copiedScores[copyIndex].Tracks[trackIndex];
            TrackLayout.SetName(copy, copiedScores.Count > 1 ? $"{baseName} (copy {copyIndex + 1})" : $"{baseName} (copy)");
            // In a part the original has its number of the song; the copy must not answer to it too.
            if (SongTrackNumbers.IsRemembered(original))
            {
                SongTrackNumbers.Remember(copy, NoSongNumber);
            }

            yield return copy;
        }
    }
}

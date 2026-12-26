using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>Rename: in matching track names, replace text (any case) with other text.</summary>
internal sealed class RenameOperation : ITrackOperation
{
    public string Validate(TrackOperationSettings settings)
    {
        if (string.IsNullOrEmpty(settings.ReplaceText))
        {
            return "Enter the text to replace in the track names.";
        }

        return TrackListEditor.RuleProblem(settings.Rule);
    }

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        var renamed = new List<Track>();
        foreach (int index in selected.Order())
        {
            var track = score.Tracks[index];
            string name = track.Name ?? "";
            string newName = name.Replace(settings.ReplaceText, settings.WithText ?? "", StringComparison.OrdinalIgnoreCase);
            // A track the text is not in keeps its own short name.
            if (newName == name)
            {
                continue;
            }

            TrackLayout.SetName(track, newName);
            // The new name may say another instrument, so it decides again.
            SongFamilies.Forget(track);
            renamed.Add(track);
        }

        TrackLayout.TellShortNamesApart(renamed, score.Tracks);
    }
}

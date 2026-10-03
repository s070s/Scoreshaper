using AlphaTab.Model;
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
        foreach (int index in selected)
        {
            var track = score.Tracks[index];
            string name = track.Name ?? "";
            track.Name = name.Replace(settings.ReplaceText, settings.WithText ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }
}

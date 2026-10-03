using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>Remove: matching tracks are removed.</summary>
internal sealed class RemoveOperation : ITrackOperation
{
    public string Validate(TrackOperationSettings settings) => TrackListEditor.RuleProblem(settings.Rule);

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        if (selected.Count == 0)
        {
            return;
        }

        TrackListEditor.KeepTracks(score, index => !selected.Contains(index), settings.Kind);
    }
}

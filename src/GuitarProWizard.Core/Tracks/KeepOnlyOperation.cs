using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>Keep only: tracks that do not match are removed.</summary>
internal sealed class KeepOnlyOperation : ITrackOperation
{
    public string Validate(TrackOperationSettings settings) => TrackListEditor.RuleProblem(settings.Rule);

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        var selected = TrackListEditor.SelectTracks(score, settings, warnings);
        TrackListEditor.KeepTracks(score, index => selected.Contains(index), settings.Kind);
    }
}

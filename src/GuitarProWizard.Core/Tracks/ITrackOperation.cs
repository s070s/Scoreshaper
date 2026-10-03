using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>One track operation from spec 7.3.</summary>
internal interface ITrackOperation
{
    /// <summary>Returns "" when the settings are fine, else a plain-language problem.</summary>
    string Validate(TrackOperationSettings settings);

    /// <summary>Changes the score in place and finishes it. Adds warnings; throws TrackOperationException on failure.</summary>
    void Apply(Score score, TrackOperationSettings settings, List<string> warnings);
}

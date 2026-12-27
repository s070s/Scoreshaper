using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A MusicXML file names the beam of every short note, and alphaTab then breaks the beam after every other beat too, also a quarter or a rest. Nobody chose
/// those marks, and a cut note would take them along, so they go. Notes shorter than a quarter keep the beams of the file.
/// </summary>
internal static class MusicXmlBeamFixer
{
    public static void Fix(Score score)
    {
        foreach (var beat in ScoreFacts.AllBeats(score).Where(beat => beat.Duration <= Duration.Quarter || beat.IsRest))
        {
            beat.BeamingMode = BeatBeamingMode.Auto;
        }
    }
}

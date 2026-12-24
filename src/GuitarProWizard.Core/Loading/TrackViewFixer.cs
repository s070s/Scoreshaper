using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Old Guitar Pro files bring a choice for each track (show the tuning, chord diagrams above the music) that is stronger on the page than the choice of
/// the whole song, which is the only one the app sets and a Guitar Pro save keeps. The choices for single tracks are dropped on loading.
/// </summary>
public static class TrackViewFixer
{
    public static void Fix(Score score)
    {
        score.Stylesheet.PerTrackDisplayTuning = null;
        score.Stylesheet.PerTrackChordDiagramsOnTop = null;
    }
}

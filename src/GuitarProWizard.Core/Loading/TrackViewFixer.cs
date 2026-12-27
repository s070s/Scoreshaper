using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Old Guitar Pro files bring a choice for each track (show the tuning, chord diagrams above the music) that is stronger on the page than the choice of
/// the whole song, which is the only one the app sets and a Guitar Pro save keeps. The choices for single tracks are dropped on loading.
/// A staff that the file switches off in every view (mostly drums, whose drum tab is not there) gets its notes, or it could not be drawn.
/// </summary>
public static class TrackViewFixer
{
    public static void Fix(Score score)
    {
        score.Stylesheet.PerTrackDisplayTuning = null;
        score.Stylesheet.PerTrackChordDiagramsOnTop = null;
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves).Where(ShowsNothing))
        {
            staff.ShowStandardNotation = true;
        }
    }

    // A tab shows something only on a staff with strings.
    private static bool ShowsNothing(Staff staff) =>
        !staff.ShowStandardNotation && !staff.ShowSlash && !staff.ShowNumbered && !(staff.ShowTablature && staff.IsStringed);
}

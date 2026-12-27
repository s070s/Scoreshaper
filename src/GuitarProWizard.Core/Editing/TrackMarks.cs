using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The lists beside a song file (track colours, pitch ranges, parts) know a track by its number. Each entry also keeps the names of all tracks at the time,
/// so that a file that another program changed does not get them on other tracks.
/// </summary>
internal static class TrackMarks
{
    public static List<string> NamesOf(Score score) => [.. score.Tracks.Select(track => track.Name)];

    /// <summary>
    /// The track of an entry made for track number <paramref name="index"/> while the tracks had <paramref name="savedNames"/>, or null when nobody can tell which it is.
    /// It is the track with that name and that place among the tracks of that name. When no track has the name, it is the one with the old number, if the song
    /// still has as many tracks and that one is not a track that had another name in the list: then it was only renamed. An entry of an earlier version has no
    /// names and goes by the number.
    /// </summary>
    public static Track? Find(Score score, List<string>? savedNames, int index)
    {
        if (index < 0 || (savedNames is not null && index >= savedNames.Count))
        {
            return null;
        }

        if (savedNames is null)
        {
            return score.Tracks.ElementAtOrDefault(index);
        }

        string name = savedNames[index];
        var namesakes = score.Tracks.Where(track => track.Name == name).ToList();
        if (namesakes.Count > 0)
        {
            // One of that name came or went: the places among them say nothing any more.
            return namesakes.Count == savedNames.Count(saved => saved == name) ? namesakes[savedNames.Take(index).Count(saved => saved == name)] : null;
        }

        if (score.Tracks.Count != savedNames.Count)
        {
            return null;
        }

        var atOldNumber = score.Tracks[index];
        return savedNames.Contains(atOldNumber.Name) ? null : atOldNumber;
    }
}

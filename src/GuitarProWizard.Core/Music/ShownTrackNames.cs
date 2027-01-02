using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// The name of a track as messages and lists show it: its own name, "Vinnie Moore (track 2)" when another track of the song has the same name, and "Track 2" when it
/// has none. Where the name is data (files, renaming, rules, pairing) the track's own name counts.
/// </summary>
public static class ShownTrackNames
{
    /// <summary>The shown names of the score's tracks, in their order: work them out once for a song, not for each note.</summary>
    public static List<string> Of(Score score)
    {
        var timesUsed = score.Tracks.GroupBy(OwnName, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        return [.. score.Tracks.Select(track => Shown(track, isAlone: timesUsed[OwnName(track)] == 1))];
    }

    public static string Of(Track track)
    {
        string name = OwnName(track);
        return Shown(track, isAlone: track.Score.Tracks.Count(other => string.Equals(OwnName(other), name, StringComparison.OrdinalIgnoreCase)) <= 1);
    }

    /// <summary>The track's own name, or "Track 2" when it has none.</summary>
    public static string OrNumber(Track track) => OrNumber(track, track.Name);

    /// <param name="name">The track's name as the caller writes it.</param>
    public static string OrNumber(Track track, string? name) => string.IsNullOrWhiteSpace(name) ? $"Track {NumberOf(track)}" : name;

    private static string Shown(Track track, bool isAlone) => isAlone || OwnName(track).Length == 0 ? OrNumber(track) : $"{track.Name.TrimEnd()} (track {NumberOf(track)})";

    private static string OwnName(Track track) => (track.Name ?? "").Trim();

    /// <summary>The number in the song; a copy that a track change added has none there, so its place in the part counts.</summary>
    private static int NumberOf(Track track) => SongTrackNumbers.Of(track) is > 0 and int number ? number : (int)track.Index + 1;
}

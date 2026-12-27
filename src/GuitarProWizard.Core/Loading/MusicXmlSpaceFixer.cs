using System.Text.RegularExpressions;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader turns every space of a title, a person or a part name into a no-break space, which looks the same: a rule or a search for
/// the typed words found nothing, and a long title could not be wrapped. A line break with its indentation arrives as several of them.
/// </summary>
internal static partial class MusicXmlSpaceFixer
{
    // Also the no-break space and line breaks.
    [GeneratedRegex("\\s+")]
    private static partial Regex Blanks();

    public static void Fix(Score score)
    {
        score.Title = Plain(score.Title);
        score.SubTitle = Plain(score.SubTitle);
        score.Artist = Plain(score.Artist);
        score.Album = Plain(score.Album);
        score.Words = Plain(score.Words);
        score.Music = Plain(score.Music);
        score.Copyright = Plain(score.Copyright);
        score.Tab = Plain(score.Tab);
        score.Instructions = Plain(score.Instructions);
        score.Notices = Plain(score.Notices);
        foreach (var track in score.Tracks)
        {
            track.Name = Plain(track.Name);
            track.ShortName = Plain(track.ShortName);
        }
    }

    // A run of blanks that holds a line break or a tab.
    [GeneratedRegex("\\s*[\\t\\r\\n]\\s*")]
    private static partial Regex BrokenBlanks();

    /// <summary>
    /// For every kind of song file: some programs write line breaks and tabs around a track name. Such a run becomes one space and the blanks at
    /// both ends go; spaces typed inside a name stay.
    /// </summary>
    public static void TidyTrackNames(Score score)
    {
        foreach (var track in score.Tracks)
        {
            track.Name = BrokenBlanks().Replace(track.Name, " ").Trim();
            track.ShortName = BrokenBlanks().Replace(track.ShortName, " ").Trim();
        }
    }

    /// <summary>The text with every run of spaces and line breaks as one space.</summary>
    public static string Plain(string text) => Blanks().Replace(text, " ").Trim();
}

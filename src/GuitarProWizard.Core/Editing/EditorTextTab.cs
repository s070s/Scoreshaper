using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The File menu's Export as text tab… and Copy as text tab: the track under the cursor as a text tab (<see cref="TextTabWriter"/>), in a .txt file (UTF-8 without a byte
/// order mark, CRLF line ends) or on the clipboard. Only a track with strings has a text tab. Like every export, both are off in the Demo; each answers with the plain
/// sentence of why nothing was made, and a failed file write leaves no file behind.
/// </summary>
public static class EditorTextTab
{
    public const string DemoLine = "The Demo does not export text tabs. The full version does.";
    public const string NoStringsLine = "This track has no strings, so it has no text tab. Choose a track with strings.";
    public const string CopiedLine = "Copied the text tab to the clipboard.";

    /// <summary>The name the file dialog starts with: "Song - Track.txt". A name that stands more than once in the song carries the number of its track, so the second guitar does not offer the file of the first.</summary>
    public static string SuggestedName(string songName, Track track) => EditorExport.BaseName(songName, ShownTrackNames.Of(track)) + TextTabWriter.Extension;

    /// <summary>The text of the track's tab, "" as the problem and the warning of what the text leaves out; or the sentence of why there is no tab.</summary>
    public static (string Problem, string Text, string Warning) Make(Score score, int trackIndex, bool isDemo)
    {
        if (isDemo)
        {
            return (DemoLine, "", "");
        }

        bool hasStrings = trackIndex >= 0 && trackIndex < score.Tracks.Count && TextTabWriter.StringedStaff(score.Tracks[trackIndex]) is not null;
        if (!hasStrings)
        {
            return (NoStringsLine, "", "");
        }

        var written = TextTabWriter.Write(score.Tracks[trackIndex]);
        return ("", written.Text, string.Join(" ", written.Notices));
    }

    /// <summary>Writes the track's text tab to <paramref name="path"/> (an existing file was asked about before this); the result names the file, or says why not.</summary>
    public static ExportResult SaveTo(Score score, int trackIndex, string path, bool isDemo)
    {
        var (problem, text, warning) = Make(score, trackIndex, isDemo);
        if (problem.Length > 0)
        {
            return new ExportResult(problem, []);
        }

        try
        {
            SafeFile.WriteAllBytes(path, TextTabWriter.ToBytes(text));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new ExportResult(ErrorText.Describe(error, $"The text tab could not be written to {path}", ErrorText.TryAgainOrChooseFolder), []);
        }

        return new ExportResult("", [path], warning);
    }
}

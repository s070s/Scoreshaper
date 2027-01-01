using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The File menu's Export as MusicXML…: the whole song as a MusicXML 4.0 file (<see cref="MusicXmlWriter"/>), plain (.musicxml) or compressed (.mxl, by the ending of the name).
/// Like every export it is off in the Demo; the answer is the file, or the plain sentence of why nothing was made, and a failed file write leaves no file behind. What the file
/// does not hold (a technique MusicXML export does not keep) comes back as the warning.
/// </summary>
public static class EditorMusicXml
{
    public const string DemoLine = "The Demo does not export MusicXML. The full version does.";

    /// <summary>The name the file dialog starts with: "Song - All tracks.musicxml".</summary>
    public static string SuggestedName(string songName) => EditorExport.BaseName(songName, SongParts.AllTracksName) + MusicXmlWriter.Extension;

    /// <summary>"" when the song can be exported, else the sentence of why not (asked before the file dialog opens).</summary>
    public static string Check(bool isDemo) => isDemo ? DemoLine : "";

    /// <summary>Writes the song to <paramref name="path"/> (an existing file was asked about before this); the result names the file, or says why not.</summary>
    public static ExportResult SaveTo(Score score, string path, bool isDemo, AudioCheck? check = null)
    {
        string problem = Check(isDemo);
        if (problem.Length > 0)
        {
            return new ExportResult(problem, []);
        }

        try
        {
            var written = MusicXmlWriter.Write(score);
            bool isCompressed = Path.GetExtension(path).Equals(MusicXmlWriter.CompressedExtension, StringComparison.OrdinalIgnoreCase);
            SafeFile.WriteAllBytes(path, isCompressed ? MusicXmlWriter.ToCompressedBytes(written.Bytes) : written.Bytes);
            string[] unchecked_ = [UncheckedNotes.Sentence(UncheckedNotes.CountIn(check), "file")];
            var warnings = written.Notices.Concat(unchecked_).Where(sentence => sentence.Length > 0);
            return new ExportResult("", [path], string.Join(" ", warnings));
        }
        catch (InvalidDataException error)
        {
            return new ExportResult(error.Message, []);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new ExportResult(ErrorText.Describe(error, $"The MusicXML file could not be written to {path}", ErrorText.TryAgainOrChooseFolder), []);
        }
    }
}

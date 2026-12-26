using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The arpeggio signs of a MusicXML song. The file names the way the pitch goes, alphaTab the way the hand moves ("up" in the file is its ArpeggioDown), and
/// its reader takes the word as it stands and gives the sign no time, so the chord would sound as a block. A sign without a direction comes in right.
/// </summary>
public static class MusicXmlArpeggioFixer
{
    // A file's divisions and the song's ticks may differ by a little rounding.
    private const double Tolerance = 5;

    public static void Fix(Score score, XDocument document)
    {
        foreach (var (track, measures) in score.Tracks.Zip(Parts(document)))
        {
            foreach (var note in Items(measures).Where(item => item.Element.Name.LocalName == "note"))
            {
                Turn(track, note);
            }
        }

        GpifPlayingTimesFixer.GiveArpeggiosTheUsualTime(score);
    }

    private static void Turn(Track track, MusicXmlDirection note)
    {
        var sign = Named(Named(note.Element.Elements(), "notations").Elements(), "arpeggiate").FirstOrDefault();
        BrushType? stroke = sign?.Attribute("direction")?.Value switch
        {
            "up" => BrushType.ArpeggioDown,
            "down" => BrushType.ArpeggioUp,
            _ => null,
        };
        if (stroke is null || note.LastStaff < 1 || note.LastStaff > track.Staves.Count || note.Bar >= track.Staves[note.LastStaff - 1].Bars.Count)
        {
            return;
        }

        var beats = track.Staves[note.LastStaff - 1].Bars[note.Bar].Voices.SelectMany(voice => voice.Beats)
            .Where(beat => beat.BrushType is BrushType.ArpeggioUp or BrushType.ArpeggioDown && Math.Abs(beat.DisplayStart - note.Ticks) <= Tolerance);
        foreach (var beat in beats)
        {
            beat.BrushType = stroke.Value;
        }
    }
}

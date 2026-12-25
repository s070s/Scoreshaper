using System.Xml.Linq;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader adds the offset of a pedal mark in the file's divisions to a place in ticks, so the marks are placed again from the file. It must run before a
/// repair that finishes the song again, which links the marks.
/// </summary>
public static class MusicXmlPedalFixer
{
    public static void Fix(Score score, XDocument document)
    {
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            bar.SustainPedals.Clear();
        }

        foreach (var (track, measures) in score.Tracks.Zip(MusicXmlFile.Parts(document)))
        {
            foreach (var direction in MusicXmlFile.Directions(measures).Where(direction => direction.Element.Name.LocalName == "direction"))
            {
                AddPedal(score, track, direction);
            }
        }
    }

    private static void AddPedal(Score score, Track track, MusicXmlDirection direction)
    {
        var pedal = MusicXmlFile.Named(direction.Element.Elements(), "direction-type").Elements()
            .FirstOrDefault(child => child.Name.LocalName == "pedal");
        SustainPedalMarkerType? type = pedal?.Attribute("type")?.Value switch
        {
            "start" => SustainPedalMarkerType.Down,
            "stop" => SustainPedalMarkerType.Up,
            "continue" => SustainPedalMarkerType.Hold,
            _ => null,
        };
        int staffNumber = MusicXmlFile.Child(direction.Element, "staff") is null ? direction.LastStaff : (int)MusicXmlFile.Value(direction.Element, "staff");
        if (type is null || staffNumber < 1 || staffNumber > track.Staves.Count || direction.Bar >= track.Staves[staffNumber - 1].Bars.Count)
        {
            return;
        }

        var bar = track.Staves[staffNumber - 1].Bars[direction.Bar];
        // As alphaTab does: a pedal that is up already is not lifted again.
        bool isDown = bar.SustainPedals.Count > 0 && bar.SustainPedals[^1].PedalType != SustainPedalMarkerType.Up;
        if (type == SustainPedalMarkerType.Up && !isDown)
        {
            return;
        }

        double barTicks = score.MasterBars[direction.Bar].CalculateDuration(respectAnacrusis: false);
        double ticks = direction.Ticks + (MusicXmlFile.Value(direction.Element, "offset") * direction.TicksPerDivision);
        bar.SustainPedals.Add(new SustainPedalMarker { PedalType = type.Value, RatioPosition = Math.Clamp(ticks, 0, barTicks) / barTicks });
    }
}

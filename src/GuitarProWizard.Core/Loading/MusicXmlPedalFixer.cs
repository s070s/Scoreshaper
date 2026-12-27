using System.Xml.Linq;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader looks only at the bar itself to tell whether the pedal is down, so a lift in a later bar is lost; it does not know a pedal
/// change and adds the offset of a mark in the file's divisions to a place in ticks. So the marks are placed again from the file, in the order of the music.
/// It must run before a repair that finishes the song again, which links the marks.
/// </summary>
public static class MusicXmlPedalFixer
{
    private sealed record PedalMark(int Bar, double Ticks, string Type);

    public static void Fix(Score score, MusicXmlContent content)
    {
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            bar.SustainPedals.Clear();
        }

        foreach (var (track, part) in score.Tracks.Zip(content.Parts))
        {
            for (int staffNumber = 1; staffNumber <= track.Staves.Count; staffNumber++)
            {
                AddPedals(score, track.Staves[staffNumber - 1], MarksOf(part, staffNumber));
            }
        }
    }

    /// <summary>The pedal marks of one staff in the order of the music; marks at one place keep the order of the file.</summary>
    private static List<PedalMark> MarksOf(MusicXmlSourcePart part, int staffNumber)
    {
        var marks = new List<PedalMark>();
        foreach (var direction in part.Directions.Where(direction => direction.Element.Name.LocalName == "direction"))
        {
            var pedal = MusicXmlFile.Named(direction.Element.Elements(), "direction-type").Elements()
                .FirstOrDefault(child => child.Name.LocalName == "pedal");
            int staff = MusicXmlFile.Child(direction.Element, "staff") is null ? direction.LastStaff : (int)MusicXmlFile.Value(direction.Element, "staff");
            if (pedal?.Attribute("type")?.Value is { } type && staff == staffNumber)
            {
                double ticks = direction.Ticks + (MusicXmlFile.Value(direction.Element, "offset") * direction.TicksPerDivision);
                marks.Add(new PedalMark(direction.Bar, ticks, type));
            }
        }

        return [.. marks.OrderBy(mark => mark.Bar).ThenBy(mark => mark.Ticks)];
    }

    private static void AddPedals(Score score, Staff staff, List<PedalMark> marks)
    {
        bool isDown = false;
        foreach (var mark in marks.Where(mark => mark.Bar < staff.Bars.Count))
        {
            var bar = staff.Bars[mark.Bar];
            double barTicks = score.MasterBars[mark.Bar].CalculateDuration(respectAnacrusis: false);
            double place = Math.Clamp(mark.Ticks, 0, barTicks) / barTicks;
            // A change is a lift and a new press at once; so is a press while the pedal is down. Sostenuto is another pedal and is left out.
            bool isPress = mark.Type is "start" or "resume" or "change";
            bool isLift = mark.Type is "stop" or "discontinue";
            if ((isPress || isLift) && isDown)
            {
                Add(bar, SustainPedalMarkerType.Up, place);
                isDown = false;
            }

            if (isPress)
            {
                Add(bar, SustainPedalMarkerType.Down, place);
                isDown = true;
            }
            else if (mark.Type == "continue")
            {
                Add(bar, SustainPedalMarkerType.Hold, place);
            }
        }
    }

    private static void Add(Bar bar, SustainPedalMarkerType type, double place) =>
        bar.SustainPedals.Add(new SustainPedalMarker { PedalType = type, RatioPosition = place });
}

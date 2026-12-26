using System.Globalization;
using System.Text.RegularExpressions;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab's writer leaves out the volume and pan changes on beats. A change on the song's first beat is what the track sounds with from the start, so
/// it is written as the track's own value into score.gpif. Only the file is changed: the song is read, never written (a backup copy is made while the
/// person works).
/// </summary>
internal static partial class GpifStartLevels
{
    private const int PanPlace = 11; // places in the channel strip's list of numbers
    private const int VolumePlace = 12;
    private const double LevelsPerFileValue = 16;
    private const double MidiPerLevel = 8;

    public static string Write(string xml, Score score)
    {
        int index = 0;

        // The file has one Track element for each track of the song, in the same order.
        return TrackElement().Replace(xml, element =>
        {
            var track = score.Tracks[index++];
            return ChannelStripNumbers().Replace(element.Value, numbers => WithStartLevels(numbers, track));
        });
    }

    private static string WithStartLevels(Match numbers, Track track)
    {
        double? volume = FirstBeatLevel(track, AutomationType.Volume);
        double? pan = FirstBeatLevel(track, AutomationType.Balance);
        if (volume is null && pan is null)
        {
            return numbers.Value;
        }

        string[] values = numbers.Groups["numbers"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (values.Length <= VolumePlace)
        {
            return numbers.Value;
        }

        // Scaled and moved as the mixer has the track, as the change sounds.
        if (volume is { } level)
        {
            values[VolumePlace] = FileValue(MixerChanges.VolumeMessage(track, level));
        }

        if (pan is { } place)
        {
            values[PanPlace] = FileValue(MixerChanges.PanMessage(track, place));
        }

        return numbers.Groups["open"].Value + string.Join(' ', values);
    }

    private static string FileValue(double midiValue) => (midiValue / MidiPerLevel / LevelsPerFileValue).ToString("0.######", CultureInfo.InvariantCulture);

    private static double? FirstBeatLevel(Track track, AutomationType type) => track.Staves
        .SelectMany(staff => staff.Bars.Take(1))
        .SelectMany(bar => bar.Voices.SelectMany(voice => voice.Beats.Take(1)))
        .SelectMany(beat => beat.Automations)
        .LastOrDefault(change => change.Type == type)?.Value;

    [GeneratedRegex("<Track id=.*?</Track>", RegexOptions.Singleline)]
    private static partial Regex TrackElement();

    [GeneratedRegex("(?<open><ChannelStrip[^>]*>\\s*<Parameters>)(?<numbers>[^<]*)")]
    private static partial Regex ChannelStripNumbers();
}

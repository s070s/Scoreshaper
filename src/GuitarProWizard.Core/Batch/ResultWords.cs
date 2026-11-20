using System.Globalization;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Batch;

/// <summary>The words of the progress card and the table: units on every number, and the tempo of speed files.</summary>
public static partial class ResultWords
{
    private const int FullSpeedPercent = 100;
    private const string TempoSeparator = " = ";

    public static string Songs(int count) => count == 1 ? "1 song" : $"{count} songs";

    public static string Files(int count) => count == 1 ? "1 file" : $"{count} files";

    /// <summary>"Song 15 of 40" while a run goes on.</summary>
    public static string SongProgress(int done, int total) => total == 0 ? "Starting…" : $"Song {done} of {total}";

    /// <summary>"60 parts from 12 songs" after a run; "20 parts from 15 of 40 songs" when the run was stopped.</summary>
    public static string PartsFromSongs(int parts, int finished, int total)
    {
        string partsText = parts == 1 ? "1 part" : $"{parts} parts";
        string songsText = finished == total ? Songs(finished) : $"{finished} of {total} songs";
        return $"{partsText} from {songsText}";
    }

    /// <summary>
    /// The names of the files a part made, comma separated. The first file of each practice speed names its tempo:
    /// "song (70%).gp = 70 BPM" (the song's main tempo at that percent). No tempo is named when the song's is unknown.
    /// </summary>
    public static string FileNames(IEnumerable<string> outputs, int mainTempo)
    {
        var namesShown = new List<string>();
        var speedsNamed = new HashSet<int>();
        foreach (string output in outputs)
        {
            string name = Path.GetFileName(output);
            var speedMark = SpeedMark().Match(name);
            bool isNewSpeed = speedMark.Success && mainTempo > 0
                && speedsNamed.Add(int.Parse(speedMark.Groups[1].Value, CultureInfo.InvariantCulture));
            namesShown.Add(isNewSpeed ? name + TempoSeparator + TempoAt(speedMark, mainTempo) : name);
        }

        return string.Join(", ", namesShown);
    }

    private static string TempoAt(Match speedMark, int mainTempo)
    {
        int percent = int.Parse(speedMark.Groups[1].Value, CultureInfo.InvariantCulture);
        int beatsPerMinute = (int)Math.Round(mainTempo * (double)percent / FullSpeedPercent, MidpointRounding.AwayFromZero);
        return $"{beatsPerMinute} BPM";
    }

    /// <summary>The " (70%)" that practice-speed files carry in their name.</summary>
    [GeneratedRegex(@"\((\d+)%\)")]
    private static partial Regex SpeedMark();
}

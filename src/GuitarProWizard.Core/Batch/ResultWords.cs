using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Batch;

/// <summary>The words of the progress card and the table: units on every number, and the tempo of speed files.</summary>
public static class ResultWords
{
    private const int FullSpeedPercent = 100;
    private const string TempoSeparator = " = ";

    public static string Songs(int count) => Counts.Of(count, "song");

    public static string Files(int count) => Counts.Of(count, "file");

    /// <summary>"Moving 12 of 132 files, reports included…" while Delete results works; the total is every file it moves.</summary>
    public static string Moving(int done, int total) => $"Moving {done} of {Files(total)}, reports included…";

    /// <summary>"Putting back file 12 of 132" while Undo takes files out of the Recycle Bin.</summary>
    public static string PuttingBack(int done, int total) => $"Putting back file {done} of {total}";

    /// <summary>"Song 15 of 40" while a run goes on.</summary>
    public static string SongProgress(int done, int total) => total == 0 ? "Starting…" : $"Song {done} of {total}";

    public static string Parts(int count) => Counts.Of(count, "part");

    /// <summary>The words on the row of a skipped song that has parts: "5 parts · Over the Demo limit".</summary>
    public static string SkippedSongParts(int count, string reason)
    {
        bool isOverTheLimit = reason.StartsWith(BatchProcessor.OverTheLimitStart, StringComparison.Ordinal);
        string shortReason = isOverTheLimit ? BatchProcessor.OverTheLimitStart : reason;
        return $"{Parts(count)} · {shortReason}";
    }

    /// <summary>
    /// The summary line after a run: "60 parts from 12 songs, 3 skipped"; "20 parts from 15 of 40 songs" when the run was
    /// stopped. The skipped count is the one of the Skipped chips, and is left out when no song was skipped.
    /// </summary>
    public static string PartsFromSongs(int parts, int finished, int total, int skipped = 0)
    {
        string songsText = finished == total ? Songs(finished) : $"{finished} of {total} songs";
        string skippedText = skipped > 0 ? $", {skipped} skipped" : "";
        return $"{Parts(parts)} from {songsText}{skippedText}";
    }

    /// <summary>The summary line after a catalogue run, which makes no parts: "40 songs in the catalogue", "15 of 40 songs in the catalogue".</summary>
    public static string SongsInCatalogue(int finished, int total, int skipped = 0)
    {
        string songsText = finished == total ? Songs(finished) : $"{finished} of {total} songs";
        string skippedText = skipped > 0 ? $", {skipped} skipped" : "";
        return $"{songsText} in the catalogue{skippedText}";
    }

    /// <summary>
    /// The names of the files a part made, comma separated. The first file of each practice speed names its tempo:
    /// "song (70%).gp = 70 BPM" (the song's main tempo at that percent). No tempo is named when the song's is unknown.
    /// </summary>
    /// <param name="speeds">The practice speed of each output whose name got one (never read off the name, which may hold such words itself).</param>
    public static string FileNames(IEnumerable<string> outputs, IReadOnlyDictionary<string, int> speeds, int mainTempo)
    {
        var namesShown = new List<string>();
        var speedsNamed = new HashSet<int>();
        foreach (string output in outputs)
        {
            string name = Path.GetFileName(output);
            int percent = speeds.GetValueOrDefault(output);
            bool isNewSpeed = percent > 0 && mainTempo > 0 && speedsNamed.Add(percent);
            namesShown.Add(isNewSpeed ? name + TempoSeparator + TempoAt(percent, mainTempo) : name);
        }

        return string.Join(", ", namesShown);
    }

    private static string TempoAt(int percent, int mainTempo)
    {
        int beatsPerMinute = (int)Math.Round(mainTempo * (double)percent / FullSpeedPercent, MidpointRounding.AwayFromZero);
        return $"{beatsPerMinute} BPM";
    }
}

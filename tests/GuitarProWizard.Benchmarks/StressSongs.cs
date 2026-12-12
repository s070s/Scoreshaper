using System.Diagnostics;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// Writes the extreme songs the performance work is measured with (very long, very wide, very dense, many changes,
/// damaged), each as a Guitar Pro and a MIDI file, and opens every file the way the Editor opens a song.
/// </summary>
public static class StressSongs
{
    /// <summary>One generated song: its file name without extension and its alphaTex text.</summary>
    public sealed record StressCase(string Name, string AlphaTex);

    private const string GuitarBar = ":8 0.6 2.6 3.5 0.4 2.4 3.3 0.2 2.2";
    private const string BassBar = ":4 0.4 3.4 2.3 0.3";
    private const string KeysBar = ":4 (C4 E4 G4) (D4 F4 A4) (E4 G4 B4) (C4 E4 G4)";
    private const string DrumsBar = ":16 (36 42) 42 38 42 36 42 (38 42) 42 (36 42) 42 38 42 36 46 (38 49) 42";

    // 64 sixty-fourth notes fill a 4/4 bar.
    private const int SixtyFourthsPerBar = 64;

    // Triplet eighths, quintuplet and septuplet sixteenths (one quarter each), then one plain quarter: a full 4/4 bar.
    private const string TupletBar = ":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} " +
        ":16 0.5 {tu 5} 2.5 {tu 5} 3.5 {tu 5} 2.5 {tu 5} 0.5 {tu 5} " +
        ":16 0.4 {tu 7} 2.4 {tu 7} 3.4 {tu 7} 5.4 {tu 7} 3.4 {tu 7} 2.4 {tu 7} 0.4 {tu 7} :4 0.3";

    private static readonly string[] ChangeKeys = ["C", "G", "D", "A", "E", "F", "Bb", "Eb"];
    private static readonly int[] ChangeTempos = [60, 90, 120, 150, 180, 210, 240];
    private const int ChangeCount = 200;

    // Damaged files are made the same way every time, so a result can be compared with the last run.
    private const int NoiseSeed = 2026;
    private const int NoiseBytes = 64 * 1024;
    private const string CutShortSource = "long-1000-bars-6-tracks";

    private enum Part { Guitar, Bass, Keys, Drums }

    private static readonly Part[] SixParts = [Part.Guitar, Part.Bass, Part.Keys, Part.Drums, Part.Guitar, Part.Keys];

    /// <summary>The songs with valid content; the damaged files are made from them in <see cref="WriteAll"/>.</summary>
    public static IReadOnlyList<StressCase> Cases() =>
    [
        new("long-1000-bars-6-tracks", Song("Long 1000", SixParts, 1000)),
        new("long-5000-bars-2-tracks", Song("Long 5000", [Part.Guitar, Part.Bass], 5000)),
        new("wide-20-tracks-300-bars", Song("Wide 20", [.. Enumerable.Range(0, 20).Select(index => (Part)(index % 4))], 300)),
        new("dense-64ths-500-bars", OneTrackSong("Dense 64ths", Repeat(DenseBar(), 500))),
        new("drums-500-bars", Header("Drums") + Track("Drums", Part.Drums, Repeat(DrumsBar, 500))),
        new("tuplets-300-bars", OneTrackSong("Tuplets", Repeat(TupletBar, 300))),
        new("changes-200-tempo-and-key", OneTrackSong("Changes", ChangingBars())),
    ];

    /// <summary>Writes every case as .gp and .mid, plus the damaged and cut-short files, and returns the written paths.</summary>
    public static List<string> WriteAll(string folder)
    {
        Directory.CreateDirectory(folder);
        var paths = new List<string>();
        foreach (StressCase stressCase in Cases())
        {
            Score score = ScoreReader.ImportAlphaTex(stressCase.AlphaTex);
            paths.Add(Write(folder, stressCase.Name + ".gp", GuitarProWriter.ToBytes(score)));
            paths.Add(Write(folder, stressCase.Name + ".mid", MidiWriter.ToBytes(score)));
        }

        var random = new Random(NoiseSeed);
        var noise = new byte[NoiseBytes];
        random.NextBytes(noise);
        paths.Add(Write(folder, "damaged-noise.gp", noise));
        // A MIDI header followed by noise: the file looks like MIDI until the reader goes past the first bytes.
        paths.Add(Write(folder, "damaged-noise.mid", [.. "MThd"u8, .. noise]));
        foreach (string extension in new[] { ".gp", ".mid" })
        {
            byte[] whole = File.ReadAllBytes(Path.Combine(folder, CutShortSource + extension));
            paths.Add(Write(folder, "cut-short" + extension, whole[..(whole.Length / 2)]));
        }

        return paths;
    }

    /// <summary>What opening a stress file must give.</summary>
    public enum Expected { Opens, OpensWithEndsEarlyWarning, FailsWithPlainMessage }

    // The MIDI reader keeps what a cut-short MIDI file holds and warns (MidiImportTests); other damaged files fail.
    private const string EndsEarlyWarning = "ends early";

    /// <summary>The expected result for a written stress file.</summary>
    public static Expected ExpectedFor(string path)
    {
        string name = Path.GetFileName(path);
        if (name == "cut-short.mid")
        {
            return Expected.OpensWithEndsEarlyWarning;
        }

        bool damaged = name.StartsWith("damaged-", StringComparison.Ordinal) || name.StartsWith("cut-short", StringComparison.Ordinal);
        return damaged ? Expected.FailsWithPlainMessage : Expected.Opens;
    }

    /// <summary>
    /// Opens each file through the Editor's open path and prints one line per file. Returns false when a file does
    /// not give its expected result (see <see cref="ExpectedFor"/>).
    /// </summary>
    public static bool OpenAll(IEnumerable<string> paths, string folder)
    {
        bool allAsExpected = true;
        foreach (string path in paths)
        {
            var clock = Stopwatch.StartNew();
            EditorSongResult result = EditorSongs.Open(path, folder, folder);
            clock.Stop();
            EditorSong? song = result.Song;
            bool asExpected = ExpectedFor(path) switch
            {
                Expected.Opens => song != null && song.LengthProblems.Count == 0,
                Expected.OpensWithEndsEarlyWarning => song != null && song.Warnings.Any(warning => warning.Contains(EndsEarlyWarning, StringComparison.Ordinal)),
                _ => song == null && result.Message.Length > 0,
            };
            allAsExpected &= asExpected;
            string facts = song != null
                ? $"{song.Score.Tracks.Count} tracks, {song.Score.MasterBars.Count} bars, {song.LengthProblems.Count} bar length problems, {song.Warnings.Count} warnings"
                : result.Message;
            Console.WriteLine($"{(asExpected ? "ok  " : "FAIL")} {Path.GetFileName(path),-36} {clock.ElapsedMilliseconds,6} ms  {facts}");
        }

        return allAsExpected;
    }

    private static string Write(string folder, string fileName, byte[] bytes)
    {
        string path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string Header(string title) => $"\\title \"{title}\" . ";

    private static string OneTrackSong(string title, IEnumerable<string> bars) => Header(title) + Track("Guitar", Part.Guitar, bars);

    private static string Song(string title, IReadOnlyList<Part> parts, int barCount) =>
        Header(title) + string.Concat(parts.Select((part, index) => Track($"{part} {index + 1}", part, Repeat(BarOf(part), barCount))));

    private static string Track(string name, Part part, IEnumerable<string> bars)
    {
        string instrument = part switch
        {
            Part.Bass => "\\instrument 33 \\tuning G2 D2 A1 E1 ",
            Part.Keys => "\\instrument 0 ",
            Part.Drums => "\\instrument percussion ",
            _ => "",
        };
        return $"\\track \"{name}\" {instrument}{string.Join(" | ", bars)} | ";
    }

    private static string BarOf(Part part) => part switch
    {
        Part.Bass => BassBar,
        Part.Keys => KeysBar,
        Part.Drums => DrumsBar,
        _ => GuitarBar,
    };

    private static IEnumerable<string> Repeat(string bar, int count) => Enumerable.Repeat(bar, count);

    // Frets 0, 2, 3, 5 walking across the six strings.
    private static readonly int[] DenseFrets = [0, 2, 3, 5];

    private static string DenseBar() =>
        ":64 " + string.Join(" ", Enumerable.Range(0, SixtyFourthsPerBar).Select(index => $"{DenseFrets[index % DenseFrets.Length]}.{6 - (index / DenseFrets.Length % 6)}"));

    // Every bar changes the tempo and the key, so the song has 200 of each.
    private static IEnumerable<string> ChangingBars() =>
        Enumerable.Range(0, ChangeCount).Select(index => $"\\tempo {ChangeTempos[index % ChangeTempos.Length]} \\ks {ChangeKeys[index % ChangeKeys.Length]} {GuitarBar}");
}

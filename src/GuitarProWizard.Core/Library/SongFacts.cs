using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// What the catalog, the filters and file names know about one song, read from the original file (spec "Library").
/// Every value is counted from the file, so the same file always gives the same facts.
/// </summary>
public sealed class SongFacts
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public required KeyResult Key { get; init; }

    /// <summary>"Guitar: Drop D; Bass: Standard" — one entry per guitar or bass track.</summary>
    public string TuningText { get; init; } = "";

    /// <summary>The distinct tuning names, for the tuning filter.</summary>
    public IReadOnlyList<string> TuningNames { get; init; } = [];

    /// <summary>The tempo held for the longest time, and the lowest and highest tempo, in BPM.</summary>
    public int MainTempo { get; init; }
    public int LowestTempo { get; init; }
    public int HighestTempo { get; init; }

    /// <summary>See <see cref="SongTiming.TempoSecondsOfBars"/>.</summary>
    private IReadOnlyList<Dictionary<double, double>> TempoSecondsOfBars { get; init; } = [];

    public double LengthSeconds { get; init; }
    public int Bars { get; init; }
    public int Tracks { get; init; }

    /// <summary>Sustained speed: notes per second that the busiest pitched track keeps up in its faster bars (see SongLevel).</summary>
    public double NotesPerSecond { get; init; }

    public IReadOnlyList<string> Techniques { get; init; } = [];

    /// <summary>1 (easy) to 10 (hard); see SongLevel for the formula.</summary>
    public int Level { get; init; }

    /// <summary>SHA-256 of the song's music (every note of every track, tempos and time signatures); equal = same music.</summary>
    public string MusicFingerprint { get; init; } = "";

    public string TempoText => LowestTempo == HighestTempo ? $"{MainTempo}" : $"{MainTempo} ({LowestTempo}-{HighestTempo})";

    public string LengthText => Audio.AudioChoice.LengthText(TimeSpan.FromSeconds(LengthSeconds));

    public static SongFacts Read(Score score)
    {
        var timing = SongTiming.Read(score);
        var tuningTracks = TuningTracks(score);
        double notesPerSecond = SongLevel.NotesPerSecond(score, timing);
        var techniques = SongLevel.Techniques(score);
        return new SongFacts
        {
            Title = score.Title ?? "",
            Artist = score.Artist ?? "",
            Album = score.Album ?? "",
            Key = KeyFinder.Find(score),
            TuningText = string.Join("; ", tuningTracks.Select(track => $"{ShownTrackNames.Of(track)}: {TuningName(track)}")),
            TuningNames = tuningTracks.Select(TuningName).Distinct().ToList(),
            MainTempo = (int)Math.Round(timing.MainTempo),
            LowestTempo = (int)Math.Round(timing.LowestTempo),
            HighestTempo = (int)Math.Round(timing.HighestTempo),
            TempoSecondsOfBars = timing.TempoSecondsOfBars,
            LengthSeconds = timing.PlayedSeconds,
            Bars = score.MasterBars.Count,
            Tracks = score.Tracks.Count,
            NotesPerSecond = notesPerSecond,
            Techniques = techniques,
            Level = SongLevel.Rate(notesPerSecond, techniques.Count),
            MusicFingerprint = Hash(FingerprintText(score)),
        };
    }

    /// <summary>
    /// The tempo that sounds longest in these written bars, counted in seconds; on a tie the one that comes first. The main tempo of the song when the bars
    /// are not known.
    /// </summary>
    public int TempoOfBars(IEnumerable<int> bars)
    {
        var secondsPerTempo = new Dictionary<double, double>();
        foreach (int bar in bars.Where(bar => bar < TempoSecondsOfBars.Count))
        {
            foreach (var (tempo, seconds) in TempoSecondsOfBars[bar])
            {
                secondsPerTempo[tempo] = secondsPerTempo.GetValueOrDefault(tempo) + seconds;
            }
        }

        return secondsPerTempo.Count == 0 ? MainTempo : (int)Math.Round(secondsPerTempo.MaxBy(pair => pair.Value).Key);
    }

    /// <summary>The guitar, bass and other stringed tracks (the ones that have a tuning).</summary>
    public static List<Track> StringedTracks(Score score) => score.Tracks.Where(IsStringed).ToList();

    private static bool IsStringed(Track track) => !track.IsPercussion && track.Staves.Any(staff => staff.IsStringed);

    /// <summary>
    /// The tracks whose tuning names a song: guitars, basses and plucked instruments. A singer or a piano written with strings does not count, unless the song
    /// has none of the others.
    /// </summary>
    public static List<Track> TuningTracks(Score score) => NamingTracks(StringedTracks(score));

    /// <summary>The tuning names of the tracks that go into one file, each once; empty when none of them has strings.</summary>
    public static List<string> TuningNamesOf(Score score, IReadOnlyList<int> trackIndexes) =>
        NamingTracks(trackIndexes.Select(index => score.Tracks[index]).Where(IsStringed).ToList()).Select(TuningName).Distinct().ToList();

    private static List<Track> NamingTracks(List<Track> stringed)
    {
        var fretted = stringed.Where(InstrumentFamilies.PlaysOnStrings).ToList();
        return fretted.Count > 0 ? fretted : stringed;
    }

    public static string TuningName(Track track)
    {
        var staff = track.Staves.First(candidate => candidate.IsStringed);
        return Tunings.NameOf(Tunings.LowToHigh(staff), Tunings.IsBass(track));
    }

    /// <summary>
    /// The music as text: per track, per bar, every note's start, length, sounding pitch and playing techniques, plus each
    /// bar's time signature, repeat signs, endings and tempos. Two songs with the same text sound the same, whatever their
    /// file type, names or order of tracks.
    /// </summary>
    public static string FingerprintText(Score score)
    {
        var text = new StringBuilder();
        foreach (var masterBar in score.MasterBars)
        {
            // Invariant numbers, so the same song gives the same text on every PC.
            text.Append(string.Create(CultureInfo.InvariantCulture, $"{masterBar.TimeSignatureNumerator}/{masterBar.TimeSignatureDenominator}"));
            text.Append(RepeatText(masterBar));
            // Old Guitar Pro files list the first tempo twice; the same mark at the same place counts once.
            var tempoTexts = masterBar.TempoAutomations
                .Select(tempo => string.Create(CultureInfo.InvariantCulture, $"@{tempo.RatioPosition:0.###}={tempo.Value:0.###}"))
                .Distinct();
            text.AppendJoin("", tempoTexts);

            text.Append('|');
        }

        var music = MusicReader.Read(score, Enumerable.Range(0, score.Tracks.Count).ToList(), CompareMode.Exact, countsDrumPairsAsOne: true);
        var allBars = Enumerable.Range(0, music.BarCount).ToList();
        // Sorted, so the same tracks in another order give the same text.
        var trackTexts = music.TracksWithNotes(allBars).Select(TrackText).Order(StringComparer.Ordinal);
        text.Append('\n').AppendJoin('\n', trackTexts);
        return text.ToString();
    }

    private static string RepeatText(MasterBar masterBar) => string.Create(
        CultureInfo.InvariantCulture,
        $"r{(masterBar.IsRepeatStart ? 1 : 0)}x{masterBar.RepeatCount}e{masterBar.AlternateEndings}");

    private static string TrackText(TrackMusic track)
    {
        var text = new StringBuilder(track.IsDrums ? "D" : "T");
        foreach (var bar in track.Bars)
        {
            text.Append('|');
            foreach (var note in bar.Notes)
            {
                text.Append(CultureInfo.InvariantCulture, $"{note.Start},{note.Duration},{note.Pitch},{note.Technique};");
            }
        }

        return text.ToString();
    }

    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

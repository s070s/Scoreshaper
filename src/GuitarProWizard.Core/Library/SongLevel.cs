using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Library;

/// <summary>Seconds per bar and the song's tempos, counted from tempo marks and time signatures.</summary>
public sealed class SongTiming
{
    private const double SecondsPerMinute = 60;
    private const double QuartersPerWhole = 4;

    public required IReadOnlyList<double> BarSeconds { get; init; }
    public double TotalSeconds => BarSeconds.Sum();

    /// <summary>The seconds of the song in the order the bars are played; a pickup bar counts with its real length.</summary>
    public double PlayedSeconds { get; init; }

    /// <summary>For each written bar: the seconds each tempo sounds in it, the tempos in the order they start.</summary>
    public IReadOnlyList<Dictionary<double, double>> TempoSecondsOfBars { get; init; } = [];
    public double MainTempo { get; init; }
    public double LowestTempo { get; init; }
    public double HighestTempo { get; init; }

    public static SongTiming Read(Score score)
    {
        double tempo = score.Tempo;
        var barSeconds = new List<double>(score.MasterBars.Count);
        var tempoSecondsOfBars = new List<Dictionary<double, double>>(score.MasterBars.Count);
        var curve = new TempoCurve(score);
        bool isGradual = curve.HasGradualChange;
        foreach (var masterBar in score.MasterBars)
        {
            double barQuarters = masterBar.TimeSignatureNumerator * QuartersPerWhole / masterBar.TimeSignatureDenominator;
            var secondsPerTempo = new Dictionary<double, double>();
            double seconds = 0;
            double position = 0;
            foreach (var (start, beatsPerMinute) in isGradual ? StepsIn(curve, masterBar) : MarksIn(masterBar))
            {
                seconds += Segment(barQuarters * (start - position), tempo, secondsPerTempo);
                position = start;
                tempo = beatsPerMinute;
            }

            seconds += Segment(barQuarters * (1 - position), tempo, secondsPerTempo);
            barSeconds.Add(seconds);
            tempoSecondsOfBars.Add(secondsPerTempo);
        }

        var tempos = tempoSecondsOfBars.SelectMany(bar => bar.Keys).DefaultIfEmpty(score.Tempo).ToList();
        var playedPerTempo = PlayedSecondsPerTempo(score, tempoSecondsOfBars);
        return new SongTiming
        {
            BarSeconds = barSeconds,
            PlayedSeconds = playedPerTempo.Values.Sum(),
            TempoSecondsOfBars = tempoSecondsOfBars,
            MainTempo = playedPerTempo.Count == 0 ? score.Tempo : playedPerTempo.MaxBy(pair => pair.Value).Key,
            LowestTempo = tempos.Min(),
            HighestTempo = tempos.Max(),
        };
    }

    // A tempo mark inside the bar starts at its share of the bar (RatioPosition 0 = bar start, 0.5 = middle).
    private static IEnumerable<(double Position, double BeatsPerMinute)> MarksIn(MasterBar masterBar) =>
        masterBar.TempoAutomations.OrderBy(mark => mark.RatioPosition).Select(mark => ((double)mark.RatioPosition, (double)mark.Value));

    /// <summary>The same for a song with a gradual tempo change: its steps inside the bar.</summary>
    private static IEnumerable<(double Position, double BeatsPerMinute)> StepsIn(TempoCurve curve, MasterBar masterBar)
    {
        double barStart = curve.BarStart((int)masterBar.Index);
        double length = masterBar.CalculateDuration();
        return curve.ChangesIn(barStart, barStart + length).Select(change => ((change.Tick - barStart) / length, change.BeatsPerMinute));
    }

    private static Dictionary<double, double> PlayedSecondsPerTempo(Score score, List<Dictionary<double, double>> tempoSecondsOfBars)
    {
        var played = new Dictionary<double, double>();
        foreach (int index in PlayedBarOrder.Read(score))
        {
            double share = ShareOfFullBar(score.MasterBars[index]);
            foreach (var (tempo, seconds) in tempoSecondsOfBars[index])
            {
                played[tempo] = played.GetValueOrDefault(tempo) + seconds * share;
            }
        }

        return played;
    }

    private static double ShareOfFullBar(MasterBar bar)
    {
        if (!bar.IsAnacrusis)
        {
            return 1;
        }

        double fullTicks = bar.TimeSignatureNumerator * MeterGrid.QuarterTicks * QuartersPerWhole / bar.TimeSignatureDenominator;
        return bar.CalculateDuration() / fullTicks;
    }

    private static double Segment(double quarters, double tempo, Dictionary<double, double> secondsPerTempo)
    {
        if (quarters <= 0 || tempo <= 0)
        {
            return 0;
        }

        double seconds = quarters * SecondsPerMinute / tempo;
        secondsPerTempo[tempo] = secondsPerTempo.GetValueOrDefault(tempo) + seconds;
        return seconds;
    }
}

/// <summary>
/// The level formula (spec "Library"): level = sustained notes per second ÷ 2 + playing technique kinds ÷ 2,
/// rounded (halves up) and kept between 1 and 10. Sustained notes per second: for each pitched track, the notes
/// started per second in every bar that has notes (a chord counts once), and the speed that only the fastest 10% of
/// those bars go above; the busiest track counts. Drums are left out.
/// </summary>
public static class SongLevel
{
    private const double SustainedShare = 0.9;
    private const double NotesPerSecondPerPoint = 2;
    private const double TechniquesPerPoint = 2;

    public static int Rate(double notesPerSecond, int techniqueKinds)
    {
        double points = notesPerSecond / NotesPerSecondPerPoint + techniqueKinds / TechniquesPerPoint;
        int rounded = (int)Math.Round(points, MidpointRounding.AwayFromZero);
        return Math.Clamp(rounded, SongLevels.Lowest, SongLevels.Highest);
    }

    public static double NotesPerSecond(Score score, SongTiming timing)
    {
        double busiest = 0;
        foreach (var track in score.Tracks.Where(track => !track.IsPercussion))
        {
            var rates = new List<double>();
            for (int barIndex = 0; barIndex < score.MasterBars.Count; barIndex++)
            {
                int starts = NoteStarts(track, barIndex);
                double seconds = timing.BarSeconds[barIndex];
                if (starts > 0 && seconds > 0)
                {
                    rates.Add(starts / seconds);
                }
            }

            busiest = Math.Max(busiest, Sustained(rates));
        }

        return busiest;
    }

    /// <summary>Distinct times in the bar where a new note starts (tied-on notes are not new; a chord counts once).</summary>
    private static int NoteStarts(Track track, int barIndex)
    {
        var starts = new HashSet<double>();
        foreach (var staff in track.Staves.Where(staff => barIndex < staff.Bars.Count))
        {
            var beats = staff.Bars[barIndex].Voices.SelectMany(voice => voice.Beats);
            foreach (var beat in beats.Where(beat => !beat.IsRest && beat.Notes.Any(note => !note.IsTieDestination)))
            {
                starts.Add(beat.PlaybackStart);
            }
        }

        return starts.Count;
    }

    /// <summary>The value at the 90th percentile (nearest rank), or 0 for no bars.</summary>
    private static double Sustained(List<double> rates)
    {
        if (rates.Count == 0)
        {
            return 0;
        }

        rates.Sort();
        int rank = (int)Math.Ceiling(SustainedShare * rates.Count);
        return rates[rank - 1];
    }

    /// <summary>The playing techniques the pitched tracks use, in a fixed order.</summary>
    public static List<string> Techniques(Score score)
    {
        var found = new HashSet<string>();
        var beats = score.Tracks.Where(track => !track.IsPercussion).SelectMany(ScoreFacts.AllBeats);
        foreach (var beat in beats)
        {
            AddBeatTechniques(beat, found);
            foreach (var note in beat.Notes)
            {
                AddNoteTechniques(note, found);
            }
        }

        return TechniqueOrder.Where(found.Contains).ToList();
    }

    public static readonly string[] TechniqueOrder =
    [
        "Bends", "Slides", "Hammer-ons", "Tapping", "Harmonics", "Palm mute", "Vibrato", "Whammy bar",
        "Tremolo picking", "Trills", "Slap and pop",
    ];

    private static void AddBeatTechniques(Beat beat, HashSet<string> found)
    {
        if (beat.Tap) found.Add("Tapping");
        if (beat.Slap || beat.Pop) found.Add("Slap and pop");
        if (beat.HasWhammyBar) found.Add("Whammy bar");
        if (beat.IsTremolo) found.Add("Tremolo picking");
        if (beat.Vibrato != VibratoType.None) found.Add("Vibrato");
        if (beat.IsPalmMute) found.Add("Palm mute");
    }

    private static void AddNoteTechniques(Note note, HashSet<string> found)
    {
        if (note.HasBend) found.Add("Bends");
        if (note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None) found.Add("Slides");
        if (note.IsHammerPullOrigin) found.Add("Hammer-ons");
        if (note.IsHarmonic) found.Add("Harmonics");
        if (note.IsPalmMute) found.Add("Palm mute");
        if (note.Vibrato != VibratoType.None) found.Add("Vibrato");
        if (note.IsTrill) found.Add("Trills");
        if (note.HarmonicType == HarmonicType.Tap || note.IsLeftHandTapped) found.Add("Tapping");
    }
}

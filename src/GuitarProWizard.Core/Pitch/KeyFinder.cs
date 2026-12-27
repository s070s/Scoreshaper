using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// The key found from the notes. Candidates are the keys that hold the most note time, the best first (several when they tie or
/// almost tie). Key is set only when the result is certain: one best key. A tie or near tie is always listed and never guessed.
/// </summary>
public sealed class KeyResult
{
    public static readonly KeyResult NoNotes = new() { Candidates = [], Coverage = 0 };

    public required IReadOnlyList<MusicalKey> Candidates { get; init; }
    public MusicalKey? Key { get; init; }

    /// <summary>
    /// For a tie: the tied key that the file's own key signature names, when the file really has one (a signature of C
    /// counts as none, because MIDI files and many exports always say C). It only pre-selects the choice, it never settles it.
    /// </summary>
    public MusicalKey? FileSignatureKey { get; init; }

    /// <summary>
    /// For a tie: the tied key the notes centre on, which "Song key" takes when nothing else settles it. The key is still
    /// listed as tied everywhere else.
    /// </summary>
    public MusicalKey? LikeliestKey { get; init; }

    /// <summary>Share of the note time (0 to 1) that lies on the seven notes of the best key(s).</summary>
    public required double Coverage { get; init; }

    public bool HasNotes => Candidates.Count > 0;
    public bool IsUnclear => HasNotes && Key == null;

    /// <summary>"C/Am", or every tied key ("C/Am | G/Em"), or "" when the song has no pitched notes.</summary>
    public string Text => Key?.Text ?? string.Join(" | ", Candidates.Select(candidate => candidate.Text));

    public string CoverageText => HasNotes ? KeyFinder.PercentOf(Coverage) : "";

    private const string FitEnding = "equally or almost equally well";

    /// <summary>"fits C/Am, F/Dm and G/Em equally or almost equally well" for a tie, "fits all 12 keys …" when every key fits, else "".</summary>
    public string FitText
    {
        get
        {
            if (!IsUnclear)
            {
                return "";
            }

            if (Candidates.Count == KeyNames.KeyCount)
            {
                return $"fits all {KeyNames.KeyCount} keys {FitEnding}";
            }

            var names = Candidates.Select(candidate => candidate.Text).ToList();
            return $"fits {string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} {FitEnding}";
        }
    }
}

/// <summary>
/// Finds a song's key from the pitches it really plays (spec "Key"). Every pitched note adds its sounding time to its
/// pitch class; the key whose seven notes hold the most of that time wins. Key signatures do not decide the key: a tie
/// between keys stays a tie (the file's signature only pre-selects the choice) and the signature chooses the spelling of
/// the key it names.
/// Drum tracks and dead (muted) notes have no pitch and are left out.
/// </summary>
public static class KeyFinder
{
    // Shares are sums of note times, so "all of them" can come out a hair under 1.
    private const double ShareTolerance = 0.000000001;

    /// <summary>A share (0 to 1) as "98%"; "100%" only when it is all, so 99.5% is "99%".</summary>
    internal static string PercentOf(double share)
    {
        double percent = share >= 1 - ShareTolerance ? 100 : Math.Min(Math.Round(share * 100), 99);
        return $"{percent}%";
    }

    /// <summary>The track number that asks for the notes of every track.</summary>
    public const int AllTracks = -1;

    private const int NoSignature = 0;

    // A key this close behind the best one (a share of all note time) is as likely: one short note would decide between them.
    private const double NearTieShare = 0.005;

    // The relative minor starts 9 semitones above the major key's first note; a fifth is 7 semitones.
    private const int RelativeMinorTonic = 9;
    private const int SemitonesPerFifth = 7;

    public static KeyResult Find(Score score) => Find(score, null);

    /// <summary>The key of these bars alone (counted from 0, of every track); null is the whole song.</summary>
    public static KeyResult Find(Score score, IReadOnlySet<int>? onlyBars)
    {
        var countedBars = score.MasterBars.Where(masterBar => onlyBars is null || onlyBars.Contains((int)masterBar.Index)).ToList();
        long[] timePerPitchClass = PitchClassTime(score, AllTracks, bar => onlyBars is null || onlyBars.Contains(bar));
        long totalTime = timePerPitchClass.Sum();
        if (totalTime == 0)
        {
            return KeyResult.NoNotes;
        }

        long[] timeInKey = new long[KeyNames.KeyCount];
        for (int keyClass = 0; keyClass < KeyNames.KeyCount; keyClass++)
        {
            timeInKey[keyClass] = TimeInKey(timePerPitchClass, keyClass);
        }

        long best = timeInKey.Max();
        // A stable sort: keys with the same time stay in key order.
        var bestClasses = Enumerable.Range(0, KeyNames.KeyCount)
            .Where(keyClass => best - timeInKey[keyClass] < totalTime * NearTieShare)
            .OrderByDescending(keyClass => timeInKey[keyClass])
            .ToList();
        int fileSignature = MainSignature(countedBars);
        var candidates = bestClasses.Select(keyClass => SpelledKey(keyClass, fileSignature)).ToList();
        return new KeyResult
        {
            Candidates = candidates,
            Key = candidates.Count == 1 ? candidates[0] : null,
            FileSignatureKey = candidates.Count == 1 ? null : SignatureKey(candidates, fileSignature),
            LikeliestKey = Likeliest(candidates, timePerPitchClass),
            Coverage = best / (double)totalTime,
        };
    }

    /// <summary>
    /// The tied key with the most time on its first note and on the first note of its relative minor; then the one in the
    /// middle of the tied keys on the circle of fifths; then, of two neighbours, the one a fifth lower; else the first.
    /// </summary>
    private static MusicalKey Likeliest(List<MusicalKey> candidates, long[] timePerPitchClass)
    {
        long TonicTime(MusicalKey key) =>
            timePerPitchClass[key.Class] + timePerPitchClass[KeyNames.Modulo(key.Class + RelativeMinorTonic, MusicLimits.SemitonesPerOctave)];
        int DistanceToTheOthers(MusicalKey key) => candidates.Sum(other => SquaredFifths(key.Class, other.Class));

        long mostTime = candidates.Max(TonicTime);
        var centred = candidates.Where(key => TonicTime(key) == mostTime).ToList();
        int nearest = centred.Min(DistanceToTheOthers);
        var middle = centred.Where(key => DistanceToTheOthers(key) == nearest).ToList();

        bool Has(int fifths) => middle.Any(key => FifthsPlace(key.Class) == KeyNames.Modulo(fifths, MusicLimits.SemitonesPerOctave));
        var lower = middle.Where(key => Has(FifthsPlace(key.Class) + 1) && !Has(FifthsPlace(key.Class) - 1)).ToList();
        return lower.Count > 0 ? lower[0] : middle[0];
    }

    /// <summary>The key's place on the circle of fifths: C is 0, G is 1, F is 11.</summary>
    private static int FifthsPlace(int keyClass) => KeyNames.Modulo(keyClass * SemitonesPerFifth, MusicLimits.SemitonesPerOctave);

    private static int SquaredFifths(int first, int second)
    {
        int around = KeyNames.Modulo(FifthsPlace(first) - FifthsPlace(second), MusicLimits.SemitonesPerOctave);
        int fifths = Math.Min(around, MusicLimits.SemitonesPerOctave - around);
        return fifths * fifths;
    }

    /// <summary>The tied key the file's key signature names; null when the file has no real signature (C) or it names none of them.</summary>
    private static MusicalKey? SignatureKey(List<MusicalKey> candidates, int fileSignature)
    {
        if (fileSignature == NoSignature)
        {
            return null;
        }

        var named = candidates.Where(candidate => candidate.Signature == fileSignature).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>
    /// The key line of a printed sheet ("Key D/Bm"), or "" for a tie. A key found from the notes that the file's own
    /// signature does not name is marked, so the sheet never contradicts the file silently.
    /// </summary>
    public static string SheetKeyText(MusicalKey? key, int fileSignature)
    {
        if (key is not MusicalKey found)
        {
            return "";
        }

        bool signatureNamesIt = KeyNames.ClassOfSignature(fileSignature) == found.Class;
        return signatureNamesIt ? $"Key {found.Text}" : $"Key {found.Text} (found from the notes)";
    }

    /// <summary>The file's spelling when its key signature names this key (Gb/Ebm stays Gb/Ebm), else the usual one.</summary>
    public static MusicalKey SpelledKey(int keyClass, int fileSignature)
    {
        bool fileNamesThisKey = KeyNames.ClassOfSignature(fileSignature) == keyClass;
        return fileNamesThisKey ? new MusicalKey(keyClass, fileSignature) : KeyNames.UsualKey(keyClass);
    }

    private static long TimeInKey(long[] timePerPitchClass, int keyClass)
    {
        long time = 0;
        for (int pitchClass = 0; pitchClass < MusicLimits.SemitonesPerOctave; pitchClass++)
        {
            if (KeyNames.Contains(keyClass, pitchClass))
            {
                time += timePerPitchClass[pitchClass];
            }
        }

        return time;
    }

    /// <summary>Sounding time per pitch class, in alphaTab ticks.</summary>
    public static long[] PitchClassTime(Score score) => PitchClassTime(score, AllTracks, 0, int.MaxValue);

    /// <summary>
    /// Sounding time per pitch class of the bars <paramref name="firstBar"/> to <paramref name="lastBar"/> (counted from 0, both included), of one track
    /// or of every track (<see cref="AllTracks"/>). The piano roll's key guess looks at its own track and at the bars it was asked about.
    /// </summary>
    public static long[] PitchClassTime(Score score, int trackIndex, int firstBar, int lastBar) =>
        PitchClassTime(score, trackIndex, bar => bar >= firstBar && bar <= lastBar);

    private static long[] PitchClassTime(Score score, int trackIndex, Func<int, bool> isCounted)
    {
        var time = new long[MusicLimits.SemitonesPerOctave];
        var tracks = score.Tracks.Where(track => !track.IsPercussion && (trackIndex == AllTracks || track.Index == trackIndex));
        foreach (var track in tracks)
        {
            // A bar with the percent sign holds no notes of its own: what is heard there counts.
            var beats = track.Staves.SelectMany(staff => staff.Bars)
                .Where(bar => isCounted((int)bar.Index))
                .SelectMany(bar => Building.SimileWriter.PlayedBar(bar).Voices)
                .SelectMany(voice => voice.Beats)
                .Where(beat => !beat.IsRest);
            foreach (var beat in beats)
            {
                AddBeat(beat, time);
            }
        }

        return time;
    }


    private static void AddBeat(Beat beat, long[] time)
    {
        long duration = (long)beat.PlaybackDuration;
        foreach (var note in beat.Notes)
        {
            if (note.IsDead || note.IsPercussion)
            {
                continue;
            }

            // A tied note sounds at its tie's first note.
            int pitchClass = KeyNames.Modulo((int)MusicReader.TieStart(note).RealValue, MusicLimits.SemitonesPerOctave);
            time[pitchClass] += duration;
        }
    }

    /// <summary>The key signature that most bars use (the first one wins a tie).</summary>
    public static int MainSignature(Score score) => MainSignature([.. score.MasterBars]);

    /// <summary>The key signature that most of these bars use (the first one wins a tie).</summary>
    public static int MainSignature(List<MasterBar> masterBars)
    {
        var barsPerSignature = new Dictionary<int, int>();
        int firstSignature = masterBars.Count > 0 ? (int)masterBars[0].KeySignature : 0;
        foreach (var masterBar in masterBars)
        {
            int signature = (int)masterBar.KeySignature;
            barsPerSignature[signature] = barsPerSignature.GetValueOrDefault(signature) + 1;
        }

        if (barsPerSignature.Count == 0)
        {
            return 0;
        }

        int most = barsPerSignature.Values.Max();
        return barsPerSignature[firstSignature] == most
            ? firstSignature
            : barsPerSignature.First(pair => pair.Value == most).Key;
    }
}

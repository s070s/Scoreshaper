using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// The key found from the notes. Candidates are the keys that hold the most note time (several when they tie).
/// Key is set when the result is certain: one best key, or a tie that the file's own key signature settles.
/// </summary>
public sealed class KeyResult
{
    public static readonly KeyResult NoNotes = new() { Candidates = [], Coverage = 0 };

    public required IReadOnlyList<MusicalKey> Candidates { get; init; }
    public MusicalKey? Key { get; init; }

    /// <summary>Share of the note time (0 to 1) that lies on the seven notes of the best key(s).</summary>
    public required double Coverage { get; init; }

    public bool HasNotes => Candidates.Count > 0;
    public bool IsUnclear => HasNotes && Key == null;

    /// <summary>"C/Am", or every tied key ("C/Am | G/Em"), or "" when the song has no pitched notes.</summary>
    public string Text => Key?.Text ?? string.Join(" | ", Candidates.Select(candidate => candidate.Text));

    public string CoverageText => HasNotes ? $"{Math.Round(Coverage * 100)}%" : "";
}

/// <summary>
/// Finds a song's key from the pitches it really plays (spec "Key"). Every pitched note adds its sounding time to its
/// pitch class; the key whose seven notes hold the most of that time wins. Key signatures do not decide the key: the
/// file's signature only breaks an exact tie between keys and chooses the spelling of the key it names.
/// Drum tracks and dead (muted) notes have no pitch and are left out.
/// </summary>
public static class KeyFinder
{
    public static KeyResult Find(Score score)
    {
        long[] timePerPitchClass = PitchClassTime(score);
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
        var bestClasses = Enumerable.Range(0, KeyNames.KeyCount).Where(keyClass => timeInKey[keyClass] == best).ToList();
        int fileSignature = MainSignature(score);
        var candidates = bestClasses.Select(keyClass => SpelledKey(keyClass, fileSignature)).ToList();
        return new KeyResult
        {
            Candidates = candidates,
            Key = ChooseKey(candidates, fileSignature),
            Coverage = best / (double)totalTime,
        };
    }

    /// <summary>One best key is certain; in a tie, the file's own key signature settles it when it names one of the tied keys.</summary>
    private static MusicalKey? ChooseKey(List<MusicalKey> candidates, int fileSignature)
    {
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        var signed = candidates.Where(candidate => candidate.Signature == fileSignature).ToList();
        return signed.Count == 1 ? signed[0] : null;
    }

    /// <summary>The file's spelling when its key signature names this key (Gb/Ebm stays Gb/Ebm), else the usual one.</summary>
    private static MusicalKey SpelledKey(int keyClass, int fileSignature)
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
    public static long[] PitchClassTime(Score score)
    {
        var time = new long[MusicLimits.SemitonesPerOctave];
        foreach (var track in score.Tracks.Where(track => !track.IsPercussion))
        {
            foreach (var beat in Building.ScoreFacts.AllBeats(track).Where(beat => !beat.IsRest))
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
    public static int MainSignature(Score score)
    {
        var barsPerSignature = new Dictionary<int, int>();
        int firstSignature = score.MasterBars.Count > 0 ? (int)score.MasterBars[0].KeySignature : 0;
        foreach (var masterBar in score.MasterBars)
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

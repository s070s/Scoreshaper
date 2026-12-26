using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>One key the notes could be in (FR-I04, FR-I05): its first note (pitch class 0-11), whether it is minor, how sure the guess is (0 to 1) and its name ("A minor").</summary>
public sealed record RollKeyGuess(int Root, bool IsMinor, double Sureness, string Name)
{
    /// <summary>"82%".</summary>
    public string SurenessText => $"{Math.Round(Sureness * 100)}%";

    /// <summary>The line of the key list: "A minor (82%)".</summary>
    public string Label => $"{Name} ({SurenessText})";

    /// <summary>The scale the roll lights up for this key: the major scale, or the natural minor scale.</summary>
    public RollScale Scale => IsMinor ? RollScale.NaturalMinorOn(Root) : RollScale.MajorOn(Root);
}

/// <summary>
/// Guesses the key of the notes (FR-I04 to FR-I06). It reuses <see cref="KeyFinder"/>'s sounding time per pitch class: a key's fit is the share of the time that lies
/// on its seven notes. The first note is a small extra for keys that fit almost equally: a key whose first note is hardly played counts a little less,
/// which tells a major key from its relative minor (they share the seven notes).
/// A key is found by its pitch classes, so F# major and Gb major are one key; the song's own key signature only chooses the spelling of its name (FR-I06).
/// </summary>
public static class RollKeyGuesser
{
    public const int MostGuesses = 3;

    /// <summary>A song written from nothing is guessed only when its notes have this many different pitch classes: one note says nothing about the key.</summary>
    public const int LeastPitchClassesForNewSong = 5;

    /// <summary>A minor key shares its seven notes with the major key 3 semitones above its first note (A minor and C major).</summary>
    private const int RelativeMajorAboveMinor = 3;

    // The first note is a small extra for keys that fit almost equally: it takes off at most 5 of 100.
    private const double LeastFitShare = 0.95;
    private const double FullFirstNoteShare = 0.4;

    /// <summary>
    /// The likeliest keys of the track's notes in the bars <paramref name="firstBar"/> to <paramref name="lastBar"/> (counted from 0, both included), the likeliest first,
    /// at most <see cref="MostGuesses"/>; none when the bars have no pitched notes.
    /// </summary>
    public static IReadOnlyList<RollKeyGuess> TopKeys(Score score, int trackIndex, int firstBar, int lastBar)
    {
        long[] timePerPitchClass = KeyFinder.PitchClassTime(score, trackIndex, firstBar, lastBar);
        long totalTime = timePerPitchClass.Sum();
        if (totalTime == 0)
        {
            return [];
        }

        long[] songTimePerPitchClass = KeyFinder.PitchClassTime(score);
        int fileSignature = KeyFinder.MainSignature(score);
        var guesses = new List<(RollKeyGuess Guess, double Coverage)>();
        for (int root = 0; root < KeyNames.KeyCount; root++)
        {
            guesses.Add(GuessFor(timePerPitchClass, totalTime, root, false, fileSignature));
            guesses.Add(GuessFor(timePerPitchClass, totalTime, root, true, fileSignature));
        }

        return [.. guesses
            .OrderByDescending(entry => entry.Guess.Sureness)
            .ThenByDescending(entry => entry.Coverage)
            .ThenByDescending(entry => TimeInKey(songTimePerPitchClass, entry.Guess))
            .ThenBy(entry => entry.Guess.IsMinor)
            .ThenBy(entry => entry.Guess.Root)
            .Take(MostGuesses)
            .Select(entry => entry.Guess)];
    }

    /// <summary>The likeliest key of the whole track, or null when it has no pitched notes (the first guess of FR-I04).</summary>
    public static RollKeyGuess? Best(Score score, int trackIndex)
    {
        var keys = TopKeys(score, trackIndex, 0, int.MaxValue);
        return keys.Count == 0 ? null : keys[0];
    }

    /// <summary>
    /// The guess that lights the scale of a song on its own: <see cref="Best"/>, except that a song which had no notes when the roll first read it
    /// (<paramref name="beganEmpty"/>) gives null until its notes have <see cref="LeastPitchClassesForNewSong"/> different pitch classes.
    /// </summary>
    public static RollKeyGuess? FirstGuess(Score score, int trackIndex, bool beganEmpty)
    {
        if (beganEmpty && KeyFinder.PitchClassTime(score, trackIndex, 0, int.MaxValue).Count(time => time > 0) < LeastPitchClassesForNewSong)
        {
            return null;
        }

        return Best(score, trackIndex);
    }

    private static (RollKeyGuess Guess, double Coverage) GuessFor(long[] timePerPitchClass, long totalTime, int root, bool isMinor, int fileSignature)
    {
        int majorClass = MajorClassOf(root, isMinor);
        long timeInKey = TimeOnNotesOf(timePerPitchClass, majorClass);
        double coverage = timeInKey / (double)totalTime;
        double firstNoteShare = timePerPitchClass[root] / (double)totalTime;
        double firstNoteWeight = Math.Min(1, firstNoteShare / FullFirstNoteShare);
        double sureness = coverage * (LeastFitShare + ((1 - LeastFitShare) * firstNoteWeight));
        return (new RollKeyGuess(root, isMinor, sureness, NameOf(majorClass, isMinor, fileSignature)), coverage);
    }

    private static int MajorClassOf(int root, bool isMinor) => isMinor ? KeyNames.Modulo(root + RelativeMajorAboveMinor, KeyNames.KeyCount) : root;

    private static long TimeInKey(long[] timePerPitchClass, RollKeyGuess guess) => TimeOnNotesOf(timePerPitchClass, MajorClassOf(guess.Root, guess.IsMinor));

    private static long TimeOnNotesOf(long[] timePerPitchClass, int majorClass) =>
        Enumerable.Range(0, KeyNames.KeyCount).Where(pitchClass => KeyNames.Contains(majorClass, pitchClass)).Sum(pitchClass => timePerPitchClass[pitchClass]);

    private static string NameOf(int majorClass, bool isMinor, int fileSignature)
    {
        var key = KeyFinder.SpelledKey(majorClass, fileSignature);
        if (!isMinor)
        {
            return KeyNames.MajorName(key.Signature) + " major";
        }

        string minorName = KeyNames.MinorName(key.Signature);
        return minorName[..^1] + " minor";
    }
}

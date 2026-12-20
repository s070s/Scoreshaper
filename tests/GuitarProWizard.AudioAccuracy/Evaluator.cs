namespace GuitarProWizard.AudioAccuracy;

/// <summary>One note or drum hit for scoring: a MIDI pitch (a General MIDI drum number for a hit) and its start in seconds.</summary>
/// <param name="IsSure">Only the cross-check marks notes unsure; every other method's notes stay sure.</param>
public sealed record ScoredNote(int Pitch, double StartSeconds, bool IsDrum, bool IsSure = true);

/// <summary>
/// How well one list of found notes matches the right ones. Precision and recall are percentages (0 to 100).
/// </summary>
public sealed record NoteScore(int Right, int Found, int Matched, double Precision, double Recall);

/// <summary>Tempo right or wrong, and whether it is the half or double of the right tempo (a common mistake).</summary>
public sealed record TempoScore(double Found, bool IsRight, bool IsHalfOrDouble);

/// <summary>
/// The cross-check numbers (percentages): how many sure notes are right, how many found notes stay unsure, and how many
/// of the right notes a sure note covers.
/// </summary>
public sealed record CrossScore(int Found, int Sure, double SurePrecision, double UnsureShare, double RightCoveredBySure);

/// <summary>
/// The scores of one transcription. Each part is null when the method gave nothing for it. The gate adds the scores of Basic Pitch
/// on the whole audio, with and without the overtone filter, and compares the cross-check with the stage 2 baseline too.
/// </summary>
public sealed record Evaluation(
    NoteScore? Pitched,
    NoteScore? Drums,
    TempoScore? Tempo,
    CrossScore? Cross = null,
    NoteScore? BasicPitchWhole = null,
    NoteScore? BasicPitchRaw = null,
    CrossScore? CrossStage2 = null);

/// <summary>What a method found: its notes, its tempo (0 = none), and which kinds of notes it was asked for.</summary>
public sealed record Prediction(IReadOnlyList<ScoredNote> Notes, double Bpm, bool ExpectPitched, bool ExpectDrums, bool ExpectCrossCheck = false);

/// <summary>
/// Scores found notes against the right answers of the generated test set. This is a port of the research's
/// evaluate.mjs (AUDIO-RESEARCH section 5), so the numbers stay comparable with the research numbers.
/// </summary>
public static class Evaluator
{
    /// <summary>A found note is right when it starts within this many seconds of a right note.</summary>
    public const double OnsetToleranceSeconds = 0.05;

    /// <summary>A tempo is right when it is within this share of the right tempo (4 %).</summary>
    public const double TempoTolerance = 0.04;

    private const double PercentFactor = 100;

    // General MIDI drum pitches of each piece; a hit is right when the piece and the time match.
    private static readonly (string Piece, int[] Pitches)[] DrumPieces =
    [
        ("kick", [35, 36]),
        ("snare", [37, 38, 39, 40]),
        ("hihat", [42, 44, 46]),
        ("tom", [41, 43, 45, 47, 48, 50]),
        ("cymbal", [49, 51, 52, 53, 55, 57, 59]),
    ];

    private const string OtherPiece = "other";

    public static string DrumPiece(int pitch)
    {
        foreach ((string piece, int[] pitches) in DrumPieces)
        {
            if (pitches.Contains(pitch))
            {
                return piece;
            }
        }

        return OtherPiece;
    }

    public static Evaluation Evaluate(IReadOnlyList<ScoredNote> truthNotes, double truthBpm, Prediction prediction)
    {
        var foundPitched = prediction.Notes.Where(note => !note.IsDrum).ToList();
        var foundDrums = prediction.Notes.Where(note => note.IsDrum).ToList();

        NoteScore? pitched = foundPitched.Count > 0 || prediction.ExpectPitched
            ? Score(truthNotes.Where(note => !note.IsDrum).ToList(), foundPitched, (right, found) => right.Pitch == found.Pitch)
            : null;
        NoteScore? drums = foundDrums.Count > 0 || prediction.ExpectDrums
            ? Score(truthNotes.Where(note => note.IsDrum).ToList(), foundDrums, (right, found) => DrumPiece(right.Pitch) == DrumPiece(found.Pitch))
            : null;
        TempoScore? tempo = prediction.Bpm > 0 ? ScoreTempo(truthBpm, prediction.Bpm) : null;

        CrossScore? cross = prediction.ExpectCrossCheck ? ScoreCrossCheck(truthNotes.Where(note => !note.IsDrum).ToList(), foundPitched) : null;

        return new Evaluation(pitched, drums, tempo, cross);
    }

    private static CrossScore ScoreCrossCheck(List<ScoredNote> rightNotes, List<ScoredNote> foundNotes)
    {
        List<ScoredNote> sureNotes = foundNotes.Where(note => note.IsSure).ToList();
        int sureRight = CountMatches(rightNotes, sureNotes, (right, found) => right.Pitch == found.Pitch);
        double surePrecision = sureNotes.Count == 0 ? 0 : PercentFactor * sureRight / sureNotes.Count;
        double unsureShare = foundNotes.Count == 0 ? 0 : PercentFactor * (foundNotes.Count - sureNotes.Count) / foundNotes.Count;
        double covered = rightNotes.Count == 0 ? 0 : PercentFactor * sureRight / rightNotes.Count;
        return new CrossScore(foundNotes.Count, sureNotes.Count, surePrecision, unsureShare, covered);
    }

    /// <summary>
    /// Counts the found notes that match a right note one to one: the same sound, a start within the tolerance,
    /// the closest starts first, each right note and each found note used once.
    /// </summary>
    public static int CountMatches(IReadOnlyList<ScoredNote> rightNotes, IReadOnlyList<ScoredNote> foundNotes, Func<ScoredNote, ScoredNote, bool> isSameSound)
    {
        var candidates = new List<(int FoundIndex, int RightIndex, double Distance)>();
        for (int foundIndex = 0; foundIndex < foundNotes.Count; foundIndex++)
        {
            for (int rightIndex = 0; rightIndex < rightNotes.Count; rightIndex++)
            {
                double distance = Math.Abs(foundNotes[foundIndex].StartSeconds - rightNotes[rightIndex].StartSeconds);
                if (distance <= OnsetToleranceSeconds && isSameSound(rightNotes[rightIndex], foundNotes[foundIndex]))
                {
                    candidates.Add((foundIndex, rightIndex, distance));
                }
            }
        }

        var usedFound = new HashSet<int>();
        var usedRight = new HashSet<int>();
        // OrderBy keeps the order of equal distances, like the research's stable sort.
        foreach (var candidate in candidates.OrderBy(candidate => candidate.Distance))
        {
            if (usedFound.Contains(candidate.FoundIndex) || usedRight.Contains(candidate.RightIndex))
            {
                continue;
            }

            usedFound.Add(candidate.FoundIndex);
            usedRight.Add(candidate.RightIndex);
        }

        return usedFound.Count;
    }

    private static NoteScore Score(List<ScoredNote> rightNotes, List<ScoredNote> foundNotes, Func<ScoredNote, ScoredNote, bool> isSameSound)
    {
        int matched = CountMatches(rightNotes, foundNotes, isSameSound);
        double precision = foundNotes.Count == 0 ? 0 : PercentFactor * matched / foundNotes.Count;
        double recall = rightNotes.Count == 0 ? 0 : PercentFactor * matched / rightNotes.Count;
        return new NoteScore(rightNotes.Count, foundNotes.Count, matched, precision, recall);
    }

    private static TempoScore ScoreTempo(double truthBpm, double foundBpm)
    {
        bool IsClose(double expected) => Math.Abs(foundBpm - expected) / expected <= TempoTolerance;
        return new TempoScore(foundBpm, IsClose(truthBpm), IsClose(truthBpm / 2) || IsClose(truthBpm * 2));
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>Which way a note outside the scale moves to reach a scale note.</summary>
public enum OutsideDirection
{
    Up,
    Down,
}

/// <summary>A scale on a root note (pitch class 0-11, 0 = C), as a dialog offers it.</summary>
public readonly record struct ScaleChoice(Scale Scale, int Root);

/// <summary>
/// The scale of "Song key" at each bar, worked out once for each different key signature and type (working it out looks through the whole song).
/// </summary>
internal sealed class SongScales(Score score)
{
    private readonly Dictionary<(int Signature, KeySignatureType Type), ScaleChoice> read = [];

    /// <summary>The scale at the bar (counted from 0, clamped into the song).</summary>
    public ScaleChoice At(int bar)
    {
        if (score.MasterBars.Count == 0)
        {
            return DiatonicStep.SongScaleOf(score);
        }

        int inside = Math.Clamp(bar, 0, score.MasterBars.Count - 1);
        var masterBar = score.MasterBars[inside];
        var written = ((int)masterBar.KeySignature, masterBar.KeySignatureType);
        if (!read.TryGetValue(written, out var scale))
        {
            scale = DiatonicStep.SongScaleOf(score, [inside]);
            read[written] = scale;
        }

        return scale;
    }

    /// <summary>Works out every scale of the song now, so that a later look reads nothing.</summary>
    public void ReadAll()
    {
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            _ = At(bar);
        }
    }
}

/// <summary>
/// Moves MIDI pitches along the notes of a scale (a diatonic step is one scale note up or down, so its size in semitones
/// differs from note to note). The results are plain numbers: keeping them inside 0-127 and playable is the caller's job.
/// </summary>
public static class DiatonicStep
{
    private const int MajorScaleIndex = 0;
    internal const string NaturalMinorName = "Natural Minor";
    /// <summary>A minor key starts on the sixth note of its relative major: 9 semitones above its root.</summary>
    private const int MinorAboveRelativeMajor = 9;

    /// <summary>
    /// The pitch moved by the given number of scale notes (positive = up, negative = down, 0 = stay). A pitch outside
    /// the scale first moves to the nearest scale note in the stated direction, then the steps are counted from there:
    /// C# in C major, Up, +1 gives E (C# to D, then one step); C#, Down, +1 gives D (C# to C, then one step).
    /// </summary>
    public static int Step(int pitch, ScaleChoice choice, int steps, OutsideDirection outside)
    {
        int result = Snap(pitch, choice, outside);
        int direction = Math.Sign(steps); // a step count of 0 runs no loop
        for (int remaining = Math.Abs(steps); remaining > 0; remaining--)
        {
            result = NextScaleNote(result, choice, direction);
        }

        return result;
    }

    /// <summary>The pitch itself when it is a scale note, else the nearest scale note above (Up) or below (Down).</summary>
    public static int Snap(int pitch, ScaleChoice choice, OutsideDirection outside)
    {
        if (choice.Scale.Contains(choice.Root, pitch))
        {
            return pitch;
        }

        return NextScaleNote(pitch, choice, outside == OutsideDirection.Up ? 1 : -1);
    }

    /// <summary>
    /// What a tool pre-selects: the major scale of the song's key (C/Am gives C major, the major key first). A tie
    /// between keys pre-selects the key the file's signature names, else the one the notes centre on; a song without notes gives
    /// C major. It only fills the dialog: the user's own choice always wins.
    /// </summary>
    public static ScaleChoice DefaultFor(KeyResult found)
    {
        MusicalKey? key = found.Key ?? found.FileSignatureKey ?? found.LikeliestKey;
        return new ScaleChoice(ScaleTable.All[MajorScaleIndex], key?.Class ?? 0);
    }

    /// <summary>
    /// The song's key as "Song key" means it: the key the notes suggest (a tie: the one the file's signature names, else the one the notes centre on). A song
    /// with no sounding note has the key its first bar is written in, which is what the New song window chose.
    /// </summary>
    internal static MusicalKey KeyOfSong(Score score, IReadOnlyCollection<int>? touchedBars = null)
    {
        var written = WrittenKeyOf(score, touchedBars);
        var found = KeyFinder.Find(score, BarsWithTheSignaturesOf(score, touchedBars));
        if (!found.HasNotes)
        {
            return written.Key;
        }

        return found.Key ?? found.FileSignatureKey ?? WrittenMinorKey(written, found) ?? found.LikeliestKey ?? default;
    }

    /// <summary>The key written in the first of the touched bars; with none, in the first bar of the song.</summary>
    private static KeyPick WrittenKeyOf(Score score, IReadOnlyCollection<int>? touchedBars) =>
        touchedBars is { Count: > 0 } ? SongKey.OfBar(score, touchedBars.Min()) : SongKey.Of(score);

    /// <summary>
    /// The bars whose notes make the key of a passage: every bar of the song with a key signature that one of the touched bars has, so a short passage is helped
    /// by the other passages in its key. Null (the whole song) when no bar is touched.
    /// </summary>
    private static HashSet<int>? BarsWithTheSignaturesOf(Score score, IReadOnlyCollection<int>? touchedBars)
    {
        if (touchedBars is not { Count: > 0 })
        {
            return null;
        }

        var signatures = touchedBars.Where(bar => bar < score.MasterBars.Count).Select(bar => (int)score.MasterBars[bar].KeySignature).ToHashSet();
        return [.. score.MasterBars.Where(masterBar => signatures.Contains((int)masterBar.KeySignature)).Select(masterBar => (int)masterBar.Index)];
    }

    /// <summary>
    /// A plain signature of C counts as none, but one marked minor was chosen on purpose, so it names A minor. Null when the
    /// first bar is not written in minor or its key is not among the tied ones.
    /// </summary>
    private static MusicalKey? WrittenMinorKey(KeyPick written, KeyResult found)
    {
        if (!written.IsMinor)
        {
            return null;
        }

        return found.Candidates.Cast<MusicalKey?>().FirstOrDefault(candidate => candidate!.Value.Class == written.Key.Class);
    }

    /// <summary>
    /// The root "Song key" stands for: the first note of the key the notes suggest, or of its relative minor when the song's
    /// first bar is written as that minor key (A for a song in A minor, so Natural Minor on "Song key" is A natural minor).
    /// </summary>
    public static int SongRoot(Score score, IReadOnlyCollection<int>? touchedBars = null)
    {
        int majorRoot = KeyOfSong(score, touchedBars).Class;
        var written = WrittenKeyOf(score, touchedBars);
        bool isMinorSong = written.IsMinor && written.Key.Class == majorRoot;
        return isMinorSong ? KeyNames.Modulo(majorRoot + MinorAboveRelativeMajor, MusicLimits.SemitonesPerOctave) : majorRoot;
    }

    /// <summary>The scale of the song's key: major, or natural minor for a song written in the minor key (see <see cref="SongRoot"/>).</summary>
    public static ScaleChoice SongScaleOf(Score score, IReadOnlyCollection<int>? touchedBars = null)
    {
        var major = new ScaleChoice(ScaleTable.All[MajorScaleIndex], KeyOfSong(score, touchedBars).Class);
        int root = SongRoot(score, touchedBars);
        return root == major.Root ? major : new ScaleChoice(ScaleTable.Find(NaturalMinorName) ?? major.Scale, root);
    }

    /// <summary>The closest scale note above (direction 1) or below (direction -1) the pitch.</summary>
    private static int NextScaleNote(int pitch, ScaleChoice choice, int direction)
    {
        // Any scale with a note repeats every octave, so the next scale note is at most 12 semitones away.
        for (int moved = 1; moved <= MusicLimits.SemitonesPerOctave; moved++)
        {
            int candidate = pitch + (direction * moved);
            if (choice.Scale.Contains(choice.Root, candidate))
            {
                return candidate;
            }
        }

        throw new ArgumentException("The scale has no notes.", nameof(choice));
    }
}

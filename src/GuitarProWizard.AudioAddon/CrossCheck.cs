using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Compares the notes of the main finder (pYIN for single notes, Basic Pitch for chords) with the notes of the other ways: the
/// spectrum method, and for single notes also Basic Pitch. A main note that every other way also finds is sure (for single notes all
/// three ways agree); every other note is unsure and keeps what the other ways heard near it. A note after a bend or slide is always unsure.
/// "Two of three" was measured first and was not good enough: pYIN and Basic Pitch make the same mistakes on bends and distorted
/// notes, so a note they both found was sure but wrong (sure notes right: bends-slides 84 %, distorted 94.5 %, fast run 97 %).
/// A single note that all three ways agree on takes the start time of Basic Pitch's note: the agreement allows a start up to 50 ms
/// from each way, and pYIN's start can lie just outside the 50 ms the scoring allows from the real start, while Basic Pitch's start
/// is the model's own onset (fast run: two right notes counted wrong for that, 95.6 % sure right instead of 100 %).
/// Below the guitar's low E the model's starts scatter (28 ms early to 60 ms late on the bass line), so such a note starts in the middle of the two.
/// </summary>
public static class CrossCheck
{
    /// <summary>The spectrum note must start within this many seconds of the pYIN note (the same 50 ms as the scoring).</summary>
    public const double StartToleranceSeconds = 0.05;

    /// <summary>
    /// An unsure note takes the pitch of the closest spectrum note that starts within this many seconds of it: two
    /// tolerances, so a note that both ways started a little apart still counts, and less than a 16th note at 140 BPM (107 ms).
    /// </summary>
    public const double HeardAsWindowSeconds = 0.1;

    // Two times this close together are the same frame of the sound.
    private const double SameSeconds = 1e-9;

    /// <summary>
    /// The main finder's notes, each marked sure or unsure; the notes come back in the same order. With one more way
    /// (<paramref name="thirdNotes"/>) a note is sure only when it agrees with the spectrum method and with that way.
    /// </summary>
    public static IReadOnlyList<FoundNote> Mark(IReadOnlyList<FoundNote> mainNotes, IReadOnlyList<FoundNote> spectrumNotes, IReadOnlyList<FoundNote>? thirdNotes = null)
    {
        IReadOnlyList<FoundNote>[] otherWays = thirdNotes == null ? [spectrumNotes] : [spectrumNotes, thirdNotes];
        Dictionary<int, int>[] agreements = otherWays.Select(way => FindAgreedNotes(mainNotes, way)).ToArray();
        HashSet<int>[] usedIndexes = agreements.Select(agreement => agreement.Values.ToHashSet()).ToArray();

        var marked = new List<FoundNote>();
        for (int index = 0; index < mainNotes.Count; index++)
        {
            FoundNote note = mainNotes[index];
            bool agreed = agreements.All(agreement => agreement.ContainsKey(index));
            if (agreed && !note.AfterBend)
            {
                double start = thirdNotes == null ? note.StartSeconds : AgreedStart(note, thirdNotes[agreements[^1][index]]);
                bool isTouchingTheNoteBefore = thirdNotes != null && index > 0 && Math.Abs(mainNotes[index - 1].EndSeconds - note.StartSeconds) <= SameSeconds;
                if (isTouchingTheNoteBefore)
                {
                    // A single line has no overlap and no new gap: the note before ends where this one now starts.
                    marked[^1] = marked[^1] with { EndSeconds = Math.Max(start, marked[^1].StartSeconds) };
                }

                marked.Add(note with { Sure = true, HeardAsPitch = note.Pitch, StartSeconds = start, EndSeconds = Math.Max(note.EndSeconds, start) });
                continue;
            }

            int heardAs = HeardAs(note, otherWays, usedIndexes, agreed);
            marked.Add(note with { Sure = false, HeardAsPitch = heardAs });
        }

        return marked;
    }

    private static double AgreedStart(FoundNote mainNote, FoundNote basicPitchNote) =>
        mainNote.Pitch < PitchRanges.GuitarLowestMidi
            ? (mainNote.StartSeconds + basicPitchNote.StartSeconds) / 2
            : basicPitchNote.StartSeconds;

    // One to one: the same pitch, a start within the tolerance, the closest starts first (like the scoring's matching).
    // Gives, for each main note that has one, the index of the note of the other way that agrees with it.
    private static Dictionary<int, int> FindAgreedNotes(IReadOnlyList<FoundNote> mainNotes, IReadOnlyList<FoundNote> otherNotes)
    {
        var candidates = new List<(int MainIndex, int OtherIndex, double Distance)>();
        for (int mainIndex = 0; mainIndex < mainNotes.Count; mainIndex++)
        {
            for (int otherIndex = 0; otherIndex < otherNotes.Count; otherIndex++)
            {
                double distance = Math.Abs(mainNotes[mainIndex].StartSeconds - otherNotes[otherIndex].StartSeconds);
                if (distance <= StartToleranceSeconds && mainNotes[mainIndex].Pitch == otherNotes[otherIndex].Pitch)
                {
                    candidates.Add((mainIndex, otherIndex, distance));
                }
            }
        }

        var agreed = new Dictionary<int, int>();
        var usedOtherIndexes = new HashSet<int>();
        // OrderBy keeps the order of equal distances.
        foreach (var candidate in candidates.OrderBy(candidate => candidate.Distance))
        {
            if (agreed.ContainsKey(candidate.MainIndex) || usedOtherIndexes.Contains(candidate.OtherIndex))
            {
                continue;
            }

            agreed.Add(candidate.MainIndex, candidate.OtherIndex);
            usedOtherIndexes.Add(candidate.OtherIndex);
        }

        return agreed;
    }

    // The pitch of the closest note of the other ways in the window (at the same distance the last way asked wins, Basic Pitch
    // for single notes, as it hears low notes better); a note that already confirmed another note is left out. A note the ways agree on (only unsure because it follows a bend) was heard as its own pitch.
    private static int HeardAs(FoundNote note, IReadOnlyList<FoundNote>[] otherWays, HashSet<int>[] usedIndexes, bool agreed)
    {
        if (agreed)
        {
            return note.Pitch;
        }

        int heardAs = note.Pitch;
        double closest = HeardAsWindowSeconds;
        for (int way = 0; way < otherWays.Length; way++)
        {
            for (int index = 0; index < otherWays[way].Count; index++)
            {
                double distance = Math.Abs(otherWays[way][index].StartSeconds - note.StartSeconds);
                if (distance <= closest && !usedIndexes[way].Contains(index))
                {
                    closest = distance;
                    heardAs = otherWays[way][index].Pitch;
                }
            }
        }

        return heardAs;
    }
}

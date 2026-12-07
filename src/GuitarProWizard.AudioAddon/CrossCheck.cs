using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Compares the notes of pYIN with the notes of the spectrum method. A pYIN note the spectrum method also finds is sure,
/// every other note is unsure and keeps what the spectrum method heard near it. A note after a bend or slide is always unsure.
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

    /// <summary>The pYIN notes, each marked sure or unsure; the notes come back in the same order.</summary>
    public static IReadOnlyList<FoundNote> Mark(IReadOnlyList<FoundNote> pyinNotes, IReadOnlyList<FoundNote> spectrumNotes)
    {
        HashSet<int> sureIndexes = FindAgreedNotes(pyinNotes, spectrumNotes, out HashSet<int> usedSpectrumIndexes);
        var marked = new List<FoundNote>();
        for (int index = 0; index < pyinNotes.Count; index++)
        {
            FoundNote note = pyinNotes[index];
            if (sureIndexes.Contains(index) && !note.AfterBend)
            {
                marked.Add(note with { Sure = true, HeardAsPitch = note.Pitch });
                continue;
            }

            int heardAs = HeardAs(note, spectrumNotes, usedSpectrumIndexes, sureIndexes.Contains(index));
            marked.Add(note with { Sure = false, HeardAsPitch = heardAs });
        }

        return marked;
    }

    // One to one: the same pitch, a start within the tolerance, the closest starts first (like the scoring's matching).
    private static HashSet<int> FindAgreedNotes(IReadOnlyList<FoundNote> pyinNotes, IReadOnlyList<FoundNote> spectrumNotes, out HashSet<int> usedSpectrumIndexes)
    {
        var candidates = new List<(int PyinIndex, int SpectrumIndex, double Distance)>();
        for (int pyinIndex = 0; pyinIndex < pyinNotes.Count; pyinIndex++)
        {
            for (int spectrumIndex = 0; spectrumIndex < spectrumNotes.Count; spectrumIndex++)
            {
                double distance = Math.Abs(pyinNotes[pyinIndex].StartSeconds - spectrumNotes[spectrumIndex].StartSeconds);
                if (distance <= StartToleranceSeconds && pyinNotes[pyinIndex].Pitch == spectrumNotes[spectrumIndex].Pitch)
                {
                    candidates.Add((pyinIndex, spectrumIndex, distance));
                }
            }
        }

        var agreed = new HashSet<int>();
        usedSpectrumIndexes = [];
        // OrderBy keeps the order of equal distances.
        foreach (var candidate in candidates.OrderBy(candidate => candidate.Distance))
        {
            if (agreed.Contains(candidate.PyinIndex) || usedSpectrumIndexes.Contains(candidate.SpectrumIndex))
            {
                continue;
            }

            agreed.Add(candidate.PyinIndex);
            usedSpectrumIndexes.Add(candidate.SpectrumIndex);
        }

        return agreed;
    }

    // The pitch of the closest spectrum note in the window; a spectrum note that already confirmed another note is left out.
    // A note both ways agree on (only unsure because it follows a bend) was heard as its own pitch.
    private static int HeardAs(FoundNote note, IReadOnlyList<FoundNote> spectrumNotes, HashSet<int> usedSpectrumIndexes, bool agreed)
    {
        if (agreed)
        {
            return note.Pitch;
        }

        int heardAs = note.Pitch;
        double closest = HeardAsWindowSeconds;
        for (int index = 0; index < spectrumNotes.Count; index++)
        {
            double distance = Math.Abs(spectrumNotes[index].StartSeconds - note.StartSeconds);
            if (distance <= closest && !usedSpectrumIndexes.Contains(index))
            {
                closest = distance;
                heardAs = spectrumNotes[index].Pitch;
            }
        }

        return heardAs;
    }
}

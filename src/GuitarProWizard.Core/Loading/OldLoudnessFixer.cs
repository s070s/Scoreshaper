using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3, .gp4 or .gp5 file gives every note its own loudness, but alphaTab keeps one for the beat: that of the note on the lowest line. The beat
/// gets the loudness most of its struck notes have, and every struck note with another one gets an exact velocity. The byte reader hands the values over.
/// </summary>
internal static class OldLoudnessFixer
{
    // The file counts 1 (ppp) to 8 (fff).
    private const int SoftestInFile = 1;
    private const int LoudestInFile = 8;

    // Which values came from a file. A tool that changes a note's values writes a new record, which is then the user's own.
    private static readonly ConditionalWeakTable<NotePerformance, object> FromFile = [];

    /// <summary>True when the note's exact values are just the loudness its file gave it.</summary>
    public static bool GaveLoudness(Note note) => NotePerformances.Get(note) is { } values && FromFile.TryGetValue(values, out _);

    /// <summary>Gives the note the sounding length its file names; a loudness that came from the file stays marked as such.</summary>
    public static void AddLength(Note note, int lengthTicks)
    {
        bool hasFileLoudness = GaveLoudness(note);
        var values = (NotePerformances.Get(note) ?? new NotePerformance()) with { LengthTicks = lengthTicks };
        if (hasFileLoudness)
        {
            FromFile.Add(values, values);
        }

        NotePerformances.Set(note, values);
    }

    public static void Fix(OldFileSong song)
    {
        foreach (var fileBeat in song.Beats)
        {
            FixBeat(fileBeat);
        }
    }

    private static void FixBeat(OldFileBeat fileBeat)
    {
        // A held note is not struck, so its loudness is not heard.
        var struck = fileBeat.Notes.Where(entry => !entry.Note.IsTieDestination)
            .Select(entry => (entry.Note, Loudness: DynamicsOf(entry.Loudness))).ToList();
        if (struck.Count == 0)
        {
            return;
        }

        // Of two loudnesses that are as frequent, the louder one is the mark.
        var mark = struck.GroupBy(entry => entry.Loudness).OrderByDescending(group => group.Count()).ThenByDescending(group => group.Key).First().Key;
        fileBeat.Beat.Dynamics = mark;
        foreach (var note in fileBeat.Beat.Notes)
        {
            note.Dynamics = mark;
        }

        foreach (var (note, loudness) in struck.Where(entry => entry.Loudness != mark))
        {
            GiveVelocity(note, loudness);
        }
    }

    // As alphaTab reads it: forte when the file gives none, or a number it does not know.
    private static DynamicValue DynamicsOf(int? fileLoudness) =>
        fileLoudness is >= SoftestInFile and <= LoudestInFile ? (DynamicValue)(fileLoudness.Value - SoftestInFile) : DynamicValue.F;

    private static void GiveVelocity(Note note, DynamicValue loudness)
    {
        int velocity = NotePerformanceRounding.VelocityOf(loudness, note);
        var values = new NotePerformance(Velocity: velocity);
        FromFile.Add(values, values);
        NotePerformances.Set(note, values);
    }
}

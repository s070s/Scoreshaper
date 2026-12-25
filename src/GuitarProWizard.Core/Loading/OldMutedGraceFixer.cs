using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3 or .gp4 file marks a muted grace note (an x) with the fret byte 255. alphaTab 1.8.4 reads it as fret -1, a tone below the open string
/// that also blocks every change in its bar. On strings it becomes a dead note; on a drum track, where it has no drum sound, it is taken out.
/// </summary>
internal static class OldMutedGraceFixer
{
    // Version 5 marks a muted grace note with a flag of its own, which alphaTab reads.
    private const int FirstVersionWithItsOwnMark = 500;
    private const int MutedFret = -1;

    public static void Fix(OldFileSong song)
    {
        if (song.Version >= FirstVersionWithItsOwnMark)
        {
            return;
        }

        var muted = song.Beats.SelectMany(beat => beat.Notes).Select(note => note.Grace?.Note).OfType<Note>()
            .Where(note => (int)note.Fret == MutedFret).ToList();
        foreach (var note in muted.Where(note => !IsOnDrums(note)))
        {
            note.IsDead = true;
            note.Fret = 0;
        }

        TakeOut(muted.Where(IsOnDrums).ToList());
    }

    // A track marked only by its channel is made a drum track later.
    private static bool IsOnDrums(Note note)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        return staff.IsPercussion || DrumKitFixer.IsUnmarkedDrumTrack(staff.Track);
    }

    private static void TakeOut(List<Note> notes)
    {
        if (notes.Count == 0)
        {
            return;
        }

        var beats = notes.Select(note => note.Beat).ToList();
        var bars = beats.Select(beat => beat.Voice.Bar).Distinct().ToList();
        foreach (var note in notes)
        {
            note.Beat.RemoveNote(note);
        }

        EmptyGraceBeats.Drop(beats);
        BarRules.Finish(bars);
    }
}

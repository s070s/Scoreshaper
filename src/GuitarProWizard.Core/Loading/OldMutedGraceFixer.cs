using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Frets below 0 that a file holds although nobody can play them: each is a tone below the open string that also blocks every change in its bar.
/// A .gp3 or .gp4 file marks a muted grace note (an x) with the fret byte 255, which alphaTab 1.8.4 reads as fret -1. On strings it becomes a
/// dead note; on a drum track, where it has no drum sound, it is taken out. <see cref="FixFretsBelowZero"/> handles the other such notes.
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

    /// <summary>
    /// Runs after <see cref="Fix"/>. A dead note below fret 0 (an x typed without a fret) has no pitch, so it gets fret 0, as do the notes tied to it.
    /// In a .gp3 to .gp5 file a note below fret 0 that is neither dead nor tied is one the file never had (alphaTab makes it for a string that
    /// only carries a grace note), so it is taken out. In newer files it is a real note of a synth track and stays.
    /// </summary>
    public static void FixFretsBelowZero(Score score, bool isOldFile)
    {
        var below = score.Tracks.SelectMany(track => track.Staves)
            .Where(staff => staff.IsStringed && !staff.IsPercussion)
            .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            // A note without a string has no fret at all, which the MusicXML and Guitar Pro 6 readers leave as -1.
            .Where(note => note.IsStringed && note.Fret < 0 && !IsOnDrums(note))
            .ToList();
        foreach (var dead in below.Where(note => note.IsDead))
        {
            SetFretZeroAlongTies(dead);
        }

        if (!isOldFile)
        {
            return;
        }

        var unwritten = below.Where(note => !note.IsDead && !note.IsTieDestination && note.Beat.GraceType == GraceType.None).ToList();
        TakeOutUnwritten(unwritten);
    }

    private static void SetFretZeroAlongTies(Note dead)
    {
        for (var note = dead; note is not null; note = note.TieDestination)
        {
            note.Fret = 0;
        }
    }

    private static void TakeOutUnwritten(List<Note> notes)
    {
        if (notes.Count == 0)
        {
            return;
        }

        var beats = notes.Select(note => note.Beat).Distinct().ToList();
        foreach (var note in notes)
        {
            ClearLinksTo(note);
            note.Beat.RemoveNote(note);
        }

        // alphaTab plays the whammy bar only on the note with number 0.
        beats.ForEach(NoteCommand.NumberNotes);
        BarRules.Finish(beats.Select(beat => beat.Voice.Bar).Distinct().ToList());
    }

    // The grace note before may slide or hammer on to the note that goes.
    private static void ClearLinksTo(Note note)
    {
        if (note.SlideOrigin is { } slide)
        {
            slide.SlideTarget = null;
            slide.SlideOutType = SlideOutType.None;
        }

        if (note.HammerPullOrigin is { } hammer)
        {
            hammer.HammerPullDestination = null;
            hammer.IsHammerPullOrigin = false;
        }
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

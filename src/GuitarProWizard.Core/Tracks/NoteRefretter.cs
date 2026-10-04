using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Rewrites notes that move to another staff so they keep their pitch: fret = pitch - string tuning on a string
/// that fits, or octave/tone for a piano-style staff; drum notes keep their drum sound.
/// Pitches are sounding pitches, so the capo and transposition of both staves are counted.
/// </summary>
internal static class NoteRefretter
{
    private const int NoValue = -1;

    /// <summary>Call while the voice still belongs to sourceStaff; changes nothing when no re-fretting is needed.</summary>
    public static void FitVoice(Voice voice, Staff sourceStaff, Staff targetStaff, int barNumber)
    {
        if (targetStaff.IsPercussion)
        {
            DrumSounds.MoveVoice(voice, sourceStaff.Track, targetStaff.Track);
            return;
        }

        if (!NeedsRefret(sourceStaff, targetStaff))
        {
            return;
        }

        foreach (var beat in voice.Beats)
        {
            FitBeat(beat, targetStaff, barNumber);
        }
    }

    private static bool NeedsRefret(Staff sourceStaff, Staff targetStaff)
    {
        if (sourceStaff == targetStaff)
        {
            return false;
        }

        if (!targetStaff.IsStringed)
        {
            return sourceStaff.IsStringed;
        }

        bool sameShift = sourceStaff.Capo == targetStaff.Capo && sourceStaff.TranspositionPitch == targetStaff.TranspositionPitch;
        return !sourceStaff.IsStringed || !sameShift || !sourceStaff.Tuning.SequenceEqual(targetStaff.Tuning);
    }

    private static void FitBeat(Beat beat, Staff targetStaff, int barNumber)
    {
        // Read pitches first, then remove and re-add notes so the beat's string lookups stay correct.
        var notes = beat.Notes.ToList();
        var pitches = notes.Select(SourcePitch).ToList();
        foreach (var note in notes)
        {
            beat.RemoveNote(note);
        }

        var usedStrings = new HashSet<int>();
        for (int index = 0; index < notes.Count; index++)
        {
            Place(notes[index], pitches[index], targetStaff, usedStrings, barNumber);
            beat.AddNote(notes[index]);
        }
    }

    /// <summary>The sounding pitch; StringTuning already includes the capo.</summary>
    private static int SourcePitch(Note note)
    {
        if (note.IsStringed)
        {
            return (int)(note.Fret + note.StringTuning - note.Beat.Voice.Bar.Staff.TranspositionPitch);
        }

        return (int)note.RealValueWithoutHarmonic;
    }

    private static void Place(Note note, int pitch, Staff targetStaff, HashSet<int> usedStrings, int barNumber)
    {
        // The written value that sounds at this pitch on the target staff.
        int writtenPitch = pitch + (int)targetStaff.TranspositionPitch;
        if (!targetStaff.IsStringed)
        {
            note.String = NoValue;
            note.Fret = NoValue;
            note.Octave = writtenPitch / MusicLimits.SemitonesPerOctave;
            note.Tone = writtenPitch % MusicLimits.SemitonesPerOctave;
            return;
        }

        int stringNumber = FindString(writtenPitch, targetStaff, usedStrings);
        if (stringNumber == NoValue)
        {
            throw new TrackOperationException(
                $"{TrackOperationNames.Of(TrackOperationKind.Merge)}: note {NoteNames.ToName(pitch)} in bar {barNumber} does not fit on any free string of the merged track.");
        }

        usedStrings.Add(stringNumber);
        note.String = stringNumber;
        note.Fret = writtenPitch - StringPitch(targetStaff, stringNumber);
        note.Octave = NoValue;
        note.Tone = NoValue;
    }

    /// <summary>The free string giving the lowest playable fret, or -1.</summary>
    private static int FindString(int pitch, Staff staff, HashSet<int> usedStrings)
    {
        int bestString = NoValue;
        int bestFret = int.MaxValue;
        for (int stringNumber = 1; stringNumber <= staff.Tuning.Count; stringNumber++)
        {
            int fret = pitch - StringPitch(staff, stringNumber);
            bool playable = fret >= 0 && fret <= MusicLimits.HighestFret && !usedStrings.Contains(stringNumber);
            if (playable && fret < bestFret)
            {
                bestString = stringNumber;
                bestFret = fret;
            }
        }

        return bestString;
    }

    /// <summary>
    /// Open string pitch with the capo. alphaTab numbers strings from 1 = lowest, while Tuning lists the highest string first.
    /// </summary>
    private static int StringPitch(Staff staff, int stringNumber) =>
        (int)(staff.Tuning[staff.Tuning.Count - stringNumber] + staff.Capo);
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Rewrites notes that move to another staff so they keep their pitch: fret = pitch - string tuning on a string
/// that fits, or octave/tone for a piano-style staff; drum notes keep their drum sound.
/// Pitches are sounding pitches, so the capo and transposition of both staves are counted. On a staff without strings a
/// harmonic becomes a plain note at the height it sounded (see <see cref="StringRemoval"/>).
/// </summary>
internal static class NoteRefretter
{
    private const int NoValue = -1;

    /// <summary>Call while the voice still belongs to sourceStaff; changes nothing when no re-fretting is needed.</summary>
    public static void FitVoice(Voice voice, Staff sourceStaff, Staff targetStaff, int barNumber, StringRemoval removal)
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
            FitBeat(beat, targetStaff, barNumber, removal);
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

    private static void FitBeat(Beat beat, Staff targetStaff, int barNumber, StringRemoval removal)
    {
        // Read pitches first, then remove and re-add notes so the beat's string lookups stay correct.
        var notes = beat.Notes.ToList();
        var pitches = notes.Select(note => targetStaff.IsStringed ? SourcePitch(note) : removal.HeightOf(note)).ToList();
        foreach (var note in notes)
        {
            beat.RemoveNote(note);
        }

        var usedStrings = new HashSet<int>();
        for (int index = 0; index < notes.Count; index++)
        {
            if (targetStaff.IsStringed)
            {
                Place(notes[index], pitches[index], targetStaff, usedStrings, barNumber);
            }
            else
            {
                removal.Count(notes[index]);
                StaffPitch.TakeOffStrings(notes[index], targetStaff, pitches[index]);
            }

            beat.AddNote(notes[index]);
        }
    }

    /// <summary>The sounding pitch of the fret; StringTuning already includes the capo.</summary>
    internal static int SourcePitch(Note note)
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

/// <summary>
/// What a move to a staff without strings does to the notes of the staves that move: the height each one sounds at, read
/// before anything changes (a tied note sounds as the note that holds it, harmonic included; a muted note keeps the pitch of
/// its fret), and how many marks that need a string came off, for the sentences that tell the person.
/// </summary>
internal sealed class StringRemoval
{
    private readonly Dictionary<Note, int> heights = [];
    private int harmonics;
    private int slides;
    private int hammerOns;
    private int stringNumbers;

    public StringRemoval(IEnumerable<Staff> sourceStaves)
    {
        var notes = sourceStaves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        foreach (var note in notes.Where(note => note.IsStringed))
        {
            heights[note] = note.IsDead ? NoteRefretter.SourcePitch(note) : (int)MusicReader.TieStart(note).RealValue;
        }
    }

    public int HeightOf(Note note) => heights.TryGetValue(note, out int height) ? height : NoteRefretter.SourcePitch(note);

    /// <summary>Call before the note comes off its string.</summary>
    public void Count(Note note)
    {
        // A tied note only holds the harmonic, which was struck once.
        harmonics += note.HarmonicType != HarmonicType.None && !note.IsTieDestination ? 1 : 0;
        slides += note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato ? 1 : 0;
        hammerOns += note.IsHammerPullOrigin ? 1 : 0;
        stringNumbers += note.ShowStringNumber ? 1 : 0;
    }

    public IReadOnlyList<string> Sentences()
    {
        var sentences = new List<string>();
        if (harmonics > 0)
        {
            sentences.Add(harmonics == 1
                ? "1 harmonic became a plain note at the height it sounded."
                : $"{harmonics} harmonics became plain notes at the height they sounded.");
        }

        var parts = new List<string>();
        AddPart(parts, slides, "slide");
        AddPart(parts, hammerOns, "hammer-on");
        AddPart(parts, stringNumbers, "circled string number");
        if (parts.Count > 0)
        {
            string list = parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}";
            string verb = slides + hammerOns + stringNumbers == 1 ? "was" : "were";
            sentences.Add($"{list} {verb} taken off, because a track without strings has none.");
        }

        return sentences;
    }

    private static void AddPart(List<string> parts, int count, string name)
    {
        if (count > 0)
        {
            parts.Add($"{count} {name}{(count == 1 ? "" : "s")}");
        }
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Rewrites notes that move to another staff so they keep their pitch. From strings to strings <see cref="StringPlacer"/> chooses the places of
/// a whole staff at once, so harmonics stay at their height and tied, slid and hammered notes stay on one string. From a staff without strings
/// each beat gets fret = pitch - string tuning on a string that fits; to such a staff the octave and tone are written; drum notes keep their drum
/// sound. Pitches are sounding pitches, so the capo and transposition of both staves are counted. On a staff without strings a harmonic becomes a
/// plain note at the height it sounded (see <see cref="StringRemoval"/>).
/// Make one before the first change: it reads every place and every note as they were.
/// </summary>
internal sealed class NoteRefretter
{
    private const int NoValue = -1;

    private readonly Staff targetStaff;
    private readonly StringRemoval removal;
    private readonly Dictionary<Note, Placement> placements = [];
    /// <summary>Every pitched note as it sounded before: its heard pitch and whether it was tied.</summary>
    private readonly Dictionary<Note, (int Pitch, bool IsTied)> soundBefore = [];

    public NoteRefretter(IReadOnlyList<Staff> sourceStaves, Staff targetStaff)
    {
        this.targetStaff = targetStaff;
        removal = new StringRemoval(sourceStaves);
        if (targetStaff.IsPercussion)
        {
            return;
        }

        foreach (var staff in sourceStaves.Distinct())
        {
            RememberSound(staff);
            PlaceStrings(staff);
        }
    }

    private readonly HandLosses handLosses = new();

    /// <summary>The sentences about marks that came off (a target staff without strings).</summary>
    public IReadOnlyList<string> Sentences()
    {
        string lost = handLosses.Sentence();
        return lost.Length > 0 ? [.. removal.Sentences(), lost] : removal.Sentences();
    }

    /// <summary>Call while the voice still belongs to sourceStaff; changes nothing when no re-fretting is needed.</summary>
    public void FitVoice(Voice voice, Staff sourceStaff, int barNumber)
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

        int trillShift = (int)(targetStaff.TranspositionPitch - sourceStaff.TranspositionPitch);
        if (sourceStaff.IsStringed && targetStaff.IsStringed)
        {
            Repitcher.ApplyPlacements(voice.Beats, placements, trillShift, losses: handLosses);
            return;
        }

        foreach (var beat in voice.Beats)
        {
            FitBeat(beat, barNumber, trillShift);
        }
    }

    /// <summary>Call after the merged staff was finished: refuses when a note is gone or does not sound or tie as before.</summary>
    public void CheckSound(Staff mergedStaff)
    {
        var present = NotesOf(mergedStaff).ToHashSet();
        var wrong = soundBefore.Keys.FirstOrDefault(note => !present.Contains(note) || !SoundsAsBefore(note));
        if (wrong is null)
        {
            return;
        }

        int barNumber = (int)wrong.Beat.Voice.Bar.Index + 1;
        throw new TrackOperationException(
            $"{TrackOperationNames.Of(TrackOperationKind.Merge)}: note {NoteNames.ToName(soundBefore[wrong].Pitch)} in bar {barNumber} would not sound as before (its pitch or tie changes), so the tracks were not merged.",
            barNumber: barNumber);
    }

    /// <summary>A muted note has no pitch, so only its tie is compared.</summary>
    private bool SoundsAsBefore(Note note)
    {
        var (pitch, isTied) = soundBefore[note];
        return note.IsTieDestination == isTied && (note.IsDead || (int)MusicReader.TieStart(note).RealValue == pitch);
    }

    private void RememberSound(Staff staff)
    {
        foreach (var note in NotesOf(staff))
        {
            soundBefore[note] = ((int)MusicReader.TieStart(note).RealValue, note.IsTieDestination);
        }
    }

    private static IEnumerable<Note> NotesOf(Staff staff) =>
        staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);

    /// <summary>The new place of every note of a staff with strings that needs one on the target's strings.</summary>
    private void PlaceStrings(Staff staff)
    {
        if (!staff.IsStringed || !targetStaff.IsStringed || !NeedsRefret(staff, targetStaff))
        {
            return;
        }

        var openPitches = Enumerable.Range(1, targetStaff.Tuning.Count).Select(number => StringPitch(targetStaff, number)).ToArray();
        // Strings added or taken off at the low end: a note starts from the string with the same open pitch, not the same number.
        int stringShift = SetTuningCommand.MatchedShift(Tunings.LowToHigh(staff), Tunings.LowToHigh(targetStaff));
        var placer = new StringPlacer(
            staff, ShownTrackNames.Of(staff.Track), 0, openPitches, BarRules.HighestFret(targetStaff), stringShift, (int)targetStaff.TranspositionPitch);
        try
        {
            foreach (var (note, placement) in placer.PlaceAll())
            {
                placements[note] = placement;
            }
        }
        catch (PitchException problem)
        {
            throw DoesNotFit(problem.Pitch, problem.BarNumber);
        }
    }

    private static TrackOperationException DoesNotFit(int pitch, int barNumber) =>
        new($"{TrackOperationNames.Of(TrackOperationKind.Merge)}: note {NoteNames.ToName(pitch)} in bar {barNumber} does not fit on any free string of the merged track.",
            barNumber: barNumber);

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

    /// <summary>For a staff without strings on one side.</summary>
    private void FitBeat(Beat beat, int barNumber, int trillShift)
    {
        // Read pitches first, then remove and re-add notes so the beat's string lookups stay correct.
        var notes = beat.Notes.ToList();
        var pitches = notes.Select(note => targetStaff.IsStringed ? SourcePitch(note) : removal.HeightOf(note)).ToList();
        if (!targetStaff.IsStringed)
        {
            handLosses.LeaveStrings(beat);
        }

        foreach (var note in notes)
        {
            beat.RemoveNote(note);
        }

        var usedStrings = new HashSet<int>();
        for (int index = 0; index < notes.Count; index++)
        {
            StaffPitch.ShiftTrill(notes[index], trillShift);
            if (targetStaff.IsStringed)
            {
                Place(notes[index], pitches[index], usedStrings, barNumber);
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

    private void Place(Note note, int pitch, HashSet<int> usedStrings, int barNumber)
    {
        // The written value that sounds at this pitch on the target staff.
        int writtenPitch = pitch + (int)targetStaff.TranspositionPitch;
        int stringNumber = FindString(note, writtenPitch, usedStrings);
        if (stringNumber == NoValue)
        {
            throw DoesNotFit(pitch, barNumber);
        }

        usedStrings.Add(stringNumber);
        note.String = stringNumber;
        note.Fret = writtenPitch - StringPitch(targetStaff, stringNumber);
        note.Octave = NoValue;
        note.Tone = NoValue;
    }

    /// <summary>The free string giving the lowest playable fret (also for the second note of a trill), or -1.</summary>
    private int FindString(Note note, int pitch, HashSet<int> usedStrings)
    {
        int bestString = NoValue;
        int bestFret = int.MaxValue;
        for (int stringNumber = 1; stringNumber <= targetStaff.Tuning.Count; stringNumber++)
        {
            int fret = pitch - StringPitch(targetStaff, stringNumber);
            bool trillFits = !note.IsTrill || StaffPitch.FretFits(targetStaff, (int)note.TrillValue - StringPitch(targetStaff, stringNumber));
            bool playable = StaffPitch.FretFits(targetStaff, fret) && trillFits && !usedStrings.Contains(stringNumber);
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

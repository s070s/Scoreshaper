using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The strings of a stringed staff as the roll needs them (FR-Q05 to Q08, Q35): the sounding pitch of each open string (capo and transposition
/// included, BR-GC24) and the highest fret a note may use. Strings are alphaTab's numbers (1 = lowest); <see cref="DisplayNumber"/> is the number
/// Guitar Pro shows (1 = highest). Tunings with more or fewer strings (drop D, 7 and 8 strings, basses) simply give another range (BR-GC8).
/// </summary>
/// <param name="OpenPitches">The sounding pitch of each open string, index 0 = string 1 (the lowest).</param>
/// <param name="Capo">The capo fret (0 = none).</param>
/// <param name="HighestFret">The highest fret a note may use on this track: the fret count less the capo, or less when the track has its own limit.</param>
public sealed record RollStringView(IReadOnlyList<int> OpenPitches, int Capo, int HighestFret)
{
    public int StringCount => OpenPitches.Count;

    /// <summary>The lowest pitch any string plays.</summary>
    public int Low => OpenPitches.Min();

    /// <summary>The highest pitch any string plays: the highest string at its highest fret.</summary>
    public int High => OpenPitches.Max() + HighestFret;

    /// <summary>The string number Guitar Pro shows (1 = the highest string).</summary>
    public int DisplayNumber(int stringNumber) => StringCount - stringNumber + 1;

    /// <summary>The fret the pitch needs on the string; negative or above <see cref="HighestFret"/> means the string cannot play it.</summary>
    public int FretOn(int stringNumber, int pitch) => pitch - OpenPitches[stringNumber - 1];

    public bool CanPlay(int stringNumber, int pitch)
    {
        int fret = FretOn(stringNumber, pitch);
        return fret >= 0 && fret <= HighestFret;
    }

    /// <summary>True when some string plays the pitch (FR-Q06: a row where this is false is shaded).</summary>
    public bool IsPlayable(int pitch) => Enumerable.Range(1, StringCount).Any(number => CanPlay(number, pitch));

    /// <summary>The strings that play the pitch, lowest string first, each with its fret.</summary>
    public IEnumerable<(int String, int Fret)> PlacesOf(int pitch) =>
        Enumerable.Range(1, StringCount).Where(number => CanPlay(number, pitch)).Select(number => (number, FretOn(number, pitch)));
}

/// <summary>
/// The guitar and bass rules of the roll that need no window (FR-Q01 to Q08, Q35): labels, the playable range and its refusal sentences,
/// moving a note to another string at the same pitch (FR-Q03) and typing a fret (FR-Q04). Each edit is one <see cref="RollChangeCommand"/>, so one undo step (BR-GA26).
/// </summary>
public static class RollStrings
{
    private const string NoStrings = "This track has no strings.";
    private const string NothingSelected = RollOperationSupport.NoneSelected;
    private const string FretSeparator = "·";

    /// <summary>The strings of the staff, or null when it has none (a piano, a drum staff). <paramref name="fretLimit"/> is the track's own highest fret (FR-Q35); it never goes above what the song allows.</summary>
    public static RollStringView? ViewOf(Staff staff, int? fretLimit = null)
    {
        if (!staff.IsStringed || staff.Tuning.Count == 0)
        {
            return null;
        }

        int transposition = (int)staff.TranspositionPitch;
        var openPitches = Enumerable.Range(1, staff.Tuning.Count).Select(number => StaffPitch.OpenPitch(staff, number) - transposition).ToList();
        int songLimit = BarRules.HighestFret(staff);
        int highestFret = fretLimit is { } own ? Math.Clamp(own, 0, songLimit) : songLimit;
        return new RollStringView(openPitches, (int)staff.Capo, highestFret);
    }

    /// <summary>
    /// What a note shows inside it (FR-Q01): its fret, or with <paramref name="withString"/> "3·12" (string 3 of Guitar Pro's numbering, fret 12).
    /// A note without a string shows its name.
    /// </summary>
    public static string LabelFor(RollNote note, RollStringView? strings, bool withString = false)
    {
        if (note.StringNumber is not { } stringNumber || note.Fret is not { } fret)
        {
            return NoteNames.ToName(note.Pitch);
        }

        string fretText = fret.ToString(CultureInfo.InvariantCulture);
        return withString ? $"{StringText(stringNumber, strings)}{FretSeparator}{fretText}" : fretText;
    }

    /// <summary>The string number as Guitar Pro shows it when the strings are known, else alphaTab's own number.</summary>
    public static string StringText(int stringNumber, RollStringView? strings) =>
        (strings?.DisplayNumber(stringNumber) ?? stringNumber).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// "" when some string plays the pitch, else the plain sentence that names the note (<paramref name="noteWords"/>) and says why not (BR-GC4, D-unplay).
    /// </summary>
    public static string WhyUnplayable(RollStringView strings, int pitch, string noteWords)
    {
        if (strings.IsPlayable(pitch))
        {
            return "";
        }

        if (pitch < strings.Low)
        {
            return $"The note {noteWords} is lower than the lowest string of this track ({NoteNames.ToName(strings.Low)}).";
        }

        if (pitch > strings.High)
        {
            return $"The note {noteWords} is higher than fret {strings.HighestFret} of the highest string ({NoteNames.ToName(strings.High)}).";
        }

        return $"The note {noteWords} cannot be played on any string of this track.";
    }

    // ----- Move to another string (FR-Q03) -----

    /// <summary>
    /// Moves each selected note to the next string above (<paramref name="direction"/> 1) or below (-1) that can play its pitch; the pitch, time
    /// and techniques stay. Refused, with the song unchanged, when a note has no such string, is a harmonic, or would meet a note on its new string.
    /// </summary>
    public static RollKeyEdit ChangeString(RollModel model, RollStringView? strings, IEnumerable<SelectedItem> selection, RollKeyContext context, int direction)
    {
        if (strings is null)
        {
            return RollKeyEdit.Refused(NoStrings);
        }

        return MoveToStrings(model, strings, selection, context, note => NextString(strings, note, direction), "Move to another string");
    }

    /// <summary>Moves each selected note to the given string (alphaTab's number), keeping its pitch; the same refusals as <see cref="ChangeString"/>.</summary>
    public static RollKeyEdit MoveToString(RollModel model, RollStringView? strings, IEnumerable<SelectedItem> selection, RollKeyContext context, int stringNumber)
    {
        if (strings is null)
        {
            return RollKeyEdit.Refused(NoStrings);
        }

        return MoveToStrings(model, strings, selection, context, _ => stringNumber, "Move to string");
    }

    private static int? NextString(RollStringView strings, RollNote note, int direction)
    {
        int step = direction >= 0 ? 1 : -1;
        for (int candidate = (note.StringNumber ?? 0) + step; candidate >= 1 && candidate <= strings.StringCount; candidate += step)
        {
            if (strings.CanPlay(candidate, note.Pitch))
            {
                return candidate;
            }
        }

        return null;
    }

    private static RollKeyEdit MoveToStrings(
        RollModel model, RollStringView strings, IEnumerable<SelectedItem> selection, RollKeyContext context, Func<RollNote, int?> targetOf, string description)
    {
        var notes = SelectedNotes(model, selection);
        if (notes.Count == 0)
        {
            return RollKeyEdit.Refused(NothingSelected);
        }

        var targets = new Dictionary<RollNote, int>();
        foreach (var note in notes)
        {
            string problem = WhyNotMovable(note, strings, targetOf(note));
            if (problem.Length > 0)
            {
                return RollKeyEdit.Refused(problem);
            }

            targets[note] = targetOf(note)!.Value;
        }

        // A note that is on its string already stays as it is; it still takes its string in the clash check.
        var moved = notes.Where(note => note.StringNumber != targets[note]).ToList();
        if (moved.Count == 0)
        {
            return RollKeyEdit.Refused($"The selected notes are on string {strings.DisplayNumber(targets[notes[0]])} already.");
        }

        string clash = FindClash(model, moved, targets, strings);
        if (clash.Length > 0)
        {
            return RollKeyEdit.Refused(clash);
        }

        var additions = moved.Select(note => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, targets[note], WrittenStart: note.WrittenStart)).ToList();
        var command = NewCommand(context, moved.Select(note => note.Item).ToList(), additions, description);
        var area = new RollArea(moved.Min(note => note.Start), moved.Max(note => note.Start + note.SoundTicks), moved.Min(note => note.Pitch), moved.Max(note => note.Pitch));
        return new RollKeyEdit(command, "", area, moved[0].Pitch);
    }

    private static string WhyNotMovable(RollNote note, RollStringView strings, int? target)
    {
        string name = NoteNames.ToName(note.Pitch);
        if (note.IsHarmonic)
        {
            return $"The note {name} is a harmonic: it sounds from its string, so it cannot move to another one.";
        }

        if (target is not { } stringNumber || stringNumber < 1 || stringNumber > strings.StringCount)
        {
            return $"The note {name} has no other string that can play it.";
        }

        if (!strings.CanPlay(stringNumber, note.Pitch))
        {
            return $"String {strings.DisplayNumber(stringNumber)} cannot play the note {name}.";
        }

        return "";
    }

    /// <summary>Two notes starting together never share a string (BR-GC3): the sentence for the first clash among the moved notes and the notes that stay, else "".</summary>
    private static string FindClash(RollModel model, List<RollNote> moved, Dictionary<RollNote, int> targets, RollStringView strings)
    {
        var taken = RollKeyEdits.EditedNotes(model).Except(moved).Where(note => note.StringNumber is not null)
            .Select(note => (note.Start, String: note.StringNumber!.Value)).ToHashSet();
        foreach (var note in moved)
        {
            var place = (note.Start, String: targets[note]);
            if (!taken.Add(place))
            {
                return $"String {strings.DisplayNumber(place.String)} already has a note at this place (the note {NoteNames.ToName(note.Pitch)}): move that note first.";
            }
        }

        return "";
    }

    // ----- Type a fret (FR-Q04) -----

    /// <summary>
    /// Gives each selected note the fret on its own string, so its pitch changes with it (FR-Q04). A fret beyond the highest fret of the track is
    /// cut back to it and the message says so; the notes keep their time and techniques.
    /// </summary>
    public static RollKeyEdit SetFret(RollModel model, RollStringView? strings, IEnumerable<SelectedItem> selection, RollKeyContext context, int fret)
    {
        if (strings is null)
        {
            return RollKeyEdit.Refused(NoStrings);
        }

        var notes = SelectedNotes(model, selection);
        if (notes.Count == 0)
        {
            return RollKeyEdit.Refused(NothingSelected);
        }

        int usedFret = Math.Clamp(fret, 0, strings.HighestFret);
        var additions = new List<RollNoteChange>();
        foreach (var note in notes)
        {
            if (note.IsHarmonic)
            {
                return RollKeyEdit.Refused($"The note {NoteNames.ToName(note.Pitch)} is a harmonic: its fret sets how it sounds, so it cannot be typed over.");
            }

            int pitch = strings.OpenPitches[note.StringNumber!.Value - 1] + usedFret;
            if (pitch > RollViewport.MaxPitch)
            {
                return RollKeyEdit.Refused($"Fret {usedFret} would be above the highest MIDI note.");
            }

            additions.Add(new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, pitch, note.Item, note.StringNumber, WrittenStart: note.WrittenStart));
        }

        if (additions.Zip(notes).All(pair => pair.First.Pitch == pair.Second.Pitch))
        {
            return RollKeyEdit.Refused($"The selected notes are on fret {usedFret} already.");
        }

        string message = usedFret == fret ? "" : $"Fret {fret} is beyond the highest fret of this track: fret {usedFret} was used.";
        var command = NewCommand(context, notes.Select(note => note.Item).ToList(), additions, "Set fret");
        var area = new RollArea(notes.Min(note => note.Start), notes.Max(note => note.Start + note.SoundTicks), additions.Min(note => note.Pitch), additions.Max(note => note.Pitch));
        return new RollKeyEdit(command, message, area, additions[0].Pitch);
    }

    private static List<RollNote> SelectedNotes(RollModel model, IEnumerable<SelectedItem> selection) =>
        selection.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint && note.StringNumber is not null).Distinct().OrderBy(note => note.Start).ThenBy(note => note.Pitch).ToList();

    private static RollChangeCommand NewCommand(RollKeyContext context, IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions, string description) =>
        new(context.TrackIndex, context.StaffIndex, context.VoiceIndex, removals, additions, description, context.GridStepTicks, context.TripletGrid);
}

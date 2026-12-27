using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the tuning window holds for one stringed track: the pitch of each string (lowest string first), the tuning's name,
/// the named tunings to choose from, the keep-frets or keep-sound choice, the one-note preview of a string, and the command
/// the Apply button runs. Strings are numbered as Guitar Pro shows them (string 1 = the highest).
/// </summary>
public sealed class TuningWindowState
{
    private const int NewStringStep = 5;

    private readonly Track track;
    private readonly int trackIndex;
    private readonly int staffIndex;
    private readonly bool isBass;
    private readonly int capo;
    private readonly List<int> pitches;

    // Strings added (plus) or taken off (minus) at the low end since the window opened. Null after a typed tuning with another
    // number of strings: the command then matches the open pitches.
    private int? lowEndStrings = 0;

    // The name chosen or saved last, with the strings it stood for.
    private (string Name, int[] Pitches)? lastNamed;

    // The strings taken off at each end, the last one last. The number box passes through every count on the way, so a string added again is the one that went.
    private readonly List<int> takenLow = [];
    private readonly List<int> takenHigh = [];

    public TuningWindowState(Score score, int trackIndex, int staffIndex = 0)
    {
        this.trackIndex = trackIndex;
        this.staffIndex = staffIndex;
        track = score.Tracks[trackIndex];
        var staff = track.Staves[staffIndex];
        isBass = Tunings.IsBass(track);
        capo = (int)staff.Capo;
        pitches = staff.IsStringed ? Tunings.LowToHigh(staff).ToList() : [];
    }

    /// <summary>What happens to the notes: they keep their sound (frets and strings move) or their frets (they sound different).</summary>
    public TuningKeep Keep { get; set; } = TuningKeep.Sound;

    /// <summary>True after <see cref="Apply"/> asked its question and got No: the window is shown again as it was.</summary>
    public bool WasDeclined { get; private set; }

    public int StringCount => pitches.Count;

    /// <summary>The track's name, for the window's title; with two staves that have strings it says which one is changed.</summary>
    public string TrackName => track.Staves.Count(staff => staff.IsStringed) > 1 ? $"{track.Name}, {(staffIndex == 0 ? "upper" : "lower")} staff" : track.Name;

    /// <summary>The plain name of the tuning as set now ("Drop D", or its notes when it has no name).</summary>
    public string TuningName => Tunings.NameOf(pitches, isBass);

    /// <summary>The named tunings for this number of strings (names only), for the drop-down: the built-in ones, then the person's saved ones (<see cref="TuningTool.Store"/>).</summary>
    public IReadOnlyList<string> NamedTunings => [.. Tunings.NamedFor(StringCount, isBass, HighestString).Select(tuning => tuning.Name), .. SavedNames()];

    private int? HighestString => pitches.Count > 0 ? pitches.Max() : null;

    /// <summary>
    /// The line of <see cref="NamedTunings"/> to select: the name chosen or saved last while its strings are still the ones set, else the built-in name of
    /// these strings, else a saved name with them; null when none.
    /// </summary>
    public string? ListedName
    {
        get
        {
            if (lastNamed is { } last && last.Pitches.SequenceEqual(pitches))
            {
                return last.Name;
            }

            if (Tunings.NamedFor(StringCount, isBass, HighestString).Any(tuning => tuning.Name == TuningName))
            {
                return TuningName;
            }

            return SavedNames().FirstOrDefault(name => TuningTool.Store.Find(name)!.SequenceEqual(pitches));
        }
    }

    /// <summary>The string's number as Guitar Pro shows it: the highest string is 1. <paramref name="index"/> counts from the lowest string (0).</summary>
    public int StringNumber(int index) => StringCount - index;

    /// <summary>The note name of the open string ("E2").</summary>
    public string NoteName(int index) => NoteNames.ToName(pitches[index]);

    /// <summary>Sets a string from a note name such as E2, F#3 or Bb1; refused with a plain sentence when it is not a note.</summary>
    public EditResult SetString(int index, string text)
    {
        if (!NoteNames.TryParse(text, out int pitch))
        {
            return NotANote(index);
        }

        pitches[index] = pitch;
        return EditResult.Done([]);
    }

    private EditResult NotANote(int index) => EditResult.Refused($"Write string {StringNumber(index)} as a note name like E2 or F#3.");

    /// <summary>Sets every string from its note name (lowest first); refused with a plain sentence, and nothing changed, when one is not a note.</summary>
    public EditResult SetAll(IReadOnlyList<string> texts)
    {
        var read = new List<int>();
        for (int index = 0; index < StringCount; index++)
        {
            if (!NoteNames.TryParse(texts[index], out int pitch))
            {
                return NotANote(index);
            }

            read.Add(pitch);
        }

        pitches.Clear();
        pitches.AddRange(read);
        return EditResult.Done([]);
    }

    /// <summary>
    /// Makes the track have this many strings (3 to 10) by adding strings at, or taking them from, the low end or the high
    /// end. A string added is the one last taken off that end, when it still lies beyond the end string; else it is tuned a fourth (5 semitones) beyond that
    /// string, as a 7-string guitar adds its low B.
    /// Refused with a plain sentence, and nothing changed, when the count is out of range or a new string would be out of the MIDI range.
    /// </summary>
    public EditResult SetStringCount(int count, bool atLowEnd)
    {
        if (pitches.Count == 0)
        {
            return EditResult.Refused("This track has no strings.");
        }

        if (count < Tunings.MinimumStrings || count > Tunings.MostStrings)
        {
            return EditResult.Refused($"A track has {Tunings.MinimumStrings} to {Tunings.MostStrings} strings.");
        }

        var changed = new List<int>(pitches);
        var taken = atLowEnd ? takenLow : takenHigh;
        var stillTaken = new List<int>(taken);
        while (changed.Count < count)
        {
            int newPitch = AddedPitch(stillTaken, atLowEnd ? changed[0] : changed[^1], atLowEnd);
            if (newPitch < MusicLimits.LowestMidiNumber || newPitch > MusicLimits.HighestMidiNumber)
            {
                return EditResult.Refused($"A string added at the {(atLowEnd ? "low" : "high")} end would be out of range. Add it at the other end.");
            }

            changed.Insert(atLowEnd ? 0 : changed.Count, newPitch);
        }

        while (changed.Count > count)
        {
            int end = atLowEnd ? 0 : changed.Count - 1;
            stillTaken.Add(changed[end]);
            changed.RemoveAt(end);
        }

        if (atLowEnd)
        {
            lowEndStrings += changed.Count - pitches.Count;
        }

        pitches.Clear();
        pitches.AddRange(changed);
        taken.Clear();
        taken.AddRange(stillTaken);
        return EditResult.Done([]);
    }

    /// <summary>The pitch of the string added beyond <paramref name="endPitch"/>; the kept string it looks at is used up.</summary>
    private static int AddedPitch(List<int> stillTaken, int endPitch, bool atLowEnd)
    {
        int fourthBeyond = atLowEnd ? endPitch - NewStringStep : endPitch + NewStringStep;
        if (stillTaken.Count == 0)
        {
            return fourthBeyond;
        }

        int kept = stillTaken[^1];
        stillTaken.RemoveAt(stillTaken.Count - 1);
        bool isBeyond = atLowEnd ? kept < endPitch : kept > endPitch;
        return isBeyond ? kept : fourthBeyond;
    }

    private void ForgetTakenStrings()
    {
        takenLow.Clear();
        takenHigh.Clear();
    }

    /// <summary>True when a saved tuning has this name, in any letter case and with any number of strings (saving then asks first).</summary>
    public static bool IsSaved(string name) => TuningTool.Store.Find(name) is not null;

    /// <summary>Sets every string at once (lowest first); refused with a plain sentence, and nothing changed, when it is not 3 to 10 notes of the MIDI range.</summary>
    public EditResult SetTuning(IReadOnlyList<int> lowToHigh)
    {
        if (pitches.Count == 0)
        {
            return EditResult.Refused("This track has no strings.");
        }

        if (lowToHigh.Count < Tunings.MinimumStrings || lowToHigh.Count > Tunings.MostStrings)
        {
            return EditResult.Refused($"A track has {Tunings.MinimumStrings} to {Tunings.MostStrings} strings.");
        }

        if (lowToHigh.Any(pitch => pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber))
        {
            return EditResult.Refused($"Every string must be tuned between {NoteNames.ToName(MusicLimits.LowestMidiNumber)} and {NoteNames.ToName(MusicLimits.HighestMidiNumber)}.");
        }

        if (lowToHigh.Count != pitches.Count)
        {
            lowEndStrings = null;
        }

        ForgetTakenStrings();
        pitches.Clear();
        pitches.AddRange(lowToHigh);
        return EditResult.Done([]);
    }

    /// <summary>The pitch of each string now, lowest first.</summary>
    public IReadOnlyList<int> Pitches => pitches;

    /// <summary>Takes all strings from the named tuning (built in or saved); false when there is no such name for this track's number of strings.</summary>
    public bool ChooseNamed(string name)
    {
        int[]? found = Tunings.NamedFor(StringCount, isBass, HighestString).FirstOrDefault(tuning => tuning.Name == name).LowToHigh;
        found ??= SavedNames().Contains(name) ? TuningTool.Store.Find(name) : null;
        if (found is null)
        {
            return false;
        }

        ForgetTakenStrings();
        pitches.Clear();
        pitches.AddRange(found);
        lastNamed = (name, found);
        return true;
    }

    /// <summary>Keeps the strings as set now under the typed name (<see cref="TuningTool.Store"/>); refused with the store's sentence, and nothing saved, when the name or the tuning is not usable.</summary>
    public EditResult SaveAs(string name)
    {
        string problem = TuningTool.Store.Save(name, pitches);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // The list's own spelling of the name, which is the one it can select.
        string listed = SavedNames().First(saved => string.Equals(saved, name.Trim(), StringComparison.OrdinalIgnoreCase));
        lastNamed = (listed, [.. pitches]);
        return EditResult.Done([]);
    }

    /// <summary>The saved tunings that have this track's number of strings.</summary>
    private IEnumerable<string> SavedNames() => TuningTool.Store.Names.Where(name => TuningTool.Store.Find(name)?.Length == StringCount);

    /// <summary>The one-note MIDI for hearing a string as it sounds with the capo on it, on the track's own instrument; null when the string is not a MIDI key.</summary>
    public byte[]? HearMidi(int index) => EditorPlayback.PreviewPitchMidi(track, TuningPitches.Hear(pitches, capo)[index]);

    /// <summary>
    /// Runs the tuning through the editor's history (one undo step). When some notes cannot keep their sound the change comes
    /// back as a question: <paramref name="askKeepFrets"/> gets it, and on yes the change runs again keeping the frets.
    /// </summary>
    public EditResult Apply(EditorScreen screen, Func<string, bool>? askKeepFrets)
    {
        var command = new SetTuningCommand(trackIndex, pitches, capo, Keep, lowEndStrings, staffIndex);
        var result = screen.Apply(command);
        WasDeclined = false;
        if (!command.IsQuestion)
        {
            return result;
        }

        bool isKeepingFrets = askKeepFrets?.Invoke(result.Message) == true;
        WasDeclined = askKeepFrets is not null && !isKeepingFrets;
        if (!isKeepingFrets)
        {
            return EditResult.Refused("The tuning was not changed.");
        }

        return screen.Apply(new SetTuningCommand(trackIndex, pitches, capo, TuningKeep.Frets, lowEndStrings, staffIndex));
    }

    /// <summary>
    /// The tool dialog's way of Apply: one undo step, no question. When some notes cannot keep their sound the song stays as it is and the
    /// refusal lists them and says to choose Keep the frets.
    /// </summary>
    public EditResult ApplyWithoutQuestion(EditorScreen screen)
    {
        var command = new SetTuningCommand(trackIndex, pitches, capo, Keep, lowEndStrings, staffIndex);
        var result = screen.Apply(command);
        return command.IsQuestion ? EditResult.Refused($"{SetTuningCommand.WithoutQuestion(result.Message)} Nothing was changed; choose Keep the frets to write them anyway.") : result;
    }
}

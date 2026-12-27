using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a tuning or capo change keeps: the written frets (the notes sound different) or the sounding notes (frets and strings move).</summary>
public enum TuningKeep { Frets, Sound }

/// <summary>The pitch of each open string, for the tuning window's "hear" button.</summary>
public static class TuningPitches
{
    /// <summary>The sounding MIDI pitch of each open string with the capo on it, lowest string first (string 1 = index 0).</summary>
    public static int[] Hear(IReadOnlyList<int> lowToHigh, int capo) => lowToHigh.Select(pitch => pitch + capo).ToArray();
}

/// <summary>
/// Sets the number of strings (3 to 10), the tuning (lowest string first, MIDI pitches) and the capo (0 = off, else fret 1 to 12)
/// of a stringed track together. Keep.Sound moves every note to a string and fret where it sounds exactly the same;
/// when a note cannot, nothing changes and IsQuestion is true: the window asks whether to keep the frets, then runs the
/// command again with Keep.Frets. Keep.Frets leaves every note on its string and fret, so the notes sound different; a note
/// on a string that is taken off, or beyond the highest fret, refuses the change. Strings count from the lowest, so strings
/// added or taken off at the low end (<paramref name="lowEndStrings"/>: plus added, minus taken off) move every string number
/// by that many, with either choice; null = work it out from the open pitches of the old and the new tuning.
/// </summary>
public sealed class SetTuningCommand(int trackIndex, IReadOnlyList<int> lowToHigh, int capo, TuningKeep keep, int? lowEndStrings = null) : IEditCommand, ICarriesMarks
{
    private const int HighestCapo = 12;
    private const int MostPlacesListed = 8;
    private const int MostRetuned = 4; // semitones a string may be retuned and still count as the same string
    private const string KeepFretsQuestion = "Keep the frets instead?";

    private readonly ChordBoxTuning boxes = new();
    private BeatSnapshot? snapshot;
    private Tuning? oldTuning;
    private double oldCapo;
    private double oldShift;

    public string Description => keep == TuningKeep.Sound ? "Change tuning and keep the sound" : "Change tuning and keep the frets";

    public bool CarriesMarks => keep == TuningKeep.Sound;

    /// <summary>True when the last Apply was refused only because some notes cannot keep their sound (the message is the question).</summary>
    public bool IsQuestion { get; private set; }

    public EditResult Apply(Score score)
    {
        IsQuestion = false;
        string problem = Check(score);
        int shift = problem.Length == 0 ? lowEndStrings ?? MatchedShift(Tunings.LowToHigh(score.Tracks[trackIndex].Staves[0]), lowToHigh) : 0;
        if (problem.Length == 0)
        {
            problem = keep == TuningKeep.Frets ? CheckStrings(score.Tracks[trackIndex].Staves[0], shift) : "";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        var staff = track.Staves[0];
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Notes.Count > 0).ToList();
        // Read before the staff changes. Frets the song already uses above 24 stay usable, as in a batch run; a capo that is added takes them down.
        int highestFret = Repitcher.FretLimit(staff) - (capo - (int)staff.Capo);
        var placements = keep == TuningKeep.Sound ? PlaceAll(staff, track.Name, shift, highestFret) : null;
        if (keep == TuningKeep.Sound && placements is null)
        {
            IsQuestion = true;
            return EditResult.Refused(QuestionFor(staff, highestFret));
        }

        // A dead note has no pitch, so it cannot sound wrong.
        var soundBefore = beats.SelectMany(beat => beat.Notes).Where(note => !note.IsDead).ToDictionary(note => note, note => (int)note.RealValue);
        boxes.Plan(staff);
        snapshot = BeatSnapshot.Take(beats);
        (oldTuning, oldCapo, oldShift) = (staff.StringTuning, staff.Capo, staff.DisplayTranspositionPitch);
        var losses = new HandLosses();
        if (placements is not null)
        {
            losses = Repitcher.ApplyPlacements(staff, placements, 0, shift);
        }
        else
        {
            MoveStrings(beats, shift);
        }

        SetStaff(staff, NewTuning(track), capo);
        var wrong = keep == TuningKeep.Sound ? soundBefore.FirstOrDefault(entry => (int)entry.Key.RealValue != entry.Value).Key : null;
        if (wrong is not null)
        {
            Revert(staff);
            return EditResult.Refused($"A note in bar {wrong.Beat.Voice.Bar.Index + 1} would not sound right, so nothing was changed.");
        }

        // The check holds to the limit the notes were placed by.
        var result = BarRules.FinishAndCheck(snapshot, highestFret);
        if (!result.Success)
        {
            Revert(staff);
            return result;
        }

        NoteCommand.RefreshBars(snapshot.Bars);
        boxes.Write(staff, shift);
        string lost = losses.Sentence();
        return lost.Length > 0 ? result with { Message = lost } : result;
    }

    public void Undo(Score score)
    {
        boxes.Undo();
        Revert(score.Tracks[trackIndex].Staves[0]);
        NoteCommand.RefreshBars(snapshot!.Bars);
    }

    private string Check(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length > 0)
        {
            return problem;
        }

        var staff = score.Tracks[trackIndex].Staves[0];
        if (!staff.IsStringed)
        {
            return "This track has no strings, so it has no tuning.";
        }

        if (lowToHigh.Count < Tunings.MinimumStrings || lowToHigh.Count > Tunings.MostStrings)
        {
            return $"A track has {Tunings.MinimumStrings} to {Tunings.MostStrings} strings.";
        }

        if (lowToHigh.Any(pitch => pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber))
        {
            return $"Every string must be tuned between {NoteNames.ToName(MusicLimits.LowestMidiNumber)} and {NoteNames.ToName(MusicLimits.HighestMidiNumber)}.";
        }

        if (capo < 0 || capo > HighestCapo)
        {
            return $"The capo goes on fret 1 to {HighestCapo}, or off.";
        }

        bool unchanged = lowToHigh.SequenceEqual(Tunings.LowToHigh(staff)) && capo == (int)staff.Capo;
        return unchanged ? "The tuning and the capo are already like this." : "";
    }

    /// <summary>
    /// For a typed tuning: how many strings came at the low end (minus = went), found by laying the old open strings against the
    /// new ones where their pitches differ least. The same number of strings gives 0, and so does another instrument's tuning,
    /// where no place brings the strings close (then the strings count as added or taken off at the high end).
    /// </summary>
    internal static int MatchedShift(int[] oldPitches, IReadOnlyList<int> newPitches)
    {
        int difference = newPitches.Count - oldPitches.Length;
        IEnumerable<int> Differences(int shift) => oldPitches
            .Select((pitch, index) => (Pitch: pitch, NewIndex: index + shift))
            .Where(entry => entry.NewIndex >= 0 && entry.NewIndex < newPitches.Count)
            .Select(entry => Math.Abs(newPitches[entry.NewIndex] - entry.Pitch));
        int closest = Enumerable.Range(Math.Min(difference, 0), Math.Abs(difference) + 1).OrderBy(shift => Differences(shift).Sum()).ThenBy(Math.Abs).First();
        return Differences(closest).All(semitones => semitones <= MostRetuned) ? closest : 0;
    }

    /// <summary>Keep frets: a note must still have its string (a place is named by bar and beat), and the second note of a trill a fret.</summary>
    private string CheckStrings(Staff staff, int shift)
    {
        var lost = AllNotes(staff).Where(note => note.String + shift < 1 || note.String + shift > lowToHigh.Count).ToList();
        if (lost.Count > 0)
        {
            return $"{Count(lost.Count, "note is", "notes are")} on a string the new tuning does not have ({PlacesOf(lost)}).";
        }

        // The second note keeps its fret too, so only a higher capo can take it away.
        var trills = AllNotes(staff).Where(note => note.IsTrill && IsNewlyTooHigh((int)(note.TrillValue - note.StringTuning), staff)).ToList();
        return trills.Count == 0 ? "" : $"The second note of a trill would be above fret {HighestFret} ({PlacesOf(trills)}).";
    }

    /// <summary>A fret above the limit of the new capo that was not above the limit of the old one.</summary>
    private bool IsNewlyTooHigh(int fret, Staff staff) => fret > HighestFret && fret <= BarRules.HighestFret(staff);

    /// <summary>Keep frets, before the staff gets its new tuning: every note moves along with its string, and a trill's second note with its pitch.</summary>
    private void MoveStrings(List<Beat> beats, int shift)
    {
        var openPitches = Hear();
        foreach (var beat in beats)
        {
            var moves = beat.Notes.Where(note => note.IsStringed).Select(note => (Note: note, String: (int)note.String + shift, Fret: (int)note.Fret)).ToList();
            moves.ForEach(move => StaffPitch.ShiftTrill(move.Note, openPitches[move.String - 1] - (int)move.Note.StringTuning));
            NoteCommand.PlaceNotes(beat, moves, shift);
        }
    }

    /// <summary>"1 note is", "3 notes are".</summary>
    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    /// <summary>The places of the notes as "bar 2, beat 3; bar 4, beat 1", at most <see cref="MostPlacesListed"/>, then "and 5 more".</summary>
    internal static string PlacesOf(IReadOnlyList<Note> notes) => EditorToolbar.PlaceList(notes.Select(note => note.Beat), MostPlacesListed);

    /// <summary>Where every note goes to keep its sound, or null when a note cannot be placed.</summary>
    private Dictionary<Note, Placement>? PlaceAll(Staff staff, string trackName, int shift, int highestFret)
    {
        try
        {
            return new StringPlacer(staff, trackName ?? "", 0, Hear(), highestFret, shift).PlaceAll();
        }
        catch (PitchException)
        {
            return null;
        }
    }

    /// <summary>The question for the window: lists the notes that fit no string of the new tuning (at least one: a clash of chords counts as one).</summary>
    private string QuestionFor(Staff staff, int highestFret)
    {
        var openPitches = Hear();
        int transposition = (int)staff.TranspositionPitch;
        bool Fits(Note note)
        {
            int written = (int)MusicReader.TieStart(note).RealValue + transposition;
            return openPitches.Any(open => written - open >= 0 && written - open <= highestFret);
        }

        var unfit = AllNotes(staff).Where(note => !note.IsDead && !Fits(note)).ToList();
        string cannot = unfit.Count <= 1 ? "1 note cannot keep its sound" : $"{unfit.Count} notes cannot keep their sound";
        string places = unfit.Count == 0 ? "" : $" ({PlacesOf(unfit)})";
        return $"{cannot}{places}. {KeepFretsQuestion}";
    }

    /// <summary>The question's sentence without its closing question, for a caller that cannot ask.</summary>
    internal static string WithoutQuestion(string question) => question.EndsWith(KeepFretsQuestion, StringComparison.Ordinal) ? question[..^KeepFretsQuestion.Length].TrimEnd() : question;

    private int HighestFret => MusicLimits.HighestFret - capo;

    private int[] Hear() => TuningPitches.Hear(lowToHigh, capo);

    private Tuning NewTuning(Track track)
    {
        string name = Tunings.NameOf([.. lowToHigh], Tunings.IsBass(track));
        return new Tuning(name, lowToHigh.Reverse().Select(pitch => (double)pitch).ToList(), name == "Standard");
    }

    private static IEnumerable<Note> AllNotes(Staff staff) =>
        staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => note.IsStringed);

    private static void SetStaff(Staff staff, Tuning tuning, double newCapo)
    {
        // A staff that shows the shapes of the hand follows the new capo and keeps its own octave.
        bool showsShapes = TrackLayout.ShowsShapes(staff);
        double capoMove = newCapo - staff.Capo;
        staff.StringTuning = tuning;
        staff.Capo = newCapo;
        if (showsShapes)
        {
            staff.DisplayTranspositionPitch += capoMove;
        }
    }

    private void Revert(Staff staff)
    {
        snapshot!.Restore();
        SetStaff(staff, oldTuning!, oldCapo);
        staff.DisplayTranspositionPitch = oldShift;
        BarRules.Finish(snapshot.Bars);
    }
}

/// <summary>
/// What a change of tuning does to the chord boxes of the track. A box that was drawn from the beat's notes (its frets are the notes' frets, with no barre) follows the notes:
/// it is drawn again from them on the new strings ("Keep the sound" moves the dots with the notes). Any other box is kept as a drawing and flagged
/// (<see cref="ChordNaming.BoxTuningFlag"/> and the strings it was drawn for): its window says "Tuning changed" until the box is edited or those strings are back.
/// Boxes are written after the notes moved; an undo puts every box back.
/// </summary>
internal sealed class ChordBoxTuning
{
    private readonly List<(Beat Beat, string Name)> followingNotes = [];
    private readonly List<Beat> keptAsDrawing = [];
    private readonly List<(Beat Beat, string? ChordId)> before = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];
    private string stringsBefore = "";

    /// <summary>True when the id is that of a box drawn for other strings than the staff has now. An id of an older save names no strings: it always counts.</summary>
    public static bool IsDrawnForOtherStrings(string? chordId, Staff staff)
    {
        var (isFlagged, strings) = FlagOf(chordId);
        return isFlagged && strings != StringsOf(staff);
    }

    /// <summary>The open strings with the capo, lowest first, as the ending of a flagged box holds them ("40.45.50.55.59.64").</summary>
    private static string StringsOf(Staff staff) =>
        string.Join(".", Tunings.LowToHigh(staff).Select(open => (open + (int)staff.Capo).ToString(CultureInfo.InvariantCulture)));

    private static (bool IsFlagged, string Strings) FlagOf(string? chordId)
    {
        int at = chordId?.LastIndexOf(ChordNaming.BoxTuningFlag, StringComparison.Ordinal) ?? -1;
        if (at < 0)
        {
            return (false, "");
        }

        // The chord list may have put ":2" behind the ending.
        string rest = chordId![(at + ChordNaming.BoxTuningFlag.Length)..].Split(':')[0];
        return (true, rest.TrimStart('='));
    }

    /// <summary>Sorts the beats with a chord box by how the box was made; call before the tuning changes.</summary>
    public void Plan(Staff staff)
    {
        followingNotes.Clear();
        keptAsDrawing.Clear();
        stringsBefore = StringsOf(staff);
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        foreach (var beat in beats.Where(beat => ChordBox.Of(beat.Chord) is not null))
        {
            var box = ChordBox.Of(beat.Chord)!;
            bool isFromNotes = beat.Notes.Count > 0 && box.Barre is null && box.Frets.SequenceEqual(ChordBox.FromNotes(beat, box.Name).Frets);
            if (isFromNotes)
            {
                followingNotes.Add((beat, beat.Chord!.Name));
            }
            else
            {
                keptAsDrawing.Add(beat);
            }
        }
    }

    /// <summary>Writes the boxes after the tuning changed; <paramref name="shift"/> strings were added at the low end (minus = taken off).</summary>
    public void Write(Staff staff, int shift)
    {
        before.Clear();
        addedChords.Clear();
        foreach (var (beat, name) in followingNotes)
        {
            before.Add((beat, beat.ChordId));
            beat.ChordId = ChordNaming.AddBoxChord(staff, ChordBox.FromNotes(beat, name).ToChord(), addedChords);
        }

        var flaggedIds = new Dictionary<string, string>();
        string stringsNow = StringsOf(staff);
        foreach (var beat in keptAsDrawing)
        {
            // A box flagged before keeps the strings it was first drawn for.
            var (isFlagged, drawnFor) = FlagOf(beat.ChordId);
            drawnFor = isFlagged ? drawnFor : stringsBefore;
            bool isBack = drawnFor == stringsNow;
            // It stays as it is when its strings do not move and its flag is right already.
            if (shift == 0 && isFlagged != isBack)
            {
                continue;
            }

            if (!flaggedIds.TryGetValue(beat.ChordId!, out string? flaggedId))
            {
                var drawing = ChordNaming.Renamed(beat.Chord!, beat.Chord!.Name);
                ShiftStrings(drawing, shift);
                string strings = drawnFor.Length > 0 ? $"={drawnFor}" : "";
                string ending = isBack ? "" : ChordNaming.BoxTuningFlag + strings;
                flaggedId = ChordNaming.AddBoxChord(staff, drawing, addedChords, ending);
                flaggedIds[beat.ChordId!] = flaggedId;
            }

            before.Add((beat, beat.ChordId));
            beat.ChordId = flaggedId;
        }
    }

    /// <summary>A drawn box lists the highest string first, so strings at the low end are at the end of the list.</summary>
    private static void ShiftStrings(Chord chord, int shift)
    {
        for (int added = 0; added < shift; added++)
        {
            chord.Strings.Add(-1);
        }

        for (int gone = 0; gone < -shift && chord.Strings.Count > 0; gone++)
        {
            chord.Strings.RemoveAt(chord.Strings.Count - 1);
        }
    }

    public void Undo()
    {
        foreach (var (beat, chordId) in before)
        {
            beat.ChordId = chordId;
        }

        foreach (var (staff, id) in addedChords)
        {
            staff.Chords!.Delete(id);
        }

        before.Clear();
        addedChords.Clear();
    }
}

/// <summary>Puts the capo on a fret (1 to 12) or takes it off (0), keeping the frets or the sound as <see cref="SetTuningCommand"/> does.</summary>
public sealed class SetCapoCommand(int trackIndex, int capo, TuningKeep keep) : IEditCommand, ICarriesMarks
{
    private SetTuningCommand? inner;

    public string Description => capo == 0 ? "Take the capo off" : $"Put the capo on fret {capo}";

    public bool CarriesMarks => keep == TuningKeep.Sound;

    /// <summary>True when the last Apply was refused only because some notes cannot keep their sound.</summary>
    public bool IsQuestion => inner?.IsQuestion ?? false;

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckPitched(score, trackIndex);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var staff = score.Tracks[trackIndex].Staves[0];
        inner = new SetTuningCommand(trackIndex, staff.IsStringed ? Tunings.LowToHigh(staff) : [], capo, keep);
        return inner.Apply(score);
    }

    public void Undo(Score score) => inner!.Undo(score);
}

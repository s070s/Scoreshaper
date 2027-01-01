using AlphaTab.Model;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using MidiTuning = GuitarProWizard.Core.Midi.Tuning;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Refret selected notes: every selected note keeps its sounding pitch and gets a new string and fret inside a string range (string numbers as Guitar Pro
/// shows them, 1 = the highest string) and a fret area. The strings come from TabPlanner (<see cref="StaffPitch.ChooseStrings"/>), so a chord keeps
/// its notes on different strings near one hand position; with more than one beat selected the strings of each voice are chosen together
/// (<see cref="TabPlanner.PlaceVoice"/>). Notes joined by a hammer-on, pull-off or slide get one string (<see cref="JoinedNotes"/>). A beat moves only when every one of its selected notes fits the range and the area; else its
/// notes stay where they are (also when the new places would stretch the hand further than it reaches, beside fretted notes that stay), as do tied notes, harmonics and notes of a track without strings, and the message says how many stayed. Every moved note is
/// checked to sound exactly as before (<see cref="MovePlanner.Write"/>). A dead note (x) has no pitch: it stays on its string inside the range, else goes to a free one on
/// fret 0, and never holds its beat back. Refused with a sentence when no note can move.
/// </summary>
public sealed class RefretCommand(IReadOnlyList<SelectedItem> selected, int highestString, int lowestString, int lowestFret, int highestFret) : IEditCommand, ICarriesMarks
{
    // An open pitch no note reaches: a string that is taken keeps its place in the list, but nothing can go on it.
    private const int ClosedString = 1000;
    private const string TiedStay = "Refret leaves tied notes and harmonics where they are";

    private BeatSnapshot? snapshot;

    public string Description => "Refret notes";

    public EditResult Apply(Score score)
    {
        if (highestString > lowestString)
        {
            return EditResult.Refused("The highest string must have a lower number than the lowest string (string 1 is the highest).");
        }

        if (lowestFret > highestFret)
        {
            return EditResult.Refused("The lowest fret must not be above the highest fret.");
        }

        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, selected, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var plan = new List<(Beat Beat, List<NoteMove> Moves)>();
        var stayed = PlanBeats(notesByBeat, plan);
        int moved = plan.Sum(entry => entry.Moves.Count);
        if (moved == 0)
        {
            return EditResult.Refused(NothingMoved(stayed, notesByBeat));
        }

        // How long each ringing note sounds, read before the notes move to other strings.
        var ringEnds = plan.Select(entry => entry.Beat.Voice.Bar.Staff).Distinct()
            .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsLetRing)
            .ToDictionary(note => note, RingEnd);
        var result = MovePlanner.Write(plan, out snapshot);
        if (!result.Success)
        {
            return result;
        }

        int shortened = ringEnds.Count(entry => RingEnd(entry.Key) < entry.Value);
        string message = string.Join(" ", new[] { Sentence(moved, stayed), ShortenedSentence(shortened), result.Message }.Where(sentence => sentence.Length > 0));
        return result with { Message = message };
    }

    /// <summary>
    /// Where a note with Let ring stops sounding (in playback ticks of the song): at the next note on its string in its voice, else after the length of its
    /// bar. A note without Let ring ends where it starts, so it holds no string for a later beat.
    /// </summary>
    private static int RingEnd(Note note)
    {
        int start = (int)note.Beat.AbsolutePlaybackStart;
        if (!note.IsLetRing)
        {
            return start;
        }

        int latest = start + (int)note.Beat.Voice.Bar.MasterBar.CalculateDuration();
        for (var beat = note.Beat.NextBeat; beat is not null && beat.AbsolutePlaybackStart < latest; beat = beat.NextBeat)
        {
            if (beat.Notes.Any(other => other.String == note.String))
            {
                return (int)beat.AbsolutePlaybackStart;
            }
        }

        return latest;
    }

    private static string ShortenedSentence(int count)
    {
        if (count == 0)
        {
            return "";
        }

        return count == 1
            ? "1 ringing note now stops earlier, because its string is needed."
            : $"{count} ringing notes now stop earlier, because their string is needed.";
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>The selected notes that stay: tied notes and harmonics, which Refret never moves, and notes that found no place.</summary>
    private sealed record Stayed(int TiedOrHarmonic, int WithoutPlace);

    /// <summary>Plans the beats that can move whole; the selected notes that stay are returned.</summary>
    private Stayed PlanBeats(Dictionary<Beat, List<Note>> notesByBeat, List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        var movableByBeat = notesByBeat.ToDictionary(entry => entry.Key, entry => entry.Value.Where(note => !MovePlanner.IsDeadNote(note) && MovePlanner.CheckMovable(note).Length == 0).ToList());
        var deadByBeat = notesByBeat.ToDictionary(entry => entry.Key, entry => entry.Value.Where(IsFreeDeadNote).ToList());
        var pitches = movableByBeat.Values.SelectMany(notes => notes).ToDictionary(note => note, note => (int)note.RealValue);
        var oneString = JoinedNotes.OneStringFor(pitches, IsInArea, IsInRange, AreaMiddle);
        var groups = JoinedNotes.GroupsOf(pitches.Keys);
        var stuck = groups.Where(group => group.Any(note => pitches.ContainsKey(note) && !oneString.ContainsKey(note)))
            .SelectMany(group => group.Select(note => note.Beat)).ToHashSet();
        // A beat that cannot move holds the beats joined with it back, so the planning starts again until no more beats are held.
        while (true)
        {
            plan.Clear();
            var placed = new Dictionary<Note, int>();
            var failed = new List<Beat>();
            foreach (var voice in movableByBeat.Keys.Where(beat => !stuck.Contains(beat)).GroupBy(beat => beat.Voice.Bar.Staff).SelectMany(staff => staff.GroupBy(beat => beat.Voice.Index)))
            {
                var beats = voice.OrderBy(beat => beat.AbsolutePlaybackStart).ToList();
                // One beat alone is placed near the hand, as before.
                var voicePlan = movableByBeat.Count > 1 || HasRingingBefore(beats[0]) ? PlanVoice(beats, movableByBeat, oneString, placed) : new Dictionary<Note, int>();
                failed.AddRange(beats.Where(beat => !TryPlan(beat, movableByBeat[beat], deadByBeat[beat], oneString, voicePlan, placed, plan)));
            }

            var held = groups.Where(group => group.Any(note => failed.Contains(note.Beat))).SelectMany(group => group.Select(note => note.Beat)).ToList();
            stuck.UnionWith(failed);
            int before = stuck.Count;
            stuck.UnionWith(held);
            if (stuck.Count == before)
            {
                break;
            }
        }

        int unmovable = notesByBeat.Values.Sum(notes => notes.Count(note => !MovePlanner.IsDeadNote(note))) - pitches.Count;
        return new Stayed(unmovable, movableByBeat.Where(entry => stuck.Contains(entry.Key)).Sum(entry => entry.Value.Count));
    }

    private static bool HasRingingBefore(Beat beat)
    {
        int start = (int)beat.AbsolutePlaybackStart;
        return VoiceNotesBefore(beat).Any(note => RingEnd(note) > start);
    }

    /// <summary>The notes of the beat's voice that start before it, in its bar and the bar before (no note rings longer than one bar).</summary>
    private static IEnumerable<Note> VoiceNotesBefore(Beat beat)
    {
        for (var earlier = beat.PreviousBeat; earlier is not null && earlier.Voice.Bar.Index >= beat.Voice.Bar.Index - 1; earlier = earlier.PreviousBeat)
        {
            foreach (var note in earlier.Notes)
            {
                yield return note;
            }
        }
    }

    private static bool IsFreeDeadNote(Note note) => note.IsDead && note.Beat.Voice.Bar.Staff.IsStringed && ChordWriting.IsRemovable(note);

    /// <summary>
    /// The strings for the free notes of the beats of one voice (in time order), chosen for all beats together; a beat has no entry, or a note
    /// no string, where nothing fits.
    /// </summary>
    private Dictionary<Note, int> PlanVoice(
        List<Beat> beats, Dictionary<Beat, List<Note>> movableByBeat, Dictionary<Note, int> oneString, Dictionary<Note, int> placed)
    {
        var staff = beats[0].Voice.Bar.Staff;
        int highest = Math.Min(highestFret, BarRules.HighestFret(staff));
        // Every moment names all strings in the same order, so a string one moment rings on is the same one in the next.
        var strings = Enumerable.Range(1, staff.Tuning.Count)
            .OrderByDescending(number => StaffPitch.OpenPitch(staff, number))
            .ThenByDescending(number => number)
            .ToList();
        var chosenBeats = new List<(Beat Beat, List<Note> Notes, List<int> Pitches, MidiTuning Tuning)>();
        foreach (var beat in beats)
        {
            var movable = movableByBeat[beat];
            var free = movable.Where(note => !oneString.ContainsKey(note)).ToList();
            if (free.Count == 0)
            {
                continue;
            }

            var taken = TakenStrings(beat, movable, [], oneString, MovePlanner.StringsOfOtherVoices(beat, movable, placed));
            var tuning = new MidiTuning([.. strings.Select(number => taken.Contains(number) ? ClosedString : StaffPitch.OpenPitch(staff, number))]);
            var pitches = free.Select(note => (int)note.RealValue + (int)staff.TranspositionPitch).ToList();
            // A beat that cannot move whole stays, so it must not pull the hand to where one of its notes would fit.
            if (TabPlanner.PlaceChord(pitches, tuning, 0, lowestFret, highest).Contains(null))
            {
                continue;
            }

            chosenBeats.Add((beat, free, pitches, tuning));
        }

        // A note that rings on keeps its new string busy up to the first of these beats that starts when it has stopped.
        var starts = chosenBeats.Select(chosen => (int)chosen.Beat.AbsolutePlaybackStart).ToList();
        var placedHere = chosenBeats.SelectMany(chosen => chosen.Notes).ToHashSet();
        var moments = chosenBeats.Select((chosen, index) => new VoiceMoment(
            index,
            chosen.Pitches,
            chosen.Notes.Select(note => starts.Count(start => start < RingEnd(note))).ToList(),
            chosen.Tuning,
            HeldStringsAt(chosen.Beat, placedHere, oneString, strings),
            chosen.Notes.Select(FingerNeed.Of).ToList())).ToList();

        int before = StaffPitch.HandPositionBefore(beats[0]);
        int? startHand = AreaMiddle is null && before > 0 ? before : null;
        var places = TabPlanner.PlaceVoice(moments, startHand, lowestFret, highest);

        var chosen = new Dictionary<Note, int>();
        for (int moment = 0; moment < places.Count; moment++)
        {
            var notes = chosenBeats[moment].Notes;
            for (int index = 0; index < notes.Count; index++)
            {
                if (places[moment][index] is { } place)
                {
                    chosen[notes[index]] = strings[place.String - 1];
                }
            }
        }

        return chosen;
    }

    /// <summary>
    /// The strings (numbers in <paramref name="strings"/> from 1) that ringing notes which are not chosen here still hold at the beat: notes that are not
    /// selected, that stay, or that are joined to their string.
    /// </summary>
    private static List<int> HeldStringsAt(Beat beat, HashSet<Note> placedHere, Dictionary<Note, int> oneString, List<int> strings)
    {
        int start = (int)beat.AbsolutePlaybackStart;
        return [.. VoiceNotesBefore(beat)
            .Where(note => !placedHere.Contains(note) && RingEnd(note) > start)
            .Select(note => strings.IndexOf(oneString.GetValueOrDefault(note, (int)note.String)) + 1)];
    }

    /// <summary>Adds the beat's changes to the plan; false when one of its notes has no place.</summary>
    private bool TryPlan(
        Beat beat, List<Note> movable, List<Note> dead, Dictionary<Note, int> oneString, Dictionary<Note, int> voicePlan, Dictionary<Note, int> placed,
        List<(Beat Beat, List<NoteMove> Moves)> plan)
    {
        if (movable.Count == 0 && dead.Count == 0)
        {
            return true;
        }

        var moves = PlanForOneHand(beat, movable, dead, oneString, voicePlan, MovePlanner.StringsOfOtherVoices(beat, movable, placed));
        if (moves is null)
        {
            return false;
        }

        moves.ForEach(move => placed[move.Note] = move.String);

        var changes = moves.Where(move => move.String != (int)move.Note.String || move.Fret != (int)move.Note.Fret).ToList();
        if (changes.Count > 0)
        {
            plan.Add((beat, changes));
        }

        return true;
    }

    /// <summary>
    /// The places of <see cref="PlanBeat"/>, unless they tear the chord apart around the notes that stay: then the hand is tried at those notes,
    /// and null when that does not help either.
    /// </summary>
    private List<NoteMove>? PlanForOneHand(
        Beat beat, List<Note> movable, List<Note> dead, Dictionary<Note, int> oneString, Dictionary<Note, int> voicePlan, List<int> otherVoices)
    {
        var moves = PlanBeat(beat, movable, dead, oneString, voicePlan, otherVoices, HandPosition(beat));
        if (moves is null || !TearsApart(beat, moves))
        {
            return moves;
        }

        var staying = StayingFrets(beat, moves);
        int middle = Math.Clamp((staying.Min() + staying.Max()) / 2, lowestFret, highestFret);
        moves = PlanBeat(beat, movable, dead, oneString, new Dictionary<Note, int>(), otherVoices, middle);
        return moves is null || TearsApart(beat, moves) ? null : moves;
    }

    /// <summary>The frets of the fretted notes that keep their place: tied notes, harmonics and notes that are not selected.</summary>
    private static List<int> StayingFrets(Beat beat, List<NoteMove> moves)
    {
        var moved = moves.Select(move => move.Note).ToHashSet();
        return [.. beat.Notes.Where(note => !moved.Contains(note) && !note.IsDead && note.Fret > 0).Select(note => (int)note.Fret)];
    }

    /// <summary>Whether the new places put the chord further apart than a hand reaches, and further than it is now.</summary>
    private static bool TearsApart(Beat beat, List<NoteMove> moves)
    {
        var staying = StayingFrets(beat, moves);
        if (staying.Count == 0)
        {
            return false;
        }

        int before = ChordSearch.StretchOf(beat.Notes.Where(note => !note.IsDead).Select(note => (int)note.Fret));
        int after = ChordSearch.StretchOf(staying.Concat(moves.Where(move => !move.Note.IsDead).Select(move => move.Fret)));
        return after > ChordSearch.HandStretch && after > before;
    }

    /// <summary>The new places of the beat's notes, or null when a sounding one has none inside the range and the area. The sounding notes are placed first.</summary>
    private List<NoteMove>? PlanBeat(
        Beat beat, List<Note> movable, List<Note> dead, Dictionary<Note, int> oneString, Dictionary<Note, int> voicePlan, List<int> otherVoices, int hand)
    {
        var moves = PlaceSounding(beat, movable, [], oneString, voicePlan, otherVoices, hand);
        bool isInTheWay = moves is null || moves.Any(move => dead.Any(note => (int)note.String == move.String));
        if (dead.Count > 0 && isInTheWay)
        {
            moves = PlaceSounding(beat, movable, dead, oneString, voicePlan, otherVoices, hand);
        }

        return moves is not null && TryPlaceDeadNotes(beat, dead, moves) ? moves : null;
    }

    /// <summary>A dead note inside the string range stays; else it takes a free string of the range on fret 0; false when a sounding note has its string and there is none.</summary>
    private bool TryPlaceDeadNotes(Beat beat, List<Note> dead, List<NoteMove> moves)
    {
        var staff = beat.Voice.Bar.Staff;
        var used = beat.Notes.Except(dead).Except(moves.Select(move => move.Note)).Select(note => (int)note.String)
            .Concat(moves.Select(move => move.String)).ToHashSet();
        var homeless = dead.Where(note => used.Contains((int)note.String) || !IsInRange(staff, (int)note.String)).ToList();
        used.UnionWith(dead.Except(homeless).Select(note => (int)note.String));
        foreach (var note in homeless)
        {
            int free = Enumerable.Range(1, staff.Tuning.Count).FirstOrDefault(number => IsInRange(staff, number) && !used.Contains(number));
            if (free == 0 && used.Contains((int)note.String))
            {
                return false;
            }

            used.Add(free == 0 ? (int)note.String : free);
            if (free != 0)
            {
                moves.Add(new NoteMove(note, (int)note.RealValueWithoutHarmonic, free, 0));
            }
        }

        return true;
    }

    /// <summary>The new place of each sounding note, the strings of <paramref name="freed"/> counting as free; null when one of them has none.</summary>
    private List<NoteMove>? PlaceSounding(
        Beat beat, List<Note> movable, List<Note> freed, Dictionary<Note, int> oneString, Dictionary<Note, int> voicePlan, List<int> otherVoices, int hand)
    {
        var staff = beat.Voice.Bar.Staff;
        var moves = movable.Where(oneString.ContainsKey)
            .Select(note => new NoteMove(note, (int)note.RealValue, oneString[note], StaffPitch.FretFor(staff, oneString[note], (int)note.RealValue))).ToList();
        var free = movable.Where(note => !oneString.ContainsKey(note)).ToList();
        var taken = TakenStrings(beat, movable, freed, oneString, otherVoices);

        var pitches = free.Select(note => (int)note.RealValue).ToList();
        bool TrillFits(int index, int number) => StaffPitch.TrillFits(free[index], staff, StaffPitch.FretFor(staff, number, pitches[index]));
        bool IsPlanned(Note note, int index) =>
            voicePlan.TryGetValue(note, out int planned) && !taken.Contains(planned) && TrillFits(index, planned);
        var strings = free.Select(IsPlanned).All(fits => fits)
            ? free.Select(note => (int?)voicePlan[note]).ToArray()
            : StaffPitch.ChooseStrings(staff, pitches, taken, hand, TrillFits, lowestFret, highestFret, [.. free.Select(FingerNeed.Of)]);
        if (strings.Any(chosen => chosen is null))
        {
            return null;
        }

        moves.AddRange(free.Select((note, index) => new NoteMove(note, pitches[index], strings[index]!.Value, StaffPitch.FretFor(staff, strings[index]!.Value, pitches[index]))));
        return moves;
    }

    /// <summary>The strings a free note of the beat cannot use: held by notes that stay or are joined, outside the range, or used by another voice.</summary>
    private HashSet<int> TakenStrings(Beat beat, List<Note> movable, List<Note> freed, Dictionary<Note, int> oneString, List<int> otherVoices)
    {
        var staff = beat.Voice.Bar.Staff;
        var taken = beat.Notes.Except(movable).Except(freed).Select(note => (int)note.String).ToHashSet();
        taken.UnionWith(movable.Where(oneString.ContainsKey).Select(note => oneString[note]));
        taken.UnionWith(Enumerable.Range(1, staff.Tuning.Count).Where(number => !IsInRange(staff, number)));
        taken.UnionWith(otherVoices);
        return taken;
    }

    private bool IsInArea(int fret) => fret >= lowestFret && fret <= highestFret;

    private bool IsInRange(Staff staff, int stringNumber)
    {
        int label = StaffPitch.Label(staff, stringNumber);
        return label >= highestString && label <= lowestString;
    }

    private int? AreaMiddle => lowestFret > 0 || highestFret < MusicLimits.HighestFret ? (lowestFret + highestFret) / 2 : null;

    /// <summary>The middle of the fret area when one is given, else where the hand was before this beat.</summary>
    private int HandPosition(Beat beat) =>
        AreaMiddle ?? StaffPitch.HandPositionBefore(beat);

    private static string Sentence(int moved, Stayed stayed)
    {
        string movedWords = $"{Counts.Of(moved, "note")} moved to another string or fret and {(moved == 1 ? "keeps its" : "keep their")} pitch.";
        string tied = stayed.TiedOrHarmonic == 0 ? ""
            : $"{stayed.TiedOrHarmonic} {(stayed.TiedOrHarmonic == 1 ? "tied note or harmonic" : "tied notes or harmonics")} stayed";
        string noPlace = stayed.WithoutPlace == 0 ? "" : $"{Counts.Of(stayed.WithoutPlace, "note")} found no place and stayed";
        string kept = string.Join(", ", new[] { tied, noPlace }.Where(words => words.Length > 0));
        return kept.Length == 0 ? movedWords : $"{movedWords} {kept}.";
    }

    private static string NothingMoved(Stayed stayed, Dictionary<Beat, List<Note>> notesByBeat)
    {
        if (RefretTool.IsWithoutStrings(notesByBeat.Keys))
        {
            return RefretTool.WithoutStrings;
        }

        if (stayed.WithoutPlace > 0)
        {
            return "No note could move inside that string range and fret area, so nothing was changed.";
        }

        if (stayed.TiedOrHarmonic == 0)
        {
            return "The selected notes are already as the string range and fret area ask, so nothing was changed.";
        }

        return stayed.TiedOrHarmonic == notesByBeat.Values.Sum(notes => notes.Count)
            ? $"{TiedStay}, so nothing was changed."
            : $"The other selected notes are already as the string range and fret area ask, and {TiedStay}, so nothing was changed.";
    }
}

using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the commands that give the selected notes new pitches (a scale remap, a pitch remap) share. Every new pitch is worked out from
/// the original pitches before anything moves, so one note never changes what another becomes; two notes that land on the same pitch at
/// the same time stay two notes, each on a string of its own. A note whose pitch does not change is left alone. Tied notes change only
/// together: every note of the tie selected, all getting the same pitch, on the string they are on, or where that has no fret for it, on one string
/// that is free in all their beats. On a track without strings (piano,
/// strings, flute) the note just gets the new pitch, and two notes of different pitch never get the same one. A beat where a changed note has no
/// playable string or fret, is half of a tie, a harmonic or a drum hit, is skipped whole (nothing of it is written,
/// nor of the other beats of its ties) and named with the fix in the result's message; the other beats are changed. Nothing is written
/// when every beat is skipped. A command with a scale rule also fits the height of a bend to it (<see cref="BendInScale"/>), so a bent note
/// reaches a pitch of the rule too; a bend that would grow past the track's bend limit skips its beat.
/// </summary>
public abstract class RemapNotesCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private readonly RenewedChordNames renewedNames = new();

    private BeatSnapshot? snapshot;
    private SecondVoiceWrite? secondVoice;
    private List<BeatChange> resized = [];

    /// <summary>Beats of a track without strings where two notes would get the same pitch.</summary>
    private protected HashSet<Beat> EqualNoteBeats { get; } = [];

    /// <summary>Beats of ties that are selected whole and cannot be played with their new pitch.</summary>
    private readonly HashSet<Beat> unplayableTieBeats = [];

    /// <summary>The new string of each note of a tie whose own string has no fret for the new pitch.</summary>
    private readonly Dictionary<Note, int> tieStrings = [];

    /// <summary>What a run does, worked out before anything changes.</summary>
    private sealed record PitchPlan(
        Dictionary<Note, int> NewPitches, List<(Beat Beat, List<NoteMove> Moves)> Beats, SecondVoiceWrite Overflow, Dictionary<Note, int> SecondNotes, List<Beat> Skipped, List<NewBend> Bends);

    public abstract string Description { get; }

    /// <summary>Whether the last run left beats out because their new pitches could not be played.</summary>
    public bool LeftBeatsOut { get; private set; }

    /// <summary>Whether the last run left a beat of a track with strings out because no string and fret plays its new pitches.</summary>
    private protected bool HasBeatsWithoutPlace { get; private set; }

    /// <summary>Whether a note that finds no free string of its beat may go to voice 2 of the bar (only when voice 2 is empty).</summary>
    protected virtual bool CanUseSecondVoice => false;

    /// <summary>The empty-selection sentence: what "nothing changed" means for this command.</summary>
    protected abstract string NothingChangesSentence { get; }

    /// <summary>Called once with the selected notes by beat before any new pitch is asked for, for a command whose pitches depend on the other beats.</summary>
    protected virtual void Prepare(Dictionary<Beat, List<Note>> notesByBeat)
    {
    }

    /// <summary>
    /// The beats whose selected notes are replaced by a different number of notes (taken out and put in, as Chord builder does) instead of
    /// getting a new pitch each; a beat that cannot take it is added to <paramref name="skipped"/>. Called after <see cref="Prepare"/>; the new pitch of
    /// such a beat's notes from <see cref="NewPitches"/> must be their own pitch.
    /// </summary>
    private protected virtual List<BeatChange> PlanResizedBeats(List<Beat> skipped) => [];

    /// <summary>The command's rule for one pitch, which the height of a bend follows; null for a command that keeps every bend as it is.</summary>
    private protected virtual ScaleBendRule? BendRuleOf(Note note) => null;

    /// <summary>Whether notes joined by a hammer-on, pull-off or slide take one string together, and a join that ends on two strings is said.</summary>
    private protected virtual bool KeepsJoinsOnOneString => false;

    // False for the second planning of a run, when a shared string left a beat without a place.
    private bool sharesJoinStrings;

    public EditResult Apply(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        // Asked before the dead notes are left out: the beats of which every sounding note is selected.
        var wholeBeats = notesByBeat.Where(entry => entry.Key.Notes.All(note => MovePlanner.IsDeadNote(note) || entry.Value.Contains(note))).Select(entry => entry.Key).ToList();
        problem = problem.Length > 0 ? problem : MovePlanner.LeaveOutDeadNotes(notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var (newPitches, plan, overflow, secondNotes, skipped, bends) = Plan(notesByBeat);
        LeftBeatsOut = skipped.Count > 0;
        HasBeatsWithoutPlace = skipped.Any(beat => IsWithoutPlace(beat, notesByBeat));
        if (plan.Count == 0)
        {
            return EditResult.Refused(skipped.Count > 0 ? PitchSkipSentence(skipped, notesByBeat) : NothingChangesSentence);
        }

        // Asked before the first write: which names say exactly the notes their beat has now.
        renewedNames.Remember(wholeBeats);
        int lostJoins = KeepsJoinsOnOneString ? JoinedNotes.LostBy(plan.SelectMany(entry => entry.Moves).ToList()) : 0;
        var ids = new IdSource(score);
        var deadBeats = wholeBeats.Where(beat => beat.Notes.All(MovePlanner.IsDeadNote)).ToList();
        var result = MovePlanner.Write(plan, out var before, () =>
        {
            WritePitched(plan, notesByBeat, newPitches);
            overflow.Write(secondNotes, ids);
            WriteResized(ids);
            WriteSecondNotes(plan, secondNotes);
            WriteBends(bends);
        }, overflow.Beats.Concat(overflow.BeatsThatLeadIn).Concat(deadBeats).Concat(HeldBeats(bends)));
        snapshot = before;
        secondVoice = overflow;
        if (result.Success && (!overflow.SoundsRight() || !ResizedSoundRight()))
        {
            Undo(score);
            return EditResult.Refused("A note moved to voice 2 would not sound right, so nothing was changed.");
        }

        if (!result.Success)
        {
            overflow.Undo();
            BarRules.Finish(before.Bars);
            NoteCommand.RefreshBars(before.Bars);
        }
        else
        {
            var planned = plan.Select(entry => entry.Beat).ToHashSet();
            var rests = SelectedRests(score);
            WrittenBeats([.. wholeBeats.Where(planned.Contains), .. deadBeats, .. rests]);
            result = result with { ChangedBars = [.. result.ChangedBars.Union(rests.Select(beat => (int)beat.Voice.Bar.Index)).Order()] };
            result = result with { Message = string.Join(" ", new[] { result.Message, renewedNames.Sentence }.Where(sentence => sentence.Length > 0)) };
        }

        if (result.Success && overflow.LostSentence.Length > 0)
        {
            result = result with { Message = string.Join(" ", new[] { result.Message, overflow.LostSentence }.Where(sentence => sentence.Length > 0)) };
        }

        if (result.Success && lostJoins > 0)
        {
            result = result with { Message = $"{JoinedNotes.LostSentence(lostJoins)} {result.Message}".TrimEnd() };
        }

        if (!result.Success || skipped.Count == 0)
        {
            return result;
        }

        string said = string.Join(" ", new[] { PitchSkipSentence(skipped, notesByBeat), SkippedTail, result.Message }.Where(sentence => sentence.Length > 0));
        return result with { Message = said };
    }

    /// <summary>The selected whole beats without notes (written rests) outside drum tracks: what stands above them moves along.</summary>
    private List<Beat> SelectedRests(Score score) =>
        [.. items.Where(item => item.IsWholeBeat).Select(item => Selection.Find(score, item.Position)).OfType<Beat>()
            .Where(beat => beat.Notes.Count == 0 && !beat.Voice.Bar.Staff.IsPercussion).Distinct()];

    /// <summary>What a run would do, without changing the song: the tool's window counts exactly the notes the run changes.</summary>
    internal PitchPreview Preview(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        problem = problem.Length > 0 ? problem : MovePlanner.LeaveOutDeadNotes(notesByBeat);
        if (problem.Length > 0)
        {
            return new PitchPreview(problem, 0, 0, 0, "");
        }

        var plan = Plan(notesByBeat);
        // A set: a whole song skips thousands of drum beats, and looking each selected beat up in the list took seconds.
        var skippedBeats = plan.Skipped.ToHashSet();
        var covered = notesByBeat.Where(entry => !skippedBeats.Contains(entry.Key)).ToList();
        int noteCount = covered.Sum(entry => entry.Value.Count);
        var bent = plan.Bends.Select(bend => bend.Note).ToHashSet();
        int changing = covered.SelectMany(entry => entry.Value).Count(note => plan.NewPitches[note] != (int)note.RealValue || bent.Contains(note));
        string skipped = plan.Skipped.Count > 0 ? PitchSkipSentence(plan.Skipped, notesByBeat) : "";
        return new PitchPreview("", covered.Count, noteCount, changing, skipped);
    }

    private bool IsWithoutPlace(Beat beat, Dictionary<Beat, List<Note>> notesByBeat) =>
        beat.Voice.Bar.Staff.IsStringed && !EqualNoteBeats.Contains(beat)
        && (unplayableTieBeats.Contains(beat)
            || SkipRules.PitchReasonFor(beat, needsStrings: false, notesByBeat.GetValueOrDefault(beat)) == SkipReason.NoPlayablePlace);

    private string PitchSkipSentence(List<Beat> skipped, Dictionary<Beat, List<Note>> notesByBeat)
    {
        var selected = notesByBeat.Values.SelectMany(notes => notes).ToHashSet();
        var heldNotes = skipped.Where(notesByBeat.ContainsKey).SelectMany(beat => notesByBeat[beat]).Where(note => !ChordWriting.IsRemovable(note));
        bool hasTieSelectedInPart = heldNotes.Any(note => !SkipRules.TieOf(note).All(selected.Contains));
        return SkipReport.ForWrittenPitches(skipped, EqualNoteBeats, unplayableTieBeats, hasTieSelectedInPart, notesByBeat).Sentence();
    }

    private PitchPlan Plan(Dictionary<Beat, List<Note>> notesByBeat)
    {
        EqualNoteBeats.Clear();
        unplayableTieBeats.Clear();
        sharesJoinStrings = KeepsJoinsOnOneString;
        var plan = PlanDealt(notesByBeat);
        if (!sharesJoinStrings || plan.Skipped.Count == 0)
        {
            return plan;
        }

        // A shared string that leaves a beat without a place is given up: the move comes first, and the message counts the lost joins.
        sharesJoinStrings = false;
        EqualNoteBeats.Clear();
        unplayableTieBeats.Clear();
        return PlanDealt(notesByBeat);
    }

    private PitchPlan PlanDealt(Dictionary<Beat, List<Note>> notesByBeat)
    {
        StartDealing();
        var plan = PlanOnce(notesByBeat);
        while (DealsAgain(plan.Skipped))
        {
            plan = PlanOnce(notesByBeat);
        }

        return plan;
    }

    /// <summary>Called before a run is planned, for a command that plans again when beats are skipped.</summary>
    private protected virtual void StartDealing()
    {
    }

    /// <summary>
    /// True when the pitches have to be handed out again without the skipped beats, for a command that only changes the order of the pitches. Each
    /// true answer leaves more beats out than before, so the planning ends.
    /// </summary>
    private protected virtual bool DealsAgain(List<Beat> skipped) => false;

    /// <summary>What the message adds after the skipped beats when the other beats were changed; "" for nothing.</summary>
    private protected virtual string SkippedTail => "";

    private PitchPlan PlanOnce(Dictionary<Beat, List<Note>> notesByBeat)
    {
        tieStrings.Clear();
        Prepare(notesByBeat);
        var skipped = new List<Beat>();
        resized = PlanResizedBeats(skipped);
        var pitchesByBeat = notesByBeat.ToDictionary(entry => entry.Key, entry => NewPitches(entry.Key, entry.Value));
        var newPitches = new Dictionary<Note, int>();
        foreach (var (beat, notes) in notesByBeat)
        {
            for (int index = 0; index < notes.Count; index++)
            {
                newPitches[notes[index]] = pitchesByBeat[beat][index];
            }
        }

        var plan = new List<(Beat Beat, List<NoteMove> Moves)>();
        var overflow = new SecondVoiceWrite();
        var secondNotes = new Dictionary<Note, int>();
        var placed = new Dictionary<Note, int>();
        var bends = new List<NewBend>();
        var joinStrings = JoinStringsFor(newPitches);
        foreach (var (beat, notes) in notesByBeat)
        {
            var pitches = pitchesByBeat[beat];
            var changing = notes.Select((note, index) => (Note: note, Pitch: pitches[index])).Where(entry => entry.Pitch != (int)entry.Note.RealValue).ToList();
            var moves = new List<NoteMove>();
            var trills = NewSecondNotes(beat, notes, pitches);
            var beatBends = NewBends(beat, notes, pitches);
            changing.ForEach(entry => ChooseTieString(entry.Note, entry.Pitch, newPitches, placed));
            if (beatBends.Any(bend => bend.IsTooHigh())
                || (changing.Count > 0 && !TryPlan(beat, changing, moves, overflow, newPitches, placed, joinStrings))
                || !SecondNotesFit(beat, trills, newPitches, moves, overflow))
            {
                skipped.Add(beat);
                RememberUnplayableTies(changing, newPitches);
            }
            else if (changing.Count > 0 || beatBends.Count > 0 || trills.Any(trill => trill.Value != SecondPitch(trill.Key)))
            {
                plan.Add((beat, moves));
                bends.AddRange(beatBends);
                moves.ForEach(move => placed[move.Note] = move.String);
                trills.ToList().ForEach(trill => secondNotes[trill.Key] = trill.Value);
            }
        }

        SkipWholeTies(plan, skipped, notesByBeat);
        // A beat skipped after its notes were planned for voice 2 sends none there.
        skipped.ForEach(overflow.Forget);
        var planned = plan.Select(entry => entry.Beat).ToHashSet();
        bends.RemoveAll(bend => !planned.Contains(bend.Note.Beat) || overflow.Has(bend.Note));
        plan.AddRange(resized.Select(change => (change.Beat, new List<NoteMove>())));
        return new PitchPlan(newPitches, plan, overflow, secondNotes, skipped, bends);
    }

    /// <summary>The string each moving note that is joined to another one takes with it; a held note goes by its tie, not by this.</summary>
    private Dictionary<Note, int> JoinStringsFor(Dictionary<Note, int> newPitches)
    {
        if (!sharesJoinStrings)
        {
            return [];
        }

        var moving = newPitches.Where(entry => entry.Value != (int)entry.Key.RealValue && ChordWriting.IsRemovable(entry.Key) && StaffPitch.IsPlain(entry.Key))
            .ToDictionary(entry => entry.Key, entry => entry.Value);
        return JoinedNotes.OneStringFor(moving);
    }

    /// <summary>The bends of these notes that need another height; a harmonic and a note of a track without strings have none to fit.</summary>
    private List<NewBend> NewBends(Beat beat, List<Note> notes, IReadOnlyList<int> pitches)
    {
        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return [];
        }

        return notes.Select((note, index) => StaffPitch.IsPlain(note) && BendRuleOf(note) is { } rule ? NewBend.Of(note, pitches[index], rule) : null).OfType<NewBend>().ToList();
    }

    /// <summary>The beats of the notes tied to a bent note: their release or hold may be written again, so an undo keeps them.</summary>
    private static IEnumerable<Beat> HeldBeats(List<NewBend> bends) => bends.SelectMany(bend => SkipRules.TieOf(bend.Note)).Select(note => note.Beat);

    private static void WriteBends(List<NewBend> bends)
    {
        bends.ForEach(bend => bend.Write());
        // A held part that was not worked out itself starts again where its bend now ends.
        var own = bends.Select(bend => bend.Note).ToHashSet();
        foreach (var bend in bends.Where(bend => bend.Points is not null && bend.Note.TieDestination is { } held && !own.Contains(held)))
        {
            BendSlideExclusion.CarryToHeldParts(bend.Note, bend.Points![^1]);
        }
    }

    /// <summary>The notes of tracks without strings get their new written pitch (the others were moved to their strings and frets).</summary>
    private static void WritePitched(List<(Beat Beat, List<NoteMove> Moves)> plan, Dictionary<Beat, List<Note>> notesByBeat, Dictionary<Note, int> newPitches)
    {
        var pitched = plan.Select(entry => entry.Beat).Where(beat => !beat.Voice.Bar.Staff.IsStringed && notesByBeat.ContainsKey(beat));
        foreach (var note in pitched.SelectMany(beat => notesByBeat[beat]).Where(note => newPitches[note] != (int)note.RealValue))
        {
            StaffPitch.MovePitched(note, newPitches[note]);
        }
    }

    /// <summary>
    /// The new pitch of the second note of a trilled note: a tool that moves by a scale or a table gives it by its own rule, the
    /// others move it as far as the note.
    /// </summary>
    private protected virtual int NewSecondPitch(Beat beat, Note note, int second, int newPitch) => second + newPitch - (int)note.RealValue;

    /// <summary>The sounding pitch of the second note of a trill.</summary>
    private static int SecondPitch(Note note) => (int)note.TrillValue - (int)note.Beat.Voice.Bar.Staff.TranspositionPitch;

    /// <summary>The second notes the tool gives by its rule. Where it would give the note's own new pitch, the note is left out: the old distance stays.</summary>
    private Dictionary<Note, int> NewSecondNotes(Beat beat, List<Note> notes, IReadOnlyList<int> pitches)
    {
        var secondNotes = new Dictionary<Note, int>();
        for (int index = 0; index < notes.Count; index++)
        {
            var note = notes[index];
            int second = note.IsTrill ? NewSecondPitch(beat, note, SecondPitch(note), pitches[index]) : pitches[index];
            if (second != pitches[index])
            {
                secondNotes[note] = second;
            }
        }

        return secondNotes;
    }

    private static bool SecondNotesFit(Beat beat, Dictionary<Note, int> secondNotes, Dictionary<Note, int> newPitches, List<NoteMove> moves, SecondVoiceWrite overflow)
    {
        var staff = beat.Voice.Bar.Staff;
        // A note on its way to voice 2 is not in the moves: whether its trill fits is seen when it is written there.
        return !staff.IsStringed || secondNotes.Where(trill => !overflow.Has(trill.Key)).All(trill =>
        {
            var move = moves.FirstOrDefault(candidate => candidate.Note == trill.Key);
            int fret = move?.Fret ?? (int)trill.Key.Fret;
            return StaffPitch.FretFits(staff, fret + trill.Value - newPitches[trill.Key]);
        });
    }

    /// <summary>Runs after the notes moved, so it replaces the plain shift the move gave the second note.</summary>
    private static void WriteSecondNotes(List<(Beat Beat, List<NoteMove> Moves)> plan, Dictionary<Note, int> secondNotes)
    {
        var planned = plan.Select(entry => entry.Beat).ToHashSet();
        foreach (var (note, second) in secondNotes.Where(trill => planned.Contains(trill.Key.Beat)))
        {
            note.TrillValue = second + note.Beat.Voice.Bar.Staff.TranspositionPitch;
        }
    }

    /// <summary>
    /// Called after the notes were written, with the beats whose sounding notes were all selected and moved, and the selected beats of dead notes only
    /// and the selected rests. A name that said exactly the old notes of a beat says the new ones; a command that moves every name overrides this.
    /// </summary>
    private protected virtual void WrittenBeats(IReadOnlyList<Beat> beats) => renewedNames.Renew(beats);

    /// <summary>Called by an undo, before the notes are put back.</summary>
    private protected virtual void UndoWrittenBeats() => renewedNames.Undo();

    public void Undo(Score score)
    {
        UndoWrittenBeats();
        snapshot!.Restore();
        secondVoice!.Undo();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>The new pitch of each of these selected notes of the beat (same order), from the original pitches.</summary>
    protected abstract IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes);

    private void WriteResized(IdSource ids)
    {
        foreach (var (beat, remove, add, soundFrom, _) in resized)
        {
            remove.ToList().ForEach(beat.RemoveNote);
            // The new notes sound like the notes they replace: a resized beat always names one of them.
            add.ToList().ForEach(place => NoteCommand.CopySound(soundFrom!, ChordWriting.AddAt(beat, place, ids)));
            NoteCommand.NumberNotes(beat);
        }
    }

    private bool ResizedSoundRight() =>
        resized.All(change => change.Add.All(place => ChordWriting.Sounds(change.Beat, place)));

    private static bool IsSelectedWhole(List<Note> tie, int pitch, Dictionary<Note, int> newPitches) =>
        tie.All(tied => newPitches.TryGetValue(tied, out int tiedPitch) && tiedPitch == pitch);

    /// <summary>A whole tie whose own string has no fret for the new pitch gets one string that is free in all its beats, when there is one.</summary>
    private void ChooseTieString(Note note, int pitch, Dictionary<Note, int> newPitches, Dictionary<Note, int> placed)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        bool isTiedOnStrings = staff.IsStringed && !staff.IsPercussion && !ChordWriting.IsRemovable(note) && StaffPitch.IsPlain(note);
        if (!isTiedOnStrings || tieStrings.ContainsKey(note))
        {
            return;
        }

        var tie = SkipRules.TieOf(note);
        int ownFret = StaffPitch.FretFor(staff, (int)note.String, pitch);
        // A tie of a bent or shaken note also leaves an open string, when another string frets all of it.
        bool wantsFret = tie.Any(FingerNeed.Of);
        if ((StaffPitch.FretFits(staff, ownFret) && !(wantsFret && ownFret == 0)) || !IsSelectedWhole(tie, pitch, newPitches))
        {
            return;
        }

        var taken = tie.SelectMany(part => StringsHeldBeside(part, newPitches, placed)).ToHashSet();
        bool CanPlay(int number)
        {
            int fret = StaffPitch.FretFor(staff, number, pitch);
            bool isOpenForAFinger = wantsFret && fret == 0 && StaffPitch.FretFits(staff, ownFret);
            return !taken.Contains(number) && !isOpenForAFinger && StaffPitch.FretFits(staff, fret) && tie.All(part => StaffPitch.TrillFits(part, staff, fret));
        }

        int? chosen = Enumerable.Range(1, staff.Tuning.Count).Where(CanPlay).OrderBy(number => Math.Abs(number - (int)note.String)).Cast<int?>().FirstOrDefault();
        if (chosen is { } found)
        {
            tie.ForEach(part => tieStrings[part] = found);
        }
    }

    /// <summary>The strings that stay taken beside this note: by the notes of its beat that do not move, and by the other voices.</summary>
    private IEnumerable<int> StringsHeldBeside(Note part, Dictionary<Note, int> newPitches, Dictionary<Note, int> placed)
    {
        bool Moves(Note other) => ChordWriting.IsRemovable(other) && newPitches.TryGetValue(other, out int pitch) && pitch != (int)other.RealValue;
        return part.Beat.Notes
            .Where(other => other != part && !Moves(other))
            .Select(other => tieStrings.GetValueOrDefault(other, (int)other.String))
            .Concat(MovePlanner.StringsOfOtherVoices(part.Beat, [part], placed));
    }

    /// <summary>A skipped tie that is selected whole has no place to go: it is named so, not as half a tie.</summary>
    private void RememberUnplayableTies(List<(Note Note, int Pitch)> changing, Dictionary<Note, int> newPitches)
    {
        var tied = changing.Where(entry => !ChordWriting.IsRemovable(entry.Note) && entry.Note.Beat.Voice.Bar.Staff.IsStringed && StaffPitch.IsPlain(entry.Note));
        foreach (var (note, pitch) in tied)
        {
            var tie = SkipRules.TieOf(note);
            if (IsSelectedWhole(tie, pitch, newPitches))
            {
                unplayableTieBeats.UnionWith(tie.Select(part => part.Beat));
            }
        }
    }

    private bool TryPlan(
        Beat beat, List<(Note Note, int Pitch)> changing, List<NoteMove> moves, SecondVoiceWrite overflow, Dictionary<Note, int> newPitches, Dictionary<Note, int> placed,
        Dictionary<Note, int> joinStrings)
    {
        bool isPlayable = changing.All(entry => entry.Pitch >= MusicLimits.LowestMidiNumber && entry.Pitch <= MusicLimits.HighestMidiNumber && IsMovable(entry.Note, entry.Pitch, newPitches));
        if (!isPlayable)
        {
            return false;
        }

        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return TryPlanPitched(beat, changing);
        }

        if (changing.Any(entry => !ChordWriting.IsRemovable(entry.Note)))
        {
            // Every note of a tie gets the same string and fret; the beat cannot send notes to voice 2.
            var fixedStrings = new Dictionary<Note, int>(joinStrings);
            tieStrings.ToList().ForEach(entry => fixedStrings[entry.Key] = entry.Value);
            return MovePlanner.PlanBeat(beat, changing, moves, fixedStrings: fixedStrings, placed: placed).Length == 0;
        }

        if (MovePlanner.PlanBeat(beat, changing, moves, fixedStrings: joinStrings, placed: placed).Length == 0)
        {
            return true;
        }

        // Keep as many notes as fit on the beat's strings; the rest go to voice 2.
        for (int staying = changing.Count - 1; CanUseSecondVoice && staying >= 0; staying--)
        {
            moves.Clear();
            var leaving = changing.Skip(staying).Select(entry => entry.Note).ToList();
            if (MovePlanner.PlanBeat(beat, changing.Take(staying).ToList(), moves, leaving, placed: placed).Length == 0)
            {
                return overflow.TryAdd(beat, changing.Skip(staying).ToList());
            }
        }

        return false;
    }

    /// <summary>A beat of a track without strings takes the pitches unless two different notes would become equal.</summary>
    private bool TryPlanPitched(Beat beat, List<(Note Note, int Pitch)> changing)
    {
        if (!StaffPitch.MakesTwoEqual(beat, changing))
        {
            return true;
        }

        EqualNoteBeats.Add(beat);
        return false;
    }

    /// <summary>
    /// Whether the note can get the new pitch: a plain note that is no drum hit; a tied note only when every note of its tie is selected and gets the
    /// same pitch, which its own string or the string chosen for the tie can play on a track with strings.
    /// </summary>
    private bool IsMovable(Note note, int pitch, Dictionary<Note, int> newPitches)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        if (staff.IsPercussion || !StaffPitch.IsPlain(note))
        {
            return false;
        }

        if (ChordWriting.IsRemovable(note))
        {
            return true;
        }

        return IsSelectedWhole(SkipRules.TieOf(note), pitch, newPitches)
            && (!staff.IsStringed || tieStrings.ContainsKey(note) || StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, (int)note.String, pitch)));
    }

    /// <summary>A tie never changes in part: a planned beat with a note tied to a note of a skipped beat is skipped too.</summary>
    private static void SkipWholeTies(List<(Beat Beat, List<NoteMove> Moves)> plan, List<Beat> skipped, Dictionary<Beat, List<Note>> notesByBeat)
    {
        bool hasChanged = true;
        while (hasChanged)
        {
            var skippedBeats = skipped.ToHashSet();
            int index = plan.FindIndex(entry => notesByBeat[entry.Beat].Any(note => !ChordWriting.IsRemovable(note) && SkipRules.TieOf(note).Any(tied => skippedBeats.Contains(tied.Beat))));
            hasChanged = index >= 0;
            if (hasChanged)
            {
                skipped.Add(plan[index].Beat);
                plan.RemoveAt(index);
            }
        }
    }

    /// <summary>The beats a command that needs strings skipped, by reason, each with its places and its fix (<see cref="SkipReport"/>).</summary>
    internal static string SkippedSentence(List<Beat> skipped) => SkipReport.ForPitchChanges(skipped).Sentence();
}

/// <summary>
/// What a pitch tool would do: the beats and notes it can write, the notes whose pitch changes and the sentence about the beats it skips
/// ("" when none); <paramref name="Problem"/> says why it cannot run at all.
/// </summary>
internal sealed record PitchPreview(string Problem, int Beats, int Notes, int Changing, string Skipped)
{
    /// <summary>The tool window's sentence: the problem, else the tool's words with what it skips.</summary>
    public string Sentence(string words) => Problem.Length > 0 ? Problem : $"{words} {Skipped}".Trim();

    /// <summary>"3 notes change pitch." for the tools that move some of the selected notes.</summary>
    public string ChangingSentence() => Sentence($"{Changing} {(Changing == 1 ? "note changes" : "notes change")} pitch.");
}

/// <summary>Moves the selected notes from one scale to another (<see cref="ScaleRemap"/>).</summary>
public sealed class RemapScaleCommand(IReadOnlyList<SelectedItem> items, ScaleChoice source, NoteScales target, OutOfScaleRule rule, NoteMatch match = NoteMatch.StepByStep)
    : RemapNotesCommand(items)
{
    public override string Description => "Remap to another scale";

    private protected override ScaleBendRule? BendRuleOf(Note note) =>
        new(pitch => ScaleRemap.Map(pitch, source, target.Of(note), rule, match), pitch => source.Scale.Contains(source.Root, pitch));

    protected override string NothingChangesSentence => "No selected note changes with these scales.";

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => ScaleRemap.Map((int)note.RealValue, source, target.Of(note), rule, match)).ToList();

    private protected override int NewSecondPitch(Beat beat, Note note, int second, int newPitch) => ScaleRemap.Map(second, source, target.Of(note), rule, match);
}

/// <summary>
/// Moves the selected notes by scale steps in a scale (<see cref="DiatonicStep"/>; two steps are a third). A note outside the scale first
/// moves to the nearest scale note in the stated direction, then the steps are counted. The spelling stays the staff's own, by the key.
/// </summary>
public sealed class TransposeDiatonicallyCommand(IReadOnlyList<SelectedItem> items, NoteScales scales, int steps, OutsideDirection outside) : RemapNotesCommand(items), ICarriesMarks
{
    public override string Description => $"Move by {steps} scale {(Math.Abs(steps) == 1 ? "step" : "steps")}";

    protected override string NothingChangesSentence => "No selected note changes with these steps.";

    private protected override ScaleBendRule? BendRuleOf(Note note)
    {
        var scale = scales.Of(note);
        return new(pitch => DiatonicStep.Step(pitch, scale, steps, outside), pitch => scale.Scale.Contains(scale.Root, pitch));
    }

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => DiatonicStep.Step((int)note.RealValue, scales.Of(note), steps, outside)).ToList();

    private protected override int NewSecondPitch(Beat beat, Note note, int second, int newPitch) => DiatonicStep.Step(second, scales.Of(note), steps, outside);
}

/// <summary>
/// Moves the selected notes by a number of semitones (12 = an octave, negative = down) but
/// a beat with a note that has no playable string and fret is skipped and named, as the other tools do, instead of refusing everything.
/// A note keeps its string when the new fret fits, else goes to a free string; notes joined by a hammer-on, pull-off or slide take one string together. The chord name above a beat whose notes all moved moves with them (a chord box keeps its drawing: a box
/// never changes unless it is edited); an undo puts the names back.
/// </summary>
public sealed class TransposeNotesCommand(IReadOnlyList<SelectedItem> items, int semitones) : RemapNotesCommand(items), ICarriesMarks
{
    private readonly ShiftedChordNames names = new();

    public override string Description => MoveWords(semitones);

    private protected override bool KeepsJoinsOnOneString => true;

    /// <summary>The words of an undo step that moves notes by <paramref name="semitones"/>: "Move up a semitone", "Move down 3 semitones", "Move up 2 octaves".</summary>
    private static string MoveWords(int semitones)
    {
        if (semitones == 0)
        {
            return "Move by 0 semitones";
        }

        string direction = semitones > 0 ? "up" : "down";
        int size = Math.Abs(semitones);
        bool isWholeOctaves = size % MusicLimits.SemitonesPerOctave == 0;
        int count = isWholeOctaves ? size / MusicLimits.SemitonesPerOctave : size;
        string unit = isWholeOctaves ? "octave" : "semitone";
        return count == 1 ? $"Move {direction} a{(isWholeOctaves ? "n" : "")} {unit}" : $"Move {direction} {count} {unit}s";
    }

    /// <summary>After a run: the chord names that could not be read, so they stayed; "" for none.</summary>
    internal string NotMovedSentence => names.NotMovedSentence;

    private protected override void WrittenBeats(IReadOnlyList<Beat> beats) => names.Move(beats, semitones);

    private protected override void UndoWrittenBeats() => names.Undo();

    /// <summary>A whole track moved below its lowest string keeps many beats, so what they do now and the way round are said.</summary>
    private protected override string SkippedTail => HasBeatsWithoutPlace
        ? "These beats keep their old notes and now sound in the old key. To play a whole track lower or higher, change its tuning in Details and choose Keep the frets."
        : "";

    protected override string NothingChangesSentence => "No selected note changes with this amount.";

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(note => (int)note.RealValue + semitones).ToList();
}

/// <summary>
/// Gives the selected notes new pitches by a remap table (<see cref="PitchRemap"/>). A changed note that lands on a pitch another note
/// of its beat already sounds stays a note of its own on another string; when the beat has no free string for it, it goes to voice 2 of
/// the bar (at the same beat, when voice 2 of the bar is empty), where it can be selected on its own.
/// </summary>
public sealed class RemapPitchesCommand(IReadOnlyList<SelectedItem> items, PitchRemap table) : RemapNotesCommand(items)
{
    public override string Description => "Remap pitches";

    protected override bool CanUseSecondVoice => true;

    /// <summary>Only a table of single notes says what the pitch a bend reaches becomes: an interval rule reads the beat before.</summary>
    private protected override ScaleBendRule? BendRuleOf(Note note) =>
        table.Rules.Any(rule => rule.Kind == RemapRuleKind.Interval) ? null : new(pitch => table.MapBeat([pitch], null)[0], _ => true);

    protected override string NothingChangesSentence => "No selected note changes with this table.";

    protected override IReadOnlyList<int> NewPitches(Beat beat, IReadOnlyList<Note> notes) => PitchesOf(table, notes);

    private protected override int NewSecondPitch(Beat beat, Note note, int second, int newPitch)
    {
        // The table reads a whole beat (its interval rules), so the second note is read in the note's place.
        var original = beat.Notes.Select(other => other == note ? second : (int)other.RealValue).ToList();
        var before = BarRules.BeatBefore(beat);
        int? lowestBefore = before is { Notes.Count: > 0 } ? before.Notes.Min(other => (int)other.RealValue) : null;
        return table.MapBeat(original, lowestBefore)[beat.Notes.IndexOf(note)];
    }

    /// <summary>
    /// The new pitch of each of these notes (same order), from the original pitches. The interval is measured on the whole beat, so a chord moves as one.
    /// A held note takes the pitch of the note that starts its tie, worked out in that note's own beat.
    /// </summary>
    internal static IReadOnlyList<int> PitchesOf(PitchRemap table, IReadOnlyList<Note> notes) =>
        [.. notes.Select(note => PitchOf(table, SkipRules.FirstOfTie(note)))];

    private static int PitchOf(PitchRemap table, Note note)
    {
        var beat = note.Beat;
        var original = beat.Notes.Select(other => (int)other.RealValue).ToList();
        var before = BarRules.BeatBefore(beat);
        int? lowestBefore = before is { Notes.Count: > 0 } ? before.Notes.Min(note => (int)note.RealValue) : null;
        return table.MapBeat(original, lowestBefore)[beat.Notes.IndexOf(note)];
    }
}

/// <summary>
/// The notes that go to voice 2 of their bar: planned with the beats, written with them, and undone on request. Voice 2 is filled with
/// rests that copy the rhythm of voice 1, so a note at beat n of voice 1 is at beat n of voice 2.
/// </summary>
internal sealed class SecondVoiceWrite
{
    private const int NoTrill = -1;

    private sealed record Placement(Beat Beat, Note Note, int Pitch, int String, int Fret);

    private sealed record SavedVoice(Bar Bar, Voice Voice, bool IsNew, List<Beat> Beats);

    private readonly List<Placement> placements = [];
    private readonly List<SavedVoice> saved = [];

    public bool Has(Beat beat) => placements.Any(placement => placement.Beat == beat);

    /// <summary>The beats that give a note to voice 2.</summary>
    public IEnumerable<Beat> Beats => placements.Select(placement => placement.Beat).Distinct();

    public bool Has(Note note) => placements.Any(placement => placement.Note == note);

    /// <summary>The beats whose hammer-on or slide leads into a note that leaves: the mark goes, so the undo saves them.</summary>
    public IEnumerable<Beat> BeatsThatLeadIn => Joins().Select(join => join.Origin.Beat).Distinct();

    /// <summary>After Write: "" or how many hammer-ons, pull-offs and slides were taken off.</summary>
    public string LostSentence { get; private set; } = "";

    public void Forget(Beat beat) => placements.RemoveAll(placement => placement.Beat == beat);

    /// <summary>Plans these notes of the beat for voice 2; false (nothing planned) when voice 2 of the bar cannot take them.</summary>
    public bool TryAdd(Beat beat, List<(Note Note, int Pitch)> notes)
    {
        var bar = beat.Voice.Bar;
        var staff = bar.Staff;
        var voice = bar.Voices.ElementAtOrDefault(1);
        // Voice 2 is filled with rests of the written lengths, which a tuplet or a grace beat does not have in the bar.
        bool isFree = beat.Voice.Index == 0 && (voice is null || voice.IsEmpty)
            && bar.Voices[0].Beats.All(other => other.TupletNumerator <= 1 && other.TupletDenominator <= 1 && other.GraceType == GraceType.None);
        if (!isFree)
        {
            return false;
        }

        var strings = StaffPitch.ChooseStrings(staff, notes.Select(entry => entry.Pitch).ToList(), new HashSet<int>(), StaffPitch.HandPositionBefore(beat));
        if (strings.Any(stringNumber => stringNumber is null))
        {
            return false;
        }

        for (int index = 0; index < notes.Count; index++)
        {
            int stringNumber = strings[index]!.Value;
            placements.Add(new Placement(beat, notes[index].Note, notes[index].Pitch, stringNumber, StaffPitch.FretFor(staff, stringNumber, notes[index].Pitch)));
        }

        return true;
    }

    /// <summary>Takes the notes out of their beats and puts them into voice 2 (run inside the write, after the other notes were placed).</summary>
    public void Write(IReadOnlyDictionary<Note, int> secondNotes, IdSource ids)
    {
        // Found before the notes move, while the links still stand.
        var joins = Joins();
        foreach (var bar in placements.Select(placement => placement.Beat.Voice.Bar).Distinct())
        {
            var voice = PrepareVoice(bar, ids);
            foreach (var placement in placements.Where(placement => placement.Beat.Voice.Bar == bar))
            {
                var host = voice.Beats[(int)placement.Beat.Index];
                placement.Beat.RemoveNote(placement.Note);
                NoteCommand.NumberNotes(placement.Beat);
                if (placement.Beat.Notes.Count == 0)
                {
                    BeatEffects.ClearNoteMarks(placement.Beat);
                }

                host.IsEmpty = false;
                host.Dynamics = placement.Note.Dynamics;
                // The note only moves, so it takes every mark along; a note added beside another one would take only the sound.
                var added = NoteCopies.Clone(placement.Note);
                added.String = placement.String;
                added.Fret = placement.Fret;
                added.Id = ids.TakeNoteId();
                RetrogradeCommand.ClearLinks(added);
                StaffPitch.DropSignWhenRenamed(added, placement.Pitch - (int)placement.Note.RealValue);
                CopyTrill(placement, added, secondNotes);
                TakeOffJoins(placement.Note, added, joins);
                host.AddNote(added);
                NoteCommand.NumberNotes(host);
            }
        }

        DropJoinsIntoMovedNotes(joins);
    }

    /// <summary>A hammer-on (or pull-off) or a slide that runs from <see cref="Origin"/> to a next note.</summary>
    private readonly record struct Join(Note Origin, bool IsSlide);

    /// <summary>The joins a move to voice 2 breaks: from a note that leaves to the next one, and from the note before into it.</summary>
    private List<Join> Joins()
    {
        var joins = new HashSet<Join>();
        foreach (var note in placements.Select(placement => placement.Note))
        {
            if (note.IsHammerPullOrigin)
            {
                joins.Add(new Join(note, IsSlide: false));
            }

            if (SlidesToNextNote(note))
            {
                joins.Add(new Join(note, IsSlide: true));
            }

            if (note.HammerPullOrigin is { IsHammerPullOrigin: true } hammer && hammer.HammerPullDestination == note)
            {
                joins.Add(new Join(hammer, IsSlide: false));
            }

            if (note.SlideOrigin is { } slide && slide.SlideTarget == note && SlidesToNextNote(slide))
            {
                joins.Add(new Join(slide, IsSlide: true));
            }
        }

        return [.. joins];
    }

    private static bool SlidesToNextNote(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    // Voice 2 has only rests around the note, so it can lead nowhere. A trill is set again by CopyTrill, when its second note has a fret.
    private static void TakeOffJoins(Note old, Note added, List<Join> joins)
    {
        if (joins.Contains(new Join(old, IsSlide: false)))
        {
            added.IsHammerPullOrigin = false;
        }

        if (joins.Contains(new Join(old, IsSlide: true)))
        {
            added.SlideOutType = SlideOutType.None;
            added.SlideTarget = null;
        }
    }

    private void DropJoinsIntoMovedNotes(List<Join> joins)
    {
        foreach (var join in joins.Where(join => !Has(join.Origin)))
        {
            if (join.IsSlide)
            {
                join.Origin.SlideOutType = SlideOutType.None;
                join.Origin.SlideTarget = null;
            }
            else
            {
                join.Origin.IsHammerPullOrigin = false;
            }
        }

        if (joins.Count > 0)
        {
            string lost = joins.Count == 1 ? "1 hammer-on, pull-off or slide was" : $"{joins.Count.ToString(CultureInfo.InvariantCulture)} hammer-ons, pull-offs or slides were";
            LostSentence = $"{lost} taken off: voice 2 has only rests around the moved note.";
        }
    }

    /// <summary>The trill goes along when its second note has a fret on the new string; it sounds by the tool's rule, else as far from the note as before.</summary>
    private static void CopyTrill(Placement placement, Note added, IReadOnlyDictionary<Note, int> secondNotes)
    {
        var note = placement.Note;
        if (!note.IsTrill)
        {
            return;
        }

        // The copy still has the old second note.
        added.TrillValue = NoTrill;

        var staff = placement.Beat.Voice.Bar.Staff;
        int transposition = (int)staff.TranspositionPitch;
        int keptDistance = (int)note.TrillValue - transposition + placement.Pitch - (int)note.RealValue;
        int written = secondNotes.GetValueOrDefault(note, keptDistance) + transposition;
        if (StaffPitch.FretFits(staff, written - StaffPitch.OpenPitch(staff, placement.String)))
        {
            added.TrillValue = written;
            added.TrillSpeed = note.TrillSpeed;
        }
    }

    /// <summary>True when every note moved to voice 2 sounds at the pitch planned for it.</summary>
    public bool SoundsRight() =>
        placements.All(placement => placement.Beat.Voice.Bar.Voices[1].Beats[(int)placement.Beat.Index].GetNoteOnString(placement.String) is { } note && (int)note.RealValue == placement.Pitch);

    /// <summary>Puts voice 2 back as it was (the beats of voice 1 are restored by the caller).</summary>
    public void Undo()
    {
        foreach (var (bar, voice, isNew, beats) in saved)
        {
            if (isNew)
            {
                bar.Voices.Remove(voice);
                continue;
            }

            voice.Beats.Clear();
            foreach (var beat in beats)
            {
                voice.Beats.Add(beat);
            }
        }

        saved.Clear();
    }

    private Voice PrepareVoice(Bar bar, IdSource ids)
    {
        var voice = bar.Voices.ElementAtOrDefault(1);
        bool isNew = voice is null;
        if (voice is null)
        {
            voice = new Voice { Id = ids.TakeVoiceId() };
            bar.AddVoice(voice);
        }

        saved.Add(new SavedVoice(bar, voice, isNew, voice.Beats.ToList()));
        voice.Beats.Clear();
        foreach (var source in bar.Voices[0].Beats)
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, source.Duration, (int)source.Dots, ids);
        }

        return voice;
    }
}

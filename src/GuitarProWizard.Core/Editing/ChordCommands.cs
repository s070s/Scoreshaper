using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>What one beat gets: the notes taken out and the notes put in, each on a string and fret. The new notes take their loudness and techniques from <paramref name="SoundFrom"/>, or the beat's dynamics when it is null (a rest).</summary>
internal sealed record BeatChange(Beat Beat, IReadOnlyList<Note> Remove, IReadOnlyList<ChordPlace> Add, Note? SoundFrom = null, ChordPlace? SoundFromMovesTo = null);

/// <summary>What the commands that build chords on beats (Chord builder, Harmonize) share: the selected beats, the check that a note can go, and the write.</summary>
internal static class ChordWriting
{
    /// <summary>The selected beats, each once, in the order of the selection; "" or the refusal sentence.</summary>
    public static string CollectBeats(Score score, IReadOnlyList<SelectedItem> items, List<Beat> beats)
    {
        if (items.Count == 0)
        {
            return "Nothing is selected.";
        }

        // Beats are compared by reference; the set tells at once whether a beat is in the list already (a chord has one item for each note).
        var seen = new HashSet<Beat>(beats, ReferenceEqualityComparer.Instance);
        foreach (var item in items)
        {
            var beat = Selection.Find(score, item.Position);
            if (beat is null)
            {
                return "A selected note is no longer in the song.";
            }

            if (seen.Add(beat))
            {
                beats.Add(beat);
            }
        }

        return "";
    }

    /// <summary>A tied note cannot be taken out (a tie keeps the pitch of the note before it).</summary>
    public static bool IsRemovable(Note note) => !(note.IsTieDestination || note.TieOrigin is not null || note.TieDestination is not null);

    /// <summary>Puts a note of a beat on the string and fret of the place.</summary>
    private static void MoveToString(Note note, ChordPlace place)
    {
        // Taking it off and putting it on again keeps the beat's list of strings right.
        var beat = note.Beat;
        beat.RemoveNote(note);
        note.String = place.String;
        note.Fret = place.Fret;
        beat.AddNote(note);
    }

    /// <summary>Puts the note of the place on the beat: on its string and fret, or by its pitch on a staff without strings.</summary>
    public static Note AddAt(Beat beat, ChordPlace place, IdSource ids) => beat.Voice.Bar.Staff.IsStringed
        ? NoteCommand.AddNote(beat, place.String, place.Fret, ids)
        : StaffPitch.AddPitched(beat, place.Pitch, ids);

    /// <summary>Whether the beat sounds the pitch of the place (on its string, where the staff has strings).</summary>
    public static bool Sounds(Beat beat, ChordPlace place) => beat.Voice.Bar.Staff.IsStringed
        ? (int?)beat.GetNoteOnString(place.String)?.RealValue == place.Pitch
        : beat.Notes.Any(note => (int)note.RealValue == place.Pitch);

    /// <summary>Whether the chord has a diagram (some string is played), not only a name.</summary>
    public static bool HasDiagram(Chord? chord) => chord is not null && chord.Strings.Any(fret => fret >= 0);

    /// <summary>
    /// Where the chord's notes go on the beat's staff; null when the beat cannot take the chord (no strings, a tied note, no voicing the tuning can play).
    /// <paramref name="usedVoicing"/> is the voicing that was placed (not the chosen one when that could not be played).
    /// </summary>
    public static IReadOnlyList<ChordPlace>? PlaceOn(Beat beat, ChordSpec spec, out ChordVoicing usedVoicing, ShapeCache? shapes = null)
    {
        usedVoicing = spec.Voicing;
        return CanTakeChord(beat) ? ChordPlacement.Place(beat.Voice.Bar.Staff, spec, StaffPitch.HandPositionBefore(beat), out usedVoicing, shapes) : null;
    }

    /// <summary>Whether a chord can be written on the beat: its staff has strings and none of its notes is tied.</summary>
    public static bool CanTakeChord(Beat beat) => beat.Voice.Bar.Staff.IsStringed && beat.Notes.All(IsRemovable);

    /// <summary>
    /// Takes the notes out and puts the new ones in, then checks every new note sounds exactly at its pitch (else puts everything back and
    /// refuses). <paramref name="snapshot"/> holds the beats as they were, for the undo. <paramref name="alsoChange"/> is more writing of the same
    /// command, run for each beat after its notes.
    /// </summary>
    public static EditResult Write(List<BeatChange> plan, out BeatSnapshot snapshot, Action<Beat>? alsoChange = null, IdSource? sharedIds = null)
    {
        snapshot = BeatSnapshot.Take(plan.Select(change => change.Beat));
        var ids = sharedIds ?? (plan.Count > 0 ? IdSource.For(plan[0].Beat) : null);
        foreach (var (beat, remove, add, soundFrom, movesTo) in plan)
        {
            StrumSettings.CloseUp(beat, remove);
            foreach (var note in remove)
            {
                beat.RemoveNote(note);
            }

            if (soundFrom is not null && movesTo is not null)
            {
                MoveToString(soundFrom, movesTo);
            }

            var dynamicsWithoutSource = NoteCommand.DynamicsAt(beat);
            foreach (var place in add)
            {
                var added = AddAt(beat, place, ids!);
                added.IsTieDestination = place.IsTied;
                if (soundFrom is null)
                {
                    added.Dynamics = dynamicsWithoutSource;
                }
                else
                {
                    NoteCommand.CopySound(soundFrom, added);
                }
            }

            NoteCommand.NumberNotes(beat);
            if (remove.Count > 0 && beat.Notes.Count == 0)
            {
                BeatEffects.ClearNoteMarks(beat);
            }

            alsoChange?.Invoke(beat);
        }

        var wrong = plan.SelectMany(change => change.Add.Append(change.SoundFromMovesTo).OfType<ChordPlace>().Select(place => (change.Beat, Place: place)))
            .FirstOrDefault(entry => !Sounds(entry.Beat, entry.Place));
        if (wrong.Beat is not null)
        {
            snapshot.Restore();
            BarRules.Finish(snapshot.Bars);
            return EditResult.Refused($"A note in bar {wrong.Beat.Voice.Bar.Index + 1} would not sound right, so nothing was changed.");
        }

        var result = BarRules.FinishAndCheck(snapshot);
        if (result.Success)
        {
            NoteCommand.RefreshBars(snapshot.Bars);
        }

        return result;
    }
}

/// <summary>
/// Builds the chord of a <see cref="ChordSpec"/> on each selected beat: the beat's own notes are taken out and the chord's notes put
/// in (a rest becomes the chord), the rhythm stays. A beat where the chord cannot be played on the track (no strings, a tied note, no voicing
/// that fits the tuning) is skipped whole and named in the result's message; the other beats are built. Nothing is written when every beat is skipped.
/// A <paramref name="label"/> (the chord name or Roman numeral) is written above every built beat as the staff's chord of that name, without a diagram;
/// without one, the name the beat showed before is taken off (it would name the old chord over the new one).
/// A command that builds many chords one after another (the chord progression) hands them one <paramref name="sharedIds"/> and one
/// <paramref name="sharedShapes"/>, so the song is scanned for the next free note id once and each guitar shape is searched once.
/// The Chord library writes a chosen fingering the same way, with exactly its strings and frets (<see cref="ChordLibrary.WriteAtCursor"/>).
/// </summary>
public sealed class ChordBuilderCommand(IReadOnlyList<SelectedItem> items, ChordSpec spec, string? label = null, IdSource? sharedIds = null, ShapeCache? sharedShapes = null) : IEditCommand
{
    private const string LabelIdStart = "ss:";

    private readonly List<(Staff Staff, string Id)> addedChords = [];
    private IReadOnlyList<ChordPlace>? exactPlaces;
    private BeatSnapshot? snapshot;
    private BarRebuild standIns = new();
    private List<FullBarRest> rewritten = [];
    private readonly WrittenRepeats repeats = new();

    /// <summary>The label of each beat, where it differs from beat to beat (a Roman numeral in the key of the bar); null uses the one label.</summary>
    public Func<Beat, string>? LabelOf { get; init; }

    /// <summary>The chord of each beat, where it differs from beat to beat (the chords of the song map); null uses the one chord.</summary>
    public Func<Beat, ChordSpec>? SpecOf { get; init; }

    /// <summary>A chord written on exactly these strings and frets (a fingering of the Chord library) instead of the shape the spec's voicing finds.</summary>
    internal ChordBuilderCommand(IReadOnlyList<SelectedItem> items, ChordSpec spec, string? label, IReadOnlyList<ChordPlace> exactPlaces)
        : this(items, spec, label)
    {
        this.exactPlaces = exactPlaces;
    }

    public string Description => exactPlaces is null ? "Build chord" : "Write chord shape";

    public EditResult Apply(Score score)
    {
        string problem = spec.Problem();
        var beats = new List<Beat>();
        if (problem.Length == 0)
        {
            problem = ChordWriting.CollectBeats(score, items, beats);
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var plan = new List<BeatChange>();
        var skipped = new List<Beat>();
        var shapes = sharedShapes ?? new ShapeCache();
        string voicingNote = "";
        foreach (var beat in beats)
        {
            var beatSpec = SpecOf?.Invoke(beat) ?? spec;
            var usedVoicing = beatSpec.Voicing;
            var places = exactPlaces is null ? ChordWriting.PlaceOn(beat, beatSpec, out usedVoicing, shapes) : ChordWriting.CanTakeChord(beat) ? exactPlaces : null;
            if (places is null)
            {
                skipped.Add(beat);
            }
            else
            {
                if (voicingNote.Length == 0)
                {
                    voicingNote = ChordBuilderTool.FallbackNote(beatSpec.Voicing, usedVoicing);
                }

                plan.Add(new BeatChange(beat, beat.Notes.ToList(), places, beat.Notes.FirstOrDefault()));
            }
        }

        if (plan.Count == 0)
        {
            return EditResult.Refused(RemapNotesCommand.SkippedSentence(skipped));
        }

        // A bar with a percent sign is written out first, and the chord goes onto the beat that stands at the place then.
        repeats.Write(plan.Select(change => change.Beat.Voice.Bar));
        plan = [.. plan.Select(WrittenOut)];
        addedChords.Clear();
        standIns = new BarRebuild();
        var ids = sharedIds ?? new IdSource(score);
        plan = [.. plan.Select(change => OnEmptySpace(change, ids))];
        rewritten = [.. plan.Select(change => FullBarRest.Write(change.Beat, ids)).OfType<FullBarRest>()];
        var result = ChordWriting.Write(plan, out var before, string.IsNullOrEmpty(label) && LabelOf is null ? ClearLabel : WriteLabel, ids);
        snapshot = before;
        if (!result.Success)
        {
            RemoveAddedChords();
            rewritten.ForEach(rest => rest.Undo());
            standIns.Undo();
            BarRules.Finish(before.Bars);
            repeats.Undo();
            return result;
        }

        string message = string.Join(" ", new[] { skipped.Count > 0 ? RemapNotesCommand.SkippedSentence(skipped) : result.Message, voicingNote }.Where(part => part.Length > 0));
        return repeats.AddTo(message.Length > 0 ? result with { Message = message } : result);
    }

    /// <summary>The change on the beat that stands at the place now that the bar is written out; any other change as it is.</summary>
    private BeatChange WrittenOut(BeatChange change)
    {
        var standIn = change.Beat;
        var bar = standIn.Voice.Bar;
        if (!repeats.HasWritten(bar))
        {
            return change;
        }

        var voice = bar.Voices.ElementAtOrDefault((int)standIn.Voice.Index) ?? bar.Voices[0];
        var beat = voice.Beats.ElementAtOrDefault((int)standIn.Index) ?? voice.Beats[0];
        return change with { Beat = beat, Remove = beat.Notes.ToList(), SoundFrom = beat.Notes.FirstOrDefault() };
    }

    public void Undo(Score score)
    {
        // The record of the chord was taken after the rests got their length, so it goes back first.
        snapshot!.Restore();
        rewritten.ForEach(rest => rest.Undo());
        standIns.Undo();
        RemoveAddedChords();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
        repeats.Undo();
    }

    /// <summary>
    /// In a bar the track does not play (voice 1), the stand-in becomes a rest of its length with empty space after it, and the chord goes on that rest,
    /// so the bar keeps its length.
    /// </summary>
    private BeatChange OnEmptySpace(BeatChange change, IdSource ids)
    {
        var standIn = change.Beat;
        var voice = standIn.Voice;
        if (voice.Index != 0 || !BarRebuild.IsUnused(voice))
        {
            return change;
        }

        standIns.KeepForUndo(voice);
        var length = standIn.Duration;
        UseEmptySpaceCommand.WriteInto(UseEmptySpaceCommand.FillUnused(standIn, ids), length, ids);
        return change with { Beat = voice.Beats[0] };
    }

    /// <summary>Points the beat at the staff's chord of this name, adding that chord (name only, no diagram) the first time.</summary>
    private void WriteLabel(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        string words = LabelOf?.Invoke(beat) ?? label ?? "";
        var chord = new Chord { Name = words, ShowDiagram = false };
        beat.ChordId = ChordNaming.IdHolding(staff, LabelIdStart + words, chord, addedChords);
    }

    /// <summary>The rebuilt beat shows no chord name (the snapshot puts the old one back on undo).</summary>
    private static void ClearLabel(Beat beat) => beat.ChordId = null;

    /// <summary>Takes the chords this command added out of their staffs again (the beats' own copies are put back by the snapshot).</summary>
    private void RemoveAddedChords()
    {
        foreach (var (staff, id) in addedChords)
        {
            staff.Chords!.Delete(id);
        }
    }
}

/// <summary>
/// A chord box (a chord diagram) on one beat: the chord name, the fret of each string, the fret the diagram starts at and one barre. <see cref="Frets"/> lists the
/// strings lowest first, as the track's tuning does: -1 is a string that is not played (muted or left out), 0 an open string, 1 to 24 a fret. A box is a drawing: it
/// never changes unless it is edited, whatever the notes do. alphaTab keeps the barre as a fret only, so it has no string range.
/// </summary>
public sealed record ChordBox(string Name, IReadOnlyList<int> Frets, int FirstFret, int? Barre)
{
    public const int NotPlayed = -1;

    /// <summary>The barres of the song's box beside <see cref="Barre"/>: drawn and written back, but the window sets one barre only.</summary>
    public IReadOnlyList<int> OtherBarres { get; init; } = [];

    public const int LowestFirstFret = 1;
    public const int MostFirstFret = MusicLimits.HighestFret;

    /// <summary>The frets one diagram shows below its nut.</summary>
    public const int ShownFrets = 5;

    /// <summary>A Guitar Pro file keeps a barre only when this many strings have a dot on its fret.</summary>
    internal const int FewestBarreDots = 2;

    /// <summary>A box for a track with this many strings with no dot: every string not played, first fret 1, no barre.</summary>
    public static ChordBox Empty(string name, int stringCount) => new(name, Enumerable.Repeat(NotPlayed, stringCount).ToList(), LowestFirstFret, null);

    /// <summary>The box a chord of the staff's chord list says, or null when it has no diagram. A barre listed twice is one barre.</summary>
    public static ChordBox? Of(Chord? chord) =>
        chord is null || !ChordWriting.HasDiagram(chord)
            ? null
            : new ChordBox(chord.Name, [.. chord.Strings.Select(fret => (int)fret).Reverse()], Math.Max((int)chord.FirstFret, LowestFirstFret), chord.BarreFrets.Select(fret => (int)fret).Cast<int?>().FirstOrDefault())
            {
                OtherBarres = [.. chord.BarreFrets.Select(fret => (int)fret).Distinct().Skip(1)],
            };

    /// <summary>The box that holds the frets the beat's notes are played on (strings with no note or a muted note are not played); the diagram starts at the lowest fret when the notes reach beyond the first five.</summary>
    public static ChordBox FromNotes(Beat beat, string name)
    {
        int stringCount = beat.Voice.Bar.Staff.Tuning.Count;
        var frets = Enumerable.Range(1, stringCount).Select(number => beat.GetNoteOnString(number) is { IsDead: false } note ? (int)note.Fret : NotPlayed).ToList();
        return new ChordBox(name, frets, FirstFretFor(frets), null);
    }

    /// <summary>The box of the chord the name says, as a shape on the staff's tuning and capo (<see cref="ChordShapes"/>); a name the chord tools do not read, or a chord this tuning cannot play, gives an empty box.</summary>
    public static ChordBox FromName(Staff staff, string name)
    {
        var empty = Empty(name, staff.Tuning.Count);
        if (BarChords.Parse(name) is not { } spec || ChordPlacement.Shape(staff, spec) is not { } places)
        {
            return empty;
        }

        var frets = empty.Frets.ToList();
        foreach (var place in places)
        {
            frets[place.String - 1] = place.Fret;
        }

        return empty with { Frets = frets, FirstFret = FirstFretFor(frets) };
    }

    /// <summary>The box a beat shows; a box that is switched off was never filled in, so it counts as none.</summary>
    internal static ChordBox? ShownOn(Beat beat) => beat.Chord is { ShowDiagram: true } shown ? Of(shown) : null;

    /// <summary>The highest fret a box may use where this one is kept: 24, or the highest number the box of the song already has.</summary>
    internal static int HighestFretFor(ChordBox? kept) =>
        kept is null ? MostFirstFret : Math.Max(MostFirstFret, kept.Frets.Append(kept.FirstFret).Append(kept.Barre ?? 0).Max());

    /// <summary>
    /// "" when the box can be written on a track with this many strings, else the plain sentence that says why not.
    /// <paramref name="highestFret"/> is above 24 only for a box of the song that goes higher (<see cref="HighestFretFor"/>).
    /// </summary>
    public string Problem(int stringCount, int highestFret = MostFirstFret)
    {
        string nameProblem = Name.Trim().Length == 0 ? "A chord box needs a chord name: type the name first." : ChordName.Problem(Name);
        if (nameProblem.Length > 0)
        {
            return nameProblem;
        }

        if (Frets.Count != stringCount)
        {
            return $"This track has {stringCount} strings, so the chord box needs {stringCount} frets.";
        }

        if (Frets.Any(fret => fret < NotPlayed || fret > highestFret))
        {
            return $"A fret of a chord box is from 0 (open) to {highestFret}.";
        }

        if (FirstFret < LowestFirstFret || FirstFret > highestFret)
        {
            return $"The first fret of a chord box is from {LowestFirstFret} to {highestFret}.";
        }

        return Barre is { } barre ? BarreProblem(barre, highestFret) : "";
    }

    private string BarreProblem(int barre, int highestFret)
    {
        if (barre < LowestFirstFret || barre > highestFret)
        {
            return $"The barre of a chord box is on a fret from {LowestFirstFret} to {highestFret}.";
        }

        return Frets.Count(fret => fret == barre) < FewestBarreDots ? $"The barre on fret {barre} needs a dot on fret {barre} on at least two strings." : "";
    }

    /// <summary>The first fret a diagram of these frets starts at: 1 when the frets fit the first five, else the lowest fretted note.</summary>
    public static int FirstFretFor(IReadOnlyList<int> frets)
    {
        var fretted = frets.Where(fret => fret > 0).ToList();
        return fretted.Count == 0 || fretted.Max() <= ShownFrets ? LowestFirstFret : Math.Min(fretted.Min(), MostFirstFret);
    }

    /// <summary>The chord for the staff's chord list, with this box's name.</summary>
    internal Chord ToChord()
    {
        var chord = new Chord { Name = ChordName.Normalised(Name), FirstFret = FirstFret, ShowName = true, ShowDiagram = true, ShowFingering = false };
        foreach (int fret in Frets.Reverse())
        {
            chord.Strings.Add(fret);
        }

        if (Barre is { } barre)
        {
            chord.BarreFrets.Add(barre);
        }

        // Another barre stays while it still has its dots.
        foreach (int other in OtherBarres.Where(other => other != Barre && Frets.Count(fret => fret == other) >= FewestBarreDots))
        {
            chord.BarreFrets.Add(other);
        }

        return chord;
    }
}

/// <summary>
/// Puts a chord box (<see cref="ChordBox"/>) on every selected beat that has notes, with the box's name as the beat's chord name, as one undo step named "Add chord box Am"
/// or "Change chord box Am". The name must not be empty. A beat with no notes is skipped (the writer would drop its box) and named; a track with no strings is refused.
/// </summary>
public sealed class SetChordBoxCommand(IReadOnlyList<SelectedItem> items, ChordBox box) : IEditCommand
{
    private readonly List<(Beat Beat, string? ChordId)> before = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];
    private string name = "Chord box";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        // A written rest keeps its box in a Guitar Pro save; empty space does not.
        var written = beats.Where(beat => !beat.IsEmpty).ToList();
        problem = problem.Length > 0 ? problem : CheckBeats(written);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var named = box with { Name = ChordName.Normalised(box.Name) };
        name = $"{(written.Any(beat => ChordWriting.HasDiagram(beat.Chord)) ? "Change" : "Add")} chord box {named.Name}";
        before.Clear();
        addedChords.Clear();
        // Another track that shows the old name at the same place gets the new name; its own chord box stays.
        var besides = written.SelectMany(MapChordNames.SameNameBeside).Except(written).Where(beat => MapChordNames.NameOn(beat) != named.Name).ToList();
        foreach (var beat in written)
        {
            before.Add((beat, beat.ChordId));
            beat.ChordId = ChordNaming.AddBoxChord(beat.Voice.Bar.Staff, named.ToChord(), addedChords);
        }

        foreach (var beat in besides)
        {
            before.Add((beat, beat.ChordId));
            beat.ChordId = ChordNaming.IdFor(beat, named.Name, addedChords);
        }

        int skipped = beats.Count - written.Count;
        string message = skipped > 0 ? $"{Counts.Of(skipped, "beat", "is", "are")} empty space and got no chord box." : "";
        return new EditResult(true, message, written.Select(beat => (int)beat.Voice.Bar.Index).Distinct().ToList());
    }

    public void Undo(Score score)
    {
        foreach (var (beat, chordId) in before)
        {
            beat.ChordId = chordId;
        }

        foreach (var (staff, id) in addedChords)
        {
            staff.Chords!.Delete(id);
        }
    }

    private string CheckBeats(List<Beat> written)
    {
        if (written.Count == 0)
        {
            return "A chord box goes on a note or a rest.";
        }

        if (written.Any(beat => !beat.Voice.Bar.Staff.IsStringed))
        {
            return "A chord box needs a track with strings.";
        }

        // A box of the song that goes above fret 24 can be written again with the same frets.
        int highestFret = written.Max(beat => ChordBox.HighestFretFor(ChordBox.ShownOn(beat)));
        return written.Select(beat => box.Problem(beat.Voice.Bar.Staff.Tuning.Count, highestFret)).FirstOrDefault(sentence => sentence.Length > 0) ?? "";
    }
}

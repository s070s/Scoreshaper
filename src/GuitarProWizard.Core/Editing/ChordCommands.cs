using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>What one beat gets: the notes taken out and the notes put in, each on a string and fret. The new notes take their loudness and techniques from <paramref name="SoundFrom"/>, or the beat's dynamics when it is null (a rest).</summary>
internal sealed record BeatChange(Beat Beat, IReadOnlyList<Note> Remove, IReadOnlyList<ChordPlace> Add, Note? SoundFrom = null);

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

    /// <summary>Whether the chord has a diagram (some string is played), not only a name.</summary>
    public static bool HasDiagram(Chord? chord) => chord is not null && chord.Strings.Any(fret => fret >= 0);

    /// <summary>Where the chord's notes go on the beat's staff; null when the beat cannot take the chord (no strings, a tied note, no voicing the tuning can play).</summary>
    public static IReadOnlyList<ChordPlace>? PlaceOn(Beat beat, ChordSpec spec, ShapeCache? shapes = null) => PlaceOn(beat, spec, out _, shapes);

    /// <summary>As above, and <paramref name="usedVoicing"/> is the voicing that was placed (not the chosen one when that could not be played).</summary>
    public static IReadOnlyList<ChordPlace>? PlaceOn(Beat beat, ChordSpec spec, out ChordVoicing usedVoicing, ShapeCache? shapes = null)
    {
        var staff = beat.Voice.Bar.Staff;
        usedVoicing = spec.Voicing;
        return staff.IsStringed && beat.Notes.All(IsRemovable) ? ChordPlacement.Place(staff, spec, StaffPitch.HandPositionBefore(beat), out usedVoicing, shapes) : null;
    }

    /// <summary>
    /// Takes the notes out and puts the new ones in, then checks every new note sounds exactly at its pitch (else puts everything back and
    /// refuses). <paramref name="snapshot"/> holds the beats as they were, for the undo. <paramref name="alsoChange"/> is more writing of the same
    /// command, run for each beat after its notes.
    /// </summary>
    public static EditResult Write(List<BeatChange> plan, out BeatSnapshot snapshot, Action<Beat>? alsoChange = null, IdSource? sharedIds = null)
    {
        snapshot = BeatSnapshot.Take(plan.Select(change => change.Beat));
        var ids = sharedIds ?? (plan.Count > 0 ? IdSource.For(plan[0].Beat) : null);
        foreach (var (beat, remove, add, soundFrom) in plan)
        {
            foreach (var note in remove)
            {
                beat.RemoveNote(note);
            }

            var dynamicsWithoutSource = NoteCommand.DynamicsAt(beat);
            foreach (var place in add)
            {
                var added = NoteCommand.AddNote(beat, place.String, place.Fret, ids);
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
            alsoChange?.Invoke(beat);
        }

        var wrong = plan.SelectMany(change => change.Add.Select(place => (change.Beat, Place: place)))
            .FirstOrDefault(entry => (int?)entry.Beat.GetNoteOnString(entry.Place.String)?.RealValue != entry.Place.Pitch);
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
/// </summary>
public sealed class ChordBuilderCommand(IReadOnlyList<SelectedItem> items, ChordSpec spec, string? label = null, IdSource? sharedIds = null, ShapeCache? sharedShapes = null) : IEditCommand
{
    private const string LabelIdStart = "ss:";

    private readonly List<(Staff Staff, string Id)> addedChords = [];
    private BeatSnapshot? snapshot;

    public string Description => "Build chord";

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
            var places = ChordWriting.PlaceOn(beat, spec, out var usedVoicing, shapes);
            if (places is null)
            {
                skipped.Add(beat);
            }
            else
            {
                if (voicingNote.Length == 0)
                {
                    voicingNote = ChordBuilderTool.FallbackNote(spec.Voicing, usedVoicing);
                }

                plan.Add(new BeatChange(beat, beat.Notes.ToList(), places, beat.Notes.FirstOrDefault()));
            }
        }

        if (plan.Count == 0)
        {
            return EditResult.Refused(RemapNotesCommand.SkippedSentence(skipped));
        }

        addedChords.Clear();
        var result = ChordWriting.Write(plan, out var before, string.IsNullOrEmpty(label) ? ClearLabel : WriteLabel, sharedIds);
        snapshot = before;
        if (!result.Success)
        {
            RemoveAddedChords();
        }

        if (!result.Success)
        {
            return result;
        }

        string message = string.Join(" ", new[] { skipped.Count > 0 ? RemapNotesCommand.SkippedSentence(skipped) : result.Message, voicingNote }.Where(part => part.Length > 0));
        return message.Length > 0 ? result with { Message = message } : result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        RemoveAddedChords();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>Points the beat at the staff's chord of this name, adding that chord (name only, no diagram) the first time.</summary>
    private void WriteLabel(Beat beat)
    {
        var staff = beat.Voice.Bar.Staff;
        string id = LabelIdStart + label;
        if (staff.Chords is null || !staff.Chords.Has(id))
        {
            staff.AddChord(id, new Chord { Name = label ?? "", ShowDiagram = false });
            addedChords.Add((staff, id));
        }

        beat.ChordId = id;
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

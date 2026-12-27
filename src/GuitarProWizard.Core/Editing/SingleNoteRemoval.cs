using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Takes many single notes out of their chords as one step of Delete selection, with the checks and the tie handling of
/// <see cref="RemoveNoteCommand"/>: one saved copy of the touched beats, then each touched bar is finished, checked and drawn anew once.
/// </summary>
internal sealed class SingleNoteRemoval
{
    private BeatSnapshot? snapshot;
    private KeptSwing? keptSwing;

    public EditResult Apply(Score score, IReadOnlyList<SelectedItem> notes)
    {
        var removals = new List<Note>();
        var taken = new HashSet<Note>();
        foreach (var item in notes)
        {
            var beat = Selection.Find(score, item.Position);
            if (beat is null)
            {
                return EditResult.Refused("There is no such beat in this song.");
            }

            var note = Selection.NoteByKey(beat, item.NoteKey!.Value);
            // A note named a second time is gone already.
            if (note is null || !taken.Add(note))
            {
                return EditResult.Refused(MissingSentence(beat, item.NoteKey!.Value));
            }

            removals.Add(note);
        }

        Remove(removals);
        var result = BarRules.FinishAndCheck(snapshot!);
        if (result.Success)
        {
            keptSwing!.Settle(snapshot!.Bars);
            NoteCommand.RefreshBars(snapshot.Bars);
        }

        return result;
    }

    public void Undo()
    {
        if (snapshot is null)
        {
            return;
        }

        keptSwing?.Undo();
        keptSwing = null;
        snapshot.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
        snapshot = null;
    }

    private static string MissingSentence(Beat beat, int noteKey)
    {
        var staff = beat.Voice.Bar.Staff;
        // Strings are counted as Guitar Pro shows them: 1 is the highest.
        return staff.IsStringed ? $"String {staff.Tuning.Count - noteKey + 1} has no note on this beat." : "This beat has no such note.";
    }

    private void Remove(List<Note> notes)
    {
        var byBeat = notes.GroupBy(note => note.Beat).ToList();
        var beats = byBeat.Select(group => group.Key).ToHashSet();
        var tied = notes.Where(TieRelease.IsTied).ToList();
        var partners = tied.SelectMany(TieRelease.PartnersOf).Select(partner => partner.Beat).Where(other => !beats.Contains(other)).Distinct();
        snapshot = BeatSnapshot.Take(byBeat.Select(group => group.Key).Concat(partners));
        keptSwing = KeptSwing.Take(snapshot.Bars);
        foreach (var note in tied.Where(TieRelease.IsTied))
        {
            // Releasing one note of a tie can untie the next one already.
            TieRelease.Release(note);
        }
        foreach (var group in byBeat)
        {
            RemoveFrom(group.Key, [.. group]);
        }
    }

    private static void RemoveFrom(Beat beat, List<Note> notes)
    {
        StrumSettings.CloseUp(beat, notes);
        notes.ForEach(beat.RemoveNote);
        NoteCommand.NumberNotes(beat);
        if (beat.Notes.Count == 0)
        {
            BeatEffects.ClearNoteMarks(beat);
        }
    }
}

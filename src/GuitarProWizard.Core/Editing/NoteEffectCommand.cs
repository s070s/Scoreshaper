using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What one selected beat does with a playing technique: it cannot take it, already has it, or gets it written.</summary>
public enum EffectPlan
{
    Skip,
    Already,
    Write,
}

/// <summary>
/// What the commands that set a Guitar Pro playing technique on the selected notes (a trill, tremolo picking, a slide) share. The technique is
/// stored as the song's own note or beat setting, so a Guitar Pro save keeps it and the MIDI file plays it. The subclass says per beat whether it
/// can take the technique; a beat that cannot is skipped whole (nothing of it is written) and named in the result's message; a beat that has it
/// already is left. Nothing is written when no beat changes. Undo puts the beats back as they were.
/// </summary>
public abstract class NoteEffectCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public abstract string Description { get; }

    /// <summary>The selected items the command works on, for a command that looks at them before the write.</summary>
    protected IReadOnlyList<SelectedItem> SelectedItems => items;

    /// <summary>Every beat of the selection, known once <see cref="Apply"/> has found them.</summary>
    protected IReadOnlyCollection<Beat> SelectedBeats { get; private set; } = [];

    /// <summary>The sentence for a run where every selected beat has the technique already.</summary>
    protected abstract string NothingChangesSentence { get; }

    /// <summary>The sentence about the settings when they cannot be written ("" when they are good).</summary>
    protected virtual string SettingsProblem => "";

    /// <summary>
    /// True for a technique that takes something from the note before: the beats are then planned and written first to last, whatever order they were
    /// selected in, and the subclass remembers what this run gives to each.
    /// </summary>
    protected virtual bool FollowsSongOrder => false;

    /// <summary>A sentence that refuses the whole run before anything is planned (a mark that makes no sense on a drum track); "" when the run may go on. Gets every selected beat.</summary>
    protected virtual string RefusalFor(IReadOnlyCollection<Beat> beats) => "";

    /// <summary>Whether this beat (with its selected notes) can take the technique, has it already, or must be skipped.</summary>
    protected abstract EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes);

    /// <summary>Why a beat planned as <see cref="EffectPlan.Skip"/> was skipped, for the sentence that says how to fix it.</summary>
    protected virtual SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipRules.PitchReasonFor(beat, chosen: notes);

    /// <summary>Writes the technique on the notes of a beat that was planned as <see cref="EffectPlan.Write"/> (the beat is the song's own beat).</summary>
    protected abstract void Write(Beat beat, IReadOnlyList<Note> notes);

    /// <summary>The beats a write changes besides this one (a slide also links to the beat of its target note), so the undo puts them back.</summary>
    protected virtual IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) => [];

    public virtual EditResult Apply(Score score)
    {
        if (SettingsProblem.Length > 0)
        {
            return EditResult.Refused(SettingsProblem);
        }

        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        SelectedBeats = notesByBeat.Keys;
        string refusal = RefusalFor(SelectedBeats);
        if (refusal.Length > 0)
        {
            return EditResult.Refused(refusal);
        }

        var writing = new List<(Beat Beat, List<Note> Notes)>();
        var skipped = new SkipReport();
        var ordered = FollowsSongOrder ? InSongOrder(notesByBeat) : notesByBeat.ToList();
        foreach (var (beat, notes) in ordered)
        {
            var plan = Plan(beat, notes);
            if (plan == EffectPlan.Skip)
            {
                skipped.Add(beat, SkipReasonFor(beat, notes));
            }
            else if (plan == EffectPlan.Write)
            {
                writing.Add((beat, notes));
            }
        }

        if (writing.Count == 0)
        {
            return EditResult.Refused(skipped.IsEmpty ? NothingChangesSentence : skipped.Sentence());
        }

        // A hammer-on set from the roll takes the slide out of its note off, and that is said (a slide says what it replaces itself).
        var slid = writing.SelectMany(entry => entry.Notes).Select(SkipRules.FirstOfTie).Distinct()
            .Where(note => BendSlideExclusion.SlidesOut(note) && !BendSlideExclusion.HasHammerOn(note)).ToList();
        var touched = writing.SelectMany(entry => AlsoTouched(entry.Beat, entry.Notes).Prepend(entry.Beat)).Distinct();
        snapshot = BeatSnapshot.Take(touched);
        writing.ForEach(entry => Write(entry.Beat, entry.Notes));
        var result = BarRules.FinishAndCheck(snapshot);
        result = result.Success && !skipped.IsEmpty ? result with { Message = skipped.Sentence() } : result;
        int replaced = slid.Count(note => !BendSlideExclusion.SlidesOut(note) && BendSlideExclusion.HasHammerOn(note));
        return BendSlideExclusion.Say(result, replaced, "hammer-on or pull-off", "slide");
    }

    private static List<KeyValuePair<Beat, List<Note>>> InSongOrder(Dictionary<Beat, List<Note>> notesByBeat) =>
        [.. notesByBeat.OrderBy(entry => entry.Key.Voice.Bar.Staff.Track.Index).ThenBy(entry => entry.Key.Voice.Bar.Staff.Index)
            .ThenBy(entry => entry.Key.Voice.Index).ThenBy(entry => entry.Key.Voice.Bar.Index).ThenBy(entry => entry.Key.Index)];

    public virtual void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }
}

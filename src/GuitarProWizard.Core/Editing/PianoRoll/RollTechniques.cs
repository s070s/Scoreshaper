using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The playing techniques the roll sets besides slides (<see cref="SlideCommand"/> does those): FR-Q09, Q12, Q13, Q14.</summary>
public enum RollTechnique
{
    HammerOnPullOff,
    PalmMute,
    LetRing,
    DeadNote,
}

/// <summary>
/// What an in-place roll edit asks for: the command (null when nothing is to be done) and, when there is none, the plain sentence that says why.
/// Techniques, slides and ties change notes without moving them in time, so they reuse the Editor's own commands (PIANO-ROLL-SPEC 2.6).
/// </summary>
public sealed record RollInPlaceEdit(IEditCommand? Command, string Message)
{
    public static RollInPlaceEdit Refused(string message) => new(null, message);
}

/// <summary>
/// Turns a technique on or off for the selected notes of a stringed track (FR-Q09, Q12, Q13, Q14). A hammer-on or pull-off goes from the note to the
/// next note on its string, so a note without one is skipped and named, as <see cref="SlideCommand"/> does. One undo step; the techniques are the
/// song's own note settings, so a Guitar Pro save keeps them.
/// </summary>
public sealed class RollTechniqueCommand(IReadOnlyList<SelectedItem> items, RollTechnique technique, bool isOn) : NoteEffectCommand(items)
{
    private const string SameFretRefusal = "The next note on the string is on the same fret, so there is nothing to hammer on or pull off to.";

    // Both are made anew by each Apply, so a redo starts clean.
    private SkipReport leftInChords = new();
    private bool hasSameFretBeat;
    private bool hasOtherBeat;

    public override string Description => $"{(isOn ? "Set" : "Remove")} {Words}";

    protected override string NothingChangesSentence => isOn ? $"The selected notes have {Words} already." : $"The selected notes have no {Words}.";

    private string Words => technique switch
    {
        RollTechnique.HammerOnPullOff => "hammer-on or pull-off",
        RollTechnique.PalmMute => "palm mute",
        RollTechnique.LetRing => "let ring",
        _ => "dead note",
    };

    public override EditResult Apply(Score score)
    {
        leftInChords = new SkipReport();
        hasSameFretBeat = false;
        hasOtherBeat = false;
        var result = base.Apply(score);
        if (!result.Success)
        {
            // When every beat was left for its equal frets, the refusal says just that.
            return hasSameFretBeat && !hasOtherBeat ? EditResult.Refused(SameFretRefusal) : result;
        }

        return leftInChords.IsEmpty ? result : result with { Message = $"{result.Message} {leftInChords.Sentence()}".TrimStart() };
    }

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        var takers = notes.Where(note => !LeadsToSameFret(note)).ToList();
        bool canTake = beat.Voice.Bar.Staff.IsStringed && takers.Count > 0
            && takers.All(note => !NeedsTarget || GuitarProLinks.Keeps(LastOf(note), Note.NextNoteOnSameLine(LastOf(note))));
        if (!canTake)
        {
            return EffectPlan.Skip;
        }

        hasOtherBeat = true;
        if (IsAlready(takers))
        {
            return EffectPlan.Already;
        }

        if (takers.Count < notes.Count)
        {
            leftInChords.Add(beat, SkipReason.SameFret);
        }

        return EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes)
    {
        if (beat.Voice.Bar.Staff.IsStringed && notes.All(LeadsToSameFret))
        {
            hasSameFretBeat = true;
            return SkipReason.SameFret;
        }

        hasOtherBeat = true;
        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return SkipRules.PitchReasonFor(beat);
        }

        return notes.Any(note => Note.NextNoteOnSameLine(LastOf(note)) is null) ? SkipReason.NoNoteToHammerTo : SkipReason.HammerTooFar;
    }

    /// <summary>A hammer-on to the same fret does nothing, so such a note gets no mark; taking a mark off stays possible.</summary>
    private bool LeadsToSameFret(Note note) => NeedsTarget && HammerFrets.GoesToSameFret(LastOf(note), Note.NextNoteOnSameLine(LastOf(note)));

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes.Where(note => !LeadsToSameFret(note)).SelectMany(PartsOf))
        {
            // The beat's own let ring would keep the mark drawn on a part of the chain.
            if (technique == RollTechnique.LetRing && !isOn)
            {
                note.Beat.IsLetRing = false;
            }

            Write(note);
            // A hammer-on changes no length; the other three do.
            if (isOn && technique != RollTechnique.HammerOnPullOff)
            {
                NoteLength.LetMarkDecide(note);
            }
        }
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) =>
        notes.SelectMany(PartsOf)
            .SelectMany(note => new[] { note, note.HammerPullDestination, NeedsTarget ? Note.NextNoteOnSameLine(LastOf(note)) : null })
            .OfType<Note>().Select(target => target.Beat);

    /// <summary>A tied note is one note in the roll, so a technique is looked for and taken off on all its written parts.</summary>
    private static IEnumerable<Note> PartsOf(Note note) => SkipRules.TieOf(note);

    /// <summary>The part a hammer-on leaves from: the next note is struck after the whole tie.</summary>
    private static Note LastOf(Note note) => SkipRules.TieOf(note)[^1];

    /// <summary>
    /// A hammer-on counts when any part has it (old files have it on the first one); the other techniques are on every part. A hammer-on beside a slide out
    /// (an older version allowed both) is not there "already": choosing it again takes the slide off.
    /// </summary>
    private bool IsAlready(IReadOnlyList<Note> notes) => technique == RollTechnique.HammerOnPullOff
        ? notes.All(note => PartsOf(note).Any(Has) == isOn && !(isOn && BendSlideExclusion.SlidesOut(note)))
        : notes.SelectMany(PartsOf).All(note => Has(note) == isOn);

    /// <summary>Only turning a hammer-on on needs the note after it.</summary>
    private bool NeedsTarget => technique == RollTechnique.HammerOnPullOff && isOn;

    private bool Has(Note note) => technique switch
    {
        RollTechnique.HammerOnPullOff => note.IsHammerPullOrigin,
        RollTechnique.PalmMute => note.IsPalmMute,
        RollTechnique.LetRing => note.IsLetRing,
        _ => note.IsDead,
    };

    private void Write(Note note)
    {
        switch (technique)
        {
            case RollTechnique.HammerOnPullOff:
                // The link to the note after goes first, so a changed mark starts clean; finishing links it again.
                if (note.HammerPullDestination is { } destination)
                {
                    destination.HammerPullOrigin = null;
                }

                note.HammerPullDestination = null;
                BendSlideExclusion.ClearSlideOut(note, isHammerOnSet: isOn);
                // Only the last part of a tie carries the mark.
                note.IsHammerPullOrigin = isOn && note.TieDestination is null;
                break;
            case RollTechnique.PalmMute:
                note.IsPalmMute = isOn;
                break;
            case RollTechnique.LetRing:
                note.IsLetRing = isOn;
                break;
            default:
                note.IsDead = isOn;
                break;
        }
    }
}

/// <summary>Tie and untie from the roll (FR-Q29, Q30), on the Editor's own commands: the roll's note is a whole tie chain addressed by its first note.</summary>
public static class RollTies
{
    private const string NothingSelected = RollOperationSupport.NoneSelected;

    // The written starts in 7:4 and 9:8 groups are rounded to whole ticks, so the next note may start a tick or two beside the end of this one.
    private const int TieGapToleranceTicks = 2;

    /// <summary>
    /// Ties each selected note to the note of the same pitch (and string) that starts right where it ends. With two or more selected notes of one string and
    /// pitch only these are tied, each to the next one, and the last is not tied on (R6-G15-001). Only the strings of the found notes are tied: the other
    /// notes of the next beat stay as they are.
    /// </summary>
    public static RollInPlaceEdit TieToNext(Score score, RollModel model, IEnumerable<SelectedItem> selection)
    {
        var notes = SelectedNotes(score, model, selection);
        if (notes.Count == 0)
        {
            return RollInPlaceEdit.Refused(NothingSelected);
        }

        var candidates = RollKeyEdits.EditedNotes(model);
        var targets = notes.GroupBy(note => (note.StringNumber, note.Pitch))
            .SelectMany(group => TiedNotesOf([.. group.OrderBy(note => note.WrittenStart)], candidates))
            .ToList();
        if (targets.Count == 0)
        {
            return RollInPlaceEdit.Refused($"The note {NoteNames.ToName(notes[0].Pitch)} has no note of the same pitch right after it to tie to.");
        }

        var stringsPerBeat = targets.GroupBy(target => target.Position)
            .ToDictionary(group => group.Key, group => (IReadOnlyCollection<int>)group.Select(target => target.NoteKey).ToList());
        return new RollInPlaceEdit(new TieCommand(stringsPerBeat.Keys.ToList(), null, stringsPerBeat), "");
    }

    /// <summary>The notes the selected ones of one string and pitch are tied to: a single one reaches any note after it, several only each other.</summary>
    private static IEnumerable<RollNote> TiedNotesOf(List<RollNote> selected, IReadOnlyList<RollNote> candidates)
    {
        if (selected.Count == 1)
        {
            return new[] { NoteRightAfter(selected[0], candidates) }.OfType<RollNote>();
        }

        return selected.Zip(selected.Skip(1), (note, following) => NoteRightAfter(note, [following])).OfType<RollNote>();
    }

    private static RollNote? NoteRightAfter(RollNote note, IReadOnlyList<RollNote> candidates)
    {
        long end = note.WrittenStart + note.WrittenTicks;
        return candidates
            .Where(other => other.Pitch == note.Pitch && other.StringNumber == note.StringNumber && Math.Abs(other.WrittenStart - end) <= TieGapToleranceTicks)
            .MinBy(other => Math.Abs(other.WrittenStart - end));
    }

    /// <summary>Takes every tie off the selected notes' chains, so each piece is a note of its own again (the pieces keep their pitch and time).</summary>
    public static RollInPlaceEdit Untie(Score score, RollModel model, IEnumerable<SelectedItem> selection)
    {
        var notes = SelectedNotes(score, model, selection);
        if (notes.Count == 0)
        {
            return RollInPlaceEdit.Refused(NothingSelected);
        }

        var pieces = new List<SelectedItem>();
        foreach (var roll in notes.Where(note => note.IsTiedChain))
        {
            var note = Selection.Find(score, roll.Position) is { } beat ? Selection.NoteByKey(beat, roll.NoteKey) : null;
            for (var piece = note?.TieDestination; piece is not null; piece = piece.TieDestination)
            {
                pieces.Add(new SelectedItem(BeatPosition.Of(piece.Beat), Selection.NoteKey(piece)));
            }
        }

        if (pieces.Count == 0)
        {
            return RollInPlaceEdit.Refused("The selected notes are not tied.");
        }

        // Only the pieces of the selected chains are released: the other notes of the same beats stay tied.
        return new RollInPlaceEdit(new UntieCommand(pieces.Select(piece => piece.Position).Distinct().ToList(), pieces), "");
    }

    /// <summary>The selected notes, a note that is the later piece of a tie found through the first note of its chain like the other roll tools do.</summary>
    private static List<RollNote> SelectedNotes(Score score, RollModel model, IEnumerable<SelectedItem> selection) => RollOperationSupport.SelectedNotes(score, model, selection);
}

using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which note stays where selected notes sound together.</summary>
public enum SoloizeKeep
{
    Highest,
    Lowest,
    Loudest,
    FirstStarted,
}

/// <summary>
/// Soloize: one note at a time. Where selected notes of a staff sound together (a note starts before another one has ended; every voice of the staff counts,
/// and a note lasts as long as it is written, with the notes tied after it), one stays and the others are taken out: the highest, the lowest, the loudest
/// (exact MIDI velocity, else the dynamics) or the first started; a tie in that order goes to the first started, then the higher note. A muted note on a
/// string (x) stays only where no sounding note does. Notes are picked
/// one after the other in that order, and a note goes only when it sounds together with a note already kept, so as few notes as possible are taken out.
/// A beat that loses all its notes becomes a rest of the same length, so the rhythm
/// does not change. A tied note is never taken out (and always counts as kept); a grace note and a note that continues a tie are not looked at.
/// The message names the tied notes that stay together. Refused: nothing selected, a selection where no notes sound together, and one where only tied notes do.
/// Undo puts every beat back.
/// </summary>
public sealed class SoloizeCommand(IReadOnlyList<SelectedItem> items, SoloizeKeep keep) : IEditCommand
{
    internal const string NothingSoundsTogether = "No selected notes sound together";
    internal const string OnlyTiedSoundTogether = "The selected notes that sound together are tied, and a tied note is not taken out: remove the tie first.";

    private BeatSnapshot? snapshot;
    private DeleteBeatsCommand? graceStep;
    private PartedJoins? parted;

    public string Description => "Soloize";

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var selected);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var removed = NotesToRemove(selected, keep, out var leftTied);
        if (removed.Count == 0)
        {
            return EditResult.Refused(leftTied.Count > 0 ? OnlyTiedSoundTogether : $"{NothingSoundsTogether}, so nothing was changed.");
        }

        var plan = removed.GroupBy(note => note.Beat).Select(group => new BeatChange(group.Key, [.. group], [])).ToList();
        // Read before the notes go: a beat that loses all of them leaves its grace notes with nothing to lead to.
        var graceBeats = plan.Where(change => change.Beat.Notes.Count == change.Remove.Count)
            .SelectMany(change => GraceNotesBefore.BeatsBefore(change.Beat)).ToList();
        var graces = graceBeats.Select(BeatPosition.Of).ToList();
        // Before the notes go: finishing would join a hammer-on or slide to a later note on the string.
        parted = PartedJoins.ByRemoving([.. removed, .. graceBeats.SelectMany(beat => beat.Notes)]);
        var result = ChordWriting.Write(plan, out var before);
        snapshot = before;
        if (!result.Success)
        {
            parted.Restore();
            return result;
        }

        result = SayingLeft(SayingParted(result), leftTied);
        if (graces.Count == 0)
        {
            return result;
        }

        graceStep = DeleteBeatsCommand.LeaveRests(graces);
        var taken = graceStep.Apply(score);
        if (!taken.Success)
        {
            // Nothing of the grace step was done; the notes taken out go back too.
            graceStep = null;
            Undo(score);
            return taken;
        }

        return EditResult.Done([.. result.ChangedBars.Union(taken.ChangedBars)]) with { Message = result.Message };
    }

    public void Undo(Score score)
    {
        graceStep?.Undo(score);
        graceStep = null;
        snapshot!.Restore();
        parted!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    private static EditResult SayingLeft(EditResult result, List<Note> leftTied)
    {
        if (leftTied.Count == 0)
        {
            return result;
        }

        return result with { Message = result.Message.Length > 0 ? $"{result.Message} {LeftSentence(leftTied)}" : LeftSentence(leftTied) };
    }

    /// <summary>"Left 2 tied notes in bars 3 and 4."</summary>
    internal static string LeftSentence(List<Note> leftTied)
    {
        var bars = leftTied.Select(note => (int)note.Beat.Voice.Bar.Index + 1).Distinct().Order().ToList();
        string notes = leftTied.Count == 1 ? "1 tied note" : $"{leftTied.Count} tied notes";
        return $"Left {notes} in {(bars.Count == 1 ? "bar" : "bars")} {OstinatoTool.BarList(bars)}.";
    }

    /// <summary>The result with the sentence about the marks taken off, and their bars among the changed ones.</summary>
    private EditResult SayingParted(EditResult result)
    {
        if (parted!.Count == 0)
        {
            return result;
        }

        var changed = result.ChangedBars.Concat(parted.Bars.Select(bar => (int)bar.Index)).Distinct().Order().ToList();
        string sentence = LooseJoins.Sentence(parted.Count);
        string message = result.Message.Length > 0 ? $"{result.Message} {sentence}" : sentence;
        return result with { Message = message, ChangedBars = changed };
    }

    /// <summary>The notes that go: those of the selected notes that sound together with a note that has a better place in the order of <paramref name="keep"/>. A tied one among them stays, and is in <paramref name="leftTied"/>.</summary>
    internal static List<Note> NotesToRemove(IReadOnlyList<Note> selected, SoloizeKeep keep, out List<Note> leftTied)
    {
        leftTied = [];
        var candidates = selected.Where(note => NoteLength.StartsSound(note) && note.Beat.GraceType == GraceType.None).ToList();
        var removed = new List<Note>();
        foreach (var staffNotes in candidates.GroupBy(note => note.Beat.Voice.Bar.Staff))
        {
            var keptSpans = new List<(int Start, int End)>();
            // The muted notes come last: the note that stays is picked among the sounding ones, and of muted notes alone one stays.
            foreach (var note in staffNotes.OrderBy(note => IsMuted(note) ? 2 : IsRemovable(note) ? 1 : 0).ThenBy(note => note, Comparer<Note>.Create((first, second) => Compare(first, second, keep))))
            {
                var written = WrittenNoteSpan.Of(note);
                bool isCovered = keptSpans.Any(span => WrittenNoteSpan.SoundTogether(span, written));
                if (isCovered && IsRemovable(note))
                {
                    removed.Add(note);
                    continue;
                }

                if (isCovered && TieRelease.IsTied(note))
                {
                    leftTied.Add(note);
                }

                keptSpans.Add(written);
            }
        }

        return removed;
    }

    private static bool IsRemovable(Note note) => ChordWriting.IsRemovable(note);

    /// <summary>A muted note on a string has no pitch; a muted drum hit is a hit like any other.</summary>
    private static bool IsMuted(Note note) => note.Beat.Voice.Bar.Staff.IsStringed && MovePlanner.IsDeadNote(note);

    /// <summary>The order the notes are picked in: the one that stays comes first.</summary>
    private static int Compare(Note first, Note second, SoloizeKeep keep)
    {
        int byLoudness = VelocityNotes.Of(second).CompareTo(VelocityNotes.Of(first));
        int byHeight = MusicReader.SoundingPitch(second).CompareTo(MusicReader.SoundingPitch(first));
        int byStart = WrittenNoteSpan.StartOf(first.Beat).CompareTo(WrittenNoteSpan.StartOf(second.Beat));
        return keep switch
        {
            SoloizeKeep.Highest => FirstNonZero(byHeight, byStart),
            SoloizeKeep.Lowest => FirstNonZero(-byHeight, byStart),
            SoloizeKeep.Loudest => FirstNonZero(byLoudness, byStart, byHeight),
            _ => FirstNonZero(byStart, byHeight),
        };
    }

    private static int FirstNonZero(params int[] comparisons) => comparisons.FirstOrDefault(comparison => comparison != 0);
}

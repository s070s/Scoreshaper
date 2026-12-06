using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>One copied beat: a detached copy and the sounding pitch of each of its notes (same order), so a paste can prove every pitch.</summary>
internal sealed record ClipBeat(Beat Copy, int[] Pitches);

/// <summary>The strings of the staff the music was copied from; equal strings let a paste keep every string and fret.</summary>
internal sealed record ClipStaff(bool IsStringed, bool IsPercussion, int Transposition, int[] OpenPitches)
{
    public static ClipStaff Of(Staff staff) => new(
        staff.IsStringed,
        staff.IsPercussion,
        (int)staff.TranspositionPitch,
        staff.IsStringed ? Enumerable.Range(1, staff.Tuning.Count).Select(number => StaffPitch.OpenPitch(staff, number)).ToArray() : []);

    public bool SameStringsAs(ClipStaff other) =>
        IsStringed == other.IsStringed && Transposition == other.Transposition && OpenPitches.SequenceEqual(other.OpenPitches);
}

/// <summary>
/// The copied beats of one voice in one bar. Offsets count from the first copied track and bar; LeadTicks is how far
/// after the copy's first beat this group starts (only for the first bar); Ticks is the length of the copied beats.
/// </summary>
internal sealed record ClipGroup(int TrackOffset, int Staff, int Voice, int BarOffset, double LeadTicks, double Ticks, ClipStaff Source, List<ClipBeat> Beats);

/// <summary>ScoreShaper's own clipboard: the copied music as detached beat copies, kept in memory (no system clipboard in Core).</summary>
public sealed class ClipboardContent
{
    private sealed record Piece(Voice Voice, ClipBeat Beat, double Start, double Ticks);

    private ClipboardContent(List<ClipGroup> groups)
    {
        Groups = groups;
    }

    internal IReadOnlyList<ClipGroup> Groups { get; }

    /// <summary>How many tracks the copied music covers.</summary>
    public int TrackCount => Groups.Max(group => group.TrackOffset) + 1;

    /// <summary>How many bars the copied music covers.</summary>
    public int BarCount => Groups.Max(group => group.BarOffset) + 1;

    /// <summary>How many beats (chords or rests) were copied.</summary>
    public int BeatCount => Groups.Sum(group => group.Beats.Count);

    /// <summary>Copies the selected beats (a whole beat, or only the selected notes of it); null with the refusal sentence in <paramref name="problem"/> when there is nothing to copy. Ties are not copied: a copied note starts a new sound.</summary>
    public static ClipboardContent? Copy(Score score, IReadOnlyList<SelectedItem> items, out string problem)
    {
        var pieces = new List<Piece>();
        foreach (var place in items.GroupBy(item => item.Position))
        {
            var beat = Selection.Find(score, place.Key);
            if (beat is null)
            {
                problem = "A selected beat is no longer in the song.";
                return null;
            }

            if (beat.IsEmpty)
            {
                continue;
            }

            bool isWhole = place.Any(item => item.IsWholeBeat);
            var kept = beat.Notes.Where(note => isWhole || place.Any(item => item.NoteKey == Selection.NoteKey(note))).ToList();
            if (!isWhole && kept.Count == 0)
            {
                problem = "A selected note is no longer in the song.";
                return null;
            }

            pieces.Add(new Piece(beat.Voice, Detach(beat, kept), beat.DisplayStart, beat.DisplayDuration));
        }

        problem = pieces.Count == 0 ? "Select notes or rests to copy first." : "";
        return pieces.Count == 0 ? null : new ClipboardContent(BuildGroups(pieces));
    }

    private static ClipBeat Detach(Beat beat, List<Note> kept)
    {
        var copy = BeatSnapshot.Copy(beat);
        for (int index = copy.Notes.Count - 1; index >= 0; index--)
        {
            if (!kept.Contains(beat.Notes[index]))
            {
                copy.RemoveNote(copy.Notes[index]);
            }
        }

        foreach (var note in copy.Notes)
        {
            note.IsTieDestination = false;
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        copy.ChordId = null; // a chord diagram belongs to the track it was written in
        return new ClipBeat(copy, kept.Select(note => (int)note.RealValue).ToArray());
    }

    private static List<ClipGroup> BuildGroups(List<Piece> pieces)
    {
        int firstTrack = pieces.Min(piece => (int)piece.Voice.Bar.Staff.Track.Index);
        int firstBar = pieces.Min(piece => (int)piece.Voice.Bar.Index);
        double firstStart = pieces.Where(piece => piece.Voice.Bar.Index == firstBar).Min(piece => piece.Start);

        var groups = new List<ClipGroup>();
        var voices = pieces.GroupBy(piece => piece.Voice).OrderBy(group => (group.Key.Bar.Staff.Track.Index, group.Key.Bar.Staff.Index, group.Key.Bar.Index, group.Key.Index));
        foreach (var voice in voices)
        {
            var ordered = voice.OrderBy(piece => piece.Start).ToList();
            var bar = voice.Key.Bar;
            int barOffset = (int)bar.Index - firstBar;
            double lead = barOffset == 0 ? ordered[0].Start - firstStart : 0;
            groups.Add(new ClipGroup((int)bar.Staff.Track.Index - firstTrack, (int)bar.Staff.Index, (int)voice.Key.Index, barOffset, lead,
                ordered.Sum(piece => piece.Ticks), ClipStaff.Of(bar.Staff), ordered.Select(piece => piece.Beat).ToList()));
        }

        return groups;
    }
}

/// <summary>Deletes the selection: a selected beat becomes a rest of its length (DeleteBeatsCommand), a selected note is taken out of its chord (RemoveNoteCommand).</summary>
public sealed class DeleteSelectionCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private List<IEditCommand> applied = [];

    public string Description => "Delete selection";

    public EditResult Apply(Score score)
    {
        applied = [];
        if (items.Count == 0)
        {
            return EditResult.Refused("Nothing is selected.");
        }

        var wholeBeats = items.Where(item => item.IsWholeBeat).Select(item => item.Position).Distinct().ToList();
        var commands = new List<IEditCommand>();
        if (wholeBeats.Count > 0)
        {
            commands.Add(DeleteBeatsCommand.LeaveRests(wholeBeats));
        }

        var singleNotes = items.Where(item => !item.IsWholeBeat && !wholeBeats.Contains(item.Position));
        commands.AddRange(singleNotes.Select(item => new RemoveNoteCommand(item.Position, item.NoteKey!.Value)));

        var changedBars = new SortedSet<int>();
        foreach (var command in commands)
        {
            var result = command.Apply(score);
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            applied.Add(command);
            changedBars.UnionWith(result.ChangedBars);
        }

        return EditResult.Done(changedBars.ToList());
    }

    public void Undo(Score score)
    {
        foreach (var command in Enumerable.Reverse(applied))
        {
            command.Undo(score);
        }

        applied = [];
    }
}

/// <summary>Copy plus delete: Clipboard holds the copy after a successful Apply; the selection becomes rests.</summary>
public sealed class CutCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private readonly DeleteSelectionCommand delete = new(items);

    /// <summary>The copied music; null until Apply has worked.</summary>
    public ClipboardContent? Clipboard { get; private set; }

    public string Description => "Cut";

    public EditResult Apply(Score score)
    {
        var copied = ClipboardContent.Copy(score, items, out string problem);
        if (copied is null)
        {
            return EditResult.Refused(problem);
        }

        var result = delete.Apply(score);
        if (result.Success)
        {
            Clipboard = copied;
        }

        return result;
    }

    public void Undo(Score score) => delete.Undo(score);
}

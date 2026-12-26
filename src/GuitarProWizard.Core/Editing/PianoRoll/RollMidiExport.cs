using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a MIDI export of the roll takes the notes from (FR-O03).</summary>
public enum RollMidiExportRange
{
    /// <summary>The notes that are selected.</summary>
    SelectedNotes,

    /// <summary>The notes that start inside the stretch of time chosen on the roll's ruler.</summary>
    TimeSelection,
}

/// <summary>Which tracks a MIDI export writes (FR-O22).</summary>
public enum RollMidiExportTracks
{
    /// <summary>Only the active track's part of the range.</summary>
    ActiveTrack,

    /// <summary>Every track that has a selected note (with a time range: every track that has a note in it).</summary>
    SelectionTracks,

    /// <summary>Every track, with all its notes in the time the range covers.</summary>
    AllTracks,
}

/// <summary>The choices of the MIDI export window (FR-O03, O10, O22).</summary>
/// <param name="NotesOnly">Write no bends: no bend, whammy or vibrato and no pitch-wheel points, only the notes (FR-O10).</param>
public sealed record RollMidiExportOptions(
    RollMidiExportRange Range = RollMidiExportRange.SelectedNotes,
    RollMidiExportTracks Tracks = RollMidiExportTracks.ActiveTrack,
    bool NotesOnly = false);

/// <summary>
/// Export from the roll as a .mid file (FR-O03 the selection, a time range; FR-O22 which tracks; FR-O10 notes only), without any window. The song to write is a
/// copy of the open song made by <see cref="NewPart.Build"/> (only the chosen notes, in the bars from the first to the last of them, every other beat a rest, so
/// the music stays in time), and the file is written by the one MIDI writer through <see cref="SongSaver"/>: the exact velocities, offsets, lengths and pitch
/// curves of the notes are written as they are (BR-GG4), the Demo refuses, and an old file is never lost. The open song does not change.
/// </summary>
public static class RollMidiExport
{
    private const string NoSelection = RollOperationSupport.NoneSelected;
    private const string UnnamedSong = "Untitled";
    private const string NoNotesInTime = "There are no notes in the time selection.";
    private const string NoneInActiveTrack = "The selection has no notes in the active track. Choose \"The tracks of the selection\" to write the notes of the other tracks.";
    private const string SuggestedWord = " selection";

    /// <summary>The song of the chosen notes, or null with the plain sentence of why not in <paramref name="problem"/>. The open song is not changed.</summary>
    public static Score? Build(Score source, IReadOnlyList<SelectedItem> selection, RollTimeRange? time, int activeTrack, RollMidiExportOptions options, out string problem)
    {
        var items = options.Range == RollMidiExportRange.TimeSelection
            ? NotesInTime(source, time, activeTrack, options.Tracks, out problem)
            : NotesOfSelection(source, selection, activeTrack, options.Tracks, out problem);
        if (problem.Length > 0)
        {
            return null;
        }

        var part = NewPart.Build(source, WithTiedPieces(source, items), out problem);
        if (part is not null && options.NotesOnly)
        {
            TakeOutBends(part);
        }

        return part;
    }

    /// <summary>The name the file dialog starts with: "Title selection.mid".</summary>
    public static string SuggestedName(string title)
    {
        char[] invalidLetters = Path.GetInvalidFileNameChars();
        string name = string.IsNullOrWhiteSpace(title) ? UnnamedSong : title.Trim();
        return string.Concat(name.Select(letter => invalidLetters.Contains(letter) ? '_' : letter)) + SuggestedWord + MidiWriter.Extension;
    }

    private static List<SelectedItem> NotesInTime(Score source, RollTimeRange? time, int activeTrack, RollMidiExportTracks tracks, out string problem)
    {
        problem = "";
        if (time is null || time.IsEmpty)
        {
            problem = RollOperations.NoTimeSelection;
            return [];
        }

        var trackNumbers = tracks == RollMidiExportTracks.ActiveTrack ? [activeTrack] : Enumerable.Range(0, source.Tracks.Count).ToList();
        var items = ItemsStartingIn(source, trackNumbers, time);
        problem = items.Count == 0 ? NoNotesInTime : "";
        return items;
    }

    private static List<SelectedItem> NotesOfSelection(Score source, IReadOnlyList<SelectedItem> selection, int activeTrack, RollMidiExportTracks tracks, out string problem)
    {
        problem = selection.Count == 0 ? NoSelection : "";
        if (problem.Length > 0)
        {
            return [];
        }

        if (tracks == RollMidiExportTracks.AllTracks)
        {
            return NotesInTimeOfSelection(source, selection);
        }

        var items = tracks == RollMidiExportTracks.ActiveTrack ? selection.Where(item => item.Position.Track == activeTrack).ToList() : [.. selection];
        problem = items.Count == 0 ? NoneInActiveTrack : "";
        return items;
    }

    /// <summary>Every note of every track that starts from the first selected note's written start to the last written end: the selected passage as all instruments play it.</summary>
    private static List<SelectedItem> NotesInTimeOfSelection(Score source, IReadOnlyList<SelectedItem> selection)
    {
        var chosen = selection.ToHashSet();
        var wholeBeats = selection.Where(item => item.IsWholeBeat).Select(item => item.Position).ToHashSet();
        var chosenNotes = new List<RollNote>();
        foreach (int track in selection.Select(item => item.Position.Track).Distinct())
        {
            chosenNotes.AddRange(AllNotes(source, track).Where(note => chosen.Contains(note.Item) || wholeBeats.Contains(note.Position)));
        }

        if (chosenNotes.Count == 0)
        {
            // Only rests are selected: there is no note to take a time from, so the selection itself is written.
            return [.. selection];
        }

        // The written places, not the sounding ones: a note that sounds late or early would leave out the other tracks' notes on its beat.
        var span = new RollTimeRange(chosenNotes.Min(note => note.WrittenStart), chosenNotes.Max(note => note.WrittenStart + note.WrittenTicks));
        return ItemsStartingIn(source, Enumerable.Range(0, source.Tracks.Count), span);
    }

    /// <summary>Every note of the track: all its staves and voices, not only those the roll is editing.</summary>
    private static IEnumerable<RollNote> AllNotes(Score source, int track)
    {
        for (int staff = 0; staff < source.Tracks[track].Staves.Count; staff++)
        {
            var model = RollModel.Build(source, track, staff);
            foreach (var note in Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar))
            {
                yield return note;
            }
        }
    }

    private static List<SelectedItem> ItemsStartingIn(Score source, IEnumerable<int> tracks, RollTimeRange time)
    {
        var range = time.Normalized();
        return [.. tracks.SelectMany(track => AllNotes(source, track)).Where(note => range.Contains(RollLoopRules.PlaceOf(note))).Select(note => note.Item)];
    }

    /// <summary>The items with every tied piece of their notes, also past the chosen time: the roll names a held note by its first piece only.</summary>
    private static List<SelectedItem> WithTiedPieces(Score source, IReadOnlyList<SelectedItem> items) =>
        [.. items.SelectMany(item => TiedPiecesOf(source, item).Prepend(item)).Distinct()];

    private static IEnumerable<SelectedItem> TiedPiecesOf(Score source, SelectedItem item)
    {
        var beat = item.NoteKey is null ? null : Selection.Find(source, item.Position);
        var note = beat is null ? null : Selection.NoteByKey(beat, item.NoteKey!.Value);
        if (note is null || note.IsTieDestination)
        {
            return [];
        }

        return SkipRules.TieOf(note).Skip(1).Select(piece => new SelectedItem(BeatPosition.Of(piece.Beat), Selection.NoteKey(piece)));
    }

    /// <summary>Takes every bend out of the song: the bends, whammy bars, vibrato and slides that alphaTab turns into pitch-wheel events, and the exact pitch-wheel points of the notes.</summary>
    private static void TakeOutBends(Score part)
    {
        foreach (var beat in ScoreFacts.AllBeats(part))
        {
            beat.Vibrato = VibratoType.None;
            beat.WhammyBarPoints?.Clear();
            beat.WhammyBarType = WhammyType.None;
            // Links set when the song was loaded; left in place they point at the removed whammy and alphaTab fails.
            beat.IsContinuedWhammy = false;
            beat.MaxWhammyPoint = null;
            beat.MinWhammyPoint = null;
        }

        foreach (var note in ScoreFacts.AllNotes(part))
        {
            note.BendPoints?.Clear();
            note.BendType = BendType.None;
            note.BendOrigin = null;
            note.IsContinuedBend = false;
            note.MaxBendPoint = null;
            note.Vibrato = VibratoType.None;
            // A slide is a glide of the pitch wheel too, and alphaTab writes no note for the end of a legato slide while it is linked.
            note.SlideInType = SlideInType.None;
            note.SlideOutType = SlideOutType.None;
            note.SlideTarget = null;
            note.SlideOrigin = null;
            if (NotePerformances.Get(note) is { } values && values.Wheel.Count > 0)
            {
                NotePerformances.Set(note, values with { PitchWheel = null });
            }
        }
    }
}

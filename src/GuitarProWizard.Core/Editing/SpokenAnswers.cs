using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The sentences about the selection that a screen reader hears after a key.</summary>
public static class SpokenAnswers
{
    /// <summary>"12 notes selected, bars 3 to 4", or "Nothing selected".</summary>
    public static string OfSelection(EditorScreen screen)
    {
        var items = screen.Selection.Items;
        if (items.Count == 0)
        {
            return "Nothing selected";
        }

        int first = items.Min(item => item.Position.Bar) + 1;
        int last = items.Max(item => item.Position.Bar) + 1;
        string bars = first == last ? $"bar {first}" : $"bars {first} to {last}";
        return $"{SizeOf(screen.Score, items)} selected, {bars}";
    }

    /// <summary>"4 notes moved to bar 2, beat 1, lowest E 2": what a key did to several notes, with the place of the first one.</summary>
    public static string OfNotes(EditorScreen screen, IReadOnlyList<SelectedItem> items, string did)
    {
        var notes = new List<Note>();
        foreach (var item in items)
        {
            if (Selection.Find(screen.Score, item.Position) is { } beat && item.NoteKey is { } key && Selection.NoteByKey(beat, key) is { } note)
            {
                notes.Add(note);
            }
        }

        if (notes.Count == 0)
        {
            return "";
        }

        var first = notes.MinBy(note => note.Beat.Voice.Bar.MasterBar.Start + note.Beat.PlaybackStart)!.Beat;
        string count = notes.Count == 1 ? "1 note" : $"{notes.Count} notes";
        string sentence = $"{count} {did} bar {first.Voice.Bar.Index + 1}, beat {EditorToolbar.BeatNumber(first)}";
        if (first.Voice.Bar.Staff.IsPercussion)
        {
            return sentence;
        }

        var lowest = notes.MinBy(EditorCursor.SoundOf)!;
        return $"{sentence}, lowest {SpokenCursor.OctaveName(EditorCursor.SoundOf(lowest), lowest.Beat.Voice.Bar, screen.ConcertPitch)}";
    }

    public static string OfSelectionMode(SelectionMode mode) => mode switch
    {
        SelectionMode.Add => "Add to selection",
        SelectionMode.Subtract => "Subtract from selection",
        _ => "New selection",
    };

    /// <summary>"3 notes"; a selection of rests only counts its rests.</summary>
    public static string SizeOf(Score score, IReadOnlyList<SelectedItem> items)
    {
        int notes = items.Sum(item => item.IsWholeBeat ? Selection.Find(score, item.Position)?.Notes.Count ?? 0 : 1);
        if (notes > 0)
        {
            return notes == 1 ? "1 note" : $"{notes} notes";
        }

        return items.Count == 1 ? "1 rest" : $"{items.Count} rests";
    }
}

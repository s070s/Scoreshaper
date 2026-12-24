using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The sentence a screen reader says when the cursor moves (the status line's live region): "Bar 3, beat 2, string 4, fret 5, quarter note, C sharp".
/// A rest says its length ("Bar 3, beat 2, quarter rest"), and so does empty space ("quarter of empty space"); a track without strings leaves out the string and
/// the fret; a spot with no note says so.
/// The strings are counted as Guitar Pro does (1 = the highest), like the status line.
/// </summary>
public static class SpokenCursor
{
    public const string EndOfSong = "End of song";

    private const string NoNoteHere = "no note here";

    /// <summary>The words for the spot the cursor is on; "End of song" after the last beat.</summary>
    public static string Sentence(Score score, EditorCursor cursor)
    {
        if (cursor.IsAtEnd || cursor.CurrentBeat is not { } beat)
        {
            return EndOfSong;
        }

        var parts = new List<string> { $"Bar {cursor.Bar + 1}", $"beat {EditorToolbar.BeatNumber(beat)}" };
        if (BarRebuild.IsUnused(beat.Voice))
        {
            parts.Add("empty bar");
            return string.Join(", ", parts);
        }

        // Empty space (left by Delete on a rest) has no rest sign, so it is not called a rest.
        if (beat.IsEmpty)
        {
            parts.Add($"{LengthWords(beat)} of empty space");
            return string.Join(", ", parts);
        }

        if (beat.Notes.Count == 0)
        {
            parts.Add($"{LengthWords(beat)} rest");
            return string.Join(", ", parts);
        }

        int stringCount = score.Tracks[cursor.Track].Staves[0].Tuning.Count;
        if (stringCount > 0)
        {
            parts.Add($"string {stringCount - cursor.StringNumber + 1}");
        }

        if (cursor.MatchingNote is not { } note)
        {
            parts.Add(NoNoteHere);
            parts.Add($"{LengthWords(beat)} note");
            return string.Join(", ", parts);
        }

        if (stringCount > 0)
        {
            parts.Add($"fret {note.Fret}");
        }

        parts.Add($"{LengthWords(beat)} note");
        if (!note.IsPercussion)
        {
            parts.Add(NameWords(EditorCursor.SoundOf(note), beat.Voice.Bar));
        }

        return string.Join(", ", parts);
    }

    /// <summary>"quarter", "dotted eighth", "triplet sixteenth": the beat's length as it is said.</summary>
    private static string LengthWords(Beat beat)
    {
        string length = beat.Duration switch
        {
            Duration.QuadrupleWhole => "quadruple whole",
            Duration.DoubleWhole => "double whole",
            Duration.Whole => "whole",
            Duration.Half => "half",
            Duration.Quarter => "quarter",
            Duration.Eighth => "eighth",
            Duration.Sixteenth => "sixteenth",
            Duration.ThirtySecond => "thirty-second",
            Duration.SixtyFourth => "sixty-fourth",
            Duration.OneHundredTwentyEighth => "one hundred twenty-eighth",
            _ => "two hundred fifty-sixth",
        };
        string dots = beat.Dots switch { 0 => "", 1 => "dotted ", _ => "double dotted " };
        bool isTriplet = beat.HasTuplet && beat.TupletNumerator == 3 && beat.TupletDenominator == 2;
        return $"{(isTriplet ? "triplet " : "")}{dots}{length}";
    }

    /// <summary>The note name as it is said, spelled for the bar's key: "C sharp", "B flat", "A".</summary>
    private static string NameWords(int pitch, Bar bar) =>
        KeySpelling.NameOf(pitch, bar).Replace("#", " sharp", StringComparison.Ordinal).Replace("b", " flat", StringComparison.Ordinal);
}

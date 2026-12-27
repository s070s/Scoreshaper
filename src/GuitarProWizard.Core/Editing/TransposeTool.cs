using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Transpose tool: the selected notes move by octaves and semitones
/// (<see cref="TransposeNotesCommand"/>; the editor's keys that move a note by a semitone or an octave are separate and unchanged).
/// </summary>
public static class TransposeTool
{
    private const string OctavesKey = "octaves";
    private const string SemitonesKey = "semitones";
    private const int MostOctaves = 10;
    private const int DefaultSemitones = 1;

    /// <summary>The settings of the Transpose tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(OctavesKey, "Octaves", 0, -MostOctaves, MostOctaves).Explained("A negative number moves down."),
        ToolField.Number(SemitonesKey, "Semitones", DefaultSemitones, -MusicLimits.SemitonesPerOctave, MusicLimits.SemitonesPerOctave).Explained("A negative number moves down."),
    ];

    /// <summary>Moves the selected notes by the dialog's amount, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int semitones = Amount(values);
        // Asked before the run, which changes the selection's notes.
        bool isWholeStretch = semitones % MusicLimits.SemitonesPerOctave != 0 && MovesWholeStretch(screen, semitones);
        var reaches = screen.Score.Tracks.Where(track => !track.IsPercussion).Select(ChordReach.Before).ToList();
        var command = new TransposeNotesCommand(screen.Selection.Items, semitones);
        var result = screen.Apply(command);
        if (!result.Success)
        {
            return result;
        }

        var sentences = reaches.Select(reach => reach.Sentence()).Prepend(result.Message).Append(command.NotMovedSentence);
        result = result with { Message = string.Join(" ", sentences.Where(sentence => sentence.Length > 0)) };
        if (!isWholeStretch)
        {
            return result;
        }

        // The signature stays, because a selection may be one phrase only; here it was all the music of these bars.
        int firstBar = screen.Selection.Items.Min(item => item.Position.Bar);
        string sentence = $"The key signature is still {SongKey.OfBar(screen.Score, firstBar).Key.Text}; Bar key signature changes it.";
        return result with { Message = $"{result.Message} {sentence}".Trim() };
    }

    /// <summary>True when no beat is skipped and every pitched note of all tracks, from the first to the last selected bar, is selected.</summary>
    private static bool MovesWholeStretch(EditorScreen screen, int semitones)
    {
        var items = screen.Selection.Items;
        var preview = new TransposeNotesCommand(items, semitones).Preview(screen.Score);
        if (items.Count == 0 || preview.Problem.Length > 0 || preview.Skipped.Length > 0)
        {
            return false;
        }

        var selected = new Dictionary<Beat, List<Note>>();
        if (MovePlanner.CollectNotes(screen.Score, items, selected).Length > 0)
        {
            return false;
        }

        var chosen = selected.Values.SelectMany(notes => notes).ToHashSet();
        int firstBar = items.Min(item => item.Position.Bar);
        int barCount = items.Max(item => item.Position.Bar) - firstBar + 1;
        return screen.Score.Tracks.SelectMany(track => track.Staves).Where(staff => !staff.IsPercussion)
            .SelectMany(staff => staff.Bars.Skip(firstBar).Take(barCount))
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .All(note => note.IsDead || chosen.Contains(note));
    }

    /// <summary>The sentence under the settings: the total move, how many notes it moves and which beats cannot take it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int semitones = Amount(values);
        if (semitones == 0)
        {
            return "Nothing changes: give an amount.";
        }

        var preview = new TransposeNotesCommand(screen.Selection.Items, semitones).Preview(screen.Score);
        int count = preview.Notes;
        string direction = semitones < 0 ? "down" : "up";
        return preview.Sentence($"{count} {(count == 1 ? "note moves" : "notes move")} {Math.Abs(semitones)} {(Math.Abs(semitones) == 1 ? "semitone" : "semitones")} {direction}.");
    }

    private static int Amount(ToolValues values) => (values.Int(OctavesKey) * MusicLimits.SemitonesPerOctave) + values.Int(SemitonesKey);
}

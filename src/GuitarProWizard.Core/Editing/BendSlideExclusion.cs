using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A bend and a slide cannot be on the same note: the one set second replaces the first, and the status line says so. What the Bend dialog (<see cref="GuitarBendCommand"/>)
/// and the slide lines (<see cref="SlideCommand"/>) share to do that.
/// </summary>
internal static class BendSlideExclusion
{
    public static bool HasSlide(Note note) => note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None;

    public static bool HasGuitarProBend(Note note) => note.BendPoints is { Count: > 0 };

    /// <summary>The note has an exact curve (the wheel drawn in the roll or written by a bend tool), which wins over the Guitar Pro bend.</summary>
    public static bool HasExactCurve(Note note) => NotePerformances.Get(note) is { Wheel.Count: > 0 };

    /// <summary>A Guitar Pro bend, or an exact curve that bends (a vibrato alone is not a bend).</summary>
    public static bool HasBend(Note note) =>
        HasGuitarProBend(note) || (NotePerformances.Get(note) is { Wheel.Count: > 0 } values && RollCurves.KindOf(values.Wheel) != RollCurveKind.Vibrato);

    /// <summary>The selected notes; none when the selection is bad (the command then refuses by itself).</summary>
    public static List<Note> Selected(Score score, IReadOnlyList<SelectedItem> items)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        return MovePlanner.CollectNotes(score, items, notesByBeat).Length > 0 ? [] : [.. notesByBeat.Values.SelectMany(notes => notes)];
    }

    /// <summary>Takes the Guitar Pro bend off the note, and the exact curve of its tie (held by the first note), which would win over a new bend or slide.</summary>
    public static void ClearBend(Note note)
    {
        var first = SkipRules.FirstOfTie(note);
        if (NotePerformances.Get(first) is { } values)
        {
            NotePerformances.Set(first, values with { PitchWheel = null });
        }

        note.BendType = BendType.None;
        note.BendStyle = BendStyle.Default;
        note.BendPoints?.Clear();
        note.MaxBendPoint = null;
    }

    /// <summary>Takes both slide marks off the note and unlinks the note it slid to.</summary>
    public static void ClearSlides(Note note)
    {
        note.SlideInType = SlideInType.None;
        note.SlideOutType = SlideOutType.None;
        if (note.SlideTarget is { } target)
        {
            target.SlideOrigin = null;
        }

        note.SlideTarget = null;
    }

    /// <summary>The result with "The bend replaced the slide on 2 notes." added to its message when a mark was replaced.</summary>
    public static EditResult Say(EditResult result, int replaced, string newMark, string oldMark)
    {
        if (!result.Success || replaced == 0)
        {
            return result;
        }

        string sentence = $"The {newMark} replaced the {oldMark} on {replaced} {(replaced == 1 ? "note" : "notes")}.";
        return result with { Message = result.Message.Length > 0 ? $"{result.Message} {sentence}" : sentence };
    }
}

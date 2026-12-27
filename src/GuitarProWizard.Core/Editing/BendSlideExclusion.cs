using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A bend and a slide cannot be on the same note, nor a hammer-on and a slide out of it: the one set second replaces the first, and the status line says so.
/// What the Bend dialog (<see cref="GuitarBendCommand"/>), the slide lines (<see cref="SlideCommand"/>) and the hammer-on of the roll share to do that.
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

        ClearGuitarProBend(note);
    }

    /// <summary>Takes the Guitar Pro bend off this written note; exact curves and the other notes of its tie stay.</summary>
    public static void ClearGuitarProBend(Note note)
    {
        note.BendType = BendType.None;
        note.BendStyle = BendStyle.Default;
        note.BendPoints?.Clear();
        note.MaxBendPoint = null;
        note.BendOrigin = null;
        note.IsContinuedBend = false;
        // The held parts after it point back at it for their height; alphaTab fails on a bend it can no longer read.
        for (var held = note.TieDestination; held is not null; held = held.TieDestination)
        {
            if (held.BendOrigin == note)
            {
                held.BendOrigin = null;
                held.IsContinuedBend = false;
            }
        }
    }

    /// <summary>
    /// After the note's bend changed so that the note now ends <paramref name="endQuarters"/> high: goes through the notes tied after it. A release or hold that
    /// no longer starts where the sound is, is written again from there; with nothing left to continue, or with another curve, the bend goes. A part
    /// without a bend hands the height on, and a part that starts a bend of its own from 0 ends the walk. Gives back the changed notes.
    /// </summary>
    public static List<Note> CarryToHeldParts(Note note, double endQuarters)
    {
        var changed = new List<Note>();
        for (var part = note.TieDestination; part is not null; part = part.TieDestination)
        {
            if (part.BendPoints is not { Count: > 0 } points)
            {
                continue;
            }

            if (points[0].Value == 0)
            {
                break;
            }

            if (points[0].Value != endQuarters)
            {
                Continue(part, endQuarters);
                changed.Add(part);
            }

            endQuarters = part.BendPoints is { Count: > 0 } now ? now[^1].Value : 0;
        }

        return changed;
    }

    /// <summary>Writes the held part's release or hold again from the new height; any other curve, or a height of 0, leaves it without a bend.</summary>
    private static void Continue(Note part, double height)
    {
        var points = part.BendPoints!;
        bool isHold = points.All(point => point.Value == points[0].Value);
        bool isRelease = points[^1].Value == 0 && points.Zip(points.Skip(1)).All(pair => pair.Second.Value <= pair.First.Value);
        ClearGuitarProBend(part);
        if (height == 0 || (!isHold && !isRelease))
        {
            return;
        }

        var kind = isHold ? GuitarBendKind.Hold : GuitarBendKind.Release;
        Write(part, kind.Points((int)height));
    }

    /// <summary>Puts a Guitar Pro bend of these points on a note that has none.</summary>
    public static void Write(Note note, IReadOnlyList<(int Offset, int Value)> curve)
    {
        note.BendType = BendType.Custom;
        foreach (var (offset, value) in BendGraph.WithoutFlatEnds(curve, point => point.Value))
        {
            note.AddBendPoint(new BendPoint(offset, value));
        }

        BarRules.ShapeCurve(note);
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

    /// <summary>A hammer-on or pull-off on any written part of the note.</summary>
    public static bool HasHammerOn(Note note) => SkipRules.TieOf(note).Any(part => part.IsHammerPullOrigin);

    /// <summary>A slide out of any written part of the note.</summary>
    public static bool SlidesOut(Note note) => SkipRules.TieOf(note).Any(part => part.SlideOutType != SlideOutType.None);

    /// <summary>Takes the hammer-on or pull-off off this written note and unlinks the note it led to.</summary>
    public static void ClearHammerOn(Note note)
    {
        if (note.HammerPullDestination is { } destination)
        {
            destination.HammerPullOrigin = null;
        }

        note.HammerPullDestination = null;
        note.IsHammerPullOrigin = false;
    }

    /// <summary>Takes the slide out of this written note off and unlinks the note it slid to; a slide into the note stays.</summary>
    public static void ClearSlideOut(Note note, bool isHammerOnSet)
    {
        if (!isHammerOnSet)
        {
            return;
        }

        note.SlideOutType = SlideOutType.None;
        if (note.SlideTarget is { } target)
        {
            target.SlideOrigin = null;
        }

        note.SlideTarget = null;
    }

    /// <summary>The result with the sentence about the held note added to its message when a held part was changed.</summary>
    public static EditResult SayHeld(EditResult result, bool isChanged)
    {
        if (!result.Success || !isChanged)
        {
            return result;
        }

        const string sentence = "The bend of the held note was changed too.";
        return result with { Message = result.Message.Length > 0 ? $"{result.Message} {sentence}" : sentence };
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

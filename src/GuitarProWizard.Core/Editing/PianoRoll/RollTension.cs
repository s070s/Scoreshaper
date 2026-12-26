using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What <see cref="RollTension.Make"/> made: the command to apply as one undo step, or the sentence that says why it was refused.</summary>
public sealed record RollTensionResult(RollTensionCommand? Command, string Refusal);

/// <summary>
/// The tension curve between two neighbouring notes (FR-F23): the two notes become one note that holds the first pitch and then slides to the second. The note
/// is as long as both together, and its pitch curve (the exact MIDI wheel) glides to the second pitch where the second note began. A slide is a bend, so it keeps
/// to the bend limit (FR-F12).
/// </summary>
public static class RollTension
{
    /// <summary>The slide lasts as long as the second note, at most an eighth note.</summary>
    private const int MostGlideTicks = 480;

    public static RollTensionResult Make(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, RollCurveLimit limit)
    {
        if (score.Tracks[model.TrackIndex].Staves[model.StaffIndex].IsPercussion)
        {
            return Refused(RollCurveCommand.DrumRefusal);
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return Refused(chosen.Refusal);
        }

        if (chosen.Notes.Count != 2)
        {
            return Refused("Select two neighbouring notes.");
        }

        var (first, second) = (chosen.Notes[0], chosen.Notes[1]);
        if (second.Start <= first.Start)
        {
            return Refused("Select two notes one after the other, not a chord.");
        }

        bool isNoteBetween = RollOperationSupport.EditedNotes(model).Any(note =>
            !note.IsGrace && note.Item != second.Item && note.WrittenStart > first.WrittenStart && note.WrittenStart <= second.WrittenStart);
        if (isNoteBetween)
        {
            return Refused("Select two neighbouring notes.");
        }

        int slide = (second.Pitch - first.Pitch) * RollCurves.SemitoneWheel;
        if (slide == 0)
        {
            return Refused("The two notes have the same pitch. Join notes makes them one note.");
        }

        if (!limit.Allows(slide))
        {
            return Refused(limit.Sentence);
        }

        long soundEnd = Math.Max(first.Start + first.SoundTicks, second.Start + second.SoundTicks);
        long writtenEnd = Math.Max(first.WrittenStart + first.WrittenTicks, second.WrittenStart + second.WrittenTicks);
        int length = (int)(soundEnd - first.Start);
        var join = new RollChangeCommand(
            model.TrackIndex, model.StaffIndex, model.EditedVoice, [first.Item, second.Item],
            [RollOperationSupport.Resized(first, first.Start, soundEnd, first.WrittenStart, writtenEnd)], "Tension curve");
        var curve = CurveOf(slide, (int)(second.Start - first.Start), Math.Min(second.WrittenTicks, MostGlideTicks), length);
        return new RollTensionResult(new RollTensionCommand(join, curve, length), "");
    }

    /// <summary>Holds the first pitch until the second note begins, glides to the second pitch, and holds it to the end of the note.</summary>
    private static List<PitchWheelPoint> CurveOf(int slide, int glideStart, int glideTicks, int length)
    {
        var curve = new List<PitchWheelPoint> { new(0, 0), new(glideStart, 0), new(glideStart + glideTicks, slide) };
        if (glideStart + glideTicks < length)
        {
            curve.Add(new PitchWheelPoint(length, slide));
        }

        return curve;
    }

    private static RollTensionResult Refused(string sentence) => new(null, sentence);
}

/// <summary>
/// Makes the one sliding note of <see cref="RollTension"/>: the roll's change that joins the two notes (as <see cref="RollChangeCommand"/>, which also checks the
/// bars), then the curve on the new note. One undo step; undoing the change puts the two notes back, so the curve goes with the new note. The new notes are
/// <see cref="Placed"/> for the selection.
/// </summary>
public sealed class RollTensionCommand(RollChangeCommand join, IReadOnlyList<PitchWheelPoint> curve, int length) : IEditCommand
{
    private readonly CurveChanges changes = new();

    public string Description => join.Description;

    /// <summary>Valid after Apply: the selection items of the sliding note.</summary>
    public IReadOnlyList<SelectedItem> Placed => join.Placed;

    public EditResult Apply(Score score)
    {
        var joined = join.Apply(score);
        if (!joined.Success)
        {
            return joined;
        }

        var note = Placed.Count == 1 ? NoteOf(score, Placed[0]) : null;
        if (note is null)
        {
            join.Undo(score);
            return EditResult.Refused("The two notes could not become one note.");
        }

        var now = NotePerformances.Get(note) ?? new NotePerformance();

        // A joined note that crosses a bar line is written as tied pieces and the first piece is shorter than the sound. The wheel points are placed from the
        // start of the first piece and play across the ties, so the sound length is kept and the curve is not squeezed into the first piece.
        if (RollCurves.DrawnTicks(note, now) < length)
        {
            now = now with { LengthTicks = length };
        }

        changes.Clear();
        changes.Write(note, now with { PitchWheel = RollCurves.Stretch(curve, length, RollCurves.CurveTicks(note, now)) });
        string message = string.Join(" ", new[] { joined.Message, changes.Done().Message }.Where(sentence => sentence.Length > 0));
        return joined with { Message = message };
    }

    public void Undo(Score score)
    {
        changes.Undo();
        join.Undo(score);
    }

    private static Note? NoteOf(Score score, SelectedItem item) =>
        Selection.Find(score, item.Position) is { } beat && item.NoteKey is { } key ? Selection.NoteByKey(beat, key) : null;
}

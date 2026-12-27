using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the whole part sits against the beat: on it, a little behind it (laid back) or a little ahead of it (pushing).</summary>
public enum GrooveFeel
{
    Even,
    LaidBack,
    Pushing,
}

/// <summary>
/// Groove and swing (FR-H08): over the given notes, the off-beat notes of the unit swing (<see cref="SwingCommand"/>, <see cref="SwingMarks.Straight"/> = straight
/// to <see cref="SwingMarks.Hardest"/> percent), the notes on a beat of the bar's time signature (a quarter in 4/4, a dotted quarter in 6/8) get <paramref name="accent"/> more
/// velocity (kept to 1-127), and the feel moves every note <see cref="FeelTicks"/> ticks later (laid back) or earlier (pushing). All of it is MIDI timing and
/// velocity (<see cref="NotePerformances"/>): the notation stays as it is, so no beat can be skipped, and a Guitar Pro save rounds the values and warns once.
/// Refused when nothing would change. One undo step: undo puts every note's earlier values back.
/// </summary>
public sealed class GrooveCommand(IReadOnlyList<SelectedItem> items, SwingUnit unit, int swingAmount, int accent, GrooveFeel feel) : IEditCommand
{
    /// <summary>The most velocity the accent adds to a note on the beat.</summary>
    public const int MostAccent = 60;

    /// <summary>How far the feel moves the notes: about 16 milliseconds at 120 beats per minute.</summary>
    public const int FeelTicks = 30;

    private const int WholeNoteTicks = 3840;
    private const int DottedQuarterTicks = 1440;
    private const double OnGridTolerance = 0.5;
    private const string SwingNotApplied = "The swing was not applied: no selected note is an off-beat note.";

    private readonly PerformanceChanges changes = new();
    private SwingCommand? swing;

    public string Description => "Groove and swing";

    public EditResult Apply(Score score)
    {
        if (swingAmount is < SwingMarks.Straight or > SwingMarks.Hardest || accent is < 0 or > MostAccent)
        {
            return EditResult.Refused($"Swing is {SwingMarks.Straight} to {SwingMarks.Hardest}% and the accent 0 to {MostAccent}.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var bars = new List<int>();
        string message = "";
        swing = null;
        changes.Clear();
        if (swingAmount > SwingMarks.Straight)
        {
            var swung = new SwingCommand(items, unit, swingAmount);
            var swingResult = swung.Apply(score);
            if (swingResult.Success)
            {
                swing = swung;
                bars.AddRange(swingResult.ChangedBars);
                message = swingResult.Message;
            }
            else if (swung.RefusedForBars)
            {
                message = swingResult.Message;
            }
            else if (swung.FoundNoOffBeatNote)
            {
                message = SwingNotApplied;
            }
        }

        // The accent and the feel are read after the swing, so a note keeps the delay the swing gave it.
        var mainNotes = notes.Where(note => note.Beat.GraceType == GraceType.None).ToList();
        foreach (var note in mainNotes)
        {
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            int? velocity = IsOnBeat(note) && accent > 0 ? VelocityNotes.Clamp(VelocityNotes.Of(note) + accent) : now.Velocity;
            changes.Write(note, now with { Velocity = velocity, OffsetTicks = now.OffsetTicks + FeelOffset() });
        }

        // A grace note keeps its distance from its note; the accent stays with the main note.
        foreach (var grace in GraceNotesBefore.Of(mainNotes))
        {
            var now = NotePerformances.Get(grace) ?? new NotePerformance();
            changes.Write(grace, now with { OffsetTicks = now.OffsetTicks + FeelOffset() });
        }

        bars.AddRange(changes.Bars);
        return swing is null && !changes.Any
            ? EditResult.Refused("Nothing changes: the swing, accent and feel are all off, or no selected note is an off-beat note.")
            : EditResult.Done([.. bars.Distinct().Order()]) with { Message = message };
    }

    public void Undo(Score score)
    {
        changes.Undo();
        swing?.Undo(score);
    }

    private static bool IsOnBeat(Note note)
    {
        int beatTicks = BeatTicks(note.Beat.Voice.Bar.MasterBar);
        double inBeat = TupletTime.StartInMeasure(note.Beat) % beatTicks;
        // Both sides: the exact places of tuplet notes can add up to a hair under the beat.
        return inBeat < OnGridTolerance || beatTicks - inBeat < OnGridTolerance;
    }

    /// <summary>The beat of the bar's time signature: a dotted quarter in 6/8, 9/8 and 12/8, else the note value of the denominator (a quarter in 4/4, an eighth in 3/8, a half in 2/2).</summary>
    private static int BeatTicks(MasterBar bar)
    {
        int denominator = (int)bar.TimeSignatureDenominator;
        bool isCompound = denominator == 8 && (int)bar.TimeSignatureNumerator is 6 or 9 or 12;
        return isCompound ? DottedQuarterTicks : WholeNoteTicks / denominator;
    }

    private int FeelOffset() => feel switch
    {
        GrooveFeel.LaidBack => FeelTicks,
        GrooveFeel.Pushing => -FeelTicks,
        _ => 0,
    };
}

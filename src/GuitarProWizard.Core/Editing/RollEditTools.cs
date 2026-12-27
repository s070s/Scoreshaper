using System.Globalization;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's edit commands that copy, flip, re-time and shorten the selected notes (FR-E10, E44, E18, E19, E20, E22, E43) as score tools
/// (<see cref="EditorTools"/>). Like <see cref="RollNoteTools"/>, each builds the roll's model of the active track for the selected notes, lets the
/// builder in <see cref="RollOperations"/> make one <see cref="RollChangeCommand"/> (one undo step) or say why not, and applies it; the changed or new
/// notes are the selection afterwards. This part holds the tools that have settings and their previews.
/// </summary>
public static class RollEditTools
{
    private const string SourceTempoKey = "sourceTempo";
    private const string UnitKey = "unit";
    private const string AmountKey = "amount";
    private const string PositionKey = "position";
    private const string PartKey = "part";
    private const string PercentKey = "percent";

    private const int DefaultSourceTempo = 120;
    private const int DefaultPercent = 80;
    private const int MostPercent = 400;
    private const int MostAmount = 100000;
    private const string DefaultPosition = "1.1.0";
    private const char PositionSeparator = '.';

    private const string MillisecondsUnit = "Milliseconds";
    private const string TicksUnit = "Ticks";
    private const string GridStepsUnit = "Grid steps";
    private const string ExactPositionUnit = "Exact position";
    private const string WholeNotePart = "Whole note";
    private const string StartOnlyPart = "Start only";
    private const string EndOnlyPart = "End only";

    /// <summary>The scale of the ticks, in the same words wherever a tool names it: a beat is not a quarter in every time signature.</summary>
    internal const string TickScale = "960 ticks = a quarter note";

    private const string TickScaleSentence = " " + TickScale + ".";

    private const string PositionHelp = "Position: type the bar, the beat and the tick as bar.beat.tick, such as 3.2.120 (the tick may be left out).";

    /// <summary>The settings of Stretch to tempo: the tempo the notes were played at (the song's tempo is read from the song).</summary>
    public static IReadOnlyList<ToolField> TempoFields { get; } =
        [ToolField.Number(SourceTempoKey, "Source tempo (BPM)", DefaultSourceTempo, (int)TempoCommand.LowestTempo, (int)TempoCommand.HighestTempo)];

    /// <summary>The settings of Exact timing nudge: the unit, how many of it (or the exact place), and which part of the note moves.</summary>
    public static IReadOnlyList<ToolField> NudgeFields { get; } =
    [
        ToolField.Choice(UnitKey, "Unit", GridStepsUnit, MillisecondsUnit, TicksUnit, GridStepsUnit, ExactPositionUnit).WithKeys("milliseconds", "ticks", "grid-steps", "exact-position"),
        ToolField.Number(AmountKey, "Amount", 1, -MostAmount, MostAmount).Explained("A minus sign moves the notes earlier.").ShownOnlyWhen(values => values.Text(UnitKey) != ExactPositionUnit),
        ToolField.Text(PositionKey, "Place", DefaultPosition, PositionProblem).Explained("Type bar.beat.tick, for example 3.1.0.").ShownOnlyWhen(UnitKey, ExactPositionUnit),
        ToolField.Choice(PartKey, "What moves", WholeNotePart, WholeNotePart, StartOnlyPart, EndOnlyPart).WithKeys("whole-note", "start-only", "end-only"),
    ];

    /// <summary>The settings of Fixed length percent: the sound length as a percentage of the written length.</summary>
    public static IReadOnlyList<ToolField> PercentFields { get; } = [ToolField.Number(PercentKey, "Percent", DefaultPercent, 1, MostPercent)];

    public static EditResult DuplicateBefore(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) =>
            RollOperations.DuplicateBefore(screen.Score, model, selection, screen.RollGridChoice.Ticks, screen.RollGridChoice.Tuplet));

    /// <summary>Duplicate into time: the time selection comes from the roll's ruler (without a roll there is none).</summary>
    public static EditResult DuplicateIntoTimeSelection(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) =>
            RollOperations.DuplicateIntoTimeSelection(screen.Score, model, selection, screen.RollView?.TimeSelection, screen.RollGridChoice.Ticks, screen.RollGridChoice.Tuplet));

    public static EditResult FlipUpsideDown(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) => RollOperations.FlipUpsideDown(screen.Score, model, selection));

    public static EditResult FlipBackToFront(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) => RollOperations.FlipBackToFront(screen.Score, model, selection));

    public static EditResult StretchToTempo(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) => RollOperations.StretchToTempo(screen.Score, model, selection, values.Int(SourceTempoKey)));

    public static EditResult SetGate(EditorScreen screen, ToolValues values) =>
        RollNoteTools.Run(screen, (model, selection) => RollOperations.SetGate(screen.Score, model, selection, values.Int(PercentKey)));

    public static EditResult ExactNudge(EditorScreen screen, ToolValues values)
    {
        var part = PartOf(values.Text(PartKey));
        return RollNoteTools.Run(screen, (model, selection) =>
        {
            if (values.Text(UnitKey) == ExactPositionUnit)
            {
                string problem = PlaceOf(model.Time, values.Text(PositionKey), out long tick);
                return problem.Length > 0 ? RollOperationResult.Refused(problem) : RollOperations.NudgeTo(screen.Score, model, selection, tick, part);
            }

            return values.Text(UnitKey) == MillisecondsUnit
                ? RollOperations.NudgeByMilliseconds(screen.Score, model, selection, values.Int(AmountKey), part)
                : RollOperations.NudgeBy(screen.Score, model, selection, AmountTicks(screen, values), part);
        });
    }

    /// <summary>The sentence under the Stretch settings: how many notes are re-timed from which tempo to which.</summary>
    public static string PreviewStretch(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return RollOperationSupport.NoneSelected;
        }

        double songTempo = RollPlayLine.TempoAtTick(screen.Score, notes.Min(note => note.WrittenStart));
        return $"{RollOperationSupport.Plural(notes.Count, "note", "is", "are")} re-timed from {values.Text(SourceTempoKey)} BPM to the song's {Math.Round(songTempo)} BPM.";
    }

    /// <summary>The sentence under the Nudge settings: how many notes move by how much.</summary>
    public static string PreviewNudge(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        int count = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model)).Count;
        if (count == 0)
        {
            return RollOperationSupport.NoneSelected;
        }

        bool isExactPosition = values.Text(UnitKey) == ExactPositionUnit;
        string how = isExactPosition ? $"to {values.Text(PositionKey)}" : $"by {values.Text(AmountKey)} {UnitWords(values)}";
        string tickScale = values.Text(UnitKey) is TicksUnit or ExactPositionUnit ? TickScaleSentence : "";
        string part = values.Text(PartKey);
        if (isExactPosition && count > 1)
        {
            // Only the first note goes to the place; the others move as far as it does.
            string first = part == EndOnlyPart ? "first end" : "first";
            return $"The {first} of {count} notes moves {how}, the others keep their distance.{tickScale}";
        }

        // "Whole note" in brackets reads as a note length, so only the choice of one end is named.
        string end = part == WholeNotePart ? "" : $" ({part.ToLowerInvariant()})";
        return $"{RollOperationSupport.Plural(count, "note", "moves", "move")} {how}{end}.{tickScale}";
    }

    /// <summary>The unit in lower case, in the singular for an amount of 1 or -1: "1 grid step", "2 grid steps".</summary>
    private static string UnitWords(ToolValues values)
    {
        string unit = values.Text(UnitKey).ToLowerInvariant();
        bool isOne = Math.Abs(values.Int(AmountKey)) == 1;
        return isOne && unit.EndsWith('s') ? unit[..^1] : unit;
    }

    /// <summary>The sentence under the Percent settings: how many notes sound how long.</summary>
    public static string PreviewGate(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        int count = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model)).Count;
        return count == 0 ? RollOperationSupport.NoneSelected : $"{RollOperationSupport.Plural(count, "note", "sounds", "sound")} {values.Text(PercentKey)}% of {RollOperationSupport.Verb(count, "its", "their")} written length.";
    }

    // ----- Helpers -----

    private static RollNudgePart PartOf(string text) => text switch
    {
        StartOnlyPart => RollNudgePart.StartOnly,
        EndOnlyPart => RollNudgePart.EndOnly,
        _ => RollNudgePart.WholeNote,
    };

    /// <summary>The ticks of the amount in ticks or grid steps.</summary>
    private static long AmountTicks(EditorScreen screen, ToolValues values)
    {
        int amount = values.Int(AmountKey);
        return values.Text(UnitKey) == GridStepsUnit ? (long)amount * screen.RollGridChoice.Ticks : amount;
    }

    /// <summary>"" when the text reads as bar.beat.tick (the tick may be left out), else the sentence that says what to type.</summary>
    private static string PositionProblem(string text) => TryReadPosition(text, out _, out _, out _) ? "" : PositionHelp;

    private static bool TryReadPosition(string text, out int bar, out int beat, out int tick)
    {
        bar = beat = tick = 0;
        var parts = text.Split(PositionSeparator, StringSplitOptions.TrimEntries);
        if (parts.Length is < 2 or > 3)
        {
            return false;
        }

        bool isBarRead = int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out bar);
        bool isBeatRead = int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out beat);
        bool isTickRead = parts.Length == 2 || int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out tick);
        return isBarRead && isBeatRead && isTickRead && bar >= 1 && beat >= 1;
    }

    /// <summary>"" and the tick of a place written as bar.beat.tick (bar and beat count from 1, the tick from 0), else the sentence that says why the place does not exist.</summary>
    private static string PlaceOf(RollTimeMap time, string text, out long tick)
    {
        tick = 0;
        if (!TryReadPosition(text, out int bar, out int beat, out int ticksIntoBeat))
        {
            return PositionHelp;
        }

        if (bar > time.BarCount)
        {
            return $"There is no bar {bar} in this song (it has {time.BarCount}).";
        }

        int barIndex = bar - 1;
        int beatTicks = time.BeatTicks(barIndex);
        long barStart = time.BarStart(barIndex);
        long origin = time.GridOrigin(barIndex);
        long firstBeat = ((barStart - origin) / beatTicks) + 1;
        long lastBeat = (time.BarEnd(barIndex) - origin + beatTicks - 1) / beatTicks;
        if (beat < firstBeat || beat > lastBeat)
        {
            return NoSuchBeat(bar, beat, firstBeat, lastBeat);
        }

        if (ticksIntoBeat >= beatTicks)
        {
            return $"A beat here is {beatTicks} ticks long; a quarter note is 960. The tick goes from 0 to {beatTicks - 1}.";
        }

        long place = origin + (long)(beat - 1) * beatTicks + ticksIntoBeat;
        if (place < barStart)
        {
            long firstTick = barStart - (origin + (long)(beat - 1) * beatTicks);
            return $"Bar {bar} is a pickup that begins inside beat {beat}: the tick there goes from {firstTick}.";
        }

        tick = place;
        return "";
    }

    /// <summary>The sentence for a beat the bar does not have; a pickup bar has the last beats of a bar.</summary>
    private static string NoSuchBeat(int bar, int beat, long firstBeat, long lastBeat)
    {
        if (firstBeat == 1)
        {
            return $"Bar {bar} has {lastBeat} {(lastBeat == 1 ? "beat" : "beats")}, so there is no beat {beat}.";
        }

        string beats = firstBeat == lastBeat ? $"beat {firstBeat}" : $"beats {firstBeat} to {lastBeat}";
        return $"Bar {bar} is a pickup with {beats}.";
    }
}

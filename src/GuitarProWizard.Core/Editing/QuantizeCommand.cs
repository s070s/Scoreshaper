using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The grids of the Quantize tool, from a quarter note down to a 64th note, each also as a triplet, with their length in ticks (a quarter note is 960).</summary>
public static class QuantizeGrid
{
    private const int QuarterTicks = 960;
    private const int TripletNumerator = 2;
    private const int TripletDenominator = 3;
    private const string TripletSuffix = " triplet";

    private static readonly string[] Plain = ["1/4", "1/8", "1/16", "1/32", "1/64"];

    /// <summary>The names the dialog offers: 1/4, 1/8, 1/16, 1/32, 1/64, then the same as triplets.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Plain.Concat(Plain.Select(name => name + TripletSuffix))];

    /// <summary>The fixed keys of <see cref="Names"/>, in the same order, that a settings file keeps instead of the shown names.</summary>
    public static IReadOnlyList<string> Keys { get; } = ["quarter", "eighth", "sixteenth", "thirty-second", "sixty-fourth", "quarter-triplet", "eighth-triplet", "sixteenth-triplet", "thirty-second-triplet", "sixty-fourth-triplet"];

    /// <summary>The distance between two grid points in ticks; 0 for a name that is not a grid.</summary>
    public static int Ticks(string name)
    {
        bool isTriplet = name.EndsWith(TripletSuffix, StringComparison.Ordinal);
        int index = Array.IndexOf(Plain, isTriplet ? name[..^TripletSuffix.Length] : name);
        if (index < 0)
        {
            return 0;
        }

        int plainTicks = QuarterTicks >> index;
        return isTriplet ? plainTicks * TripletNumerator / TripletDenominator : plainTicks;
    }
}

/// <summary>What the Quantize tool does: the grid distance in ticks, the strength 0-100 percent, whether note ends are snapped too, and whether written notes off the grid are moved.</summary>
public sealed record QuantizeSettings(int GridTicks, int Strength, bool IncludeEnds = false, bool MoveWritten = false);

/// <summary>
/// Quantize: moves the sound of each selected note toward the nearest point of a grid (counted from the start of the measure, which a pickup bar is the end of), by the strength (100 =
/// onto the point, 50 = half way, 0 = nothing). The sound's start is its written place plus its MIDI timing offset, so by default only the
/// offset changes and the notation stays as it is; 100 % on a note that sits on the grid clears its offset. Choices where the task left room:
/// - With ends, the sound's end (start plus sound length) is moved by the same strength toward its grid point at full strength: the point nearest to the
///   old end, else the first one after the start's own point. So the length goes evenly to the length at 100 %. It is written as the note's MIDI sound
///   length (none when it equals the written length).
/// - With written notes, a beat that starts off the grid is moved onto the nearest grid point in the notation (always the whole way): the
///   beat before it gets longer or shorter by the same distance, so the bar keeps its length; the sound stays where it was and is then
///   quantized by the strength. A beat that is in a tuplet, a grace note, first in its bar, or whose own or earlier beat could not be written
///   as one length is left where it is and named in the message, and its sound stays too. Beats on the grid are untouched.
/// - A grace note has no grid place of its own: it gets the same shift as the sound of its main note.
/// Undo puts every note's earlier values and every changed beat back.
/// </summary>
public sealed class QuantizeCommand(IReadOnlyList<SelectedItem> items, QuantizeSettings settings) : IEditCommand, ICarriesMarks
{
    private const int PercentBase = 100;
    private const double OnGridTolerance = 0.5;

    private readonly PerformanceChanges changes = new();
    private BeatSnapshot? snapshot;
    private List<Bar> movedBars = [];

    public string Description => "Quantize";

    public EditResult Apply(Score score)
    {
        if (settings.GridTicks < 1 || settings.Strength is < 0 or > PercentBase)
        {
            return EditResult.Refused("Quantize needs a grid and a strength from 0 to 100.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changes.Clear();
        snapshot = null;
        movedBars = [];
        var mainNotes = notes.Where(note => note.Beat.GraceType == GraceType.None).ToList();
        var before = mainNotes.ToDictionary(note => note, note => (Start: TupletTime.StartInBar(note.Beat), Length: NoteLength.WrittenTicks(note)));
        var graces = GraceNotesBefore.Of(mainNotes).Select(grace => (Note: grace, Start: grace.Beat.PlaybackStart, Main: MainNoteOf(grace, mainNotes))).ToList();
        var soundBefore = graces.Select(grace => grace.Main).Distinct().ToDictionary(main => main, SoundStartOf);
        var skipped = new List<(Beat Beat, SkipReason Reason)>();
        string moveProblem = settings.MoveWritten ? MoveWrittenBeats(mainNotes, skipped) : "";
        if (moveProblem.Length > 0)
        {
            return EditResult.Refused(moveProblem);
        }

        var leftBeats = skipped.Select(entry => entry.Beat).ToHashSet();
        foreach (var note in mainNotes.Where(note => !leftBeats.Contains(note.Beat)))
        {
            QuantizeSound(note, before[note].Start, before[note].Length);
        }

        foreach (var (grace, oldStart, main) in graces)
        {
            MoveWithMain(grace, SoundStartOf(main) - soundBefore[main] - (grace.Beat.PlaybackStart - oldStart));
        }

        var changedBars = changes.Bars.Union(movedBars.Select(bar => (int)bar.Index)).Order().ToList();
        if (changedBars.Count == 0)
        {
            return EditResult.Refused(skipped.Count > 0 ? SkippedSentence(skipped) : "No selected note moves with these settings.");
        }

        var result = EditResult.Done(changedBars);
        return skipped.Count > 0 ? result with { Message = SkippedSentence(skipped) } : result;
    }

    public void Undo(Score score)
    {
        changes.Undo();
        RestoreWrittenBeats();
    }

    private void RestoreWrittenBeats()
    {
        if (snapshot is null)
        {
            return;
        }

        snapshot.Restore();
        BarRules.Finish(movedBars);
        NoteCommand.RefreshBars(movedBars);
    }

    /// <summary>The time moved toward its nearest grid point (never before <paramref name="earliest"/>) by the strength percent.</summary>
    internal static double Snapped(double time, int gridTicks, int strength, double earliest = 0)
    {
        double target = Math.Max(earliest, Math.Round(time / gridTicks, MidpointRounding.AwayFromZero) * gridTicks);
        return time + ((target - time) * strength / PercentBase);
    }

    /// <summary>The first of the chosen notes of the beat the grace note leads to.</summary>
    private static Note MainNoteOf(Note grace, List<Note> mainNotes)
    {
        var main = grace.Beat.Voice.Beats.Skip((int)grace.Beat.Index + 1).First(beat => beat.GraceType == GraceType.None);
        return mainNotes.First(note => note.Beat == main);
    }

    private static double SoundStartOf(Note note) => TupletTime.StartInBar(note.Beat) + (NotePerformances.Get(note)?.OffsetTicks ?? 0);

    private void MoveWithMain(Note grace, double shift)
    {
        var now = NotePerformances.Get(grace) ?? new NotePerformance();
        changes.Write(grace, now.WithOffset(now.OffsetTicks + (int)Math.Round(shift, MidpointRounding.AwayFromZero)));
    }

    /// <summary>Gives the note the offset (and with ends the sound length) that moves its sound toward the grid; its sound start and length before any written move are given.</summary>
    private void QuantizeSound(Note note, double oldStart, int oldWrittenLength)
    {
        var now = NotePerformances.Get(note) ?? new NotePerformance();
        double start = TupletTime.StartInBar(note.Beat);
        double oldSoundStart = oldStart + now.OffsetTicks;
        double missing = TupletTime.MissingBeforeBar(note.Beat.Voice.Bar.MasterBar);
        double snapped = Snapped(oldSoundStart + missing, settings.GridTicks, settings.Strength, earliest: missing) - missing;
        int offset = (int)Math.Round(snapped - start, MidpointRounding.AwayFromZero);
        int? length = now.LengthTicks;
        if (settings.IncludeEnds && !NoteLength.SoundsByItsMarks(note))
        {
            double oldEnd = oldSoundStart + (now.LengthTicks ?? oldWrittenLength);
            double startGoal = Snapped(oldSoundStart + missing, settings.GridTicks, strength: PercentBase, earliest: missing);
            length = NoteLength.StoredTicks(note, SoundLength(start + offset + missing, startGoal, oldEnd + missing));
        }

        changes.Write(note, now.WithOffset(offset) with { LengthTicks = length });
    }

    /// <summary>
    /// The sound length with the end moved toward its grid point by the strength (all times counted in the measure). The point is chosen from
    /// <paramref name="startGoal"/>, where the start would be at full strength: a short note keeps its length until both have arrived.
    /// </summary>
    private int SoundLength(double soundStart, double startGoal, double oldEnd)
    {
        double target = Math.Round(oldEnd / settings.GridTicks, MidpointRounding.AwayFromZero) * settings.GridTicks;
        if (target <= startGoal)
        {
            target = (Math.Floor(startGoal / settings.GridTicks) + 1) * settings.GridTicks;
        }

        double end = oldEnd + ((target - oldEnd) * settings.Strength / PercentBase);
        return Math.Max(1, (int)Math.Round(end - soundStart, MidpointRounding.AwayFromZero));
    }

    /// <summary>Moves the selected beats that start off the grid onto it, in the notation. "" or the refusal sentence; the beats left where they are go in <paramref name="skipped"/>.</summary>
    private string MoveWrittenBeats(List<Note> notes, List<(Beat Beat, SkipReason Reason)> skipped)
    {
        var beats = notes.Select(note => note.Beat).Distinct()
            .OrderBy(beat => beat.Voice.Bar.Staff.Track.Index).ThenBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Voice.Index).ThenBy(beat => beat.Index).ToList();
        var written = PlanMoves(beats, skipped);
        if (written.Count == 0)
        {
            return "";
        }

        // The beat before a new quarter or rest may lose its join to it.
        var before = written.Keys.Where(beat => beat.Index > 0).Select(beat => beat.Voice.Beats[(int)beat.Index - 1]);
        snapshot = BeatSnapshot.Take(written.Keys.Concat(before).Distinct());
        movedBars = snapshot.Bars.ToList();
        foreach (var (beat, length) in written)
        {
            beat.Duration = length.Duration;
            beat.Dots = length.Dots;
            BeamTool.AfterNewLength(beat);
        }

        BarRules.Finish(movedBars);
        string problem = BarRules.Check(movedBars, before: snapshot.Faults);
        if (problem.Length > 0)
        {
            RestoreWrittenBeats();
            return problem;
        }

        NoteCommand.RefreshBars(movedBars);
        return "";
    }

    /// <summary>The new written length of every beat that changes: each off-grid beat takes the distance to its grid point from the beat before it. Changes nothing.</summary>
    private Dictionary<Beat, (Duration Duration, int Dots)> PlanMoves(List<Beat> beats, List<(Beat Beat, SkipReason Reason)> skipped)
    {
        var written = new Dictionary<Beat, (Duration Duration, int Dots)>();
        var starts = new Dictionary<Beat, double>();
        var lengths = new Dictionary<Beat, int>();
        foreach (var beat in beats)
        {
            var previous = beat.Index > 0 ? beat.Voice.Beats[(int)beat.Index - 1] : null;
            double start = starts.GetValueOrDefault(beat, TupletTime.StartInMeasure(beat));
            double distance = start % settings.GridTicks;
            bool isOffGrid = distance >= OnGridTolerance && settings.GridTicks - distance >= OnGridTolerance;
            if (!isOffGrid)
            {
                continue;
            }

            int delta = (int)Math.Round((Math.Round(start / settings.GridTicks, MidpointRounding.AwayFromZero) * settings.GridTicks) - start);
            int beatTicks = lengths.GetValueOrDefault(beat, (int)Math.Round(beat.DisplayDuration)) - delta;
            int previousTicks = previous is null ? 0 : lengths.GetValueOrDefault(previous, (int)Math.Round(previous.DisplayDuration)) + delta;
            var beatLength = WrittenLength(beatTicks);
            var previousLength = WrittenLength(previousTicks);
            if (previous is null || !IsPlain(beat) || !IsPlain(previous) || beatLength is null || previousLength is null)
            {
                bool isTaken = previous is not null && IsPlain(beat) && IsPlain(previous) && (beatTicks <= 0 || previousTicks <= 0);
                var reason = isTaken ? SkipReason.PlaceTaken : SkipRules.TupletOrGraceReasonFor(beat) ?? SkipReason.NoWrittenLength;
                skipped.Add((beat, reason));
                continue;
            }

            starts[beat] = start + delta;
            lengths[beat] = beatTicks;
            lengths[previous] = previousTicks;
            written[beat] = beatLength.Value;
            written[previous] = previousLength.Value;
        }

        return written;
    }

    private static bool IsPlain(Beat beat) => beat.TupletNumerator <= 1 && beat.TupletDenominator <= 1 && beat.GraceType == GraceType.None;

    /// <summary>The one written length (note value and dots) of exactly this many ticks; null when there is none.</summary>
    private static (Duration Duration, int Dots)? WrittenLength(int ticks)
    {
        var pieces = ticks > 0 ? BeatChunker.RestPieces(ticks) : [];
        return pieces.Count == 1 && pieces[0].Ticks == ticks ? (pieces[0].Duration, pieces[0].Dots) : null;
    }

    /// <summary>The beats left where they are, by reason (a tuplet, a grace note, a taken place, or no written length fits), each with its fix.</summary>
    private static string SkippedSentence(List<(Beat Beat, SkipReason Reason)> skipped)
    {
        var report = new SkipReport();
        foreach (var (beat, reason) in skipped)
        {
            report.Add(beat, reason);
        }

        return report.Sentence();
    }
}

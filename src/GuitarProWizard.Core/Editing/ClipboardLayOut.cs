using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The copy laid out anew for a paste by time: each voice is one row that keeps the time between its notes, and the row is cut at the bar lines
/// of the place it goes to.
/// </summary>
public sealed partial class ClipboardContent
{
    private const double Tolerance = 1;

    /// <summary>One beat of a voice's row; Start counts in ticks from the start of the first bar pasted into.</summary>
    private sealed record RowBeat(ClipBeat Clip, double Start, double Ticks)
    {
        public double End => Start + Ticks;
    }

    /// <summary>The bar lines of the place pasted into, counted from the start of the first bar pasted into.</summary>
    private sealed class BarLines(Func<int, double> lengthOfBar)
    {
        private readonly List<double> starts = [0];

        public double StartOf(int bar)
        {
            while (starts.Count <= bar)
            {
                starts.Add(starts[^1] + lengthOfBar(starts.Count - 1));
            }

            return starts[bar];
        }

        /// <summary>The bar a time lies in; a time on a bar line belongs to the bar after it.</summary>
        public int BarAt(double time)
        {
            while (starts[^1] <= time + Tolerance)
            {
                StartOf(starts.Count);
            }

            int found = starts.BinarySearch(time + Tolerance);
            return found >= 0 ? found : ~found - 1;
        }
    }

    /// <summary>Where the first copied beat stood in its bar.</summary>
    private double FirstStart { get; init; }

    /// <summary>The number of the beat it stood on, as the musician counts (1 is the first).</summary>
    private int FirstBeatNumber { get; init; }

    /// <summary>The lengths of the copied bars by bar offset; empty for content a command built itself, which only goes bar by bar.</summary>
    private double[] BarLengths { get; init; } = [];

    /// <summary>Whether a paste with the cursor at this place in its bar goes by time: always, except from the start of a bar to the start of a bar.</summary>
    internal bool GoesByTime(double cursorStart) => BarLengths.Length > 0 && (FirstStart >= Tolerance || cursorStart >= Tolerance);

    /// <summary>The length of each copied bar: its own, or that of its music where an odd bar holds more.</summary>
    private static double[] LengthsOfCopiedBars(Score score, int firstBar, double firstStart, List<ClipGroup> groups) =>
        Enumerable.Range(0, groups.Max(group => group.BarOffset) + 1)
            .Select(offset => groups
                .Where(group => group.BarOffset == offset)
                .Select(group => (offset == 0 ? firstStart + group.LeadTicks : 0) + group.Ticks)
                .Append(BarRules.LengthOf(score.MasterBars[firstBar + offset]))
                .Max())
            .ToArray();

    /// <summary>
    /// The copy with one group for each bar it covers when it starts <paramref name="cursorStart"/> ticks into bar <paramref name="cursorBar"/>.
    /// A note over a bar line becomes tied pieces. Section names, tempo marks and time signatures of copied bars do not go along.
    /// Null with the refusal sentence in <paramref name="problem"/> where a tuplet would be torn.
    /// </summary>
    internal ClipboardContent? LaidOutByTime(int cursorBar, double cursorStart, Func<int, double> lengthOfBar, out string problem)
    {
        var lines = new BarLines(lengthOfBar);
        var groups = new List<ClipGroup>();
        foreach (var voice in Groups.GroupBy(group => (group.TrackOffset, group.Staff, group.Voice)))
        {
            var row = RowOf(voice.OrderBy(group => group.BarOffset).ToList(), cursorStart);
            var torn = row is null ? null : TornTuplet(row, lines);
            if (torn is { } tuplet)
            {
                string what = tuplet.Notes == 3 ? "A triplet" : "A tuplet";
                problem = $"{what} would lie over the bar line of bar {cursorBar + tuplet.Bar + 1}. "
                    + $"Paste at beat {FirstBeatNumber}, where the music was copied from, or at the start of a beat.";
                return null;
            }

            var cut = row is null ? null : GroupsOf(voice.First(), row, lines, cursorStart);
            if (cut is null)
            {
                problem = $"Bar {cursorBar + 1}: the paste would leave part of a tuplet at the cursor, so nothing was pasted.";
                return null;
            }

            // A voice that was only silent stays so: it empties what is there and needs no voice of its own.
            bool isSilent = voice.All(group => group.IsSilent);
            groups.AddRange(isSilent ? cut.Select(group => group with { Beats = [] }) : cut);
        }

        problem = "";
        return new ClipboardContent(groups.OrderBy(group => (group.TrackOffset, group.Staff, group.BarOffset, group.Voice)).ToList());
    }

    /// <summary>The beats of one voice in one row, with rests for the time between its groups; null where rests cannot last that long.</summary>
    private List<RowBeat>? RowOf(List<ClipGroup> voice, double cursorStart)
    {
        var row = new List<RowBeat>();
        var dynamics = voice.SelectMany(group => group.Beats).Select(clip => clip.Copy.Dynamics).FirstOrDefault(DynamicValue.F);
        double next = cursorStart + PlaceInCopy(voice[0]);
        foreach (var group in voice)
        {
            double start = cursorStart + PlaceInCopy(group);
            if (start > next + Tolerance && !TryAddRests(row, next, start - next, dynamics))
            {
                return null;
            }

            next = Math.Max(next, start);
            double silence = group.IsSilent ? BarLengths[group.BarOffset] - (group.BarOffset == 0 ? FirstStart : 0) : 0;
            if (silence > 0 && !TryAddRests(row, next, silence, dynamics))
            {
                return null;
            }

            next += silence;
            foreach (var clip in group.Beats)
            {
                double ticks = TicksOf(clip.Copy);
                row.Add(new RowBeat(clip, next, ticks));
                next += ticks;
                dynamics = clip.Copy.Dynamics;
            }
        }

        return row;
    }

    /// <summary>How long after the first copied beat the group starts.</summary>
    private double PlaceInCopy(ClipGroup group) => group.BarOffset == 0 ? group.LeadTicks : BarLengths.Take(group.BarOffset).Sum() - FirstStart;

    /// <summary>A copied beat's length; a rest the copy made has only its written value yet.</summary>
    private static double TicksOf(Beat beat)
    {
        if (beat.GraceType != GraceType.None)
        {
            return 0;
        }

        double written = BarRules.WrittenLength(beat);
        return written > 0 ? written : RhythmCommand.Ticks(beat.Duration, (int)beat.Dots);
    }

    private static bool TryAddRests(List<RowBeat> row, double start, double ticks, DynamicValue dynamics)
    {
        if (!PasteCommand.IsExactInRests(ticks))
        {
            return false;
        }

        foreach (var piece in BeatChunker.RestPieces((int)Math.Round(ticks)))
        {
            var rest = new Beat { Duration = piece.Duration, Dots = piece.Dots, DisplayDuration = piece.Ticks, Dynamics = dynamics };
            row.Add(new RowBeat(new ClipBeat(rest, []), start, piece.Ticks));
            start += piece.Ticks;
        }

        return true;
    }

    /// <summary>The first tuplet group a bar line would fall inside: the bar it starts in and the notes of its ratio; null when none.</summary>
    private static (int Bar, int Notes)? TornTuplet(List<RowBeat> row, BarLines lines)
    {
        var places = row.ToDictionary(entry => entry.Clip.Copy);
        foreach (var group in TupletGroups.Of(row.Select(entry => entry.Clip.Copy)))
        {
            int bar = lines.BarAt(places[group[0]].Start);
            if (places[group[^1]].End > lines.StartOf(bar + 1) + Tolerance)
            {
                return (bar, (int)group[0].TupletNumerator);
            }
        }

        return null;
    }

    /// <summary>One group for each bar the row covers; null where a note cannot be cut at a bar line.</summary>
    private static List<ClipGroup>? GroupsOf(ClipGroup voice, List<RowBeat> row, BarLines lines, double cursorStart)
    {
        var cut = new List<RowBeat>();
        foreach (var entry in row)
        {
            var pieces = CutAtBarLines(entry, lines);
            if (pieces is null)
            {
                return null;
            }

            cut.AddRange(pieces);
        }

        var groups = new List<ClipGroup>();
        foreach (var bar in cut.GroupBy(entry => lines.BarAt(entry.Start)))
        {
            var beats = bar.ToList();
            // A later bar is filled from its start: a voice that comes in there later gets rests before it.
            double late = bar.Key == 0 ? 0 : beats[0].Start - lines.StartOf(bar.Key);
            var before = new List<RowBeat>();
            if (late > Tolerance && !TryAddRests(before, lines.StartOf(bar.Key), late, beats[0].Clip.Copy.Dynamics))
            {
                return null;
            }

            beats.InsertRange(0, before);
            double lead = bar.Key == 0 ? beats[0].Start - cursorStart : 0;
            groups.Add(voice with { BarOffset = bar.Key, LeadTicks = lead, Ticks = beats.Sum(entry => entry.Ticks), Beats = beats.Select(entry => entry.Clip).ToList() });
        }

        return groups;
    }

    /// <summary>The beat itself when it ends in its bar, else its pieces: a note is held from piece to piece. Null where no lengths fit.</summary>
    private static List<RowBeat>? CutAtBarLines(RowBeat entry, BarLines lines)
    {
        var beat = entry.Clip.Copy;
        // A rest that fills its bar is written as a whole rest also where the bar is shorter; it needs its true length in another place.
        bool isWrittenAsLong = entry.Ticks == 0 || VoiceFlow.IsTuplet(beat) || Math.Abs(RhythmCommand.Ticks(beat.Duration, (int)beat.Dots) - entry.Ticks) < Tolerance;
        if (isWrittenAsLong && entry.End <= lines.StartOf(lines.BarAt(entry.Start) + 1) + Tolerance)
        {
            return [entry];
        }

        var pieces = new List<RowBeat>();
        double time = entry.Start;
        while (time < entry.End - Tolerance)
        {
            double part = Math.Min(entry.End, lines.StartOf(lines.BarAt(time) + 1)) - time;
            if (!PasteCommand.IsExactInRests(part))
            {
                return null;
            }

            foreach (var length in BeatChunker.RestPieces((int)Math.Round(part)))
            {
                pieces.Add(new RowBeat(PieceOf(entry.Clip, length, isFirst: pieces.Count == 0), time, length.Ticks));
                time += length.Ticks;
            }
        }

        return pieces;
    }

    /// <summary>One piece of a cut beat. The later ones are held from the one before; the paste then shares the beat's marks among them.</summary>
    private static ClipBeat PieceOf(ClipBeat clip, (int Ticks, Duration Duration, int Dots) length, bool isFirst)
    {
        var copy = BeatSnapshot.Copy(clip.Copy);
        copy.Duration = length.Duration;
        copy.Dots = length.Dots;
        copy.DisplayDuration = length.Ticks;
        if (isFirst)
        {
            return clip with { Copy = copy, CutFrom = clip.Copy };
        }

        foreach (var note in copy.Notes)
        {
            note.IsTieDestination = true;
            NoteLength.ForgetExactLength(note);
        }

        // The chord name stands once, at the first piece.
        return clip with { Copy = copy, CutFrom = clip.Copy, ChordName = "", Chord = null, IsHeldPiece = true };
    }
}

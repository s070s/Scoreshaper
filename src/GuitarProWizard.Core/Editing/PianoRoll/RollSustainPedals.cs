using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One stretch with the sustain pedal down, in ticks, and the marks of the song that make it (Down, then any Hold marks for a pedal change, then Up).
/// <paramref name="End"/> is null when the pedal is never lifted (it stays down to the song's end).
/// </summary>
public sealed record RollPedalSpan(long Start, long? End, IReadOnlyList<SustainPedalMarker> Marks)
{
    /// <summary>Where the span stops, the song's end for a pedal never lifted.</summary>
    public long EndOrSongEnd(long songEnd) => End ?? songEnd;
}

/// <summary>
/// The sustain pedal of a keyboard track (FR-S01, FR-S02, BR-GC22): Guitar Pro keeps it as marks on the bars of the track (pedal down, pedal change,
/// pedal up), each at a place in the bar between 0 and 1. The roll shows the stretches with the pedal down as a bar under the notes, and sets or takes
/// them away for a stretch of time. Only keyboard tracks (<see cref="InstrumentFamily.Keys"/>) have pedal marks in the roll.
/// </summary>
public static class RollSustainPedals
{
    /// <summary>True for a keyboard track: the tracks whose roll shows and edits the pedal.</summary>
    public static bool IsKeyboard(Track track) => !track.IsPercussion && InstrumentFamilies.Of(track) == InstrumentFamily.Keys;

    /// <summary>The tick a mark sits on: its bar's start plus its place in the bar.</summary>
    public static long TickOf(SustainPedalMarker mark, RollTimeMap time)
    {
        int bar = (int)mark.Bar.Index;
        return time.BarStart(bar) + (long)Math.Round(mark.RatioPosition * (time.BarEnd(bar) - time.BarStart(bar)));
    }

    /// <summary>The place in the bar (0 to 1) of a tick; a tick at the end of a bar belongs to the end of that bar, so a pedal lifted there stays in the bar it ends.</summary>
    public static double RatioOf(long tick, int bar, RollTimeMap time) =>
        (double)(tick - time.BarStart(bar)) / (time.BarEnd(bar) - time.BarStart(bar));

    /// <summary>
    /// A Hold mark with no pedal down before it (none, or an Up) is a press: it becomes Down. alphaTab makes a Hold of every Down of a bar that begins with the
    /// pedal down, also one after an Up, and writes no Hold marks, so without this such a pedal is lost by a save; the page draws "Ped." only for a Down.
    /// </summary>
    public static void TurnPressingHoldsIntoDowns(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            TurnPressingHoldsIntoDowns(staff);
        }
    }

    private static void TurnPressingHoldsIntoDowns(Staff staff)
    {
        bool isDown = false;
        foreach (var mark in staff.Bars.SelectMany(bar => bar.SustainPedals.OrderBy(mark => mark.RatioPosition)))
        {
            if (mark.PedalType == SustainPedalMarkerType.Hold && !isDown)
            {
                mark.PedalType = SustainPedalMarkerType.Down;
            }

            isDown = mark.PedalType != SustainPedalMarkerType.Up;
        }
    }

    /// <summary>
    /// After an undo: takes away the Hold marks that hold nothing. alphaTab puts a Hold at the start of every bar without marks after a pedal that is still down;
    /// when the press is taken back they stay, and would be heard, drawn and saved as a new press.
    /// </summary>
    public static void DropHoldsOfNothing(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            bool isDown = false;
            foreach (var bar in staff.Bars.Where(bar => bar.SustainPedals.Count > 0))
            {
                var first = bar.SustainPedals[0];
                if (!isDown && first.PedalType == SustainPedalMarkerType.Hold && first.RatioPosition <= 0)
                {
                    bar.SustainPedals.RemoveAt(0);
                }

                isDown = bar.SustainPedals.Count > 0 ? bar.SustainPedals[^1].PedalType != SustainPedalMarkerType.Up : isDown;
            }
        }
    }

    /// <summary>The stretches with the pedal down on the staff, in time order; none for a track that is not a keyboard or has no marks.</summary>
    public static List<RollPedalSpan> SpansOf(Score score, int trackIndex, int staffIndex, RollTimeMap time)
    {
        var spans = new List<RollPedalSpan>();
        var staff = score.Tracks.ElementAtOrDefault(trackIndex)?.Staves.ElementAtOrDefault(staffIndex);
        if (staff is null || !IsKeyboard(staff.Track) || time.BarCount == 0)
        {
            return spans;
        }

        long? start = null;
        var marks = new List<SustainPedalMarker>();
        var ordered = staff.Bars.SelectMany(bar => bar.SustainPedals).Where(mark => (int)mark.Bar.Index < time.BarCount)
            .Select(mark => (Mark: mark, Tick: TickOf(mark, time))).OrderBy(entry => entry.Tick).ToList();
        foreach (var (mark, tick) in ordered)
        {
            if (mark.PedalType == SustainPedalMarkerType.Up)
            {
                if (start is not null)
                {
                    marks.Add(mark);
                    spans.Add(new RollPedalSpan(start.Value, tick, [.. marks]));
                    start = null;
                    marks.Clear();
                }

                continue;
            }

            // A pedal change (Hold) with the pedal up presses it, as a Down does.
            start ??= tick;
            marks.Add(mark);
        }

        if (start is not null)
        {
            spans.Add(new RollPedalSpan(start.Value, null, [.. marks]));
        }

        return spans;
    }
}

/// <summary>
/// Sets or takes away the sustain pedal for a stretch of time on a keyboard track (FR-S02), as one undo step. Setting makes one pedal-down mark at the start and
/// one pedal-up mark at the end of the stretch; a stretch that touches a pedal stretch that is down already joins it into one (so no pedal marks pile up). Taking
/// away removes every pedal stretch that overlaps the stretch of time, with all its marks. A stretch of no time, a track that is not a keyboard and a stretch
/// with nothing to change are refused. With <paramref name="joinsTouching"/> off (a recorded take) only stretches that overlap are joined, and one that
/// only touches stays a press of its own. Undo puts the marks of the changed bars back as they were.
/// </summary>
public sealed class SustainPedalCommand(int trackIndex, int staffIndex, long startTick, long endTick, bool isOn, bool joinsTouching = true) : IEditCommand
{
    private readonly List<(Bar Bar, List<SustainPedalMarker> Before)> saved = [];

    public string Description => isOn ? "Set sustain pedal" : "Remove sustain pedal";

    public EditResult Apply(Score score)
    {
        saved.Clear();
        var staff = score.Tracks.ElementAtOrDefault(trackIndex)?.Staves.ElementAtOrDefault(staffIndex);
        if (staff is null || !RollSustainPedals.IsKeyboard(staff.Track))
        {
            return EditResult.Refused("The sustain pedal is for keyboard tracks.");
        }

        if (endTick <= startTick)
        {
            return EditResult.Refused("Choose a stretch of time, or select notes, for the pedal.");
        }

        var time = RollTimeMap.From(score);
        var touching = RollSustainPedals.SpansOf(score, trackIndex, staffIndex, time)
            .Where(span => span.Start <= endTick && span.EndOrSongEnd(time.SongEnd) >= startTick).ToList();
        var overlapping = touching.Where(span => span.Start < endTick && span.EndOrSongEnd(time.SongEnd) > startTick).ToList();
        // A pedal that only touches the stretch is not taken away, so it is nothing to remove.
        if (!isOn && overlapping.Count == 0)
        {
            return EditResult.Refused("No sustain pedal in that stretch of time.");
        }

        if (!isOn)
        {
            Remove(overlapping);
            return Done();
        }

        return SetPedal(staff, time, joinsTouching ? touching : overlapping);
    }

    public void Undo(Score score)
    {
        foreach (var (bar, before) in saved)
        {
            bar.SustainPedals.Clear();
            before.ForEach(bar.SustainPedals.Add);
        }
    }

    private EditResult SetPedal(Staff staff, RollTimeMap time, List<RollPedalSpan> touching)
    {
        long newStart = touching.Select(span => span.Start).Append(startTick).Min();
        bool isLifted = touching.All(span => span.End is not null);
        long newEnd = touching.Select(span => span.EndOrSongEnd(time.SongEnd)).Append(endTick).Max();
        bool isUnchanged = touching.Count == 1 && touching[0].Start == newStart && touching[0].End == (isLifted ? newEnd : null);
        if (isUnchanged)
        {
            return EditResult.Refused("The sustain pedal is down for that stretch already.");
        }

        Remove(touching);
        AddMark(staff, time, newStart, SustainPedalMarkerType.Down, startsBar: true);
        if (isLifted)
        {
            AddMark(staff, time, newEnd, SustainPedalMarkerType.Up, startsBar: false);
        }

        return Done();
    }

    private void Remove(List<RollPedalSpan> spans)
    {
        foreach (var mark in spans.SelectMany(span => span.Marks))
        {
            Save(mark.Bar);
            mark.Bar.SustainPedals.Remove(mark);
        }
    }

    /// <summary>Puts a mark at the tick: a pedal-down mark in the bar the tick starts in, a pedal-up mark in the bar the stretch ends in (a tick on a bar line ends the bar before).</summary>
    private void AddMark(Staff staff, RollTimeMap time, long tick, SustainPedalMarkerType type, bool startsBar)
    {
        int barIndex = time.BarAt(startsBar ? tick : tick - 1);
        var bar = staff.Bars[barIndex];
        Save(bar);
        var added = new SustainPedalMarker { Bar = bar, PedalType = type, RatioPosition = RollSustainPedals.RatioOf(tick, barIndex, time) };
        // A file is read with the marks of a bar in time order; a mark behind a later one would be lost.
        bar.SustainPedals.Insert(bar.SustainPedals.Count(mark => ComesBefore(mark, added)), added);
    }

    /// <summary>At one place the pedal goes up before it goes down again.</summary>
    private static bool ComesBefore(SustainPedalMarker mark, SustainPedalMarker added)
    {
        if (mark.RatioPosition != added.RatioPosition)
        {
            return mark.RatioPosition < added.RatioPosition;
        }

        return mark.PedalType == SustainPedalMarkerType.Up || added.PedalType == SustainPedalMarkerType.Down;
    }

    /// <summary>Remembers the bar's marks before the first change to it, for Undo.</summary>
    private void Save(Bar bar)
    {
        if (saved.All(entry => entry.Bar != bar))
        {
            saved.Add((bar, [.. bar.SustainPedals]));
        }
    }

    private EditResult Done() => EditResult.Done([.. saved.Select(entry => (int)entry.Bar.Index).Order()]);
}

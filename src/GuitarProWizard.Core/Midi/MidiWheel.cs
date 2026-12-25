using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// The pitch wheel of each channel over the whole file, in the scale of the app (a full wheel is 16 half steps). The bend range of the
/// file is followed in order of time, and every track counts, because the wheel and its range belong to the channel.
/// </summary>
internal sealed class MidiWheel
{
    private const int FileCentre = 8192;
    private const int UsualRange = 2;
    private const double AppRange = 16;
    private const double HundredthsPerHalfStep = 100;

    // The controllers that choose a setting of a channel (101 and 100; 99 and 98 choose another kind) and give its value (6 and 38).
    private const int ParameterHigh = 101;
    private const int ParameterLow = 100;
    private const int OtherParameterHigh = 99;
    private const int OtherParameterLow = 98;
    private const int ValueInHalfSteps = 6;
    private const int ValueInHundredths = 38;
    private const int NoParameter = 127;

    /// <summary>A return to the centre this close to a note's end (in song ticks) is meant for the next note.</summary>
    private const int ReturnBeforeNextNote = 30;

    private sealed class Channel
    {
        public int High { get; set; } = NoParameter;
        public int Low { get; set; } = NoParameter;
        public int HalfSteps { get; set; } = UsualRange;
        public int Hundredths { get; set; }
        public int Wheel { get; set; }
        public List<(long Tick, int Value)> Points { get; } = [];

        private bool ChoosesBendRange => High == 0 && Low == 0;

        public int Value
        {
            get
            {
                double range = HalfSteps + (Hundredths / HundredthsPerHalfStep);
                int value = (int)Math.Round(Wheel * range / AppRange, MidpointRounding.AwayFromZero);
                return Math.Clamp(value, NotePerformance.MinWheel, NotePerformance.MaxWheel);
            }
        }

        public void Control(int controller, int value)
        {
            switch (controller)
            {
                case ParameterHigh:
                    High = value;
                    break;
                case ParameterLow:
                    Low = value;
                    break;
                case OtherParameterHigh or OtherParameterLow:
                    High = Low = NoParameter;
                    break;
                case ValueInHalfSteps when ChoosesBendRange:
                    HalfSteps = value;
                    break;
                case ValueInHundredths when ChoosesBendRange:
                    Hundredths = value;
                    break;
            }
        }
    }

    private readonly Dictionary<int, Channel> channels = [];
    private readonly double songTicksPerFileTick;

    public MidiWheel(IEnumerable<TimedEvent> eventsInTimeOrder, double songTicksPerFileTick)
    {
        this.songTicksPerFileTick = songTicksPerFileTick;
        foreach (var timed in eventsInTimeOrder)
        {
            if (timed.Event is PitchBendEvent bend)
            {
                var channel = ChannelOf(bend.Channel);
                channel.Wheel = bend.PitchValue - FileCentre;
                channel.Points.Add((timed.Time, channel.Value));
            }
            else if (timed.Event is ControlChangeEvent control)
            {
                Change(ChannelOf(control.Channel), timed.Time, control);
            }
        }
    }

    private Channel ChannelOf(int number)
    {
        if (!channels.TryGetValue(number, out var channel))
        {
            channel = channels[number] = new Channel();
        }

        return channel;
    }

    /// <summary>A new range also moves a wheel that stands off the centre.</summary>
    private static void Change(Channel channel, long tick, ControlChangeEvent control)
    {
        int before = channel.Value;
        channel.Control(control.ControlNumber, control.ControlValue);
        if (channel.Value != before)
        {
            channel.Points.Add((tick, channel.Value));
        }
    }

    /// <summary>
    /// The curve of one note (start and end in file ticks), with song ticks counted from its start; empty when the wheel stays in the
    /// centre.
    /// </summary>
    public IReadOnlyList<PitchWheelPoint> CurveOf(int channelNumber, long start, long end)
    {
        if (!channels.TryGetValue(channelNumber, out var channel))
        {
            return [];
        }

        int afterStart = FirstAfter(channel.Points, start);
        int atStart = afterStart == 0 ? 0 : channel.Points[afterStart - 1].Value;
        // Of several events at one tick, the last one is heard.
        var inside = channel.Points.Skip(afterStart)
            .TakeWhile(point => point.Tick <= end)
            .Where(point => point.Value != 0 || (end - point.Tick) * songTicksPerFileTick > ReturnBeforeNextNote)
            .GroupBy(point => point.Tick)
            .Select(sameTick => sameTick.Last())
            .ToList();
        DropNextNotesValue(inside, atStart, end);
        if (atStart == 0 && inside.All(point => point.Value == 0))
        {
            return [];
        }

        List<PitchWheelPoint> curve = [new PitchWheelPoint(0, atStart)];
        foreach (var (tick, value) in inside)
        {
            Add(curve, (int)Math.Round((tick - start) * songTicksPerFileTick), value);
        }

        return curve;
    }

    /// <summary>
    /// The app writes the last step of a bend at the note's very end. Any other value there (the wheel was in the centre, or it jumps)
    /// is set for the next note.
    /// </summary>
    private static void DropNextNotesValue(List<(long Tick, int Value)> inside, int atStart, long end)
    {
        if (inside.Count == 0 || inside[^1].Tick != end)
        {
            return;
        }

        int before = inside.Count > 1 ? inside[^2].Value : atStart;
        bool endsTheMovement = before != 0 && Math.Abs(inside[^1].Value - before) < BendCurve.WheelPerSemitone;
        if (!endsTheMovement)
        {
            inside.RemoveAt(inside.Count - 1);
        }
    }

    /// <summary>The piano roll and a Guitar Pro save draw straight lines between points, so a jump gets the old value one tick before.</summary>
    private static void Add(List<PitchWheelPoint> curve, int tick, int value)
    {
        var last = curve[^1];
        bool jumps = Math.Abs(value - last.Value) >= BendCurve.WheelPerSemitone && tick - last.Tick > 1;
        if (jumps)
        {
            curve.Add(new PitchWheelPoint(tick - 1, last.Value));
        }

        // Two file ticks may round to one song tick.
        if (curve[^1].Tick == tick)
        {
            curve[^1] = new PitchWheelPoint(tick, value);
            return;
        }

        curve.Add(new PitchWheelPoint(tick, value));
    }

    /// <summary>The place of the first point after the tick (binary search).</summary>
    private static int FirstAfter(List<(long Tick, int Value)> points, long tick)
    {
        int low = 0;
        int high = points.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (points[middle].Tick <= tick)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}

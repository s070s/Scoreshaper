using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab keeps the sustain pedal marks of a keyboard track but writes no sound for them. Here each bar as it is played gets its pedal as controller 64 (127
/// down, 0 up) on the track's channels. A pedal stays down over a bar line; where the music jumps (a repeat, a sign) it is lifted at the end of the bar and
/// pressed again in a bar that is entered in the middle of a stretch. The written lengths of the notes stay. A song without pedal marks is not touched.
/// </summary>
internal static class SustainPedalMidi
{
    private const int Down = 127;
    private const int Up = 0;

    /// <summary>A mark at its place in its bar (0 to 1).</summary>
    private sealed record Place(int Bar, double Ratio, bool IsUp);

    /// <summary>One stretch with the pedal down as the written song has it; the end tick is null when it is never lifted.</summary>
    private sealed record Stretch(long Start, long? End, int FirstBar, List<Place> Places);

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var tracks = score.Tracks.Where(track => track.Index < midiFile.Tracks.Count && HasPedalMarks(track)).ToList();
        if (tracks.Count == 0)
        {
            return;
        }

        var time = RollTimeMap.From(score);
        var passes = lookup.MasterBars.ToList();
        foreach (var track in tracks)
        {
            var stretches = StretchesOf(score, track, time);
            var midiTrack = midiFile.Tracks[(int)track.Index];
            var channels = new[] { track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel }.Distinct().ToList();
            foreach (var (tick, value) in MessagesOf(stretches, passes, time))
            {
                foreach (double channel in channels)
                {
                    TrackEvents.AddBeforeNotes(midiTrack, new ControlChangeEvent(track.Index, tick + tickShift, channel, ControllerType.HoldPedal, value));
                }
            }
        }
    }

    private static bool HasPedalMarks(Track track) => track.Staves.Any(staff => staff.Bars.Any(bar => bar.SustainPedals.Count > 0));

    /// <summary>The stretches of all staves of the track, in time order; where those of two staves overlap they are one.</summary>
    private static List<Stretch> StretchesOf(Score score, Track track, RollTimeMap time)
    {
        var spans = track.Staves.SelectMany(staff => RollSustainPedals.SpansOf(score, (int)track.Index, (int)staff.Index, time)).OrderBy(span => span.Start);
        var stretches = new List<Stretch>();
        foreach (var span in spans)
        {
            var places = span.Marks.Select(mark => new Place((int)mark.Bar.Index, mark.RatioPosition, mark.PedalType == SustainPedalMarkerType.Up)).ToList();
            if (stretches.Count == 0 || (stretches[^1].End is { } end && span.Start >= end))
            {
                stretches.Add(new Stretch(span.Start, span.End, places[0].Bar, places));
                continue;
            }

            stretches[^1] = Joined(stretches[^1], span, places);
        }

        return stretches;
    }

    /// <summary>A second staff's press inside a stretch changes nothing; the stretch ends where the later of the two ends.</summary>
    private static Stretch Joined(Stretch stretch, RollPedalSpan span, List<Place> places)
    {
        long? end = stretch.End is null || span.End is null ? null : Math.Max(stretch.End.Value, span.End.Value);
        bool endsLater = end != stretch.End;
        var kept = stretch.Places.Where(place => !endsLater || !place.IsUp).ToList();
        kept.AddRange(places.Skip(1).Where(place => !place.IsUp || endsLater));
        return stretch with { End = end, Places = kept };
    }

    /// <summary>The pedal as (tick, value) in the order the bars are played.</summary>
    private static List<(double Tick, int Value)> MessagesOf(List<Stretch> stretches, List<MasterBarTickLookup> passes, RollTimeMap time)
    {
        var placesByBar = stretches.SelectMany(stretch => stretch.Places).OrderBy(place => place.Ratio).ToLookup(place => place.Bar);
        var messages = new List<(double Tick, int Value)>();
        bool isDown = false;
        MasterBarTickLookup? before = null;
        foreach (var pass in passes)
        {
            int bar = (int)pass.MasterBar.Index;
            if (before is null || bar != before.MasterBar.Index + 1)
            {
                if (isDown)
                {
                    messages.Add((before!.End - 1, Up));
                }

                isDown = IsDownAtStart(stretches, bar, time);
                if (isDown)
                {
                    messages.Add((pass.Start, Down));
                }
            }

            foreach (var place in placesByBar[bar])
            {
                double tick = pass.Start + Math.Round(place.Ratio * (pass.End - pass.Start));
                isDown = Mark(messages, tick, place.IsUp, isDown);
            }

            before = pass;
        }

        if (isDown)
        {
            messages.Add((before!.End, Up));
        }

        LiftJustBeforeAPress(messages);
        return messages;
    }

    /// <summary>Adds what one mark does and says whether the pedal is down after it. A press while it is down is a pedal change: up and down again.</summary>
    private static bool Mark(List<(double Tick, int Value)> messages, double tick, bool isUp, bool isDown)
    {
        if (isUp)
        {
            if (isDown)
            {
                messages.Add((tick, Up));
            }

            return false;
        }

        if (isDown)
        {
            messages.Add((tick, Up));
        }

        messages.Add((tick, Down));
        return true;
    }

    private static bool IsDownAtStart(List<Stretch> stretches, int bar, RollTimeMap time) =>
        stretches.Any(stretch => stretch.FirstBar < bar && (stretch.End is null || stretch.End > time.BarStart(bar)));

    // No tick gets two values of the pedal: a lift that shares its tick with a press comes one tick earlier.
    private static void LiftJustBeforeAPress(List<(double Tick, int Value)> messages)
    {
        for (int index = 0; index + 1 < messages.Count; index++)
        {
            if (messages[index].Value == Up && messages[index + 1].Value == Down && messages[index].Tick == messages[index + 1].Tick)
            {
                messages[index] = (Math.Max(0, messages[index].Tick - 1), Up);
            }
        }
    }
}

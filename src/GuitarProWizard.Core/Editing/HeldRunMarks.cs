using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Keeps what stands on the rests of a run of bars that a command makes new: sound, volume and pan changes, texts, chord names and lyrics. Unlike
/// <see cref="HeldRestMarks"/> it counts the time from the start of the run, so a mark keeps its time when the bar lines move. <see cref="Take"/> before the
/// bars change, <see cref="Place"/> or <see cref="PlaceInPickup"/> after they are finished, <see cref="Undo"/> before the beats go back.
/// </summary>
internal sealed class HeldRunMarks
{
    private const double SameTime = 1;

    /// <param name="Offset">Ticks from the start of the rest's own bar.</param>
    /// <param name="Time">Ticks from the start of the run.</param>
    private sealed record Held(Beat Rest, Staff Staff, int Voice, int Bar, double Offset, double Time);

    private sealed record Before(Beat Beat, List<Automation> Automations, string? Text, string? ChordId, IList<string>? Lyrics);

    private readonly int firstBar;
    private readonly List<Held> held;
    private readonly List<Before> changed = [];

    private HeldRunMarks(int firstBar, List<Held> held) => (this.firstBar, this.held) = (firstBar, held);

    public static HeldRunMarks Take(IEnumerable<Staff> staves, int firstBar, int barCount)
    {
        var held = new List<Held>();
        foreach (var staff in staves)
        {
            var barStarts = new Dictionary<int, double>();
            foreach (var voice in staff.Bars.Skip(firstBar).Take(barCount).SelectMany(bar => bar.Voices))
            {
                double barStart = barStarts.GetValueOrDefault((int)voice.Index);
                held.AddRange(MarkedRests(voice, barStart));
                barStarts[(int)voice.Index] = barStart + RoomOf(voice);
            }
        }

        return new HeldRunMarks(firstBar, held);
    }

    /// <summary>
    /// Join bars: the marks on the stand-ins of unused voices, which the joined voice does not take over. The parts are one voice in the bars of the run,
    /// <paramref name="lengths"/> their lengths; to be taken before the joined voice gets its beats and placed with <see cref="PlaceIn"/>.
    /// </summary>
    public static HeldRunMarks TakeStandIns(IReadOnlyList<Voice> parts, IReadOnlyList<double> lengths)
    {
        var held = new List<Held>();
        double barStart = 0;
        for (int part = 0; part < parts.Count; part++)
        {
            if (BarRebuild.IsUnused(parts[part]))
            {
                held.AddRange(MarkedRests(parts[part], barStart));
            }

            barStart += lengths[part];
        }

        return new HeldRunMarks((int)parts[0].Bar.Index, held);
    }

    /// <summary>Gives the marks of <see cref="TakeStandIns"/> to the beats of the joined voice at their times. Returns what the message has to say.</summary>
    public List<string> PlaceIn(Voice joined)
    {
        var said = new List<string>();
        // A voice that no bar uses keeps the stand-in of the first bar, with its marks; the later ones go on it in the order of time.
        foreach (var entry in held.Where(entry => !joined.Beats.Contains(entry.Rest)).OrderBy(entry => entry.Time))
        {
            var target = joined.Beats.Count == 1 ? joined.Beats[0] : BeatAt([joined.Bar], (int)joined.Index, entry.Time, takesEmptyVoices: true);
            if (target is not null)
            {
                said.AddRange(HandTo(entry.Rest, target, withSounds: true));
            }
        }

        return said;
    }

    /// <summary>
    /// Gives the marks of every rest that is gone to the beat of its voice that starts at its time now, else to the one that lies over that time; a mark
    /// behind the new end goes to the last beat. Returns what the message has to say.
    /// </summary>
    /// <param name="barCount">How many bars the run has now.</param>
    /// <param name="staysInItsBar">True for a voice that was not laid out again: its marks keep their place in their own bar.</param>
    /// <param name="shift">By how many ticks the music of a voice at this time of the run moved.</param>
    public List<string> Place(int barCount, Func<Staff, int, bool>? staysInItsBar = null, Func<Staff, int, double, double>? shift = null)
    {
        var said = new List<string>();
        foreach (var entry in Gone())
        {
            bool stays = staysInItsBar?.Invoke(entry.Staff, entry.Voice) ?? false;
            List<Bar> bars = stays ? [entry.Staff.Bars[entry.Bar]] : [.. entry.Staff.Bars.Skip(firstBar).Take(barCount)];
            double time = stays ? entry.Offset : entry.Time + (shift?.Invoke(entry.Staff, entry.Voice, entry.Time) ?? 0);
            if (BeatAt(bars, entry.Voice, time) is { } target)
            {
                said.AddRange(HandTo(entry.Rest, target, withSounds: true));
            }
        }

        return said;
    }

    /// <summary>
    /// The same for the first bar of the run after it became shorter or longer: a text past its end goes on its last beat, and a sound, volume or pan
    /// change there goes on the first beat of the next bar when that has none of its own.
    /// </summary>
    /// <param name="removedInFront">By how many ticks the music of the bar moved earlier.</param>
    /// <param name="removedWith">What the sentences say a mark without a place went with.</param>
    public List<string> PlaceInPickup(int newTicks, double removedInFront = 0, string removedWith = "the rest")
    {
        var said = new List<string>();
        var gone = Gone().Select(entry => entry with { Offset = Math.Max(0, entry.Offset - removedInFront) }).ToList();
        foreach (var entry in gone)
        {
            bool isPastEnd = entry.Offset >= newTicks - SameTime;
            double time = Math.Min(entry.Offset, newTicks - SameTime - 1);
            if (BeatAt([entry.Staff.Bars[firstBar]], entry.Voice, time) is { } target)
            {
                said.AddRange(HandTo(entry.Rest, target, withSounds: !isPastEnd, removedWith));
            }
        }

        // The latest first: it takes the place, and an earlier one of its kind finds it taken.
        foreach (var entry in Enumerable.Reverse(gone).Where(entry => entry.Offset >= newTicks - SameTime))
        {
            MoveSoundsToNextBar(entry);
        }

        return said;
    }

    public void Undo()
    {
        foreach (var before in Enumerable.Reverse(changed))
        {
            before.Beat.Automations.Clear();
            before.Automations.ForEach(before.Beat.Automations.Add);
            before.Beat.Text = before.Text;
            before.Beat.ChordId = before.ChordId;
            before.Beat.Lyrics = before.Lyrics;
        }

        changed.Clear();
    }

    private static List<Held> MarkedRests(Voice voice, double barStart)
    {
        var found = new List<Held>();
        var staff = voice.Bar.Staff;
        double offset = 0;
        foreach (var beat in voice.Beats)
        {
            if (beat.Notes.Count == 0 && (HeldRestMarks.HasMarks(beat) || beat.Automations.Any(IsKept)))
            {
                found.Add(new Held(beat, staff, (int)voice.Index, (int)voice.Bar.Index, offset, barStart + offset));
            }

            offset += BarRules.WrittenLength(beat);
        }

        return found;
    }

    /// <summary>The time the voice takes in its bar: an over-full voice takes more than the bar, as its music does when it is laid out again.</summary>
    private static double RoomOf(Voice voice) => Math.Max(BarRules.LengthOf(voice.Bar.MasterBar), BarRules.WrittenLength(voice));

    internal static bool IsKept(Automation mark) => mark.Type != AutomationType.Instrument || SoundChangeSpot.IsSoundChange(mark);

    /// <summary>The held rests that are no longer in their voices, in time order.</summary>
    private List<Held> Gone() => [.. held.Where(entry => !entry.Rest.Voice.Beats.Contains(entry.Rest)).OrderBy(entry => entry.Time)];

    /// <summary>The beat of the voice that starts at the time, else the one that lies over it; the last one for a time behind the end.</summary>
    private static Beat? BeatAt(List<Bar> bars, int voiceIndex, double time, bool takesEmptyVoices = false)
    {
        Beat? found = null;
        double foundAt = 0;
        double barStart = 0;
        foreach (var bar in bars)
        {
            double start = barStart;
            var voice = bar.Voices.ElementAtOrDefault(voiceIndex);
            foreach (var beat in voice is not null && (takesEmptyVoices || !voice.IsEmpty) ? voice.Beats : [])
            {
                // A grace note shares its time with the note behind it: only one at the bar start is taken, where the sound is read.
                bool isCandidate = beat.GraceType == GraceType.None || start <= barStart;
                if (isCandidate && (found is null || (start > foundAt && start <= time + SameTime)))
                {
                    (found, foundAt) = (beat, start);
                }

                start += BarRules.WrittenLength(beat);
            }

            barStart += voice is null ? BarRules.LengthOf(bar.MasterBar) : RoomOf(voice);
        }

        return found;
    }

    private List<string> HandTo(Beat rest, Beat target, bool withSounds, string removedWith = "the rest")
    {
        Remember(target);
        foreach (var mark in withSounds ? rest.Automations.Where(IsKept).ToList() : [])
        {
            // The later change in time wins.
            var same = target.Automations.FirstOrDefault(other => other.Type == mark.Type);
            if (same is not null)
            {
                TakeOff(target, same);
            }

            target.Automations.Add(mark);
        }

        return RemovedBeatMarks.HandOver(rest, target, removedWith, withSounds: false);
    }

    private void MoveSoundsToNextBar(Held entry)
    {
        if (entry.Staff.Bars.Count <= firstBar + 1)
        {
            return;
        }

        var second = entry.Staff.Bars[firstBar + 1];
        var target = BeatAt([second], entry.Voice, 0) ?? SoundPlace.HeardBeat(second);
        if (target is null)
        {
            return;
        }

        foreach (var mark in entry.Rest.Automations.Where(IsKept).Where(mark => !target.Automations.Any(other => other.Type == mark.Type)).ToList())
        {
            Remember(target);
            target.Automations.Add(mark);
            if (string.IsNullOrEmpty(target.Text) && SoundChangeSpot.IsNamed(entry.Rest, mark))
            {
                target.Text = entry.Rest.Text;
            }
        }
    }

    private void Remember(Beat beat) => changed.Add(new Before(beat, [.. beat.Automations], beat.Text, beat.ChordId, beat.Lyrics));

    /// <summary>Takes a change off a beat, with the sound name above it when that is ours.</summary>
    private static void TakeOff(Beat beat, Automation mark)
    {
        if (SoundChangeSpot.IsSoundChange(mark) && SoundChangeSpot.IsNamed(beat, mark))
        {
            beat.Text = null;
        }

        beat.Automations.Remove(mark);
    }
}

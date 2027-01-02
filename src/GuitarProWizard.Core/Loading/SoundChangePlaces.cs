using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 6 to 8 file gives the place of a sound change in quarter notes from the start of its bar, but alphaTab hangs every change of a bar on the
/// bar's first beat, where the whole bar would play it. Each change goes to the first beat that starts at or after its place.
/// </summary>
internal static class SoundChangePlaces
{
    private const double TicksPerQuarter = 960;

    // A place inside a tuplet is a rounded number.
    private const double TupletSlackTicks = 5;

    /// <summary>One change: its bar, its place in quarter notes and its marks (the bank, when the file has one, and the instrument).</summary>
    private sealed record Change(int Bar, double Place, List<Automation> Marks);

    public static void Fix(Score score)
    {
        foreach (var staff in score.Tracks.Select(track => track.Staves[0]))
        {
            // All are taken off first and put back in time order, so a change carried on from the bar before gives way to one of the bar's own.
            foreach (var change in TakeOff(staff))
            {
                Put(staff, change);
            }
        }
    }

    private static List<Change> TakeOff(Staff staff)
    {
        var changes = new List<Change>();
        foreach (var bar in staff.Bars)
        {
            var beat = bar.Voices.FirstOrDefault()?.Beats.FirstOrDefault();
            if (beat is not null)
            {
                changes.AddRange(TakeOff(beat, (int)bar.Index).OrderBy(change => change.Place));
            }
        }

        return changes;
    }

    private static List<Change> TakeOff(Beat beat, int barIndex)
    {
        var changes = new List<Change>();
        Automation? bank = null;
        foreach (var mark in beat.Automations.ToList())
        {
            if (mark.Type == AutomationType.Bank)
            {
                bank = mark;
            }

            if (mark.Type != AutomationType.Instrument)
            {
                continue;
            }

            List<Automation> marks = bank is null ? [mark] : [bank, mark];
            marks.ForEach(taken => beat.Automations.Remove(taken));
            changes.Add(new Change(barIndex, mark.RatioPosition, marks));
            bank = null;
        }

        return changes;
    }

    /// <summary>A save keeps one change per beat, so the last one that comes to a beat is the one that stays.</summary>
    private static void Put(Staff staff, Change change)
    {
        var beat = BeatFor(staff, change.Bar, change.Place * TicksPerQuarter);
        var replaced = beat.Automations.Where(mark => mark.Type is AutomationType.Instrument or AutomationType.Bank).ToList();
        replaced.ForEach(mark => beat.Automations.Remove(mark));
        foreach (var mark in change.Marks)
        {
            mark.RatioPosition = beat.PlaybackStart / TicksPerQuarter;
            beat.Automations.Add(mark);
        }
    }

    /// <summary>
    /// The first beat that starts at or after the place in the bar; the first of the next bar when none does. The sound at the start of the song goes to the
    /// very first beat, also when that is a grace note, which plays before the start: alphaTab gives that beat the track's sound when it has none.
    /// </summary>
    internal static Beat BeatFor(Staff staff, int barIndex, double ticks)
    {
        var heard = SoundPlace.HeardBeat(staff.Bars[barIndex])!;
        if (barIndex == 0 && ticks <= TupletSlackTicks)
        {
            return heard.Voice.Beats[0];
        }

        var following = heard.Voice.Beats.FirstOrDefault(beat => beat.PlaybackStart >= ticks - TupletSlackTicks);
        if (following is not null)
        {
            return following;
        }

        var next = barIndex + 1 < staff.Bars.Count ? SoundPlace.HeardBeat(staff.Bars[barIndex + 1]) : null;
        // The last bar has no next one: the change stays on its last beat, so a save keeps it.
        return next ?? heard.Voice.Beats[heard.Voice.Beats.Count - 1];
    }
}

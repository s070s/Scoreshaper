using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Keeps the fermata lists of bars right while a command moves beats in time. A fermata belongs to a time in the bar, and finishing gives it to every beat
/// there and never takes one away. <see cref="Take"/> before the beats change, <see cref="Place"/> after them and before the finishing, <see cref="Undo"/>
/// after the beats went back and before the finishing.
/// </summary>
internal sealed class HeldFermatas
{
    private const double SameTime = 1;

    private sealed record Held(MasterBar Bar, double Offset, Fermata Fermata, Beat Carrier);

    private readonly HashSet<Bar> changedBars;
    private readonly List<(MasterBar Bar, List<(double Offset, Fermata Fermata)> Entries)> saved = [];
    private readonly List<Held> held = [];

    private HeldFermatas(IEnumerable<Bar> bars) => changedBars = [.. bars];

    public static HeldFermatas Take(IEnumerable<Bar> bars)
    {
        var fermatas = new HeldFermatas(bars);
        foreach (var masterBar in fermatas.changedBars.Select(bar => bar.MasterBar).Distinct().ToList())
        {
            fermatas.Remember(masterBar);
        }

        return fermatas;
    }

    /// <summary>Moves each fermata with the beat it stood on, unless a note of another staff still starts at its old time.</summary>
    public void Place()
    {
        if (held.Count == 0)
        {
            return;
        }

        var changedStaves = changedBars.Select(bar => bar.Staff).ToHashSet();
        var moves = held.Select(entry => (Entry: entry, Target: TargetOf(entry, changedStaves))).Where(move => move.Target is not null).ToList();
        foreach (var (entry, _) in moves)
        {
            entry.Bar.Fermata!.Delete(entry.Offset);
        }

        foreach (var (entry, target) in moves)
        {
            var (masterBar, offset) = target!.Value;
            if (saved.All(list => list.Bar != masterBar))
            {
                Remember(masterBar);
            }

            masterBar.AddFermata(offset, entry.Fermata);
        }

        TakeOffBeats();
    }

    public void Undo()
    {
        if (held.Count == 0)
        {
            return;
        }

        foreach (var (masterBar, entries) in saved)
        {
            foreach (double offset in masterBar.Fermata?.Keys().ToList() ?? [])
            {
                masterBar.Fermata!.Delete(offset);
            }

            entries.ForEach(entry => masterBar.AddFermata(entry.Offset, entry.Fermata));
        }

        TakeOffBeats();
    }

    private void Remember(MasterBar masterBar)
    {
        var entries = (masterBar.Fermata?.Keys().ToList() ?? []).Select(offset => (offset, masterBar.Fermata!.Get(offset)!)).ToList();
        saved.Add((masterBar, entries));
        var beats = changedBars.Where(bar => bar.MasterBar == masterBar).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Where(beat => beat.GraceType == GraceType.None).OrderByDescending(beat => beat.Notes.Count > 0).ToList();
        foreach (var (offset, fermata) in entries)
        {
            if (beats.FirstOrDefault(beat => Math.Abs(beat.DisplayStart - offset) < SameTime) is { } carrier)
            {
                held.Add(new Held(masterBar, offset, fermata, carrier));
            }
        }
    }

    /// <summary>Where the fermata goes now; null when it stays.</summary>
    private static (MasterBar Bar, double Offset)? TargetOf(Held entry, HashSet<Staff> changedStaves)
    {
        var voice = entry.Carrier.Voice;
        if (!voice.Beats.Contains(entry.Carrier))
        {
            return null;
        }

        var masterBar = voice.Bar.MasterBar;
        double offset = voice.Beats.TakeWhile(beat => beat != entry.Carrier).Sum(LengthAsWritten);
        bool isUnmoved = masterBar == entry.Bar && Math.Abs(offset - entry.Offset) < SameTime;
        // A staff the command changes too does not hold the fermata back: its notes move along.
        bool isStillUsed = entry.Bar.Score.Tracks.SelectMany(track => track.Staves)
            .Where(staff => !changedStaves.Contains(staff))
            .SelectMany(staff => staff.Bars[(int)entry.Bar.Index].Voices)
            .SelectMany(other => other.Beats)
            .Any(beat => beat.Notes.Count > 0 && Math.Abs(beat.DisplayStart - entry.Offset) < SameTime);
        return isUnmoved || isStillUsed ? null : (masterBar, offset);
    }

    // Not BarRules.WrittenLength: alphaTab's own length of a changed beat is the old one until the bar is finished.
    private static double LengthAsWritten(Beat beat)
    {
        // A grace beat takes no time; lengths longer than a whole note are below zero in alphaTab's list and are not changed by these tools.
        if (beat.GraceType != GraceType.None || (int)beat.Duration < 0)
        {
            return beat.GraceType == GraceType.None ? beat.DisplayDuration : 0;
        }

        double written = RhythmCommand.Ticks(beat.Duration, (int)beat.Dots);
        bool isTuplet = beat.TupletNumerator > 1 && beat.TupletDenominator >= 1;
        return isTuplet ? written * beat.TupletDenominator / beat.TupletNumerator : written;
    }

    /// <summary>Takes the marks off every beat of the bars, so finishing gives them from the lists alone. The bars the command does not change are finished here.</summary>
    private void TakeOffBeats()
    {
        // A bar the command added is gone again after its Undo.
        var masterBars = saved.Select(list => list.Bar).Where(masterBar => masterBar.Score.MasterBars.Contains(masterBar)).ToList();
        var bars = masterBars.SelectMany(masterBar => masterBar.Score.Tracks.SelectMany(track => track.Staves)
            .Select(staff => staff.Bars[(int)masterBar.Index])).ToList();
        foreach (var beat in bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats))
        {
            beat.Fermata = null;
        }

        BarRules.Finish(bars.Where(bar => !changedBars.Contains(bar)));
    }
}

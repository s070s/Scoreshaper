using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Maps;

/// <summary>A place in the song as it is written: the bar from 0 and the ticks inside the bar (a quarter note is 960).</summary>
public readonly record struct MapPlace(int Bar, int Tick) : IComparable<MapPlace>
{
    public int CompareTo(MapPlace other) => Bar != other.Bar ? Bar.CompareTo(other.Bar) : Tick.CompareTo(other.Tick);

    public static bool operator <(MapPlace left, MapPlace right) => left.CompareTo(right) < 0;

    public static bool operator >(MapPlace left, MapPlace right) => left.CompareTo(right) > 0;

    public static bool operator <=(MapPlace left, MapPlace right) => left.CompareTo(right) <= 0;

    public static bool operator >=(MapPlace left, MapPlace right) => left.CompareTo(right) >= 0;
}

/// <summary>
/// Turns places into song ticks and back. Every bar counts with its real length, so a pickup bar is as long as its music. The song is taken as it is
/// written, without repeats.
/// </summary>
public sealed class MapRuler
{
    internal const int TicksPerWhole = 3840;

    private readonly long[] barStarts;
    private readonly int[] beatTicks;

    public MapRuler(Score score)
    {
        barStarts = new long[score.MasterBars.Count + 1];
        beatTicks = new int[score.MasterBars.Count];
        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            barStarts[bar + 1] = barStarts[bar] + (long)Math.Round(BarRules.LengthOf(score.MasterBars[bar]));
            beatTicks[bar] = TicksPerWhole / (int)score.MasterBars[bar].TimeSignatureDenominator;
        }
    }

    public int BarCount => beatTicks.Length;

    /// <summary>The ticks of the whole song.</summary>
    public long SongTicks => barStarts[^1];

    public int BarTicks(int bar) => (int)(barStarts[bar + 1] - barStarts[bar]);

    /// <summary>The ticks of one beat of the bar's time signature: 960 in 3/4, 480 in 7/8.</summary>
    public int BeatTicks(int bar) => beatTicks[bar];

    /// <summary>True when the place lies inside a bar of the song.</summary>
    public bool Holds(MapPlace place) => place.Bar >= 0 && place.Bar < BarCount && place.Tick >= 0 && place.Tick < BarTicks(place.Bar);

    /// <summary>The ticks from the start of the song to the place.</summary>
    public long SongTick(MapPlace place) => barStarts[Math.Clamp(place.Bar, 0, BarCount)] + place.Tick;

    /// <summary>The ticks from the first place to the second; negative when the second one comes earlier.</summary>
    public long Distance(MapPlace from, MapPlace to) => SongTick(to) - SongTick(from);

    /// <summary>The place at a song tick. A tick before the song gives its start; the end of the song and every tick after it give the last tick.</summary>
    public MapPlace PlaceAt(long songTick)
    {
        if (SongTicks == 0)
        {
            return default;
        }

        long inside = Math.Clamp(songTick, 0, SongTicks - 1);
        int found = Array.BinarySearch(barStarts, inside);
        int bar = found >= 0 ? found : ~found - 1;
        // Bars without any length start at the same tick: the last one of them holds it.
        while (BarTicks(bar) == 0)
        {
            bar++;
        }

        return new MapPlace(bar, (int)(inside - barStarts[bar]));
    }

    /// <summary>The next beat of the time signature after the place, or null when the song ends first. The beats of a pickup bar are the last ones of its measure.</summary>
    public MapPlace? NextBeat(MapPlace place)
    {
        int beat = beatTicks[place.Bar];
        int first = BarTicks(place.Bar) % beat;
        int next = place.Tick < first ? first : first + ((((place.Tick - first) / beat) + 1) * beat);
        if (next < BarTicks(place.Bar))
        {
            return new MapPlace(place.Bar, next);
        }

        return place.Bar + 1 < BarCount ? new MapPlace(place.Bar + 1, 0) : null;
    }
}

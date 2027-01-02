using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Analyzer;

/// <param name="AsPlayed">Repeats, endings and jumps are played out; else every written bar counts once.</param>
public sealed record NoteTableOptions(bool AsPlayed = false);

/// <summary>One bar in the order of a table: the bar as written (from 0), its length and how long it sounds.</summary>
public readonly record struct TableBar(int Bar, int Ticks, double Seconds);

/// <summary>What a table knows beside its notes: the bars in their order, and the names its numbers stand for.</summary>
public sealed record NoteTableSong(IReadOnlyList<TableBar> Bars, IReadOnlyList<string> TrackNames, IReadOnlyList<string> SectionNames)
{
    public static NoteTableSong Empty { get; } = new([], [], []);
}

/// <summary>
/// All sounding notes of a song, one row for each, sorted by track, start and pitch. It is made of plain numbers and keeps nothing of the song it was read
/// from, so it can be stored and used on any thread. Everything the Analyzer shows is counted from it.
/// </summary>
public sealed class NoteTable
{
    /// <summary>The note has no such value: a drum hit has no pitch.</summary>
    public const int None = int.MinValue;

    /// <summary>The chord kinds the column <see cref="NoteProperty.ChordKind"/> counts in. New kinds go to the end, because tables are stored.</summary>
    public static IReadOnlyList<ChordQuality> ChordKinds { get; } = [ChordQualities.Power, .. ChordQualities.All];

    private const int MeterBase = 1000;

    private static readonly int PropertyCount = Enum.GetValues<NoteProperty>().Length;

    private readonly int[][] columns;

    internal NoteTable(int[][] columns, NoteTableSong song)
    {
        if (columns.Length != PropertyCount || columns.Any(column => column.Length != columns[0].Length))
        {
            throw new ArgumentException("Every property needs a column, and all columns need the same number of rows.", nameof(columns));
        }

        this.columns = columns;
        Song = song;
    }

    public int RowCount => columns[0].Length;

    public NoteTableSong Song { get; }

    public int Value(NoteProperty property, int row) => columns[(int)property][row];

    /// <summary>The value of every row, for a pass over the whole table.</summary>
    public ReadOnlySpan<int> Column(NoteProperty property) => columns[(int)property];

    public static NoteTable Read(Score score, NoteTableOptions? options = null) => NoteTableReader.Read(score, options ?? new NoteTableOptions());

    /// <summary>A time signature as one number: 7/8 is 7008.</summary>
    public static int MeterValue(int beats, int unit) => (beats * MeterBase) + unit;

    public static (int Beats, int Unit) MeterOf(int meterValue) => (meterValue / MeterBase, meterValue % MeterBase);

    /// <summary>The same notes with the scale steps, chords and sections of this map; the other columns are shared.</summary>
    public NoteTable WithMap(SongMap map)
    {
        var changed = (int[][])columns.Clone();
        foreach (var property in MapProperties)
        {
            changed[(int)property] = new int[RowCount];
        }

        var scales = new MapSteps<ScaleChoice>([.. map.Scales.Select(scale => (scale.Place, scale.Choice))]);
        var chords = new MapSteps<ChordSpec>([.. map.Chords.Select(chord => (chord.Place, chord.Chord))]);
        var sections = new MapSteps<int>([.. map.Sections.Select((section, index) => (new MapPlace(section.Bar, 0), index))]);
        for (int row = 0; row < RowCount; row++)
        {
            int bar = Value(NoteProperty.Bar, row);
            // A grace note before the first beat of a bar belongs to it.
            int tick = Math.Max(0, Value(NoteProperty.PlaceInBar, row) - PickupShift(MeterOf(Value(NoteProperty.Meter, row)), map.Ruler.BarTicks(bar)));
            var place = new MapPlace(bar, tick);
            int pitch = Value(NoteProperty.Pitch, row);
            bool isDrum = Value(NoteProperty.DrumPiece, row) != None;
            bool hasChord = chords.TryAt(place, out var chord) && !isDrum;
            changed[(int)NoteProperty.ScaleStep][row] = pitch != None && scales.TryAt(place, out var scale) ? StepIn(scale, pitch) : None;
            changed[(int)NoteProperty.ChordRoot][row] = hasChord ? chord!.Root : None;
            changed[(int)NoteProperty.ChordKind][row] = hasChord ? KindOf(chord!.Quality) : None;
            changed[(int)NoteProperty.Section][row] = sections.TryAt(place, out int section) ? section : None;
        }

        return new NoteTable(changed, Song with { SectionNames = [.. map.Sections.Select(section => section.Name)] });
    }

    private static readonly NoteProperty[] MapProperties = [NoteProperty.ScaleStep, NoteProperty.ChordRoot, NoteProperty.ChordKind, NoteProperty.Section];

    /// <summary>How far into its measure a bar starts: a pickup bar of one beat in 4/4 starts after three beats.</summary>
    internal static int PickupShift((int Beats, int Unit) meter, int barTicks) => Math.Max(0, (meter.Beats * MapRuler.TicksPerWhole / meter.Unit) - barTicks);

    private static int KindOf(ChordQuality quality) => Enumerable.Range(0, ChordKinds.Count).First(kind => ChordKinds[kind].Name == quality.Name);

    private static int StepIn(ScaleChoice scale, int pitch)
    {
        int interval = KeyNames.Modulo(pitch - scale.Root, MusicLimits.SemitonesPerOctave);
        for (int step = 0; step < scale.Scale.Intervals.Count; step++)
        {
            if (scale.Scale.Intervals[step] == interval)
            {
                return step + 1;
            }
        }

        return 0;
    }

    /// <summary>The entries of one map in the order of the song, asked place by place.</summary>
    private sealed class MapSteps<T>((MapPlace Place, T Value)[] entries)
    {
        private readonly MapPlace[] places = [.. entries.Select(entry => entry.Place)];

        /// <summary>The entry that holds at the place; false before the first one.</summary>
        public bool TryAt(MapPlace place, out T? value)
        {
            int found = Array.BinarySearch(places, place);
            int index = found >= 0 ? found : ~found - 1;
            value = index >= 0 ? entries[index].Value : default;
            return index >= 0;
        }
    }
}

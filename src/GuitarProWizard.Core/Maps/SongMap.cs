using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>
/// What a song says about itself from its start to its end: tempo, time signature, sections, scales and chords, each list in the order of the song. It is
/// one map for the whole song, read from the song and never kept apart from it: the song itself holds everything.
/// </summary>
public sealed class SongMap
{
    private readonly TempoCurve tempoCurve;
    private readonly int[] signatures;

    private SongMap(Score score)
    {
        Ruler = new MapRuler(score);
        tempoCurve = new TempoCurve(score);
        Tempos = ReadTempos(score, Ruler);
        Meters = ReadMeters(score);
        Sections = [.. score.MasterBars.Select(bar => new MapSection((int)bar.Index, SectionMarker.TitleOf(bar.Section))).Where(section => section.Name.Length > 0)];
        Scales = [.. MapAnchor.Read(score, Ruler, MapScaleText.Parse).DistinctBy(mark => mark.Place).Select(mark => new MapScale(mark.Place, mark.Value))];
        Chords = [.. MapChordNames.Read(score, Ruler).DistinctBy(mark => mark.Place).Select(mark => new MapChord(mark.Place, mark.Chord, mark.Name))];
        signatures = [.. score.MasterBars.Select(bar => (int)bar.KeySignature)];
    }

    public MapRuler Ruler { get; }

    public IReadOnlyList<MapTempo> Tempos { get; }

    public IReadOnlyList<MapMeter> Meters { get; }

    public IReadOnlyList<MapSection> Sections { get; }

    public IReadOnlyList<MapScale> Scales { get; }

    /// <summary>The chord names printed above the notes, where they are chords.</summary>
    public IReadOnlyList<MapChord> Chords { get; }

    public static SongMap Read(Score score) => new(score);

    /// <summary>The tempo at the place, in beats per minute; on a slope the one reached there.</summary>
    public double TempoAt(MapPlace place) => tempoCurve.At(Ruler.SongTick(place));

    /// <summary>The time signature of the bar.</summary>
    public MapMeter MeterAt(int bar) => Meters.Last(meter => meter.Bar <= Math.Max(0, bar));

    /// <summary>The section the bar belongs to, or null before the first one.</summary>
    public MapSection? SectionAt(int bar) => Sections.LastOrDefault(section => section.Bar <= bar);

    /// <summary>The scale at the place, or null before the first one.</summary>
    public MapScale? ScaleAt(MapPlace place) => Scales.LastOrDefault(scale => scale.Place <= place);

    /// <summary>The chord at the place, or null before the first one.</summary>
    public MapChord? ChordAt(MapPlace place) => Chords.LastOrDefault(chord => chord.Place <= place);

    /// <summary>Whether the black keys have flat names at the place: as the scale there spells them, or without a scale as the bar's key signature does.</summary>
    public bool UsesFlatsAt(MapPlace place) => ScaleAt(place) is { } scale ? MapKeySignature.UseFlats(scale.Choice) : signatures[place.Bar] < 0;

    /// <summary>The name of a pitch at the place, without its octave: "Bb" in F major, "A#" in B major.</summary>
    public string NoteNameAt(MapPlace place, int pitch) => KeyNames.PitchClassName(pitch, UsesFlatsAt(place));

    private static List<MapTempo> ReadTempos(Score score, MapRuler ruler)
    {
        // Of several marks at one place the last one counts, as it does when the song plays.
        var found = new SortedDictionary<MapPlace, MapTempo> { [default] = new(default, score.Tempo, IsSlope: false) };
        foreach (var masterBar in score.MasterBars)
        {
            int bar = (int)masterBar.Index;
            foreach (var mark in masterBar.TempoAutomations.Where(mark => mark.Value > 0).OrderBy(mark => mark.RatioPosition))
            {
                // A mark at the very end of a bar counts from the start of the next one.
                long tick = ruler.SongTick(new MapPlace(bar, 0)) + (long)Math.Round(mark.RatioPosition * ruler.BarTicks(bar));
                var place = ruler.PlaceAt(tick);
                found[place] = new MapTempo(place, mark.Value, mark.IsLinear);
            }
        }

        return [.. found.Values];
    }

    private static List<MapMeter> ReadMeters(Score score)
    {
        var meters = new List<MapMeter>();
        foreach (var masterBar in score.MasterBars)
        {
            var meter = new MapMeter((int)masterBar.Index, (int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator);
            bool isChange = meters.Count == 0 || (meters[^1].Beats, meters[^1].Unit) != (meter.Beats, meter.Unit);
            if (isChange)
            {
                meters.Add(meter);
            }
        }

        return meters;
    }
}

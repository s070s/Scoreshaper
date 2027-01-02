using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>
/// What a tool uses at a place of the song: the scale, the chord, the tempo, the time signature and the section of the song map where that map is ticked and says
/// something there, else the tool's own. The map is the one of the song before the tool writes.
/// </summary>
public sealed class HarmonySource(SongMap map, MapKinds followed, Func<MapPlace, ScaleChoice> ownScale, Func<MapPlace, ChordSpec?>? ownChord = null)
{
    /// <summary>The source of a tool with these settings; <paramref name="ownScale"/> is the scale its own settings name.</summary>
    public static HarmonySource Of(EditorScreen screen, ToolValues values, ScaleChoice ownScale, Func<MapPlace, ChordSpec?>? ownChord = null) =>
        new(SongMapCache.Of(screen.History, screen.Score), FollowMaps.Read(values), _ => ownScale, ownChord);

    public (ScaleChoice Scale, ChordSpec? Chord) At(MapPlace place) =>
        (MapScaleAt(place)?.Choice ?? ownScale(place), MapChordAt(place)?.Chord ?? ownChord?.Invoke(place));

    /// <summary>The scale of the map that is followed at the place; null when the tool's own counts there.</summary>
    public MapScale? MapScaleAt(MapPlace place) => followed.HasFlag(MapKinds.Scale) ? map.ScaleAt(place) : null;

    /// <summary>The chord of the map that is followed at the place; null when the tool's own counts there.</summary>
    public MapChord? MapChordAt(MapPlace place) => followed.HasFlag(MapKinds.Chords) ? map.ChordAt(place) : null;

    public double TempoAt(MapPlace place, double ownTempo) => followed.HasFlag(MapKinds.Tempo) ? map.TempoAt(place) : ownTempo;

    public MapMeter MeterAt(int bar, MapMeter ownMeter) => followed.HasFlag(MapKinds.TimeSignature) ? map.MeterAt(bar) : ownMeter;

    public MapSection? SectionAt(int bar) => followed.HasFlag(MapKinds.Sections) ? map.SectionAt(bar) : null;

    /// <summary>The place so many ticks after another one, over the bar lines; the last tick of the song when it ends first.</summary>
    public MapPlace PlaceAfter(MapPlace place, int ticks) => map.Ruler.PlaceAt(map.Ruler.SongTick(place) + ticks);

    /// <summary>The chords used from <paramref name="firstBar"/> on over <paramref name="barCount"/> bars: the one each bar starts with and every change of the map inside it.</summary>
    public IReadOnlyList<ChordSpec?> ChordsIn(int firstBar, int barCount)
    {
        var changes = followed.HasFlag(MapKinds.Chords) ? map.Chords.Select(chord => chord.Place).Where(place => place.Tick > 0) : [];
        return [.. Enumerable.Range(firstBar, barCount)
            .SelectMany(bar => changes.Where(place => place.Bar == bar).Prepend(new MapPlace(bar, 0)))
            .Select(place => At(place).Chord)];
    }

    /// <summary>The scale of each note, for the commands that change pitches by a scale.</summary>
    public NoteScales Scales => new(note => At(PlaceOf(SkipRules.FirstOfTie(note).Beat)).Scale);

    /// <summary>Where the beat starts.</summary>
    public static MapPlace PlaceOf(Beat beat) => new((int)beat.Voice.Bar.Index, MapChordNames.StartOf(beat));
}

/// <summary>The scale of a note: one scale for every note, or the one at the place where the note starts. A held note has one scale for all its parts.</summary>
public sealed class NoteScales(Func<Note, ScaleChoice> scaleOf)
{
    public ScaleChoice Of(Note note) => scaleOf(note);

    public static NoteScales FromScaleChoice(ScaleChoice scale) => new(_ => scale);

    public static implicit operator NoteScales(ScaleChoice scale) => FromScaleChoice(scale);
}

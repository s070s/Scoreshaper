using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Maps;

/// <summary>The beat that carries an entry of the map, and the beat number its text must name when the entry does not start with that beat.</summary>
internal readonly record struct MapAnchorPlace(Beat Beat, double? BeatNumber);

/// <summary>An entry of the map that is kept as a text above a beat: the beat, the part of its text, the place it stands for and what it says.</summary>
internal sealed record MapMark<T>(Beat Beat, string Part, MapPlace Place, T Value);

/// <summary>
/// Entries of the map that have no place of their own in a song file are kept as texts above a beat. The first beat of any track that starts at the place
/// carries the text. Where none starts, the beat that sounds there does, and the text names the beat number. A text that is on the beat already stays: the
/// parts are joined with " | ".
/// </summary>
internal static class MapAnchor
{
    private const string Separator = " | ";

    /// <summary>
    /// Null when the bar has nothing but empty space: a Guitar Pro file keeps no text there. With <paramref name="isWanted"/> only the beats it says yes to count.
    /// </summary>
    public static MapAnchorPlace? Find(Score score, MapRuler ruler, MapPlace place, Func<Beat, bool>? isWanted = null)
    {
        var beats = BeatsOfBar(score, place.Bar).Where(beat => CanCarry(beat) && isWanted?.Invoke(beat) != false).Select(beat => (Beat: beat, Tick: TickOf(beat))).ToList();
        if (beats.Count == 0)
        {
            return null;
        }

        var starting = beats.FirstOrDefault(beat => beat.Tick == place.Tick).Beat;
        if (starting is not null)
        {
            return new MapAnchorPlace(starting, null);
        }

        // The beat that sounds there, of the first track that has one; a bar that is silent at its start has only later ones.
        var sounding = beats.Where(beat => beat.Tick < place.Tick).ToList();
        var carrier = sounding.Count == 0 ? beats[0].Beat : sounding.Where(beat => beat.Beat.Voice == sounding[0].Beat.Voice).MaxBy(beat => beat.Tick).Beat;
        return new MapAnchorPlace(carrier, 1 + ((double)place.Tick / ruler.BeatTicks(place.Bar)));
    }

    /// <summary>The entries <paramref name="read"/> finds in the texts of the beats, in the order of the song; of several at one place those of the first track come first.</summary>
    public static List<MapMark<T>> Read<T>(Score score, MapRuler ruler, Func<string, (T Value, double? Beat)?> read) =>
        [.. score.Tracks.SelectMany(track => ReadTrack(track, ruler, read)).OrderBy(mark => mark.Place)];

    /// <summary>The same for the texts of one track.</summary>
    public static IEnumerable<MapMark<T>> ReadTrack<T>(Track track, MapRuler ruler, Func<string, (T Value, double? Beat)?> read)
    {
        var beats = track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        foreach (var beat in beats.Where(beat => !string.IsNullOrEmpty(beat.Text)))
        {
            foreach (string part in PartsOf(beat.Text))
            {
                if (read(part) is { } entry)
                {
                    yield return new MapMark<T>(beat, part, PlaceOf(beat, entry.Beat, ruler), entry.Value);
                }
            }
        }
    }

    /// <summary>The text with one more part behind what is there.</summary>
    public static string Added(string? text, string part) => string.IsNullOrEmpty(text) ? part : text + Separator + part;

    /// <summary>The text without the part; null when nothing is left.</summary>
    public static string? Without(string? text, string part)
    {
        var parts = PartsOf(text).ToList();
        parts.Remove(part);
        return parts.Count == 0 ? null : string.Join(Separator, parts);
    }

    /// <summary>The texts that were joined into the text of one beat.</summary>
    public static string[] PartsOf(string? text) => (text ?? "").Split(Separator);

    /// <summary>A beat number past the end of the bar (the time signature was changed later) gives the last tick of the bar.</summary>
    private static MapPlace PlaceOf(Beat beat, double? beatNumber, MapRuler ruler)
    {
        int bar = (int)beat.Voice.Bar.Index;
        int tick = beatNumber is { } number ? (int)Math.Round((number - 1) * ruler.BeatTicks(bar)) : TickOf(beat);
        return new MapPlace(bar, Math.Clamp(tick, 0, Math.Max(0, ruler.BarTicks(bar) - 1)));
    }

    private static int TickOf(Beat beat) => (int)Math.Round(TupletTime.StartInBar(beat));

    /// <summary>A grace note has no time of its own, and the writer drops the text of empty space.</summary>
    private static bool CanCarry(Beat beat) => !beat.IsEmpty && beat.GraceType == GraceType.None;

    /// <summary>The beats of the bar in every track, the first track first.</summary>
    public static IEnumerable<Beat> BeatsOfBar(Score score, int bar) =>
        score.Tracks.SelectMany(track => track.Staves).Where(staff => bar < staff.Bars.Count)
            .SelectMany(staff => staff.Bars[bar].Voices).SelectMany(voice => voice.Beats);
}

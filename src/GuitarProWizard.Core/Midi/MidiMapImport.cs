using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// The markers of a MIDI file become the song's sections, and the scale and chord texts ScoreShaper wrote (<see cref="MidiMapTexts"/>) its scales and chords.
/// Texts of other programs are no part of the song.
/// </summary>
internal static class MidiMapImport
{
    private const string MarkersBetween = " / ";

    /// <summary>Run it last: the key signature of each scale takes the place of the one the file names.</summary>
    public static void Add(Score score, MidiSong song, List<string> warnings)
    {
        var ruler = new MapRuler(score);
        AddSections(score, song, ruler, warnings);
        AddChords(score, song, ruler);
        AddScales(score, song, ruler);
    }

    /// <summary>A marker inside a bar goes to the start of the nearest bar.</summary>
    private static void AddSections(Score score, MidiSong song, MapRuler ruler, List<string> warnings)
    {
        var late = song.Markers.Where(marker => SongTickOf(marker, song) >= ruler.SongTicks).Select(marker => marker.Text).Distinct().ToList();
        foreach (var bar in song.Markers.Where(marker => SongTickOf(marker, song) < ruler.SongTicks).GroupBy(marker => NearestBar(SongTickOf(marker, song), ruler)))
        {
            string title = string.Join(MarkersBetween, bar.Select(marker => marker.Text).Distinct());
            score.MasterBars[bar.Key].Section = MusicXmlSectionNameFixer.SectionOf(title[..Math.Min(title.Length, SectionMarker.MostNameCharacters)]);
        }

        if (late.Count > 0)
        {
            warnings.Add($"Left out, because nothing plays any more at their place: {(late.Count == 1 ? "marker" : "markers")} {string.Join(", ", late)}.");
        }
    }

    private static int NearestBar(long songTick, MapRuler ruler)
    {
        var place = ruler.PlaceAt(songTick);
        bool isNextNearer = place.Tick * 2 > ruler.BarTicks(place.Bar) && place.Bar + 1 < ruler.BarCount;
        return isNextNearer ? place.Bar + 1 : place.Bar;
    }

    private static void AddChords(Score score, MidiSong song, MapRuler ruler)
    {
        var edit = new MapChordEdit(score, ruler, []);
        foreach (var (place, name) in EntriesOf(song, ruler, MidiMapTexts.ChordStart).Where(entry => BarChords.Parse(entry.Text) is not null))
        {
            edit.Put(place, name);
        }
    }

    private static void AddScales(Score score, MidiSong song, MapRuler ruler)
    {
        var scales = EntriesOf(song, ruler, MidiMapTexts.ScaleStart).Select(entry => (entry.Place, Scale: MapScaleText.Parse(entry.Text)))
            .Where(entry => entry.Scale is not null).ToList();
        if (scales.Count == 0)
        {
            return;
        }

        var edit = new MapTextEdit(score);
        foreach (var (place, scale) in scales)
        {
            edit.Put(ruler, place, beat => MapScaleText.Format(scale!.Value.Choice, beat));
        }

        new MapScaleKeys(score).Write([.. scales.Select(entry => entry.Place.Bar).Distinct()]);
    }

    /// <summary>The texts that start with these words, without them, one for each place.</summary>
    private static List<(MapPlace Place, string Text)> EntriesOf(MidiSong song, MapRuler ruler, string start)
    {
        var entries = song.Texts.Where(text => text.Text.StartsWith(start, StringComparison.Ordinal) && SongTickOf(text, song) < ruler.SongTicks)
            .Select(text => (Place: ruler.PlaceAt(SongTickOf(text, song)), Text: text.Text[start.Length..].Trim()));
        return [.. entries.DistinctBy(entry => entry.Place)];
    }

    private static long SongTickOf(MidiText text, MidiSong song) =>
        (long)Math.Round(text.Tick * (double)Building.BeatChunker.TicksPerQuarter / song.TicksPerQuarter);
}

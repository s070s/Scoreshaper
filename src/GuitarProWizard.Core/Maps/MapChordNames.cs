using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>A chord name of the song: the beat that shows it, its place and what it says. <paramref name="TextPart"/> is the part of the beat's text when it is kept as a text, null for a printed chord name.</summary>
internal sealed record ChordMark(Beat Beat, MapPlace Place, ChordSpec Chord, string Name, string? TextPart);

/// <summary>
/// The chord names of the song are the map's chords. A chord that no beat starts on is kept as a text that names its beat: "Am (beat 3)". A name that is no
/// chord stays printed and is no entry of the map; a Roman numeral is read in the key of its bar.
/// </summary>
internal static class MapChordNames
{
    /// <summary>The chords in the order of the song; of several at one place those of the first track come first.</summary>
    public static List<ChordMark> Read(Score score, MapRuler ruler)
    {
        var printed = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Where(beat => NameOn(beat).Length > 0)
            .Select(beat => (Beat: beat, Name: NameOn(beat)));
        var scales = new SongScales(score);
        var marks = new List<ChordMark>();
        foreach (var (beat, name) in printed)
        {
            int bar = (int)beat.Voice.Bar.Index;
            if (BarChords.ParseIn(name, scales.At(bar)) is { } chord)
            {
                marks.Add(new ChordMark(beat, new MapPlace(bar, StartOf(beat)), chord, name, null));
            }
        }

        marks.AddRange(MapAnchor.Read(score, ruler, ReadText).Select(text => new ChordMark(text.Beat, text.Place, text.Value.Chord, text.Value.Name, text.Part)));
        return [.. marks.OrderBy(mark => mark.Place)];
    }

    /// <summary>The name printed above the beat, "" for none.</summary>
    public static string NameOn(Beat beat)
    {
        var chords = beat.Voice.Bar.Staff.Chords;
        bool hasChord = !string.IsNullOrEmpty(beat.ChordId) && chords?.Has(beat.ChordId) == true;
        return hasChord ? (chords!.Get(beat.ChordId!)?.Name ?? "").Trim() : "";
    }

    /// <summary>The beats of other staves and voices that start with this beat and show the same chord name.</summary>
    public static IEnumerable<Beat> SameNameBeside(Beat beat)
    {
        string name = NameOn(beat);
        var bar = beat.Voice.Bar;
        int start = StartOf(beat);
        return name.Length == 0
            ? []
            : bar.Staff.Track.Score.Tracks.SelectMany(track => track.Staves).Where(staff => bar.Index < staff.Bars.Count)
                .SelectMany(staff => staff.Bars[(int)bar.Index].Voices).SelectMany(voice => voice.Beats)
                .Where(other => other != beat && NameOn(other) == name && StartOf(other) == start);
    }

    /// <summary>The names of the chords that are kept as texts in this bar, in the order of the song.</summary>
    public static IEnumerable<string> TextsInBar(Score score, int bar) =>
        MapAnchor.BeatsOfBar(score, bar).SelectMany(beat => MapAnchor.PartsOf(beat.Text)).Select(ReadText).OfType<((ChordSpec Chord, string Name) Value, double? Beat)>()
            .OrderBy(entry => entry.Beat).Select(entry => entry.Value.Name);

    public static bool IsChordText(string text) => ReadText(text) is not null;

    public static string TextOf(string name, double beat) => name + MapBeatText.Format(beat);

    /// <summary>A chord name alone is the person's own text; only one with its beat was written for the map.</summary>
    private static ((ChordSpec Chord, string Name) Value, double? Beat)? ReadText(string text)
    {
        var (name, beat) = MapBeatText.Split(text);
        return beat is not null && BarChords.Parse(name) is { } chord ? ((chord, name), beat) : null;
    }

    internal static int StartOf(Beat beat) => (int)Math.Round(TupletTime.StartInBar(beat));
}

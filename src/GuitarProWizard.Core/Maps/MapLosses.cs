using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Maps;

/// <summary>What of the song map, and beside it, a MIDI or MusicXML file cannot hold. Both keep the sections, the scales and every name that is a chord.</summary>
internal static class MapLosses
{
    /// <summary>The marks from which the tempo changes gradually: a file holds the tempos on the way, not the mark.</summary>
    public static int GradualTempos(Score score) => score.MasterBars.Sum(bar => bar.TempoAutomations.Count(mark => mark.IsLinear));

    /// <summary>The printed names no chord can be read from.</summary>
    public static int NamesThatAreNoChord(Score score)
    {
        var chords = MapChordNames.Read(score, new MapRuler(score)).Where(mark => mark.TextPart is null).Select(mark => mark.Beat).ToHashSet();
        return Building.ScoreFacts.AllBeats(score).Count(beat => MapChordNames.NameOn(beat).Length > 0 && !chords.Contains(beat));
    }

    /// <summary>Whether the beat has a text of the musician: one that is no entry of the map.</summary>
    public static bool HasOwnText(Beat beat) =>
        MapAnchor.PartsOf(beat.Text).Any(part => !string.IsNullOrWhiteSpace(part) && MapScaleText.Parse(part) is null && !MapChordNames.IsChordText(part));
}

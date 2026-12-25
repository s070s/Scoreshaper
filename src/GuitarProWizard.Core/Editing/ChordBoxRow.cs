using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The row of chord boxes alphaTab draws above the first line of music.</summary>
public static class ChordBoxRow
{
    /// <summary>True when alphaTab draws the row for these tracks (the same questions it asks itself).</summary>
    public static bool IsDrawn(Score score, IReadOnlyList<Track> tracks)
    {
        var style = score.Stylesheet;
        if (!style.GlobalDisplayChordDiagramsOnTop)
        {
            return false;
        }

        var shown = tracks.Where(track => style.PerTrackChordDiagramsOnTop?.Has(track.Index) != true || style.PerTrackChordDiagramsOnTop.Get(track.Index) == true);
        return shown.SelectMany(track => track.Staves).Any(staff => staff.Chords?.Values().Any(chord => chord.ShowDiagram) == true);
    }

    /// <summary>
    /// Hides the boxes a sheet leaves out (a chord no beat plays, a box with no fret), for a drawing only; returns them for <see cref="Restore"/>.
    /// </summary>
    public static List<Chord> HideUnprinted(IReadOnlyList<Track> tracks)
    {
        var hidden = new List<Chord>();
        foreach (var staff in tracks.SelectMany(track => track.Staves).Where(staff => staff.Chords?.Values().Any(chord => chord.ShowDiagram) == true))
        {
            var used = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
                .Select(beat => beat.ChordId).OfType<string>().ToHashSet();
            foreach (string chordId in staff.Chords!.Keys().ToList())
            {
                var chord = staff.Chords.Get(chordId)!;
                if (chord.ShowDiagram && (!used.Contains(chordId) || !chord.Strings.Any(fret => fret >= 0)))
                {
                    chord.ShowDiagram = false;
                    hidden.Add(chord);
                }
            }
        }

        return hidden;
    }

    public static void Restore(List<Chord> hidden) => hidden.ForEach(chord => chord.ShowDiagram = true);
}

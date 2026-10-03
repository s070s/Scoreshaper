using AlphaTab.Importer;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests;

/// <summary>Shared helpers that build small songs from alphaTex text for tests.</summary>
public static class TestSongs
{
    /// <summary>
    /// Parses alphaTex, e.g. "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | r r r r |".
    /// Note syntax: fret.string (string 6 = low E); "r" = rest; ":4" = quarter notes; "|" ends a bar.
    /// </summary>
    public static Score FromAlphaTex(string alphaTex)
    {
        var importer = new AlphaTexImporter();
        importer.InitFromString(alphaTex, ScoreReader.CreateAlphaTabSettings());
        return importer.ReadScore();
    }

    /// <summary>One-track song where each bar is four quarter notes of the given fret on string 6 (or rests for -1).</summary>
    public static Score FromBarFrets(params int[] fretPerBar)
    {
        var bars = fretPerBar.Select(fret => fret < 0 ? "r r r r" : $"{fret}.6 {fret}.6 {fret}.6 {fret}.6");
        return FromAlphaTex("\\title \"Test\" . :4 " + string.Join(" | ", bars) + " |");
    }

    public static byte[] ToGuitarProBytes(Score score) => AlphaTabBytes.ExportGuitarPro(score);
}

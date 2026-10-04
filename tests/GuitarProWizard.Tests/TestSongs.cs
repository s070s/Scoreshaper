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
    public static Score FromAlphaTex(string alphaTex) => ScoreReader.ImportAlphaTex(alphaTex);

    /// <summary>One-track song where each bar is four quarter notes of the given fret on string 6 (or rests for -1).</summary>
    public static Score FromBarFrets(params int[] fretPerBar)
    {
        var bars = fretPerBar.Select(fret => fret < 0 ? "r r r r" : $"{fret}.6 {fret}.6 {fret}.6 {fret}.6");
        return FromAlphaTex("\\title \"Test\" . :4 " + string.Join(" | ", bars) + " |");
    }

    public static byte[] ToGuitarProBytes(Score score) => AlphaTabBytes.ExportGuitarPro(score);

    /// <summary>Exports to Guitar Pro 7 and loads again, proving the changed score is still valid.</summary>
    public static Score RoundTrip(Score score) => ScoreReader.Load(ToGuitarProBytes(score));
}

/// <summary>A new empty folder in the system's temporary folder, deleted with everything in it at the end of a test.</summary>
public sealed class TempFolder : IDisposable
{
    public TempFolder(string name)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gpw-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, true);
        }
    }
}

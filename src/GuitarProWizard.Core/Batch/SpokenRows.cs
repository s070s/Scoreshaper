namespace GuitarProWizard.Core.Batch;

/// <summary>What a screen reader is told about a row of the results table.</summary>
public static class SpokenRows
{
    private const string KeyArrow = " → ";

    /// <summary>", key C/Am, level 7" for a song row; each only when it is known.</summary>
    public static string KeyAndLevel(string key, string level)
    {
        string keyWords = key.Length > 0 ? $", {KeyWords(key)}" : "";
        string levelWords = level.Length > 0 ? $", level {level}" : "";
        return keyWords + levelWords;
    }

    /// <summary>"Song.gp, part 6, Breakdown, bars 37-44, Done"; a section or bars that are not there are left out.</summary>
    public static string Part(string playName, string section, string bars, string status)
    {
        string[] words = [playName, section, bars];
        return $"{string.Join(", ", words.Where(word => word.Length > 0))}, {status}";
    }

    // The column's text: "C/Am", "E/C#m → C/Am" after a move, every fitting key or "(key unclear)" when unclear.
    private static string KeyWords(string key)
    {
        int arrow = key.IndexOf(KeyArrow, StringComparison.Ordinal);
        if (arrow >= 0)
        {
            return $"key {key[..arrow]}, now {key[(arrow + KeyArrow.Length)..]}";
        }

        bool isUnclear = key.Contains('|', StringComparison.Ordinal) || key.Contains("unclear", StringComparison.Ordinal);
        return isUnclear ? "key unclear" : $"key {key}";
    }
}

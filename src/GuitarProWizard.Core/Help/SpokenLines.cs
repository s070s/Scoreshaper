namespace GuitarProWizard.Core.Help;

/// <summary>Lines that stand on the screen as a list, as one text a screen reader reads with a stop after each.</summary>
public static class SpokenLines
{
    public static string Join(IEnumerable<string> lines)
    {
        List<string> sentences = lines.Select(line => line.Trim().TrimEnd('.')).Where(line => line.Length > 0).ToList();
        return sentences.Count == 0 ? "" : string.Join(". ", sentences) + ".";
    }
}

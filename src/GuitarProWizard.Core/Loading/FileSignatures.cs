using System.Text;

namespace GuitarProWizard.Core.Loading;

/// <summary>Recognises files by their first bytes, whatever they are called.</summary>
public static class FileSignatures
{
    /// <summary>Guitar Pro 7/8 files are zip archives.</summary>
    public static bool IsZip(byte[] bytes) => StartsWith(bytes, "PK");

    /// <summary>Guitar Pro 6 (.gpx) packed container.</summary>
    public static bool IsPackedGpx(byte[] bytes) => StartsWith(bytes, "BCFZ");

    /// <summary>Standard MIDI File.</summary>
    public static bool IsMidi(byte[] bytes) => StartsWith(bytes, "MThd");

    public static bool StartsWith(byte[] bytes, string start)
    {
        byte[] startBytes = Encoding.UTF8.GetBytes(start);
        return bytes.Length >= startBytes.Length && bytes.AsSpan(0, startBytes.Length).SequenceEqual(startBytes);
    }
}

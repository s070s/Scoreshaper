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

    /// <summary>The length of the RIFF header (.rmi) that wraps a Standard MIDI File: "RIFF", size, "RMID", "data", size.</summary>
    public const int RiffMidiHeaderLength = 20;

    /// <summary>A Standard MIDI File inside a RIFF wrapper (.rmi).</summary>
    public static bool IsRiffMidi(byte[] bytes) =>
        bytes.Length >= RiffMidiHeaderLength && StartsWith(bytes, "RIFF") && bytes.AsSpan(8, 8).SequenceEqual("RMIDdata"u8);

    public static bool StartsWith(byte[] bytes, string start)
    {
        byte[] startBytes = Encoding.UTF8.GetBytes(start);
        return bytes.Length >= startBytes.Length && bytes.AsSpan(0, startBytes.Length).SequenceEqual(startBytes);
    }
}

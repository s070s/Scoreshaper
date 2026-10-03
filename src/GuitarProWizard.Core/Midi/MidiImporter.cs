using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Midi;

/// <summary>Reads MIDI files (.mid, .midi) as songs: MIDI → alphaTex → alphaTab song → Guitar Pro 7 bytes.</summary>
public static class MidiImporter
{
    private static readonly byte[] MidiSignature = "MThd"u8.ToArray();

    /// <summary>True when the bytes start like a Standard MIDI File, whatever the file is called.</summary>
    public static bool IsMidi(byte[] bytes) =>
        bytes.Length >= MidiSignature.Length && bytes.AsSpan(0, MidiSignature.Length).SequenceEqual(MidiSignature);

    /// <summary>
    /// Converts a MIDI file to Guitar Pro 7 bytes, so splitting, Patterns and writing work exactly as for Guitar Pro
    /// files. Anything that had to be changed or left out is added to warnings.
    /// </summary>
    public static byte[] ToGuitarProBytes(byte[] midiBytes, List<string> warnings) =>
        GuitarProWriter.ToBytes(ToScore(midiBytes, warnings));

    /// <summary>Converts a MIDI file to a finished alphaTab song. Anything changed or left out is added to warnings.</summary>
    public static Score ToScore(byte[] midiBytes, List<string> warnings)
    {
        var song = MidiFileReader.Read(midiBytes);
        string alphaTex = MidiToAlphaTex.Write(song, warnings);
        return ScoreReader.ImportAlphaTex(alphaTex);
    }
}

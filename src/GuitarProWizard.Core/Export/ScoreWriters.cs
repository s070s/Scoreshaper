using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

/// <summary>Guitar Pro 7 ".gp" bytes (opens in Guitar Pro 7 and 8).</summary>
public static class GuitarProWriter
{
    public const string Extension = ".gp";

    public static byte[] ToBytes(Score score) => AlphaTabBytes.ExportGuitarPro(score);
}

/// <summary>Standard MIDI File type 1 ".mid" bytes with all tracks of the score.</summary>
public static class MidiWriter
{
    public const string Extension = ".mid";

    public static byte[] ToBytes(Score score)
    {
        var midiFile = new MidiFile { Format = MidiFileFormat.MultiTrack };
        // SMF1 mode: MIDI 2.0 note-bend events cannot be stored in a standard MIDI file.
        var handler = new AlphaSynthMidiFileHandler(midiFile, true);
        var generator = new MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), handler);
        generator.Generate();
        return AlphaTabBytes.ToArray(midiFile.ToBinary());
    }
}

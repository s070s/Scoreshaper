using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB9-C04-B01: the MIDI file keeps the right time signature after a first ending in another one.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PlayedSignatureTests
{
    private const long Quarter = 960;
    private const string TwoBeats = " :4 1.6 1.6 ";
    private const string Endings =
        "\\tempo 120 . \\ro :4 1.6 1.6 1.6 1.6 | \\ae 1 \\ts 2 4 \\rc 2" + TwoBeats + "| \\ae 2" + TwoBeats + "|";

    private static byte[] MidiOf(string tex) => MidiWriter.ToBytes(TestSongs.FromAlphaTex(tex));

    private static List<string> Signatures(byte[] midi) => [.. MidiNotes.SongEvents(midi).Where(line => line.Contains(": time "))];

    [Fact]
    public void TheSecondEnding_GetsItsTimeSignature()
    {
        byte[] midi = MidiOf(Endings);

        Assert.Equal(["0: time 4/4", "3840: time 2/4", "5760: time 4/4", "9600: time 2/4"], Signatures(midi));
        Assert.Equal(4, new TempoClock(MidiFileReader.Read(midi)).BarBeatAtTick(10 * Quarter).Bar);
    }

    [Fact]
    public void AJoinedSecondPart_StartsBehindTheWholeSong()
    {
        byte[] second = MidiOf("\\tempo 120 . :4 3.6 3.6 3.6 3.6 |");

        byte[] joined = MidiJoiner.Join([MidiOf(Endings), second], 0);

        Assert.Equal(12 * Quarter, MidiNotes.Of(joined).Where(note => note.Pitch == 43).Min(note => note.Start));
    }

    [Fact]
    public void ARepeatWithoutEndings_GetsNoOtherSignature()
    {
        byte[] midi = MidiOf("\\tempo 120 . \\ro :4 1.6 1.6 1.6 1.6 | \\rc 2 1.6 1.6 1.6 1.6 |");

        Assert.Equal(["0: time 4/4"], Signatures(midi));
    }
}

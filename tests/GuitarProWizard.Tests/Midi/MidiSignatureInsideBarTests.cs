using System.Globalization;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

/// <summary>A time signature that changes inside a bar ends that bar there.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiSignatureInsideBarTests
{
    private const int Step = BarLayout.StepsPerQuarter;

    private static (long Tick, MidiEvent Event) Signature(long tick, int numerator) => (tick, new TimeSignatureEvent((byte)numerator, 4));

    private static List<string> Bars(byte[] midi, int quarters) =>
        [.. BarLayout.Build(MidiFileReader.Read(midi), quarters * Step, [])
            .Select(bar => string.Create(CultureInfo.InvariantCulture, $"{bar.Start / (double)Step}:{bar.Numerator}/{bar.Denominator}{(bar.GoesOn ? "+" : "")}"))];

    private static byte[] Song(int quarters, params (long Tick, MidiEvent Event)[] signatures) =>
        BytesOf(Chunk(signatures), Chunk(NoteEvents(0, quarters * Quarter, 45)));

    [Fact]
    public void ChangesInsideABar_EndItThere()
    {
        byte[] midi = Song(27, Signature(0, 4), Signature(17 * Quarter, 2), Signature(19 * Quarter, 4));

        Assert.Equal(["0:4/4", "4:4/4", "8:4/4", "12:4/4", "16:1/4", "17:2/4", "19:4/4", "23:4/4"], Bars(midi, 27));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void AChangeOnABarLine_OrFiveTicksBehindIt_AddsNoShortBar(int ticksBehind)
    {
        byte[] midi = Song(22, Signature(0, 4), Signature((16 * Quarter) + ticksBehind, 2), Signature((18 * Quarter) + ticksBehind, 4));

        Assert.Equal(["0:4/4", "4:4/4", "8:4/4", "12:4/4", "16:2/4", "18:4/4"], Bars(midi, 22));
    }

    [Fact]
    public void AChangeInsideAPieceOfACutLongBar_EndsThere()
    {
        byte[] midi = Song(37, Signature(0, 40), Signature(34 * Quarter, 3));

        Assert.Equal(["0:32/4+", "32:2/4", "34:3/4"], Bars(midi, 37));
    }

    [Fact]
    public void TheNotesKeepTheirTimes()
    {
        long[] quarters = [0, 16, 17, 19, 23];
        var notes = quarters.SelectMany(quarter => NoteEvents(quarter * Quarter, (quarter + 1) * Quarter, 45));
        byte[] midi = BytesOf(Chunk(Signature(0, 4), Signature(17 * Quarter, 2), Signature(19 * Quarter, 4)), Chunk(notes));

        var score = MidiImporter.ToScore(midi, []);

        Assert.Equal([0, 15_360, 16_320, 18_240, 22_080], ScoreFacts.AllNotes(score).Select(note => (int)note.Beat.AbsolutePlaybackStart));
        Assert.Equal(8, score.MasterBars.Count);
    }
}

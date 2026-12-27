using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

[Collection(AlphaTabCollection.Name)]
public sealed class MidiClefTests
{
    private const int BassProgram = 33;
    private const int GuitarProgram = 27;
    private const int DrumChannel = 9;
    private const int OneBar = MidiTestFiles.Bar;
    private const int OneQuarter = MidiTestFiles.Quarter;

    private static List<Clef> Clefs(Score score, int track) => [.. score.Tracks[track].Staves[0].Bars.Select(bar => bar.Clef)];

    [Fact]
    public void ABassAndADrumTrackOfAMidiFile_HaveTheirClefsInEveryBar_AlsoAfterASave()
    {
        byte[] midi = BytesOf(
            Chunk([ProgramAt(0, BassProgram), .. NoteEvents(0, OneQuarter, 33), .. NoteEvents(OneBar, OneBar + OneQuarter, 35)]),
            Chunk([ProgramAt(0, GuitarProgram, 1), .. NoteEvents(0, OneQuarter, 64, 1), .. NoteEvents(OneBar, OneBar + OneQuarter, 64, 1)]),
            Chunk([.. NoteEvents(0, OneQuarter, 36, DrumChannel), .. NoteEvents(OneBar, OneBar + OneQuarter, 38, DrumChannel)]));

        var score = MidiImporter.ToScore(midi, []);

        foreach (var song in new[] { score, ScoreReader.Load(GuitarProWriter.ToBytes(score)) })
        {
            Assert.Equal([Clef.F4, Clef.F4], Clefs(song, 0));
            Assert.Equal([Clef.G2, Clef.G2], Clefs(song, 1));
            Assert.Equal([Clef.Neutral, Clef.Neutral], Clefs(song, 2));
            Assert.Equal(-12, song.Tracks[0].Staves[0].DisplayTranspositionPitch);
        }
    }
}

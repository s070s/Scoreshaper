using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

[Collection(AlphaTabCollection.Name)]
public sealed class MidiKeyAndInstrumentImportTests
{
    private const int OneBar = MidiTestFiles.Bar;

    private static Score SavedAndReloaded(byte[] midi) => ScoreReader.Load(GuitarProWriter.ToBytes(MidiImporter.ToScore(midi, [])));

    /// <summary>"bar:program" for every instrument change of the first track, with bars counted from 1.</summary>
    private static List<string> InstrumentChanges(Score score) =>
    [
        .. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices.SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Automations)
            .Where(automation => automation.Type == AutomationType.Instrument)
            .Select(automation => $"{(int)bar.Index + 1}:{(int)automation.Value}")),
    ];

    [Fact]
    public void Import_KeepsADMajorKeyAndALaterMinorKey()
    {
        var conductor = Chunk((0, new KeySignatureEvent(2, 0)), (OneBar, new KeySignatureEvent(-1, 1)));
        var guitar = Chunk([.. NoteEvents(0, OneBar, 62), .. NoteEvents(OneBar, 2 * OneBar, 62), .. NoteEvents(2 * OneBar, 3 * OneBar, 62)]);

        var score = SavedAndReloaded(BytesOf(conductor, guitar));

        Assert.Equal([2, -1, -1], score.MasterBars.Select(masterBar => (int)masterBar.KeySignature));
        Assert.Equal([2, -1, -1], score.Tracks[0].Staves[0].Bars.Select(bar => (int)bar.KeySignature));
        Assert.Equal(
            [KeySignatureType.Major, KeySignatureType.Minor, KeySignatureType.Minor],
            score.Tracks[0].Staves[0].Bars.Select(bar => bar.KeySignatureType));
    }

    [Fact]
    public void Import_KeepsASecondProgramChange()
    {
        var guitar = Chunk([ProgramAt(0, 30), ProgramAt(OneBar, 33), .. NoteEvents(0, OneBar, 45), .. NoteEvents(OneBar, 2 * OneBar, 45)]);

        var score = SavedAndReloaded(BytesOf(guitar));

        Assert.Equal(30, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Contains("2:33", InstrumentChanges(score));
        Assert.DoesNotContain("1:33", InstrumentChanges(score));
    }

    [Fact]
    public void Import_UsesTheLastInstrumentBeforeTheFirstNote()
    {
        var bass = Chunk([ProgramAt(0, 0), ProgramAt(10, 33), .. NoteEvents(Quarter, 2 * Quarter, 28)]);

        var score = SavedAndReloaded(BytesOf(bass));

        var track = Assert.Single(score.Tracks);
        Assert.Equal(33, (int)track.PlaybackInfo.Program);
        Assert.Equal(4, track.Staves[0].Tuning.Count);
        Assert.All(InstrumentChanges(score), change => Assert.Equal("1:33", change));
    }

    [Fact]
    public void Import_AChannelThatGetsItsFirstInstrumentAfterItsFirstNote_PlaysItFromTheStart()
    {
        var bass = Chunk([ProgramAt(OneBar, 33), .. NoteEvents(0, OneBar, 28), .. NoteEvents(OneBar, 2 * OneBar, 28)]);

        var score = SavedAndReloaded(BytesOf(bass));

        Assert.Equal(33, (int)Assert.Single(score.Tracks).PlaybackInfo.Program);
        Assert.DoesNotContain("2:33", InstrumentChanges(score));
    }

    [Fact]
    public void Import_TwoChannelsOfOneGuitarThatChangeTogether_StayOneTrack()
    {
        // As the app writes it: a second channel for bent notes gets every instrument change too.
        var guitar = Chunk(
        [
            ProgramAt(0, 30, 0), ProgramAt(0, 30, 1), ProgramAt(OneBar, 33, 0), ProgramAt(OneBar, 33, 1),
            .. NoteEvents(0, OneBar, 45, 0), .. NoteEvents(OneBar, 2 * OneBar, 47, 1),
            // The bend that makes the second channel the guitar's helper.
            Wheel(OneBar + 10, 2000, 1),
        ]);

        var score = SavedAndReloaded(BytesOf(guitar));

        var track = Assert.Single(score.Tracks);
        Assert.Equal(30, (int)track.PlaybackInfo.Program);
        Assert.Contains("2:33", InstrumentChanges(score));
    }
}

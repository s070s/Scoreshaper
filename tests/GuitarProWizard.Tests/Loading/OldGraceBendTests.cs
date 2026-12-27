using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A grace note of a .gp3 to .gp5 file that is bent into its main note.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldGraceBendTests
{
    private const byte Bend = 2;
    private const int PitchWheelCentre = 8192;

    private static Score Load(int version, byte graceFret, byte fret, byte transition)
    {
        var note = new TestNote(2, fret) { Grace = new TestGrace(graceFret, transition) };
        return ScoreReader.Load(new OldSongBuilder { Version = version }.Build([[new TestBeat { Notes = [note] }]]));
    }

    private static Note GraceNoteOf(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static List<int> HeightsOf(Note note) => note.BendPoints is { } points ? [.. points.Select(point => (int)Math.Round(point.Value))] : [];

    private static bool BendsUpInMidi(Score score) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks()
            .SelectMany(chunk => chunk.Events).OfType<PitchBendEvent>().Any(wheel => wheel.PitchValue > PitchWheelCentre);

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    public void AGraceNoteBentIntoItsMainNote_HasTheBend_AlsoInMidiAndAfterASave(int version)
    {
        var score = Load(version, 12, 14, Bend);

        Assert.Equal([0, 4], HeightsOf(GraceNoteOf(score)));
        Assert.True(BendsUpInMidi(score));
        Assert.Equal([0, 4], HeightsOf(GraceNoteOf(TestSongs.RoundTrip(score))));
    }

    [Theory]
    [InlineData(5, 17, Bend)] // an octave
    [InlineData(14, 12, Bend)] // downwards
    [InlineData(12, 14, 0)] // no transition
    public void AnyOtherGraceNote_HasNoBend(byte graceFret, byte fret, byte transition)
    {
        var score = Load(500, graceFret, fret, transition);

        Assert.Empty(HeightsOf(GraceNoteOf(score)));
    }
}

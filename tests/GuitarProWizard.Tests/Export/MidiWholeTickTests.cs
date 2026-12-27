using AlphaTab.Model;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>Places between two ticks (strokes of a rasgueado, a tempo mark) do not add up along a track of a MIDI file.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiWholeTickTests
{
    private const long Quarter = 960;

    [Theory]
    [InlineData(Rasgueado.Amii)]
    [InlineData(Rasgueado.Amip)]
    [InlineData(Rasgueado.Ii)]
    [InlineData(Rasgueado.Mi)]
    public void ARasgueadoTrack_StaysWithThePlainTrackBesideIt(Rasgueado pattern)
    {
        string bars = string.Concat(Enumerable.Repeat(":4 0.6 0.6 0.6 0.6 | ", 32));
        var score = TestSongs.FromAlphaTex($"\\track \"Strummed\" {bars} \\track \"Plain\" {bars}");
        foreach (var beat in score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats))
        {
            beat.Rasgueado = pattern;
        }

        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        var tracks = MidiFile.Read(stream).GetTrackChunks().Where(chunk => chunk.GetNotes().Count > 0).ToList();

        Assert.Equal(2, tracks.Count);
        Assert.All(tracks, track => Assert.Contains(track.GetNotes(), note => note.Time == 127 * Quarter));
    }

    [Fact]
    public void TimeSignaturesBehindATempoMarkBetweenTwoTicks_StandOnTheirBarLines()
    {
        var score = TestSongs.FromAlphaTex("r.1 | r.1 | \\ts 3 4 :4 r r r | r r r | \\ts 4 4 r r r r | r r r r | \\ts 2 4 r r |");
        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 100, RatioPosition = 0.3334 });

        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        var signatureTicks = MidiFile.Read(stream).GetTimedEvents().Where(timed => timed.Event is TimeSignatureEvent).Select(timed => timed.Time);

        Assert.Equal([0L, 7680L, 13440L, 21120L], signatureTicks);
    }
}

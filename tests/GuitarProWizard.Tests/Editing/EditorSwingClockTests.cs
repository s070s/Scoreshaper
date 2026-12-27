using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

/// <summary>In a bar with a swing feel the play cursor and a start from a beat follow the times the notes sound at.</summary>
public class EditorSwingClockTests
{
    [Theory]
    [InlineData(TripletFeel.Triplet8th)]
    [InlineData(TripletFeel.Scottish8th)]
    public void ASwungNote_IsWhereItSounds(TripletFeel feel)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 |");
        score.MasterBars[0].TripletFeel = feel;
        var file = MidiFile.Read(new MemoryStream(Core.Export.MidiWriter.ToBytes(score)));
        var second = file.GetNotes().OrderBy(found => found.Time).ElementAt(1);
        double start = TimeConverter.ConvertTo<MetricTimeSpan>(second.Time, file.GetTempoMap()).TotalMicroseconds / 1000.0;
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);

        Assert.Equal(start, playback.StartsInMilliseconds(0, new PlayPosition(0, 1))[0], 1.0);
        Assert.Equal(new PlayPosition(0, 0), playback.PositionAt(0, start - 2));
        Assert.Equal(new PlayPosition(0, 1), playback.PositionAt(0, start + 1));
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>A crescendo or diminuendo over one held note is heard: the expression controller rises or falls while it sounds.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HeldHairpinTests
{
    private const int Expression = 11;
    private const string FourTiedBars = "\\title \"T\" . \\track \"V\" :1 5.3 | -.3 | -.3 | -.3 |";

    private static Score Marked(string alphaTex, CrescendoType type)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        foreach (var bar in score.Tracks[0].Staves[0].Bars)
        {
            foreach (var beat in bar.Voices[0].Beats)
            {
                beat.Crescendo = type;
            }
        }

        return score;
    }

    /// <summary>The expression values after the start of the song, where the writer sets every channel to full.</summary>
    private static List<(long Time, int Value)> CurveOf(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is ControlChangeEvent change && change.ControlNumber == Expression && change.Channel == 0)
            .Select(timed => (timed.Time, Value: (int)((ControlChangeEvent)timed.Event).ControlValue))
            .SkipWhile(point => point.Value == 127)];

    [Fact]
    public void ACrescendoOverATiedNote_RisesToFullAtItsEnd()
    {
        var curve = CurveOf(Marked(FourTiedBars, CrescendoType.Crescendo));
        var values = curve.Select(point => point.Value).ToList();

        Assert.Equal(95, values[0]);
        Assert.Equal(127, values[^1]);
        Assert.Equal(values.Order(), values);
        Assert.Equal(4 * 4 * 960, curve[^1].Time);
    }

    [Fact]
    public void ADiminuendo_FallsAndIsFullAgainAfterTheNote()
    {
        var values = CurveOf(Marked(FourTiedBars, CrescendoType.Decrescendo)).Select(point => point.Value).ToList();

        // The first value is full, so the list starts at the first step down.
        Assert.Equal(96, values[^2]);
        Assert.Equal(127, values[^1]);
        Assert.Equal(values.SkipLast(1).OrderDescending(), values.SkipLast(1));
    }

    [Fact]
    public void ARepeat_SwellsBothTimes()
    {
        var score = Marked("\\title \"T\" . \\track \"V\" \\ro :1 5.3 | \\rc 2 -.3 |", CrescendoType.Crescendo);

        Assert.Equal(2, CurveOf(score).Count(point => point.Value == 95));
    }

    [Fact]
    public void PlayingFromInsideTheNote_GetsTheValueOfThatPlace()
    {
        var playback = new EditorPlayback(Marked(FourTiedBars, CrescendoType.Crescendo));
        Assert.True(playback.TryPrepare(out var sound, out string problem), problem);

        // Half of the eight seconds of the note.
        var chased = ChannelState.ChaseBefore(sound!, sound!.IndexAt(4000));

        var level = chased.Last(message => message.Kind == SoundEvent.ControllerKind && message.Data1 == Expression);
        Assert.InRange(level.Data2, 108, 114);
    }

    [Theory]
    [InlineData("\\title \"T\" . \\track \"V\" :4 5.3 6.3 7.3 8.3 |")]
    [InlineData("\\title \"T\" . \\track \"V\" :1 5.3 | -.3 | \\voice :4 7.5 r r r | r.1 |")]
    public void StruckNotesAndASecondVoice_GiveNoCurve(string alphaTex)
    {
        Assert.Empty(CurveOf(Marked(alphaTex, CrescendoType.Crescendo)));
    }
}

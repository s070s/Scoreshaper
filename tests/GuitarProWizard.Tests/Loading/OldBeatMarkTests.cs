using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The finger vibrato and the whammy bar dive of Guitar Pro 3 songs.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldBeatMarkTests
{
    private const byte FingerVibrato = 0x01;
    private const byte BarVibrato = 0x02;
    private const int WheelCentre = 8192;

    private static Score Loaded(int version, TestBeat beat) => ScoreReader.Load(new OldSongBuilder { Version = version }.Build([[beat]]));

    private static Beat FirstBeat(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

    private static List<(int Offset, int Value)> DiveOf(Score score) =>
        [.. (FirstBeat(score).WhammyBarPoints ?? []).Select(point => ((int)point.Offset, (int)point.Value))];

    [Theory]
    [InlineData(100, -4)]
    [InlineData(600, -24)]
    public void ADive_IsADipOnTheBeat_AlsoAfterASave(int depth, int lowest)
    {
        var score = Loaded(300, new TestBeat { Dive = depth, Notes = [new TestNote(2, 5)] });

        Assert.True(FirstBeat(score).HasWhammyBar);
        Assert.Equal([(0, 0), (30, lowest), (60, 0)], DiveOf(score));
        Assert.Equal([(0, 0), (30, lowest), (60, 0)], DiveOf(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ADive_OfAHundred_PlaysAWholeToneDownAndBack()
    {
        var score = Loaded(300, new TestBeat { Dive = 100, Notes = [new TestNote(2, 5)] });

        var wheel = BendCurveTests.WheelOf(score).Select(change => change.Value).ToList();

        Assert.NotEmpty(wheel);
        Assert.Equal(WheelCentre - (2 * BendCurveTests.Semitone), wheel.Min());
        Assert.Equal(WheelCentre, wheel[^1]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TappingSlappingAndPopping_StayAsTheyAre(byte kind)
    {
        var beat = FirstBeat(Loaded(300, new TestBeat { TapKind = kind, Notes = [new TestNote(2, 5)] }));

        Assert.False(beat.HasWhammyBar);
        Assert.Equal((kind == 1, kind == 2, kind == 3), (beat.Tap, beat.Slap, beat.Pop));
    }

    [Fact]
    public void AFingerVibrato_IsOnTheNotes_AlsoAfterASave()
    {
        var score = Loaded(300, new TestBeat { VibratoBits = FingerVibrato, Notes = [new TestNote(2, 5), new TestNote(3, 5)] });

        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            Assert.Equal(VibratoType.None, FirstBeat(song).Vibrato);
            Assert.All(FirstBeat(song).Notes, note => Assert.Equal(VibratoType.Slight, note.Vibrato));
        }
    }

    [Fact]
    public void AFingerVibrato_SwingsAsTheNoteVibratoOfVersionFour()
    {
        var third = Loaded(300, new TestBeat { VibratoBits = FingerVibrato, Notes = [new TestNote(2, 5)] });
        var fourth = Loaded(406, new TestBeat { Notes = [new TestNote(2, 5) { HasVibrato = true }] });

        var wheel = BendCurveTests.WheelOf(third);

        Assert.Contains(wheel, change => change.Value != WheelCentre);
        Assert.Equal(BendCurveTests.WheelOf(fourth), wheel);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(500)]
    public void ABarVibrato_StaysOnTheBeat(int version)
    {
        var beat = FirstBeat(Loaded(version, new TestBeat { VibratoBits = BarVibrato, Notes = [new TestNote(2, 5)] }));

        Assert.Equal(VibratoType.Slight, beat.Vibrato);
        Assert.Equal(VibratoType.None, beat.Notes[0].Vibrato);
    }
}

using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Whammy bar curves of old Guitar Pro songs that start late or end early.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldWhammyTests
{
    private const int MiddleOfTheWheel = 8192;
    private const sbyte Whole = -2;
    private const int BarTicks = 4 * 960;

    /// <summary>"0,0 60,-600": places from 0 to 60 and heights of 100 for a whole tone, as the file has them.</summary>
    private static Score Load(string fileCurve)
    {
        var points = fileCurve.Split(' ').Select(point => point.Split(','))
            .Select(point => (int.Parse(point[0], CultureInfo.InvariantCulture), int.Parse(point[1], CultureInfo.InvariantCulture)))
            .ToArray();
        var beat = new TestBeat { Duration = Whole, Dive = 100, DivePoints = points, Notes = [new TestNote(3, 5)] };
        return ScoreReader.Load(new OldSongBuilder().Build([[beat]]));
    }

    private static string Curve(Score score) =>
        string.Join(" ", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].WhammyBarPoints!
            // alphaTab works the places out as fractions.
            .Select(point => FormattableString.Invariant($"{Math.Round(point.Offset)}:{point.Value}")));

    [Theory]
    [InlineData("0,0 13,0 45,0 49,-600 60,-600", "45:0 49:-24")]
    [InlineData("0,0 10,-100 20,0 60,0", "0:0 10:-4 20:0")]
    [InlineData("0,0 60,-600", "0:0 60:-24")]
    [InlineData("0,0 30,-200 60,0", "0:0 30:-8 60:0")]
    [InlineData("0,0 30,-200 45,-200 60,-200", "0:0 30:-8")]
    [InlineData("0,0 15,100 30,100 60,-200", "0:0 15:4 30:4 60:-8")]
    [InlineData("0,-100 30,-100 60,-100", "0:-4 60:-4")]
    public void ACurve_KeepsWhereItsMoveStartsAndEnds_AlsoAfterAChangeAndASave(string fileCurve, string expected)
    {
        var score = Load(fileCurve);

        Assert.Equal(expected, Curve(score));
        Assert.True(new TestEditCommand(0, 0, 0, beat => beat.Dynamics = DynamicValue.PP, "softer").Apply(score).Success);
        Assert.Equal(expected, Curve(score));
        score.Finish(ScoreReader.CreateAlphaTabSettings());
        Assert.Equal(expected, Curve(score));
        Assert.Equal(expected, Curve(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ACurveOfANewerGuitarProSongThatStartsLate_IsNotChangedOnOpening()
    {
        var made = TestSongs.FromAlphaTex("\\track \"G\" :1 3.6 |");
        var beat = made.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.WhammyBarType = WhammyType.Custom;
        beat.AddWhammyBarPoint(new BendPoint(0, 0));
        beat.AddWhammyBarPoint(new BendPoint(30, 0));
        beat.AddWhammyBarPoint(new BendPoint(45, -4));

        var reopened = TestSongs.RoundTrip(made);

        Assert.StartsWith("0:0 ", Curve(reopened));
    }

    [Fact]
    public void ALateDive_LeavesTheWheelInTheMiddleForThreeQuartersOfTheNote()
    {
        var score = Load("0,0 13,0 45,0 49,-600 60,-600");

        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));

        var moved = midi.GetTimedEvents().Where(timed => timed.Event is PitchBendEvent bend && bend.PitchValue != MiddleOfTheWheel).ToList();
        Assert.NotEmpty(moved);
        Assert.All(moved, timed => Assert.True(timed.Time >= BarTicks * 3 / 4, $"The wheel moved at {timed.Time}."));
    }
}

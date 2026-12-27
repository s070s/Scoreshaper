using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>What old Guitar Pro files say and alphaTab drops: words at later tempo marks, the vibrato of bend points and the beam groups of .gp5.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldFileWordsAndBeamsTests
{
    private static TestBeat Quarter() => new() { Notes = [new TestNote(3, 5)] };

    private static TestBeat Change(int tempo, string words) =>
        new() { Mix = new TestMix(Tempo: tempo) { Words = words }, Notes = [new TestNote(3, 5)] };

    private static TestBeat[] Bar(TestBeat first) => [first, Quarter(), Quarter(), Quarter()];

    private static List<string> WordsOfBar(Score score, int bar) => score.MasterBars[bar].TempoAutomations.Select(mark => mark.Text ?? "").ToList();

    [Theory]
    [InlineData(500)]
    [InlineData(510)]
    public void AWordAtALaterTempoMark_IsOnTheMark_AlsoAfterASave(int version)
    {
        var builder = new OldSongBuilder { Version = version };
        byte[] bytes = builder.Build([Bar(Quarter())], [Bar(Quarter())], [Bar(Change(90, "Slower"))]);

        var score = ScoreReader.Load(bytes);
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal(["Slower"], WordsOfBar(score, 2));
        Assert.Equal(["Slower"], WordsOfBar(saved, 2));
    }

    [Fact]
    public void ATempoChangeWithoutAWord_GetsNone()
    {
        byte[] bytes = new OldSongBuilder().Build([Bar(Quarter())], [Bar(Change(90, ""))]);

        var score = ScoreReader.Load(bytes);

        Assert.Equal([""], WordsOfBar(score, 1));
    }

    [Fact]
    public void OfSeveralTracksAtOnePlace_TheFirstWordCounts()
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("A"), new TestTrack("B"), new TestTrack("C")] };
        byte[] bytes = builder.Build(
            [Bar(Quarter()), Bar(Quarter()), Bar(Quarter())],
            [Bar(Change(90, "")), Bar(Change(90, "Slower")), Bar(Change(90, "Other"))]);

        var score = ScoreReader.Load(bytes);

        Assert.Equal(["Slower"], WordsOfBar(score, 1));
    }

    [Theory]
    [InlineData(406)]
    [InlineData(500)]
    public void AVibratoOnABendPoint_MarksTheNote_AlsoAfterASave(int version)
    {
        var bent = new TestNote(3, 5) { Bend = [(0, 0), (30, 100), (60, 100)], BendVibrato = 2 };
        var still = new TestNote(3, 7) { Bend = [(0, 0), (30, 100), (60, 100)] };
        var builder = new OldSongBuilder { Version = version };

        var score = ScoreReader.Load(builder.Build([[new TestBeat { Notes = [bent] }, new TestBeat { Notes = [still] }, Quarter(), Quarter()]]));
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        foreach (var song in new[] { score, saved })
        {
            var beats = song.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
            Assert.Equal(VibratoType.Slight, beats[0].Notes[0].Vibrato);
            Assert.Equal(VibratoType.None, beats[1].Notes[0].Vibrato);
        }
    }

    [Fact]
    public void AVibratoOnAWhammyPoint_MarksTheBeat()
    {
        var dived = new TestBeat { Dive = 100, DivePoints = [(0, 0), (30, -100), (60, 0)], DiveVibrato = 1, Notes = [new TestNote(3, 5)] };

        var score = ScoreReader.Load(new OldSongBuilder().Build([[dived, Quarter(), Quarter(), Quarter()]]));

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(VibratoType.Slight, beats[0].Vibrato);
        Assert.Equal(VibratoType.None, beats[1].Vibrato);
    }

    private static TestBeat[] Eighths(int count) => [.. Enumerable.Range(0, count).Select(_ => new TestBeat { Duration = 1, Notes = [new TestNote(3, 5)] })];

    private static OldSongBuilder SignatureSong(int version, params (int Bar, byte Count, byte[] Beams)[] signatures) => new()
    {
        Version = version,
        Signs = signatures.ToDictionary(found => found.Bar, found => new TestBarSigns { Time = (found.Count, found.Count == 4 ? (byte)4 : (byte)8), Beams = found.Beams }),
    };

    private static List<double>? GroupsOf(Score score, int bar) => BeamGroups.InForce(score.MasterBars[bar])?.Groups.Get(Duration.Eighth)?.ToList();

    [Fact]
    public void TheBeamGroupsOfSevenEight_AreKept_AlsoAfterASave_AndDoNotRunOnIntoFourFour()
    {
        var builder = SignatureSong(500, (0, 7, [2, 2, 3, 0]), (2, 4, [2, 2, 2, 2]));
        byte[] bytes = builder.Build([Eighths(7)], [Eighths(7)], [Eighths(8)], [Eighths(8)]);

        var score = ScoreReader.Load(bytes);
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        foreach (var song in new[] { score, saved })
        {
            Assert.Equal([2.0, 2, 3], GroupsOf(song, 0));
            Assert.Equal([2.0, 2, 3], GroupsOf(song, 1));
            Assert.Equal([2.0, 2, 2, 2], GroupsOf(song, 2));
            Assert.Equal([2.0, 2, 2, 2], GroupsOf(song, 3));
        }
    }

    [Theory]
    [InlineData(500, 4, new byte[] { 2, 2, 2, 2 })]
    [InlineData(500, 7, new byte[] { 2, 2, 2, 0 })]
    [InlineData(500, 7, new byte[] { 4, 3, 0, 0 })]
    [InlineData(406, 7, new byte[] { 2, 2, 3, 0 })]
    public void UsualGroups_GroupsThatDoNotAddUp_AndAnOlderFile_GiveNoRules(int version, byte count, byte[] beams)
    {
        var builder = SignatureSong(version, (0, count, beams));

        var score = ScoreReader.Load(builder.Build([Eighths(count == 4 ? 8 : 7)]));

        Assert.Null(score.MasterBars[0].BeamingRules);
    }
}

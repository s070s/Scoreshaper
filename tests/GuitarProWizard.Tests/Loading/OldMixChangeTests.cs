using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Volume and pan changes of .gp3 to .gp5 songs that take some time or count for all tracks.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldMixChangeTests
{
    private const long QuarterTicks = 960;
    private const long BarTicks = 4 * QuarterTicks;

    private static readonly OldSongBuilder TwoTracks = new() { Tracks = [new TestTrack("A"), new TestTrack("B")] };

    private static TestBeat Note(TestMix? mix = null) => new() { Mix = mix, Notes = [new TestNote(1, 0)] };

    /// <summary>Four quarters, with a change on the first one when given.</summary>
    private static TestBeat[] Bar(TestMix? mix = null) => [Note(mix), Note(), Note(), Note()];

    /// <summary>The controller values of each track that has any, with their ticks, in time order.</summary>
    private static List<List<(long Tick, int Value)>> Controllers(AlphaTab.Model.Score score, int controller) =>
    [
        .. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks()
            .Select(chunk => chunk.GetTimedEvents()
                .Where(timed => timed.Event is ControlChangeEvent change && change.ControlNumber == (SevenBitNumber)(byte)controller)
                .Select(timed => (timed.Time, (int)((ControlChangeEvent)timed.Event).ControlValue))
                .Distinct()
                .ToList())
            .Where(values => values.Count > 0),
    ];

    [Fact]
    public void AFadeForAllTracks_FallsBeatByBeatOnEveryTrack()
    {
        var loud = new TestMix(Volume: 13);
        var fade = new TestMix(Volume: 0, VolumeLength: 4, AllTracks: 1);
        var score = ScoreReader.Load(TwoTracks.Build([Bar(loud), Bar(loud)], [Bar(fade), Bar()], [Bar(), Bar()]));

        var tracks = Controllers(score, controller: 7);

        Assert.Equal(2, tracks.Count);
        foreach (var track in tracks)
        {
            var fading = track.Where(value => value.Tick >= BarTicks).ToList();
            Assert.Equal([BarTicks + QuarterTicks, BarTicks + (2 * QuarterTicks), BarTicks + (3 * QuarterTicks), 2 * BarTicks], fading.Select(value => value.Tick));
            Assert.Equal(0, fading[^1].Value);
            Assert.Equal(fading.Select(value => value.Value).OrderByDescending(value => value), fading.Select(value => value.Value));
            Assert.Equal(4, fading.Select(value => value.Value).Distinct().Count());
        }
    }

    [Fact]
    public void AChangeWithoutALength_IsOneJumpOnItsOwnTrack()
    {
        var loud = new TestMix(Volume: 13);
        var soft = new TestMix(Volume: 5);
        var score = ScoreReader.Load(TwoTracks.Build([Bar(loud), Bar(loud)], [Bar(soft), Bar()]));

        var tracks = Controllers(score, controller: 7);

        Assert.Single(tracks[0], value => value.Tick >= BarTicks);
        Assert.DoesNotContain(tracks[1], value => value.Tick >= BarTicks);
    }

    [Fact]
    public void APanMove_OfSomeQuarters_GoesBeatByBeat()
    {
        var left = new TestMix(Pan: 0);
        var right = new TestMix(Pan: 16, PanLength: 4);
        var score = ScoreReader.Load(new OldSongBuilder().Build([Bar(left)], [Bar(right)], [Bar()]));

        var moving = Controllers(score, controller: 10)[0].Where(value => value.Tick > BarTicks).ToList();

        Assert.Equal(4, moving.Count);
        Assert.Equal(moving.Select(value => value.Value).Order(), moving.Select(value => value.Value));
    }

    [Fact]
    public void ALength_CountsQuarterNotes_NotTheBeatsOfTheTrack()
    {
        // Twelve triplet eighths fill a bar; a length of 8 from its start ends where the bar after the next one starts.
        var triplets = Enumerable.Range(0, 12).Select(_ => new TestBeat { Duration = 1, Tuplet = 3, Notes = [new TestNote(1, 0)] }).ToArray();
        triplets[0] = triplets[0] with { Mix = new TestMix(Volume: 0, VolumeLength: 8) };
        var rest = Enumerable.Range(0, 12).Select(_ => triplets[1]).ToArray();
        var score = ScoreReader.Load(new OldSongBuilder().Build([Bar(new TestMix(Volume: 13))], [triplets], [rest], [Bar()]));

        var fade = Controllers(score, controller: 7)[0].Where(value => value.Tick > BarTicks).ToList();

        Assert.Equal((3 * BarTicks, 0), fade[^1]);
    }
}

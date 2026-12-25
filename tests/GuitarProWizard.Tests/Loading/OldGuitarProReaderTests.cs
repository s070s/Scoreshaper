using System.Buffers.Binary;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The second reading of .gp3, .gp4 and .gp5 bytes: each value on its own note or beat, and nothing at all when a file cannot be followed.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldGuitarProReaderTests
{
    private static readonly (int, int)[] Curve = [(0, 0), (30, 100), (60, 100)];

    /// <summary>Two tracks and two bars with every mark the reader has to pass over or hand on.</summary>
    private static OldSongBuilder RichBuilder(int version) => new()
    {
        Version = version,
        Tempo = 96,
        Key = 2,
        IsStartTempoHidden = true,
        Tracks = [new TestTrack("Muted", Flags: 0x20), new TestTrack("Solo", Flags: 0x10)],
    };

    private static byte[] RichSong(int version)
    {
        var first = new TestBeat
        {
            Mix = new TestMix(Tempo: 90, Volume: 13, Pan: 3, TempoLength: 4, VolumeLength: 16, PanLength: 125, AllTracks: 1, IsTempoHidden: true),
            ChordShown = 0,
            Text = "Intro",
            VibratoBits = 3,
            Dive = 150,
            Notes =
            [
                new TestNote(6, 5) { Loudness = 2, HasAccent = true, Grace = new TestGrace(3, 2), Bend = Curve },
                new TestNote(2, 7) { Harmonic = version >= 500 ? [2, 5, 1, 2] : [1], HasOtherEffects = true },
            ],
        };
        var second = new TestBeat { Notes = [new TestNote(1, 0)] };
        var rest = new TestBeat();
        return RichBuilder(version).Build([[first, second], [rest]], [[rest], [second]]);
    }

    private static OldFileSong? Read(Score score, byte[] bytes) => OldGuitarProReader.Read(score, bytes);

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void TheValuesOfTheFile_StandOnTheNotesAndBeatsOfTheSong(int version)
    {
        byte[] bytes = RichSong(version);
        var score = ScoreReader.Load(bytes);

        var song = Read(score, bytes);

        Assert.NotNull(song);
        Assert.Equal((version, 2, 96, version >= 510), (song.Version, song.KeyNumber, song.StartTempo, song.IsStartTempoHidden));
        Assert.Equal([(true, false), (false, true)], song.Tracks.Select(track => (track.IsMute, track.IsSolo)));
        Assert.Equal(score.Tracks, song.Tracks.Select(track => track.Track));
        Assert.Equal(5, song.Beats.Count);
        var voice = score.Tracks[0].Staves[0].Bars[0].Voices[0];
        var first = song.Beats[0];
        // alphaTab's grace beat stands in front, so the first beat of the file is its second.
        Assert.Same(voice.Beats[1], first.Beat);
        Assert.Equal(new OldFileMix(90, 4, version >= 510, 13, 16, 3, 125, version >= 400 ? 1 : 0), first.Mix);
        Assert.Equal((byte)0, first.ChordBoxSwitch);
        Assert.Equal(version < 400 ? 3 : 0, first.VibratoBits);
        Assert.Equal(version < 400 ? 150 : null, first.DiveDepth);
        var high = first.Notes[0];
        Assert.Same(voice.Beats[1].Notes[0], high.Note);
        Assert.Equal((6, 2, true), (high.StringLine, high.Loudness, high.HasAccentBit));
        Assert.Equal(Curve, high.BendPoints);
        Assert.Same(voice.Beats[0].Notes[0], high.Grace!.Note);
        Assert.Equal(2, high.Grace.Transition);
        var low = first.Notes[1];
        Assert.Same(voice.Beats[1].Notes[1], low.Note);
        Assert.Equal((2, null, false), (low.StringLine, low.Loudness, low.HasAccentBit));
        Assert.Equal(version >= 500 ? new OldFileHarmonic(5, 1, 2) : null, low.Harmonic);
        Assert.Same(voice.Beats[2], song.Beats[1].Beat);
        Assert.Same(score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0], Assert.Single(song.Beats[4].Notes).Note);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void ACutOffFile_GivesNothing(int version)
    {
        byte[] bytes = RichSong(version);
        var score = ScoreReader.Load(bytes);

        Assert.All(Enumerable.Range(0, bytes.Length), length => Assert.Null(Read(score, bytes[..length])));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void WildNumbersAnywhereInTheFile_ThrowNothing(int version)
    {
        byte[] bytes = RichSong(version);
        var score = ScoreReader.Load(bytes);
        int[] wildNumbers = [int.MaxValue, int.MinValue, -1, 100_000];

        for (int place = 0; place + 4 <= bytes.Length; place++)
        {
            foreach (int number in wildNumbers)
            {
                byte[] damaged = [.. bytes];
                BinaryPrimitives.WriteInt32LittleEndian(damaged.AsSpan(place), number);
                Read(score, damaged);
            }
        }
    }

    [Fact]
    public void ANegativeNumberOfBeats_WhichAlphaTabOpens_GivesNothing()
    {
        byte[] bytes = RichSong(500);
        // The last four bytes are the number of beats of the last second voice.
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(bytes.Length - 4), -1);
        var score = ScoreReader.Load(bytes);

        Assert.Null(Read(score, bytes));
    }

    [Theory]
    [InlineData(2, 1, 1, 1)]
    [InlineData(1, 2, 1, 1)]
    [InlineData(1, 1, 2, 1)]
    [InlineData(1, 1, 1, 2)]
    public void ASongWithAnotherNumberOfTracksBarsBeatsOrNotes_GivesNothing(int trackCount, int barCount, int beatCount, int noteCount)
    {
        static byte[] Song(int trackCount, int barCount, int beatCount, int noteCount)
        {
            var beat = new TestBeat { Notes = [.. Enumerable.Range(1, noteCount).Select(line => new TestNote(line, 0))] };
            var bar = Enumerable.Range(0, trackCount).Select(_ => Enumerable.Repeat(beat, beatCount).ToArray()).ToArray();
            var builder = new OldSongBuilder { Tracks = [.. Enumerable.Range(0, trackCount).Select(_ => new TestTrack())] };
            return builder.Build([.. Enumerable.Repeat(bar, barCount)]);
        }

        var score = ScoreReader.Load(Song(1, 1, 1, 1));

        Assert.NotNull(Read(score, Song(1, 1, 1, 1)));
        Assert.Null(Read(score, Song(trackCount, barCount, beatCount, noteCount)));
    }

    [Fact]
    public void AFileOfAnotherKind_GivesNothing()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 0.6 |");

        Assert.Null(Read(score, TestSongs.ToGuitarProBytes(score)));
        Assert.Null(Read(score, []));
    }
}

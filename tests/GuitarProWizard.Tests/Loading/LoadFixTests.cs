using System.IO.Compression;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

[Collection(AlphaTabCollection.Name)]
/// <summary>Fixes made while loading, so saved .gp files keep drum sounds and bends.</summary>
public sealed class LoadFixTests
{
    [Fact]
    public void StandardKit_IsFoundInAlphaTab() => Assert.True(DrumKitFixer.StandardKitSize > 0);

    [Fact]
    public void DrumsWithoutAList_KeepTheirSoundsWhenSavedAsGuitarPro7()
    {
        // alphaTex, like Guitar Pro 3-6, gives drum notes no drum list; 36 = kick, 38 = snare, 42 = closed hi-hat, 49 = crash.
        var score = TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 36 38 42 49 |");
        var sounds = TrackSongs.SortedPitches(score.Tracks[0]);

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal([36, 38, 42, 49], sounds);
        Assert.Equal(sounds, TrackSongs.SortedPitches(reopened.Tracks[0]));
    }

    [Fact]
    public void EveryGeneralMidiDrumSound_SurvivesSaving()
    {
        // The General MIDI drum sounds 35-81, four quarter notes per bar.
        var bars = Enumerable.Range(35, 47).Chunk(4)
            .Select(chunk => string.Join(" ", chunk.Select(sound => sound.ToString(System.Globalization.CultureInfo.InvariantCulture)).Concat(Enumerable.Repeat("r", 4 - chunk.Length))));
        var score = TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 " + string.Join(" | ", bars) + " |");
        var before = TrackSongs.Notes(score.Tracks[0]).Select(Core.Tracks.DrumSounds.SoundingPitch).ToList();

        var after = TrackSongs.Notes(TestSongs.RoundTrip(score).Tracks[0]).Select(Core.Tracks.DrumSounds.SoundingPitch).ToList();

        Assert.Equal(before, after);
    }

    [Fact]
    public void LongBendCurves_AreKeptWhenSavedAsGuitarPro7()
    {
        // Older files allow more than 4 bend points; Guitar Pro 7 files hold 4, and alphaTab used to leave such bends out.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.3{b (0 4 4 4 0)} r r r |");
        var bend = TrackSongs.Notes(score.Tracks[0]).Single().BendPoints!;

        var reopened = TrackSongs.Notes(TestSongs.RoundTrip(score).Tracks[0]).Single();

        Assert.True(bend.Count <= 4);
        Assert.True(reopened.HasBend);
        Assert.Equal(4, reopened.BendPoints!.Max(point => point.Value));
        Assert.Equal(0, reopened.BendPoints!.Last().Value);
    }

    [Fact]
    public void WrittenGuitarProFile_HasTheRightChecksumInEveryEntry()
    {
        // 7-Zip and unzip check the stored CRC-32 of each entry; alphaTab's own zip writer stores wrong ones.
        var score = TestSongs.FromBarFrets(3, 5);

        byte[] bytes = GuitarProWriter.ToBytes(score);

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotEmpty(archive.Entries);
        foreach (var entry in archive.Entries)
        {
            using var content = new MemoryStream();
            using (var stream = entry.Open())
            {
                stream.CopyTo(content);
            }

            Assert.True(Crc32Of(content.ToArray()) == entry.Crc32, $"Wrong checksum for {entry.FullName}");
        }
    }

    [Fact]
    public void WrittenGuitarProFile_ReadsBackWithTheSameNotes()
    {
        var score = TestSongs.FromBarFrets(3, 5);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal(TrackSongs.SortedPitches(score.Tracks[0]), TrackSongs.SortedPitches(reopened.Tracks[0]));
    }

    [Fact]
    public void FretAboveTheHighestFret_GetsAWarning_AndNormalSongsGetNone()
    {
        var impossible = TestSongs.FromAlphaTex("\\title \"T\" . :4 99.6 3.6 r r |");
        var normal = TestSongs.FromBarFrets(3);
        var impossibleWarnings = new List<string>();
        var normalWarnings = new List<string>();

        SongProcessor.ReadScore(TestSongs.ToGuitarProBytes(impossible), impossibleWarnings, out _);
        SongProcessor.ReadScore(TestSongs.ToGuitarProBytes(normal), normalWarnings, out _);

        // Fret 99 on the low string is also a pitch far above 127, so both warnings are right.
        var fretWarning = Assert.Single(impossibleWarnings, text => text.Contains("above fret 24", StringComparison.Ordinal));
        Assert.Contains("fret 99", fretWarning, StringComparison.Ordinal);
        Assert.Single(impossibleWarnings, text => text.Contains("pitch range 0-127", StringComparison.Ordinal));
        Assert.Empty(normalWarnings);
    }

    /// <summary>The standard CRC-32 (the one zip files store), written out so the test does not depend on a library.</summary>
    private static uint Crc32Of(byte[] data)
    {
        const uint Polynomial = 0xEDB88320;
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ Polynomial : crc >> 1;
            }
        }

        return ~crc;
    }
}

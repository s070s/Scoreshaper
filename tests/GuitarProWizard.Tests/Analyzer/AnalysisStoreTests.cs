using System.Diagnostics;
using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>The results of the Analyzer on disk: found again, never a crash, and not larger than they need to be.</summary>
[Collection(AlphaTabCollection.Name)]
public class AnalysisStoreTests(ITestOutputHelper output)
{
    private static SongStamp Song(int number) => new($"song{number}", number, DateTime.UnixEpoch, new SongId((ulong)number + 1, 0));

    private static byte[] Bytes(int number, int length = 100) => [.. Enumerable.Range(0, length).Select(index => (byte)(index * number))];

    private static string Write(TempFolder folder, string name, string text, int day = 1)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
        return path;
    }

    [Theory]
    [InlineData("r.1")]
    [InlineData("\\tempo 90 . \\track \"Ä\" :8 3.5{pm} x.5 (0.4 2.3).4 | \\section \"Chorus\" 3.5.1 \\track \"Drums\" \\instrument percussion :4 36 38 r.2 | r.1")]
    public void ATable_IsReadAsItWasWritten_AndAChangedByteIsNoticed(string tex)
    {
        var table = NoteTable.Read(TestSongs.FromAlphaTex(tex));
        byte[] bytes = NoteTableBytes.Write(table);

        var read = NoteTableBytes.Read(bytes)!;

        Assert.All(Enum.GetValues<NoteProperty>(), property => Assert.Equal(table.Column(property).ToArray(), read.Column(property).ToArray()));
        Assert.Equal(table.Song.Bars, read.Song.Bars);
        Assert.Equal(table.Song.TrackNames, read.Song.TrackNames);
        Assert.Equal(table.Song.SectionNames, read.Song.SectionNames);
        for (int index = 0; index < bytes.Length; index++)
        {
            bytes[index] ^= 1;
            Assert.Null(NoteTableBytes.Read(bytes));
            bytes[index] ^= 1;
        }

        Assert.Null(NoteTableBytes.Read([]));
    }

    [Fact]
    public void AThousandResults_AreFoundAgainAfterClosing_OverSeveralDataFiles()
    {
        using var folder = new TempFolder("analysis");
        using (var store = AnalysisStore.Open(folder.Path, longestDataFile: 20_000))
        {
            for (int song = 0; song < 1000; song++)
            {
                store.Put(Song(song), StoreKind.Notes, Bytes(song));
            }

            store.Put(Song(7), new StoreKind("other"), Bytes(99));
        }

        // Songs without a known file would be tidied away: the store is read as a second window reads it.
        using var holder = new FileStream(Path.Combine(folder.Path, "lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var again = AnalysisStore.Open(folder.Path);
        Assert.Equal(6, Directory.GetFiles(folder.Path, "data-*.bin").Length);
        Assert.All(Enumerable.Range(0, 1000), song => Assert.Equal(Bytes(song), again.TryGet(Song(song), StoreKind.Notes)));
        Assert.Equal(Bytes(99), again.TryGet(Song(7), new StoreKind("other")));
        Assert.Null(again.TryGet(Song(8), new StoreKind("other")));
    }

    [Fact]
    public void ASongFile_IsReadOnlyWhenItChanged_AndFoundAgainWhenItMoved()
    {
        using var folder = new TempFolder("analysis");
        using var songs = new TempFolder("analysis-songs");
        using var store = AnalysisStore.Open(folder.Path);
        string path = Write(songs, "a.gp", "first");
        store.Put(store.Stamp(path), StoreKind.Notes, Bytes(1));
        bool IsKnown(string file) => store.Has(store.Stamp(file), StoreKind.Notes);

        Assert.True(IsKnown(path));
        Assert.Equal(1, store.FilesRead);

        // Touched: read once more, the same song.
        Write(songs, "a.gp", "first", day: 2);
        Assert.True(IsKnown(path));
        Assert.True(IsKnown(path));
        Assert.Equal(2, store.FilesRead);

        Assert.True(IsKnown(Write(songs, "copy.gp", "first", day: 3)));
        string moved = Path.Combine(songs.Path, "moved.gp");
        File.Move(path, moved);
        Assert.True(IsKnown(moved));
        Assert.Equal(4, store.FilesRead);

        Assert.False(IsKnown(Write(songs, "moved.gp", "other", day: 4)));
    }

    [Fact]
    public void AStopBetweenDataAndIndex_LosesOnlyTheLastResult()
    {
        using var folder = new TempFolder("analysis");
        using var songs = new TempFolder("analysis-songs");
        var stamps = new List<SongStamp>();
        using (var store = AnalysisStore.Open(folder.Path))
        {
            for (int song = 0; song < 3; song++)
            {
                stamps.Add(store.Stamp(Write(songs, $"{song}.gp", $"{song}")));
                store.Put(stamps[song], StoreKind.Notes, Bytes(song));
            }
        }

        string index = Path.Combine(folder.Path, "index.bin");
        using (var file = new FileStream(index, FileMode.Open))
        {
            file.SetLength(file.Length - 64);
        }

        using var again = AnalysisStore.Open(folder.Path);
        Assert.Equal([true, true, false], stamps.Select(stamp => again.Has(stamp, StoreKind.Notes)));
        again.Put(stamps[2], StoreKind.Notes, Bytes(5));
        Assert.Equal(Bytes(5), again.TryGet(stamps[2], StoreKind.Notes));
        Assert.Equal(Bytes(1), again.TryGet(stamps[1], StoreKind.Notes));
    }

    [Theory]
    [InlineData("cut", 1)]
    [InlineData("garbage", 0)]
    [InlineData("version", 0)]
    [InlineData("middle", 0)]
    public void ADamagedStore_IsShorterOrEmpty_WithOneLineInTheLog(string damage, int left)
    {
        using var folder = new TempFolder("analysis");
        using var songs = new TempFolder("analysis-songs");
        var stamps = new List<SongStamp>();
        using (var store = AnalysisStore.Open(folder.Path))
        {
            for (int song = 0; song < 2; song++)
            {
                stamps.Add(store.Stamp(Write(songs, $"{song}.gp", $"{song}")));
                store.Put(stamps[song], StoreKind.Notes, Bytes(song));
            }
        }

        string index = Path.Combine(folder.Path, "index.bin");
        byte[] bytes = File.ReadAllBytes(index);
        switch (damage)
        {
            case "cut": bytes = bytes[..^10]; break;
            case "garbage": bytes = [.. Enumerable.Range(0, 5000).Select(value => (byte)(value * 31))]; break;
            case "version": bytes[4]++; break;
            default: bytes[70] ^= 0xFF; break;
        }

        File.WriteAllBytes(index, bytes);
        var log = new List<string>();
        using (var again = AnalysisStore.Open(folder.Path, log.Add))
        {
            Assert.Single(log);
            Assert.Equal(left, stamps.Count(stamp => again.Has(stamp, StoreKind.Notes)));
            again.Put(again.Stamp(stamps[0].Path), StoreKind.Notes, Bytes(9));
        }

        using var healed = AnalysisStore.Open(folder.Path, log.Add);
        Assert.Equal(Bytes(9), healed.TryGet(stamps[0], StoreKind.Notes));
        Assert.Single(log);
    }

    [Fact]
    public void ADamagedDataFile_LosesTheResult_WithoutACrash()
    {
        using var folder = new TempFolder("analysis");
        using var songs = new TempFolder("analysis-songs");
        SongStamp stamp;
        using (var store = AnalysisStore.Open(folder.Path))
        {
            stamp = store.Stamp(Write(songs, "a.gp", "a"));
            store.Put(stamp, StoreKind.Notes, Bytes(3));
        }

        File.WriteAllBytes(Path.Combine(folder.Path, "data-0001.bin"), Bytes(4));
        var log = new List<string>();
        using var again = AnalysisStore.Open(folder.Path, log.Add);

        Assert.Null(again.TryGet(stamp, StoreKind.Notes));
        Assert.False(again.Has(stamp, StoreKind.Notes));
        Assert.Single(log);
    }

    [Fact]
    public void ASecondWindow_ReadsTheStore_AndKeepsItsOwnResultsInMemory()
    {
        using var folder = new TempFolder("analysis");
        using var first = AnalysisStore.Open(folder.Path);
        first.Put(Song(1), StoreKind.Notes, Bytes(1));

        using (var second = AnalysisStore.Open(folder.Path))
        {
            Assert.False(second.CanWrite);
            Assert.Equal(Bytes(1), second.TryGet(Song(1), StoreKind.Notes));
            second.Put(Song(2), StoreKind.Notes, Bytes(2));
            Assert.Equal(Bytes(2), second.TryGet(Song(2), StoreKind.Notes));
            Assert.Equal(AnalysisStore.OtherWindowSentence, second.Empty());
        }

        Assert.Null(first.TryGet(Song(2), StoreKind.Notes));
    }

    [Fact]
    public void Emptying_GivesTheSpaceBack_ButNotWhileAnAnalysisRuns()
    {
        using var folder = new TempFolder("analysis");
        using var store = AnalysisStore.Open(folder.Path);
        store.Put(Song(1), StoreKind.Notes, Bytes(1, 50_000));
        Assert.True(store.Size > 50_000);

        using (store.BeginRun())
        {
            Assert.Equal(AnalysisStore.RunsSentence, store.Empty());
            Assert.True(store.Has(Song(1), StoreKind.Notes));
        }

        Assert.Equal("", store.Empty());
        Assert.False(store.Has(Song(1), StoreKind.Notes));
        Assert.True(store.Size < 1000);
        Assert.Equal(store.Size, AnalysisStore.SizeOf(folder.Path));
        Assert.Equal(0, AnalysisStore.SizeOf(Path.Combine(folder.Path, "missing")));
        Assert.Equal(("Less than 1 MB is stored.", "3 MB are stored."), (AnalysisStore.SizeText(store.Size), AnalysisStore.SizeText(3_500_000)));
        store.Put(Song(1), StoreKind.Notes, Bytes(2));
        Assert.Equal(Bytes(2), store.TryGet(Song(1), StoreKind.Notes));
    }

    [Fact]
    public void WhenHalfOfItIsUnused_TheStoreIsWrittenAnew_AndKeepsEveryResultThatCounts()
    {
        using var folder = new TempFolder("analysis");
        using var songs = new TempFolder("analysis-songs");
        using var store = AnalysisStore.Open(folder.Path);
        var stamps = new List<SongStamp>();
        using (store.BeginRun())
        {
            for (int song = 0; song < 10; song++)
            {
                stamps.Add(store.Stamp(Write(songs, $"{song}.gp", $"{song}")));
                store.Put(stamps[song], StoreKind.Notes, Bytes(song, 1000));
            }

            // Two songs change twice: their first results are not needed any more.
            for (int round = 0; round < 12; round++)
            {
                stamps[0] = store.Stamp(Write(songs, "0.gp", $"new {round}", day: 2 + round));
                store.Put(stamps[0], StoreKind.Notes, Bytes(round, 1000));
            }

            Assert.True(store.Size > 22_000);
        }

        Assert.InRange(store.Size, 10_000, 13_000);
        Assert.Single(Directory.GetFiles(folder.Path, "data-*.bin"));
        Assert.Equal(Bytes(11, 1000), store.TryGet(stamps[0], StoreKind.Notes));
        Assert.All(Enumerable.Range(1, 9), song => Assert.Equal(Bytes(song, 1000), store.TryGet(stamps[song], StoreKind.Notes)));
        Assert.Equal(stamps[3], store.Stamp(stamps[3].Path));
        Assert.Equal(22, store.FilesRead);
    }

    [Fact]
    public void AHundredThousandSongs_OpenQuickly_AndTakeLittleMemory()
    {
        const int songs = 100_000;
        using var folder = new TempFolder("analysis");
        using (var file = new BufferedStream(File.Create(Path.Combine(folder.Path, "index.bin"))))
        {
            file.Write(StoreIndex.Header());
            for (int song = 0; song < songs; song++)
            {
                var checksum = new SongId((ulong)song + 1, 0);
                file.Write(StoreIndex.RowOf(checksum, new KnownFile(song, song, checksum)));
                file.Write(StoreIndex.RowOf(new BlockKey(checksum, 1), new StoredBlock(1, song, 1, 0)));
            }
        }

        File.WriteAllBytes(Path.Combine(folder.Path, "data-0001.bin"), new byte[songs]);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        var watch = Stopwatch.StartNew();
        using var store = AnalysisStore.Open(folder.Path);
        double opened = watch.Elapsed.TotalMilliseconds;
        double perSong = (GC.GetTotalMemory(forceFullCollection: true) - before) / (double)songs;
        watch.Restart();
        for (int question = 0; question < 1000; question++)
        {
            store.Has(Song(question), StoreKind.Notes);
        }

        output.WriteLine($"{songs} songs: opened in {opened:0} ms, a question takes {watch.Elapsed.TotalMilliseconds:0.000} µs, {perSong:0} bytes for a song");
        Assert.Equal(songs, store.Index.Blocks.Count);
        // Two lists with room to grow: a multiple of this would mean that results are kept in memory.
        Assert.InRange(perSong, 0, 300);
    }
}

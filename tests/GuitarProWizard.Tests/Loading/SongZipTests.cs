using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A wrong check number in a song's zip is put right before it is read: .NET 11 refuses it (SS-QB-C16-D01).</summary>
public class SongZipTests
{
    private const int ListChecksum = 16;

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    /// <summary>The same file with a wrong number in each line of its list.</summary>
    private static byte[] WithWrongChecksums(byte[] bytes)
    {
        byte[] wrong = [.. bytes];
        for (int place = 0; (place = Next(wrong, place)) >= 0; place++)
        {
            wrong[place + ListChecksum] ^= 0xFF;
        }

        return wrong;
    }

    private static int Next(byte[] bytes, int from)
    {
        int found = bytes.AsSpan(from).IndexOf("PK\u0001\u0002"u8);
        return found < 0 ? -1 : from + found;
    }

    private static Dictionary<string, (uint Stored, uint Right)> Checksums(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(SongZip.WithRightChecksums(bytes)), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var content = new MemoryStream();
            using var from = entry.Open();
            from.CopyTo(content);
            return (entry.Crc32, Crc32.Of(content.ToArray()));
        });
    }

    [Fact]
    public void TheCheckNumber_IsTheKnownOne()
    {
        Assert.Equal(0xCBF43926u, Crc32.Of("123456789"u8));
        Assert.Equal(0xCBF43926u, Crc32.Of(Crc32.Of("1234"u8), "56789"u8));
    }

    [Fact]
    public void WrongNumbers_ArePutRight_AndRightOnesLeaveTheBytesAlone()
    {
        byte[] right = Zip(("Content/score.gpif", "<GPIF/>"), ("VERSION", "7.0"), ("empty", ""));

        Assert.Same(right, SongZip.WithRightChecksums(right));
        Assert.Equal(right, SongZip.WithRightChecksums(WithWrongChecksums(right)));
    }

    [Fact]
    public void WhatCannotBeFollowed_IsLeftAsItIs()
    {
        byte[] cut = Zip(("VERSION", "7.0"))[..^30];
        byte[] text = Encoding.UTF8.GetBytes("no zip");

        Assert.Same(cut, SongZip.WithRightChecksums(cut));
        Assert.Same(text, SongZip.WithRightChecksums(text));
    }

    [Fact]
    public void TheFileAlphaTabWrites_GetsTheRightNumbers()
    {
        var written = AlphaTabBytes.ExportGuitarPro(TestSongs.FromAlphaTex(":4 0.6 2.6 3.6 5.6 |"));

        var checksums = Checksums(written);

        Assert.NotEmpty(checksums);
        Assert.All(checksums.Values, numbers => Assert.Equal(numbers.Right, numbers.Stored));
    }

    [Fact]
    public void ASongWithWrongNumbers_OpensAsBefore()
    {
        byte[] saved = GuitarProWizard.Core.Export.GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(":4 0.6 2.6 3.6 5.6 |"));

        var score = ScoreReader.Load(WithWrongChecksums(saved));

        Assert.Equal([0d, 2, 3, 5], ScoreFacts.AllNotes(score).Select(note => note.Fret));
    }
}

using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A file dropped on the Editor is told by its first bytes, and the common neighbours of a song file get their own sentence.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DroppedFileTests : IDisposable
{
    private readonly TempFolder folder = new("dropped");

    public void Dispose() => folder.Dispose();

    private string FileOf(string name, byte[] bytes)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    [Theory]
    [InlineData("song")]
    [InlineData("song.zip")]
    public void AGuitarProSongUnderAnotherName_IsASong(string name)
    {
        byte[] song = GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(":4 3.5 r r r |"));

        Assert.Equal("", ReadFailures.DroppedRefusal(FileOf(name, song)));
    }

    [Fact]
    public void AnOldGuitarProSongUnderAnotherName_IsASong()
    {
        byte[] head = [24, .. "FICHIER GUITAR PRO v5.00"u8.ToArray(), .. new byte[60]];

        Assert.Equal("", ReadFailures.DroppedRefusal(FileOf("song.bak", head)));
    }

    [Theory]
    [InlineData("picture.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 })]
    [InlineData("paper.pdf", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 1, 2, 3 })]
    [InlineData("random.bin", new byte[] { 7, 250, 3, 0, 9, 200, 1, 99 })]
    public void AFileThatIsNoSong_IsRefusedWithItsReason(string name, byte[] bytes)
    {
        Assert.StartsWith("This is not a Guitar Pro, MIDI or MusicXML file", ReadFailures.DroppedRefusal(FileOf(name, bytes)));
    }

    [Fact]
    public void AFileWithNothingInIt_IsRefusedWithItsReason()
    {
        Assert.Equal(ReadFailures.Empty, ReadFailures.DroppedRefusal(FileOf("nothing", [])));
        Assert.Equal(ReadFailures.OnlyZeros, ReadFailures.DroppedRefusal(FileOf("zeros", new byte[600])));
    }

    [Fact]
    public void AZipWithSongs_AsksToBeUnzipped()
    {
        string songs = FileOf("songs.zip", Zip(("one.gp", "a"), ("two.gp", "b")));
        string xml = FileOf("xml.zip", Zip(("one.xml", "<score-partwise version=\"4.0\"><part-list/></score-partwise>")));

        Assert.Equal("songs.zip: " + ReadFailures.ZipOfSongs, EditorSongs.Open(songs, "", "").Message);
        Assert.Equal("xml.zip: " + ReadFailures.ZipOfSongs, EditorSongs.Open(xml, "", "").Message);
    }

    [Fact]
    public void TheNeighboursOfASongFile_GetTheirOwnSentence()
    {
        string museScore = FileOf("song.mscz", Zip(("META-INF/container.xml", "<container/>"), ("song.mscx", "<museScore/>")));
        string powerTab = FileOf("song.ptb", [.. Encoding.ASCII.GetBytes("ptab"), 4, 0, 1, 2, 3, 200]);
        string word = FileOf("letter.docx", Zip(("word/document.xml", "<w:document xmlns:w=\"w\"/>")));

        Assert.Equal("song.mscz: " + ReadFailures.CannotReadKind(".mscz"), EditorSongs.Open(museScore, "", "").Message);
        Assert.Equal("song.ptb: " + ReadFailures.CannotReadKind(".ptb"), EditorSongs.Open(powerTab, "", "").Message);
        Assert.Equal("letter.docx: " + ReadFailures.NotASong(""), EditorSongs.Open(word, "", "").Message);
    }

    [Fact]
    public void TheApp_RefusesADroppedFileBeforeItOpensIt_AndSaysWhereARecordingBelongs()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "public void OpenDropped(");

        Assert.Contains("ReadFailures.DroppedRefusal(path)", method, StringComparison.Ordinal);
        Assert.Contains("Message = BackingAudioText.NeedsSong;", AppSource.File("ViewModels", "EditorViewModel.BackingAudio.cs"), StringComparison.Ordinal);
    }
}

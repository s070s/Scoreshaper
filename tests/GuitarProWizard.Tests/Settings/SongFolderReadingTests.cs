using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The tunings and keys of the songs folder: what is left out is said, and only new, changed and unread songs are opened again.</summary>
public class SongFolderReadingTests
{
    private static readonly DateTime Changed = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static SongStamp Song(string name, long size = 10) => new(name, size, Changed);

    [Theory]
    [InlineData(1, 0, 0, false, "Tunings and keys found in 1 song.")]
    [InlineData(3, 0, 0, false, "Tunings and keys found in 3 songs.")]
    [InlineData(3, 0, 0, true, "Tunings and keys of the first 3 songs.")]
    [InlineData(3, 1, 0, false, "Tunings and keys found in 2 of 3 songs; 1 is only in the cloud.")]
    [InlineData(5, 2, 0, false, "Tunings and keys found in 3 of 5 songs; 2 are only in the cloud.")]
    [InlineData(3, 0, 1, false, "Tunings and keys found in 2 of 3 songs; 1 could not be read.")]
    [InlineData(5, 2, 2, false, "Tunings and keys found in 1 of 5 songs; 2 are only in the cloud, 2 could not be read.")]
    [InlineData(5, 0, 2, true, "Tunings and keys found in 3 of the first 5 songs; 2 could not be read.")]
    public void TheSentence_SaysHowManySongsWereRead_AndWhyTheOthersWereNot(int songs, int onlyInCloud, int notRead, bool isOnlyTheFirst, string sentence)
    {
        Assert.Equal(sentence, SongFolderReading.Sentence(songs, onlyInCloud, notRead, isOnlyTheFirst));
    }

    [Fact]
    public void ASongThatCannotBeRead_IsCounted_AndOnlyItIsOpenedAgain()
    {
        var reading = new SongFolderReading();
        var songs = new[] { Song("a"), Song("b"), Song("c") };
        var opened = new List<string>();
        FoundValues Read(string path)
        {
            lock (opened)
            {
                opened.Add(path);
            }

            return path == "b" ? throw new IOException("locked") : new FoundValues();
        }

        Assert.Equal(1, reading.Read(songs, Read, null, CancellationToken.None));
        Assert.Equal(["b"], reading.ToRead(songs).Select(song => song.Path));
        opened.Clear();
        Assert.Equal(1, reading.Read(songs, Read, null, CancellationToken.None));
        Assert.Equal(["b"], opened);
    }

    [Fact]
    public void ASongThatChanged_IsOpenedAgain_AndTheSameFolderOpensNothing()
    {
        var reading = new SongFolderReading();
        var songs = new[] { Song("a"), Song("b") };
        reading.Read(songs, _ => new FoundValues(), null, CancellationToken.None);

        Assert.Empty(reading.ToRead(songs));
        Assert.Equal(["b", "c"], reading.ToRead([Song("a"), Song("b", 11), Song("c")]).Select(song => song.Path));
    }

    [Fact]
    public void TheLibraryPage_SaysTheSentence_AndKeepsWhatItReadPerFolder()
    {
        string lookups = AppSource.File("ViewModels", "SongLookups.cs");

        Assert.Contains("ReadingSongsText = SongFolderReading.Sentence(files.Count, files.Count - onThisPc.Count, notRead, files.Count == MostSongsRead);", lookups);
        Assert.Contains("Dictionary<string, SongFolderReading>", lookups);
        Assert.DoesNotContain("finishedReadings", lookups);
    }
}

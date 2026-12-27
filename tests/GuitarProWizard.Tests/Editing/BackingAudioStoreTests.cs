using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The audio file a song plays along with is kept per song file in backing-audio.json (SS-ED4-AUDIO-READ), as the track colours are: no settings of a run are touched.</summary>
public sealed class BackingAudioStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "backing-audio-store-" + Guid.NewGuid().ToString("N"));

    public BackingAudioStoreTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string SongPath(string name) => Path.Combine(folder, name);

    [Fact]
    public void ThePathAndTheOffset_ComeBackForTheSameSong_AndNotForAnother()
    {
        var store = new BackingAudioStore(folder);
        store.Save(SongPath("a.gp"), @"C:\Music\band.mp3", 1.5);

        Assert.Equal(new BackingAudioEntry(@"C:\Music\band.mp3", 1.5), new BackingAudioStore(folder).Load(SongPath("a.gp")));
        Assert.Null(store.Load(SongPath("b.gp")));
    }

    private BackingAudioStore WithAudioFor(string songName)
    {
        var store = new BackingAudioStore(folder);
        store.Save(SongPath(songName), @"C:\Music\band.mp3", 2);
        return store;
    }

    [Theory]
    [InlineData("a.gp")]
    [InlineData("")]
    public void ASongWithoutAudio_SavedOverAFileWithAudio_TakesThatAudioAway(string openedName)
    {
        var store = WithAudioFor("b.gp");

        store.SongSaved(openedName.Length == 0 ? "" : SongPath(openedName), SongPath("b.gp"), inUse: null);

        Assert.Null(store.Load(SongPath("b.gp")));
    }

    [Fact]
    public void TheSongsOwnFile_SavedWhileItsAudioIsMissing_KeepsTheEntry()
    {
        var store = WithAudioFor("a.gp");

        store.SongSaved(SongPath("a.gp"), SongPath("A.GP"), inUse: null);

        Assert.Equal(new BackingAudioEntry(@"C:\Music\band.mp3", 2), store.Load(SongPath("a.gp")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherFile_GetsTheAudioOfTheSong(bool isInUse)
    {
        var store = WithAudioFor("a.gp");
        var entry = new BackingAudioEntry(@"C:\Music\band.mp3", 2);

        store.SongSaved(SongPath("a.gp"), SongPath("copy.gp"), isInUse ? entry : null);

        Assert.Equal(entry, store.Load(SongPath("copy.gp")));
        Assert.Equal(entry, store.Load(SongPath("a.gp")));
    }

    [Fact]
    public void TheSongsPath_IsTheKey_WhateverTheLetterCase()
    {
        var store = new BackingAudioStore(folder);
        store.Save(SongPath("Riff.GP"), @"C:\Music\band.wav", -2);

        Assert.Equal(-2, store.Load(SongPath("riff.gp"))!.OffsetSeconds);
    }

    [Fact]
    public void SavingAgain_ReplacesTheEntry_AndRemoveForgetsIt()
    {
        var store = new BackingAudioStore(folder);
        store.Save(SongPath("a.gp"), @"C:\Music\one.mp3", 0);
        store.Save(SongPath("a.gp"), @"C:\Music\two.flac", 3);
        store.Save(SongPath("b.gp"), @"C:\Music\three.wav", 0);

        Assert.Equal(new BackingAudioEntry(@"C:\Music\two.flac", 3), store.Load(SongPath("a.gp")));

        store.Remove(SongPath("a.gp"));

        Assert.Null(store.Load(SongPath("a.gp")));
        Assert.NotNull(store.Load(SongPath("b.gp")));
    }

    [Fact]
    public void ASongWithNoPath_RemembersNothing_AndRemovingWhatIsNotThereWritesNothing()
    {
        var store = new BackingAudioStore(folder);
        store.Save("", @"C:\Music\band.mp3", 0);
        store.Save(SongPath("a.gp"), "", 0);
        store.Remove(SongPath("a.gp"));

        Assert.Empty(Directory.GetFiles(folder));
        Assert.Null(store.Load(""));
    }

    [Fact]
    public void AFileThatCannotBeRead_MeansNoAudio_AndIsWrittenOverByTheNextSave()
    {
        File.WriteAllText(Path.Combine(folder, "backing-audio.json"), "{ not json");
        var store = new BackingAudioStore(folder);

        Assert.Null(store.Load(SongPath("a.gp")));

        store.Save(SongPath("a.gp"), @"C:\Music\band.mp3", 0);

        Assert.NotNull(store.Load(SongPath("a.gp")));
    }

    [Fact]
    public void ASavedOffsetOutOfRange_IsCutToTheRange()
    {
        File.WriteAllText(Path.Combine(folder, "backing-audio.json"),
            "{\"version\":1,\"songs\":{\"" + Path.GetFullPath(SongPath("a.gp")).ToUpperInvariant().Replace("\\", "\\\\") + "\":{\"path\":\"C:\\\\x.mp3\",\"offset\":99999}}}");

        Assert.Equal(BackingAudioStore.MostOffsetSeconds, new BackingAudioStore(folder).Load(SongPath("a.gp"))!.OffsetSeconds);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1.5", 1.5)]
    [InlineData("1,5", 1.5)]
    [InlineData(" -2 ", -2)]
    [InlineData("600", 600)]
    [InlineData("-600", -600)]
    [InlineData("-1500", -1500)]
    [InlineData("-10800", -10800)]
    public void AnOffsetIsANumberOfSeconds_WithACommaOrAPointForTheDecimals(string text, double expected)
    {
        Assert.True(BackingAudioStore.TryParseOffset(text, out double seconds));
        Assert.Equal(expected, seconds);
        Assert.Equal("", BackingAudioStore.CheckOffset(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("601")]
    [InlineData("-10801")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1.2.3")]
    public void AnythingElse_IsRefusedWithOneSentenceThatSaysWhatToType(string text)
    {
        Assert.False(BackingAudioStore.TryParseOffset(text, out _));
        Assert.Equal("Type a number of seconds from -10800 to 600, for example 0 or 1.5.", BackingAudioStore.CheckOffset(text));
    }

    [Fact]
    public void TheOffsetText_IsShortAndNeverUsesAComma()
    {
        Assert.Equal("0", BackingAudioStore.OffsetText(0));
        Assert.Equal("1.5", BackingAudioStore.OffsetText(1.5));
        Assert.Equal("-2.25", BackingAudioStore.OffsetText(-2.25));
        Assert.Equal("0.333", BackingAudioStore.OffsetText(1.0 / 3));
    }

    [Fact]
    public void TheOfferedStart_IsTheAddedFiles_ElseTheMissingFiles_ElseZero()
    {
        var added = new BackingAudioEntry(@"C:\Music\new.mp3", 1.5);
        var missing = new BackingAudioEntry(@"C:\Music\moved.mp3", -2.35);

        Assert.Equal(1.5, BackingAudioStore.OfferedStart(added, missing, null, @"C:\Music\other.mp3"));
        Assert.Equal(-2.35, BackingAudioStore.OfferedStart(null, missing, null, @"C:\Music\other.mp3"));
        Assert.Equal(0, BackingAudioStore.OfferedStart(null, null, null, @"C:\Music\other.mp3"));
    }

    [Fact]
    public void TheOfferedStart_OfTheFileTakenOffLast_IsItsOwnAgain()
    {
        var takenOff = new BackingAudioEntry(@"C:\Music\Band.mp3", -7.35);
        var replacement = new BackingAudioEntry(@"C:\Music\other.mp3", 2);

        Assert.Equal(-7.35, BackingAudioStore.OfferedStart(null, null, takenOff, @"c:\music\BAND.MP3"));
        Assert.Equal(-7.35, BackingAudioStore.OfferedStart(replacement, null, takenOff, takenOff.Path));
        Assert.Equal(0, BackingAudioStore.OfferedStart(null, null, takenOff, @"C:\Music\another.mp3"));
        // After another song was opened nothing is kept.
        Assert.Equal(0, BackingAudioStore.OfferedStart(null, null, null, takenOff.Path));
    }

    [Fact]
    public void AnEntryIsTheSame_OnlyWithTheSamePathAndStart()
    {
        var asked = new BackingAudioEntry(@"C:\Music\band.mp3", 1.5);

        Assert.True(BackingAudioStore.IsSameEntry(asked, new BackingAudioEntry(@"C:\Music\band.mp3", 1.5)));
        Assert.False(BackingAudioStore.IsSameEntry(asked, new BackingAudioEntry(@"C:\Music\new.mp3", 1.5)));
        Assert.False(BackingAudioStore.IsSameEntry(asked, new BackingAudioEntry(@"C:\Music\band.mp3", 2)));
        Assert.False(BackingAudioStore.IsSameEntry(asked, null));
    }

    [Fact]
    public void TheRemoveQuestion_NamesTheStartOnlyWhenOneWasSet()
    {
        Assert.EndsWith("The audio file itself is not deleted. Its Audio start was -7.35.", BackingAudioText.RemoveQuestion(-7.35), StringComparison.Ordinal);
        Assert.EndsWith("The audio file itself is not deleted.", BackingAudioText.RemoveQuestion(0), StringComparison.Ordinal);
    }
}

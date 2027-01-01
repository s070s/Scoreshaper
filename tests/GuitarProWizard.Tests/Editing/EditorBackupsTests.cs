using System.Diagnostics;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Playback;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

public class EditorBackupsTests(ITestOutputHelper output)
{
    private const string OneTrack = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | ";
    private const string LongSongBar = "0.6 2.6 3.6 0.6 | ";
    private const int LongSongBars = 300;
    // Wide: only against a write that has become far slower, never against a busy PC.
    private const int SlowestWriteMilliseconds = 30_000;

    private static Score Song() => TestSongs.FromAlphaTex(OneTrack);

    private static BackupInfo Saved(string folder, string name = "Test Track 03.gp") => new(Path.Combine(folder, name), "", name);

    private static string[] Copies(string backupFolder) => Directory.GetFiles(backupFolder, "*.gp");

    [Fact]
    public void Write_MakesAGuitarProCopyThatOpensAsTheSong()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);

        string problem = backups.Write(Saved(folder.Path), Song());

        Assert.Equal("", problem);
        Assert.Equal(8, GuitarProWizard.Core.Building.ScoreFacts.CountNotes(ScoreReader.LoadFile(Assert.Single(Copies(folder.Path)))));
        Assert.DoesNotContain(Directory.GetFiles(folder.Path), file => file.EndsWith(".saving", StringComparison.Ordinal));
    }

    [Fact]
    public void Write_ASongFromAudioKeepsItsNotesToCheckSoTheRestoredSongStaysOutOfRuns()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var unsure = new NoteMark(0, 0, 0, 40, 6, Sure: false, HeardAsPitch: 42, AfterBend: false);

        Assert.Equal("", backups.Write(Saved(folder.Path), Song(), new AudioCheck(Checked: false, [unsure])));
        var restored = EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path).Song;

        Assert.NotNull(restored);
        Assert.False(restored.AudioCheck!.Checked);
        Assert.Equal(unsure, Assert.Single(restored.AudioCheck.UnsureNotes));
    }

    [Fact]
    public void Write_AnOrdinarySongGetsNoCheckList()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);

        Assert.Equal("", backups.Write(Saved(folder.Path), Song()));
        var restored = EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path).Song;

        Assert.NotNull(restored);
        Assert.Null(restored.AudioCheck);
    }

    [Fact]
    public void Write_KeepsTheLastThreeCopiesOfASong()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);

        for (int round = 0; round < 5; round++)
        {
            Assert.Equal("", backups.Write(Saved(folder.Path), Song()));
        }

        var names = Copies(folder.Path).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(EditorBackups.KeepPerSong, names.Count);
        Assert.EndsWith(".000003.gp", names[0]);
        Assert.EndsWith(".000005.gp", names[^1]);
    }

    [Fact]
    public void Write_KeepsTheCopiesOfTwoSongsApart()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var first = Saved(Path.Combine(folder.Path, "one"));
        var second = Saved(Path.Combine(folder.Path, "two"));

        for (int round = 0; round < 4; round++)
        {
            backups.Write(first, Song());
            backups.Write(second, Song());
        }

        Assert.Equal(2 * EditorBackups.KeepPerSong, Copies(folder.Path).Length);
        Assert.Equal(2, Directory.GetFiles(folder.Path, "*.song").Length);
        Assert.Equal(2, backups.LeftOver().Count);
    }

    [Fact]
    public void Remove_DeletesTheCopiesOfThatSongOnly()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);
        var other = Saved(folder.Path, "Other.gp");
        backups.Write(saved, Song());
        backups.Write(saved, Song());
        backups.Write(other, Song());

        backups.Remove(saved);

        var left = backups.LeftOver();
        Assert.Equal(other.SongPath, Assert.Single(left).Info.SongPath);
        Assert.Single(Copies(folder.Path));
    }

    [Fact]
    public void RemoveFor_FindsTheCopiesByTheSongsPathOnly()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);
        backups.Write(saved, Song());

        backups.RemoveFor(saved.SongPath);

        Assert.Empty(backups.LeftOver());
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void LeftOver_FindsTheNewestCopyAfterACrashAndTheSongItBelongsTo()
    {
        using var folder = new TempFolder("backup");
        var saved = Saved(folder.Path);
        var newSong = new BackupInfo("", "abc123", "Untitled");
        new EditorBackups(folder.Path, isDemo: false).Write(saved, Song());
        new EditorBackups(folder.Path, isDemo: false).Write(saved, Song());
        new EditorBackups(folder.Path, isDemo: false).Write(newSong, Song());

        // A new instance is the next start of the app.
        var found = new EditorBackups(folder.Path, isDemo: false).LeftOver();

        Assert.Equal(2, found.Count);
        var forSaved = found.Single(backup => backup.Info.SongPath == saved.SongPath);
        Assert.EndsWith(".000002.gp", forSaved.FilePath);
        Assert.Equal("Test Track 03.gp", forSaved.Info.Name);
        Assert.Equal("abc123", found.Single(backup => backup.Info.SongPath.Length == 0).Info.NewSongId);
    }

    [Fact]
    public void For_MatchesASongByItsPathNotByItsName()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var inOne = Saved(Path.Combine(folder.Path, "one"));
        backups.Write(inOne, Song());

        Assert.NotNull(backups.For(inOne.SongPath));
        Assert.NotNull(backups.For(inOne.SongPath.ToUpperInvariant()));
        Assert.Null(backups.For(Path.Combine(folder.Path, "two", "Test Track 03.gp")));
    }

    [Fact]
    public void LeftOver_IgnoresAnInfoFileThatIsDamaged()
    {
        using var folder = new TempFolder("backup");
        File.WriteAllText(Path.Combine(folder.Path, "Broken-00000000.song"), "{ not json");
        File.WriteAllText(Path.Combine(folder.Path, "Empty-00000000.song"), "null");

        Assert.Empty(new EditorBackups(folder.Path, isDemo: false).LeftOver());
    }

    [Fact]
    public void Restore_OpensTheCopyAsTheSongWithItsOwnFileAndPlace()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        string songsFolder = Path.Combine(folder.Path, "songs");
        var saved = Saved(songsFolder);
        backups.Write(saved, Song());

        var result = EditorBackups.Restore(backups.LeftOver().Single(), songsFolder, Path.Combine(folder.Path, "save"));

        Assert.NotNull(result.Song);
        Assert.Equal(saved.SongPath, result.Song.FilePath);
        Assert.Equal(SongPlace.SongsFolder, result.Song.Place);
        Assert.Single(result.Song.Score.Tracks);
    }

    [Fact]
    public void Restore_OfANewSongHasNoFileYet()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        backups.Write(new BackupInfo("", "abc123", "Untitled"), Song());

        var result = EditorBackups.Restore(backups.LeftOver().Single(), "", "");

        Assert.Equal("", result.Song!.FilePath);
        Assert.Equal(SongPlace.New, result.Song.Place);
    }

    [Fact]
    public void Demo_WritesNoCopyAndOffersNone()
    {
        using var folder = new TempFolder("backup");
        new EditorBackups(folder.Path, isDemo: false).Write(Saved(folder.Path), Song());
        var demo = new EditorBackups(Path.Combine(folder.Path, "demo"), isDemo: true);

        Assert.Equal("", demo.Write(Saved(folder.Path), Song()));

        Assert.False(Directory.Exists(Path.Combine(folder.Path, "demo")));
        Assert.Empty(new EditorBackups(folder.Path, isDemo: true).LeftOver());
    }

    [Fact]
    public void Write_ReportsAFolderThatCannotBeMadeAndNeverThrows()
    {
        using var folder = new TempFolder("backup");
        string blocker = Path.Combine(folder.Path, "file");
        File.WriteAllText(blocker, "x");

        string problem = new EditorBackups(Path.Combine(blocker, "inside"), isDemo: false).Write(Saved(folder.Path), Song());

        Assert.StartsWith("The backup copy could not be written", problem);
    }

    [Fact]
    public void MakeCopy_ThenWrite_IsACopyThatOpensAsTheSong_AndACopyWithoutBytesWritesNoFile()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);

        var copy = EditorBackups.MakeCopy(Song());
        Assert.Equal("", copy.Problem);
        Assert.Equal("", backups.Write(Saved(folder.Path), copy));
        Assert.Equal(8, GuitarProWizard.Core.Building.ScoreFacts.CountNotes(ScoreReader.LoadFile(Assert.Single(Copies(folder.Path)))));

        Assert.Equal("why not", backups.Write(Saved(folder.Path, "Other.gp"), new BackupCopy(null, "why not")));
        Assert.Single(Copies(folder.Path));
    }

    [Fact]
    public void IsDue_NeedsUnsavedChangesThatNoCopyHoldsYetAndNeverInTheDemo()
    {
        Assert.True(EditorBackups.IsDue(demoEdition: false, hasUnsavedChanges: true, changedSinceBackup: true));
        Assert.False(EditorBackups.IsDue(false, hasUnsavedChanges: false, changedSinceBackup: true));
        Assert.False(EditorBackups.IsDue(false, hasUnsavedChanges: true, changedSinceBackup: false));
        Assert.False(EditorBackups.IsDue(demoEdition: true, true, true));
    }

    [Theory]
    [InlineData(-3, 1)]
    [InlineData(0, 1)]
    [InlineData(5, 5)]
    [InlineData(30, 30)]
    [InlineData(500, 30)]
    public void IntervalFor_StaysBetweenOneAndThirtyMinutes(int minutes, int expected) =>
        Assert.Equal(TimeSpan.FromMinutes(expected), EditorBackups.IntervalFor(minutes));

    [Fact]
    public void RestoreQuestion_SaysWhenTheCopyWasMade_AndWhetherTheSongFileHoldsOtherContent()
    {
        using var folder = new TempFolder("backup");
        string song = Path.Combine(folder.Path, "Test Track 03.gp");
        File.WriteAllText(song, "as opened");
        var stamp = FileStamp.Of(song)!;
        string copy = Path.Combine(folder.Path, "copy.gp");
        File.WriteAllText(copy, "copy");
        File.SetLastWriteTime(copy, new DateTime(2026, 12, 21, 18, 40, 0));
        var backup = new Backup(new BackupInfo(song, "", "Test Track 03.gp", stamp), copy);
        const string Changed = "changed by another program";

        string question = EditorBackups.RestoreQuestion(backup);
        Assert.StartsWith("Restore the unsaved changes of Test Track 03.gp?", question);
        Assert.Contains("Copy of 21 December, 18:40.", question);
        Assert.DoesNotContain(Changed, question);

        File.SetLastWriteTimeUtc(song, stamp.LastWriteUtc.AddHours(1));
        Assert.DoesNotContain(Changed, EditorBackups.RestoreQuestion(backup));

        File.WriteAllText(song, "saved elsewhere");
        File.SetLastWriteTimeUtc(song, stamp.LastWriteUtc.AddHours(-1));
        Assert.Contains(Changed, EditorBackups.RestoreQuestion(backup));
        Assert.DoesNotContain(Changed, EditorBackups.RestoreQuestion(backup with { Info = backup.Info with { Stamp = null } }));

        File.Delete(song);
        Assert.DoesNotContain(Changed, EditorBackups.RestoreQuestion(backup));
    }

    [Fact]
    public void MarkUnsaved_ShowsTheSongAsChangedUntilItIsSaved()
    {
        var history = new EditHistory(Song());
        Assert.False(history.IsModified);

        history.MarkUnsaved();
        Assert.True(history.IsModified);

        history.MarkSaved();
        Assert.False(history.IsModified);
    }

    [Fact]
    public void RenameAndDelete_DropTheCopiesOfTheSong()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(Path.Combine(folder.Path, "backups"), isDemo: false);
        string songFile = Path.Combine(folder.Path, "Song.gp");
        File.WriteAllText(songFile, "song");
        backups.Write(Saved(folder.Path, "Song.gp"), Song());
        var files = new SongFiles(path => { File.Delete(path); return ""; }, _ => true, false);
        var actions = new EditorFileActions(new AnsweringQuestions(), files, _ => true, false, backups);

        var outcome = actions.Delete(songFile, () => "");

        Assert.Equal(FileOutcomeKind.Deleted, outcome.Kind);
        Assert.Empty(backups.LeftOver());
    }

    [Fact]
    public void Rename_MovesTheCopiesToTheNewNameSoNoneIsOfferedForASongThatIsGone()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(Path.Combine(folder.Path, "backups"), isDemo: false);
        string songFile = Path.Combine(folder.Path, "Song.gp");
        File.WriteAllText(songFile, "song");
        backups.Write(Saved(folder.Path, "Song.gp"), Song());
        var files = new SongFiles(path => { File.Delete(path); return ""; }, _ => true, false);
        var actions = new EditorFileActions(new AnsweringQuestions("Renamed"), files, _ => true, false, backups);

        var outcome = actions.Rename(songFile, () => "");

        Assert.Equal(FileOutcomeKind.Renamed, outcome.Kind);
        Assert.False(File.Exists(songFile));
        Assert.Equal("Renamed.gp", Assert.Single(backups.LeftOver()).Info.Name);
        Assert.Null(backups.For(songFile));
    }

    [Fact]
    public void LeftOver_OffersAnOlderCopyWhenTheNewestCannotBeRead()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);
        backups.Write(saved, Song());
        backups.Write(saved, Song());
        File.WriteAllBytes(Copies(folder.Path).Order().Last(), []);

        var offer = Assert.Single(backups.LeftOver(out var unreadable));

        Assert.EndsWith(".000001.gp", offer.FilePath);
        Assert.Empty(unreadable);
        Assert.NotNull(EditorBackups.Restore(offer, folder.Path, folder.Path).Song);
    }

    [Fact]
    public void LeftOver_WhenEveryCopyOfASongIsDamagedOffersNoneAndSetsThemAside()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);
        backups.Write(saved, Song());
        backups.Write(saved, Song());
        backups.Write(Saved(folder.Path, "Other.gp"), Song());
        foreach (string copy in Directory.GetFiles(folder.Path, "Test Track*.gp"))
        {
            File.WriteAllText(copy, "damaged");
        }

        var offers = backups.LeftOver(out var unreadable);

        Assert.Equal("Other.gp", Assert.Single(offers).Info.Name);
        Assert.Equal("Test Track 03.gp", Assert.Single(unreadable));
        Assert.All(Directory.GetFiles(folder.Path, "Test Track*"), file => Assert.EndsWith(".unreadable", file));
        Assert.Equal(2, SetAside(folder.Path).Length);
        Assert.Single(backups.LeftOver(out var again));
        Assert.Empty(again);
    }

    [Fact]
    public void Write_ABigSongIsFastEnoughToDoWhileTheWindowWaits()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 " + string.Concat(Enumerable.Repeat(LongSongBar, LongSongBars)));
        backups.Write(Saved(folder.Path), score);

        // Another program can slow a single try, a slow write is slow every time: the fastest of three counts.
        const int tries = 3;
        var times = new List<long>();
        for (int count = 0; count < tries; count++)
        {
            var clock = Stopwatch.StartNew();
            string problem = backups.Write(Saved(folder.Path), score);
            times.Add(clock.ElapsedMilliseconds);
            Assert.Equal("", problem);
        }

        output.WriteLine($"Backup of {score.MasterBars.Count} bars: {string.Join(", ", times)} ms");
        Assert.Equal(LongSongBars, score.MasterBars.Count);
        Assert.True(times.Min() < SlowestWriteMilliseconds, $"{string.Join(", ", times)} ms");
    }

    [Fact]
    public void SpoiledBackups_AfterThreeSpoiledCopiesInARow_TheNextIsMadeOnTheWindowThread_ThenTheCountStartsAgain()
    {
        var spoiled = new SpoiledBackups();

        for (int copy = 1; copy <= SpoiledBackups.MostSpoiledInARow; copy++)
        {
            Assert.False(spoiled.IsNextMadeOnWindowThread);
            spoiled.Spoiled(byEdit: true);
        }

        Assert.True(spoiled.IsNextMadeOnWindowThread);
        spoiled.Reset();
        Assert.False(spoiled.IsNextMadeOnWindowThread);
    }

    [Fact]
    public void SpoiledBackups_ACopyMadeBetweenSpoiledOnes_StartsTheCountAgain()
    {
        var spoiled = new SpoiledBackups();

        spoiled.Spoiled(byEdit: true);
        spoiled.Spoiled(byEdit: true);
        spoiled.Reset();
        spoiled.Spoiled(byEdit: true);
        spoiled.Spoiled(byEdit: true);

        Assert.False(spoiled.IsNextMadeOnWindowThread);
        spoiled.Spoiled(byEdit: true);
        Assert.True(spoiled.IsNextMadeOnWindowThread);
    }

    private sealed class AnsweringQuestions(string? typedName = null) : IFileQuestions
    {
        public string? AskName(string question, string currentName, Func<string, string> check) => typedName ?? currentName;

        public bool Confirm(string question, string actionText) => true;

        public bool OpenSongHasChanges() => false;
    }

    [Fact]
    public void Write_TheFileThatNamesTheSongIsNotWrittenAgainWhileNothingInItChanged()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        backups.Write(Saved(folder.Path), Song());
        string infoFile = Assert.Single(Directory.GetFiles(folder.Path, "*.song"));
        var longAgo = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(infoFile, longAgo);

        Assert.Equal("", backups.Write(Saved(folder.Path), Song()));

        Assert.Equal(longAgo, File.GetLastWriteTimeUtc(infoFile));
    }

    [Fact]
    public void Remove_KeepsTheCopiesOfASongWhoseNameFileIsZeroFilled()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        backups.Write(Saved(folder.Path), Song());
        string infoFile = Assert.Single(Directory.GetFiles(folder.Path, "*.song"));
        File.WriteAllBytes(infoFile, new byte[80]);

        backups.Remove(Saved(folder.Path));

        Assert.Single(Copies(folder.Path));
        Assert.True(File.Exists(infoFile));
    }

    [Fact]
    public void LeftOver_AZeroFilledNameFileIsSaidAndTheCopiesStay()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        backups.Write(Saved(folder.Path), Song());
        File.WriteAllBytes(Assert.Single(Directory.GetFiles(folder.Path, "*.song")), new byte[80]);

        var offers = backups.LeftOver(out var unreadable, out var damaged);

        Assert.Empty(offers);
        Assert.Empty(unreadable);
        Assert.Contains("Test Track 03 cannot be offered", Assert.Single(damaged));
        Assert.Single(Copies(folder.Path));
    }

    [Fact]
    public void BackupWarning_ToldOnce_AgainAfterACopyWorkedOrForAnotherSong()
    {
        var warning = new BackupWarning();

        Assert.Equal("full", warning.Next("full"));
        Assert.Equal("", warning.Next("full"));
        Assert.Equal("", warning.Next(""));
        Assert.Equal("full", warning.Next("full"));
        warning.AnotherSong();
        Assert.Equal("full", warning.Next("full"));
    }

    [Fact]
    public void Write_ACopyThatCannotBeWritten_SaysToSaveTheSongAndKeepsTheReason()
    {
        using var folder = new TempFolder("backup");
        // A file where the backup folder should be.
        string blocked = Path.Combine(folder.Path, "blocked");
        File.WriteAllText(blocked, "");
        var backups = new EditorBackups(blocked, isDemo: false);

        string problem = backups.Write(Saved(folder.Path), Song());

        Assert.StartsWith("The backup copy could not be written: ", problem);
        Assert.EndsWith("Save the song now.", problem);
        Assert.NotNull(backups.LastError);
    }

    [Fact]
    public void Restore_ACopyKeepsTheStampOfTheSongsFile_AlsoAfterARename()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var stamp = FileStamp.Of([1, 2, 3], new DateTime(2026, 12, 23, 14, 5, 0, DateTimeKind.Utc));
        var info = Saved(folder.Path) with { Stamp = stamp };
        Assert.Equal("", backups.Write(info, Song()));
        Assert.Equal(stamp, EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, "").Song!.Stamp);

        backups.MoveTo(info.SongPath, Path.Combine(folder.Path, "Renamed.gp"));

        Assert.Equal(stamp, backups.LeftOver().Single().Info.Stamp);
    }

    [Fact]
    public void Rename_ThrowsAwayTheCopyStillBeingMadeUnderTheOldName()
    {
        // The view model is in the app, which the tests do not reference: its two lines are read as text.
        string files = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "ViewModels", "EditorViewModel.Files.cs"));
        string moveOpenSong = files[files.IndexOf("private void MoveOpenSongTo", StringComparison.Ordinal)..files.IndexOf("private void ChangeFile", StringComparison.Ordinal)];
        string backupsSource = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "ViewModels", "EditorViewModel.Backups.cs"));

        Assert.Contains("backupRound++;", moveOpenSong, StringComparison.Ordinal);
        Assert.Contains("if (round != backupRound)", backupsSource, StringComparison.Ordinal);
    }

    [Fact]
    public void Restore_ACopyWithoutAStamp_HasNone()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        Assert.Equal("", backups.Write(Saved(folder.Path), Song()));

        Assert.Null(EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, "").Song!.Stamp);
    }

    [Fact]
    public void LeftOver_OffersAnOlderCopyWhenTheNewestHoldsOnlyZeros()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);
        backups.Write(saved, Song());
        backups.Write(saved, Song());
        File.WriteAllBytes(Copies(folder.Path).Order().Last(), new byte[20_000]);

        var offer = Assert.Single(backups.LeftOver(out var unreadable));

        Assert.EndsWith(".000001.gp", offer.FilePath);
        Assert.Empty(unreadable);
    }
    private static string[] SetAside(string backupFolder) => Directory.GetFiles(backupFolder, "*.unreadable");

    private static void Damage(string backupFolder)
    {
        foreach (string copy in Copies(backupFolder))
        {
            File.WriteAllText(copy, "damaged");
        }
    }

    [Fact]
    public void SetAsideCopies_StayWhenTheSongsCopiesAreRemoved()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);
        backups.Write(saved, Song());
        backups.Write(saved, Song());
        Damage(folder.Path);
        Assert.Empty(backups.LeftOver());
        backups.Write(saved, Song());

        backups.Remove(saved);

        Assert.Empty(Copies(folder.Path));
        Assert.Equal(2, SetAside(folder.Path).Length);
    }

    [Fact]
    public void ACopyOfTheSameName_SetAsideTwice_IsKeptBothTimes_AndTheMessageNamesTheFolder()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var saved = Saved(folder.Path);

        for (int round = 0; round < 2; round++)
        {
            backups.Write(saved, Song());
            Damage(folder.Path);
            Assert.Empty(backups.LeftOver());
        }

        Assert.Equal(2, SetAside(folder.Path).Length);
        Assert.Equal($"The backup copy of Old.gp could not be read. It was set aside in {folder.Path}.", backups.UnreadableMessage("Old.gp"));
    }

    [Fact]
    public void TrimSetAside_KeepsTheTwentySetAsideLast_WhateverTheirDatesSay()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        for (int number = 1; number <= 25; number++)
        {
            string file = Path.Combine(folder.Path, FormattableString.Invariant($"Song-1A2B3C4D.000001.{number:D4}.unreadable"));
            File.WriteAllText(file, "damaged");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(number == 6 ? -365 : 365));
        }

        backups.LeftOver();
        Assert.Equal(25, SetAside(folder.Path).Length);
        backups.TrimSetAside();

        var numbers = SetAside(folder.Path).Select(file => Path.GetFileNameWithoutExtension(file)[^4..]).Order().ToList();
        Assert.Equal(20, numbers.Count);
        Assert.Equal("0006", numbers[0]);
    }

    [Fact]
    public void TheApp_TrimsTheSetAsideCopies_BeforeItLooksForCopies()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.Backups.cs"), "public bool OfferLeftOverBackups(");

        Assert.Contains("backups.TrimSetAside();", method, StringComparison.Ordinal);
        Assert.Contains("CutSaves.Finish(", method, StringComparison.Ordinal);
        Assert.True(method.IndexOf("backups.TrimSetAside();", StringComparison.Ordinal) < method.IndexOf("backups.LeftOver(", StringComparison.Ordinal));
        Assert.True(method.IndexOf("CutSaves.Finish(", StringComparison.Ordinal) < method.IndexOf("backups.LeftOver(", StringComparison.Ordinal));
    }

}

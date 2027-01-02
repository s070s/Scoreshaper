using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class EditorSavingTests
{
    private const string OneTrack = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | ";
    private const string SongsFolder = @"C:\Music\Songs";
    private const string SaveFolder = @"C:\Music\Made";

    private static TestEditCommand Change(string description = "Set fret", int fret = 7) =>
        new(0, 0, 0, beat => beat.Notes[0].Fret = fret, description);

    // ----- The saved point of the history: the blue dot -----

    [Fact]
    public void History_IsCleanWhenOpened_ModifiedAfterAChange_CleanAgainAfterSaving()
    {
        var history = new EditHistory(TestSongs.FromAlphaTex(OneTrack));
        Assert.False(history.IsModified);

        history.Do(Change());
        Assert.True(history.IsModified);

        history.MarkSaved();
        Assert.False(history.IsModified);
    }

    [Fact]
    public void History_UndoBackToTheSavedPointIsClean_AndRedoIsModifiedAgain()
    {
        var history = new EditHistory(TestSongs.FromAlphaTex(OneTrack));
        history.Do(Change());
        history.MarkSaved();

        history.Do(Change("Set fret again", 9));
        Assert.True(history.IsModified);
        history.Undo();
        Assert.False(history.IsModified);
        history.Redo();
        Assert.True(history.IsModified);
    }

    [Fact]
    public void History_UndoPastTheSavedPointIsModified()
    {
        var history = new EditHistory(TestSongs.FromAlphaTex(OneTrack));
        history.Do(Change());
        history.MarkSaved();

        history.Undo();

        Assert.True(history.IsModified);
    }

    [Fact]
    public void History_ANewChangeAfterUndoingPastTheSavedPointIsNotTheSavedPoint_EvenWithTheSameStepCount()
    {
        var history = new EditHistory(TestSongs.FromAlphaTex(OneTrack));
        history.Do(Change());
        history.MarkSaved();
        history.Undo();

        history.Do(Change("Another change", 4));

        Assert.Equal(1, history.UndoSteps);
        Assert.True(history.IsModified);
    }

    [Fact]
    public void Toolbar_ShowsTheBlueDotFromTheHistory()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneTrack), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        Assert.False(toolbar.HasUnsavedChanges);

        screen.Apply(Change());
        Assert.True(toolbar.HasUnsavedChanges);

        screen.History.MarkSaved();
        Assert.False(toolbar.HasUnsavedChanges);
        screen.Dispose();
    }

    // ----- Which step a save takes -----

    [Fact]
    public void StepFor_Demo_BlocksEverySave_EvenOverAnExistingSong()
    {
        using var folder = new TempFolder("demo-save");
        string path = Path.Combine(folder.Path, "Song.gp");
        File.WriteAllText(path, "old");

        Assert.Equal(SaveStep.Blocked, EditorSaving.StepFor(path, isDemo: true));
        Assert.Equal(SaveStep.Blocked, EditorSaving.StepFor("", isDemo: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Song.gp5")]
    [InlineData("Song.musicxml")]
    public void StepFor_ANewSongOrAnotherFileType_ChoosesAFileFirst(string path)
    {
        Assert.Equal(SaveStep.ChooseFile, EditorSaving.StepFor(path, isDemo: false));
    }

    [Fact]
    public void StepFor_AnExistingSongAsksFirst_ANewNameWritesAtOnce()
    {
        using var folder = new TempFolder("save-step");
        string path = Path.Combine(folder.Path, "Song.gp");
        File.WriteAllText(path, "old");

        Assert.Equal(SaveStep.AskSaveOver, EditorSaving.StepFor(path, isDemo: false));
        Assert.Equal(SaveStep.Write, EditorSaving.StepFor(Path.Combine(folder.Path, "New.mid"), isDemo: false));
    }

    // ----- The questions -----

    [Fact]
    public void SaveOverQuestion_NamesTheFile_AndSaysTheOldVersionGoesToTheRecycleBin()
    {
        string question = EditorSaving.SaveOverQuestion(Path.Combine(SongsFolder, "Test Track 03.gp"), SongsFolder, SaveFolder, hasRecycleBin: true);

        var (title, body) = DialogText.Split(question);
        Assert.Equal("Save over Test Track 03.gp?", title);
        Assert.Equal("This song is in your songs folder. The old version goes to the Recycle Bin, so you can get it back from there."
            + EditorFiles.FolderSentence(Path.Combine(SongsFolder, "Test Track 03.gp")), body);
    }

    [Fact]
    public void SaveOverQuestion_OnADriveWithoutARecycleBin_SaysTheOldVersionIsDeletedForGood()
    {
        string question = EditorSaving.SaveOverQuestion(Path.Combine(SongsFolder, "Test Track 03.gp"), SongsFolder, SaveFolder, hasRecycleBin: false);

        var (_, body) = DialogText.Split(question);
        Assert.Contains("deleted for good", body);
        Assert.DoesNotContain("get it back", body);
    }

    [Theory]
    [InlineData(@"C:\Music\Made\A.gp", "the folder where ScoreShaper saves its songs")]
    [InlineData(@"D:\Other\A.gp", "another folder")]
    public void SaveOverQuestion_SaysWhereTheSongIs(string path, string place)
    {
        Assert.Contains($"This song is in {place}.", EditorSaving.SaveOverQuestion(path, SongsFolder, SaveFolder, hasRecycleBin: true));
    }

    private const string Lost = "Effects in this file cannot be kept.";

    [Fact]
    public void SaveOverQuestion_WithSomethingThatCannotBeKept_SaysSo()
    {
        string question = EditorSaving.SaveOverQuestion(Path.Combine(SongsFolder, "A.gp"), SongsFolder, SaveFolder, hasRecycleBin: true, Lost);

        var (_, body) = DialogText.Split(question);
        Assert.EndsWith($"get it back from there. {Lost}{EditorFiles.FolderSentence(Path.Combine(SongsFolder, "A.gp"))}", body);
    }

    [Theory]
    [InlineData("", "Save over it", "Save as a new song", false)]
    [InlineData(Lost, "Save as a new song", "Save over it", true)]
    public void SaveOverAnswers_SuggestTheNewSong_OnlyWhenSomethingCannotBeKept(string lost, string first, string second, bool isNewSongFirst)
    {
        Assert.Equal(new SaveOverAnswers(first, second, isNewSongFirst), EditorSaving.AnswersFor(lost));
    }

    [Fact]
    public void SaveUnderANewName_PutsWhatTheOpenedFileHoldsBehindTheSavedLine()
    {
        using var folder = new TempFolder("lost");
        string opened = GuitarProFiles.Write(folder, "old.gp", GuitarProFiles.RealisticSound);
        string target = Path.Combine(folder.Path, "new.gp");

        string lost = EditorSaving.LostFromOpenedFile(opened, target);

        Assert.Equal("Guitar Pro's own sounds in this file cannot be kept.", lost);
        Assert.Equal($"Saved new.gp. Rounded. {lost}", EditorSaving.SavedNotice(EditorSaving.SavedLine(target, isCopy: false), "Rounded.", lost));
        Assert.Equal($"Saved a copy as new.gp. {lost}", EditorSaving.SavedNotice(EditorSaving.SavedLine(target, isCopy: true), "", lost));
        Assert.Equal("", EditorSaving.LostFromOpenedFile(opened, opened));
        Assert.Equal("", EditorSaving.LostFromOpenedFile(opened, Path.Combine(folder.Path, "new.mid")));
        Assert.Equal("", EditorSaving.LostFromOpenedFile("", target));
    }

    [Fact]
    public void LeaveQuestion_AsksToSaveChangesToTheFile()
    {
        var (title, body) = DialogText.Split(EditorSaving.LeaveQuestion("Test Track 03.gp", isDemo: false));

        Assert.Equal("Save changes to Test Track 03.gp?", title);
        Assert.Contains("lost", body);
    }

    [Fact]
    public void LeaveQuestion_InTheDemo_OffersNoSave_AndGivesTheDemoLine()
    {
        string question = EditorSaving.LeaveQuestion("Test Track 03.gp", isDemo: true);

        Assert.DoesNotContain("Save changes", question);
        Assert.Contains(EditorSaving.DemoLine, question);
        Assert.Equal("The Demo Editor does not save, export or print. The full version does.", EditorSaving.DemoLine);
    }

    // ----- Names and file types of Save as -----

    [Fact]
    public void NameOf_IsTheFileName_OrTheTitleOfANewSong()
    {
        Assert.Equal("Song.gp", EditorSaving.NameOf(@"C:\Music\Songs\Song.gp", "Title"));
        Assert.Equal("My tune", EditorSaving.NameOf("", "My tune"));
        Assert.Equal("Untitled", EditorSaving.NameOf("", "  "));
    }

    [Theory]
    [InlineData(true, "m/Song easy 1.gp", "Song", "Song easy 1.gp - ScoreShaper 2.10.0")]
    [InlineData(true, "m/Song easy 2.gp", "Song", "Song easy 2.gp - ScoreShaper 2.10.0")]
    [InlineData(true, "", "My tune", "My tune - ScoreShaper 2.10.0")]
    [InlineData(false, "m/Song easy 1.gp", "Song", "ScoreShaper 2.10.0")]
    [InlineData(false, "", "", "ScoreShaper 2.10.0")]
    public void TheWindowTitle_NamesTheOpenFileFirst(bool showsSong, string path, string title, string expected) =>
        Assert.Equal(expected, EditorSaving.WindowTitle(showsSong, path, title, "ScoreShaper 2.10.0"));

    [Fact]
    public void ThePlaceBesideTheTitle_TellsTheWholePath()
    {
        Assert.Equal("m/Song.gp", EditorSaving.FileTip("m/Song.gp"));
        Assert.Equal("New song, not saved yet", EditorSaving.FileTip(""));
        Assert.Contains("ToolTip=\"{Binding FileTip}\" AutomationProperties.HelpText=\"{Binding FileTip}\"", AppSource.File("EditorView.xaml"));
    }

    [Theory]
    [InlineData(@"C:\Music\Song.gp", "T", false, "Song.gp")]
    [InlineData(@"C:\Music\Song.mid", "T", false, "Song.mid")]
    [InlineData(@"C:\Music\Song.gp", "T", true, "Song copy.gp")]
    [InlineData(@"C:\Music\Song.gp5", "T", false, "Song.gp")]
    [InlineData("", "Live: take 2", false, "Live_ take 2.gp")]
    public void SuggestedName_KeepsTheSaveableType_OtherwiseGuitarPro(string path, string title, bool isCopy, string expected)
    {
        Assert.Equal(expected, EditorSaving.SuggestedName(path, title, isCopy));
    }

    [Theory]
    [InlineData(@"C:\Music\New", 1, @"C:\Music\New.gp")]
    [InlineData(@"C:\Music\New", 2, @"C:\Music\New.mid")]
    [InlineData(@"C:\Music\New.mid", 1, @"C:\Music\New.mid")]
    [InlineData(@"C:\Music\New.GP", 2, @"C:\Music\New.GP")]
    [InlineData(@"C:\Music\New", 9, @"C:\Music\New.mid")]
    public void TargetPath_TheTypedEndingWins_ElseTheChosenFileTypeIsAdded(string chosen, int choice, string expected)
    {
        Assert.Equal(expected, EditorSaving.TargetPath(chosen, choice));
    }

    [Fact]
    public void SavedLine_SaysSavedOrSavedACopy()
    {
        Assert.Equal("Saved Song.gp.", EditorSaving.SavedLine(@"C:\Music\Song.gp", isCopy: false));
        Assert.Equal("Saved a copy as Song copy.gp.", EditorSaving.SavedLine(@"C:\Music\Song copy.gp", isCopy: true));
    }

    // ----- The side panel's note fields (the entry sound) -----

    [Theory]
    [InlineData(PanelField.String, true)]
    [InlineData(PanelField.Fret, true)]
    [InlineData(PanelField.Length, true)]
    [InlineData(PanelField.TrackName, false)]
    [InlineData(PanelField.Tempo, false)]
    public void IsNoteField_IsTheThisNoteGroup(PanelField field, bool expected)
    {
        Assert.Equal(expected, EditorSidePanel.IsNoteField(field));
    }

    // ----- The folder of a picked file and the older file that stays (R15-U01-001, R15-U01-002) -----

    [Theory]
    [InlineData(@"C:\Music\Practice\Song.gp", false, "Saved Song.gp in Practice.")]
    [InlineData(@"C:\Music\Practice\Song copy.gp", true, "Saved a copy as Song copy.gp in Practice.")]
    [InlineData(@"C:\Music\Practice\Song.mid", false, "Saved Song.mid in Practice.")]
    [InlineData(@"E:\Song.gp", false, "Saved Song.gp in E:\\.")]
    public void SavedLine_OfAPickedFile_NamesTheFolder(string path, bool isCopy, string expected)
    {
        Assert.Equal(expected, EditorSaving.SavedLine(path, isCopy, isPicked: true));
    }

    private static string OlderSong(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, "old");
        return path;
    }

    private static string StillThere(string name) =>
        $" The old {name} is still in your songs folder and counts as a song of its own. To keep only the new one, delete the old one in the files panel.";

    [Theory]
    [InlineData("Ritual.gp")]
    [InlineData("Ritual corrected.gp")]
    public void Saved_AnOlderSongAsAGuitarProFile_SaysThatBothAreThere(string newName)
    {
        using var folder = new TempFolder("older");
        string opened = OlderSong(folder.Path, "Ritual.gp4");

        var saved = EditorSaving.Saved(opened, Path.Combine(folder.Path, newName), isCopy: false, isPicked: true, folder.Path, "");

        Assert.Equal($"Saved {newName} in {Path.GetFileName(folder.Path)}.{StillThere("Ritual.gp4")}", saved.Line);
        Assert.Equal(folder.Path, saved.Folder);
    }

    [Theory]
    [InlineData("Ritual.gp", "Ritual.gp", false)]
    [InlineData("Ritual.gp", "Other.gp", false)]
    [InlineData("Ritual.gp4", "Ritual.gp", true)]
    public void Saved_AGuitarProSongOrACopy_SaysNothingAboutAnOlderFile(string openedName, string newName, bool isCopy)
    {
        using var folder = new TempFolder("older");
        string opened = OlderSong(folder.Path, openedName);

        var saved = EditorSaving.Saved(opened, Path.Combine(folder.Path, newName), isCopy, isPicked: true, folder.Path, "");

        Assert.DoesNotContain("still in your songs folder", saved.Line);
    }

    [Fact]
    public void Saved_ANewSongAFileElsewhereOrAGoneFile_SaysNothingAboutAnOlderFile()
    {
        using var folder = new TempFolder("older");
        using var elsewhere = new TempFolder("older-elsewhere");
        string target = Path.Combine(folder.Path, "Ritual.gp");
        string outside = OlderSong(elsewhere.Path, "Ritual.gp4");

        Assert.DoesNotContain("The old", EditorSaving.Saved("", target, false, true, folder.Path, "").Line);
        Assert.DoesNotContain("The old", EditorSaving.Saved(outside, target, false, true, folder.Path, "").Line);
        Assert.DoesNotContain("The old", EditorSaving.Saved(Path.Combine(folder.Path, "Gone.gp4"), target, false, true, folder.Path, "").Line);
    }

    [Fact]
    public void Saved_APlainSave_KeepsTheShortLineWithoutAFolder()
    {
        var saved = EditorSaving.Saved(@"C:\Music\Song.gp", @"C:\Music\Song.gp", isCopy: false, isPicked: false, SongsFolder, SaveFolder);

        Assert.Equal(new SavedPlace("Saved Song.gp.", ""), saved);
    }

    // ----- What the file looked like (R8-U10-001) -----

    [Fact]
    public void FileStamp_ChangedOnlyByOtherContent_AndByAFileThatCannotBeRead()
    {
        using var folder = new TempFolder("stamp");
        string path = OlderSong(folder.Path, "Song.gp");
        var stamp = FileStamp.Of(path)!;
        Assert.False(stamp.IsChanged(path));

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1));
        Assert.False(stamp.IsChanged(path));
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.True(stamp.IsChanged(path));
        }

        File.WriteAllText(path, "new");
        // Two writes can fall into one tick of the clock, and "new" is as long as "old".
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(2));
        Assert.True(stamp.IsChanged(path));
    }

    [Fact]
    public void Open_KeepsAStampOfTheFile_AndAfterAWriteOfTheOwnFileTheStampIsTheNewOne()
    {
        using var folder = new TempFolder("stamp");
        string path = Path.Combine(folder.Path, "Song.atex");
        File.WriteAllText(path, OneTrack);
        var song = EditorSongs.Open(path, folder.Path, "").Song!;
        Assert.False(song.Stamp!.IsChanged(path));

        // The Editor's own save, or a copy saved onto the song's own file.
        File.WriteAllText(path, OneTrack + "1.6 |");

        Assert.True(song.Stamp.IsChanged(path));
        Assert.False(SongSaver.StampedAfterWrite(song, path).Stamp!.IsChanged(path));
        Assert.Same(song, SongSaver.StampedAfterWrite(song, Path.Combine(folder.Path, "Other.gp")));
    }

    [Fact]
    public void StepFor_OnlyTheGoneOwnFileIsAskedAbout()
    {
        using var folder = new TempFolder("gone");
        string there = OlderSong(folder.Path, "There.gp");
        string gone = Path.Combine(folder.Path, "Gone.gp");
        string noFolder = Path.Combine(folder.Path, "missing", "Gone.gp");

        Assert.Equal(SaveStep.AskSaveOver, EditorSaving.StepFor(there, false, there));
        Assert.Equal(SaveStep.AskSaveAgain, EditorSaving.StepFor(gone, false, gone));
        Assert.Equal(SaveStep.Write, EditorSaving.StepFor(gone, false, there));
        Assert.Equal(SaveStep.FolderMissing, EditorSaving.StepFor(noFolder, false, noFolder));
        Assert.Equal(SaveStep.ChooseFile, EditorSaving.StepFor("", false, ""));
        Assert.Equal(SaveStep.Blocked, EditorSaving.StepFor(gone, true, gone));
    }

    [Fact]
    public void TheApp_KeepsTheStampAfterAWrite_AndShowsTheFolderOfAPickedFile()
    {
        string write = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private bool Write(");

        Assert.Contains("openSong = SongSaver.StampedAfterWrite(openSong!, path);", write);
        Assert.Contains("SaveNoticeFolder = saved.Folder;", write);
        Assert.Contains("AutomationProperties.Name=\"Open folder of the saved file\"", AppSource.File("EditorView.xaml"));
    }

    [Fact]
    public void TheApp_TurnsTheSaveCommandsOffAndHoldsASongBackWhileOneIsRead()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("[NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(SaveAsCommand), nameof(SaveCopyCommand))]\n    private bool isOpening;", editor);
        Assert.Contains("private bool CanSaveByCommand => CanSave && !IsOpening;", editor);
        Assert.Contains("openings.ShowOrWait(ticket, () => ShowArrived(", AppSource.Method(editor, "private async Task ReadAndShow("));
        Assert.Contains("openings: openings", editor);
    }
    // ----- A temporary copy, and leaving for another page -----

    private static EditorSong SongAt(string path, SongPlace place) => new(TestSongs.FromAlphaTex(OneTrack), path, place, [], []);

    [Fact]
    public void ATemporaryCopy_HasNoPathForAPlainSave_SoSaveAsksForAFile()
    {
        string path = SaveFolder + @"\Song.gp";

        Assert.Equal("", EditorSaving.PlainSavePath(SongAt(path, SongPlace.TemporaryCopy)));
        Assert.Equal(SaveStep.ChooseFile, EditorSaving.StepFor(EditorSaving.PlainSavePath(SongAt(path, SongPlace.TemporaryCopy)), isDemo: false));
        Assert.Equal(path, EditorSaving.PlainSavePath(SongAt(path, SongPlace.Elsewhere)));
    }

    [Fact]
    public void SaveAs_OfATemporaryCopy_StartsInTheSongsFolder_ElseInDocuments()
    {
        using var songs = new TempFolder("startsongs");
        var copy = SongAt(SaveFolder + @"\Song.gp", SongPlace.TemporaryCopy);

        Assert.Equal(songs.Path, EditorSaving.StartFolder(copy, songs.Path, @"C:\Documents"));
        Assert.Equal(@"C:\Documents", EditorSaving.StartFolder(copy, "", @"C:\Documents"));
        using var made = new TempFolder("made");
        Assert.Equal(made.Path, EditorSaving.StartFolder(SongAt(Path.Combine(made.Path, "Song.gp"), SongPlace.SaveFolder), songs.Path, @"C:\Documents"));
    }

    [Fact]
    public void APageChange_NeverAsks_AndASongThatGoesAwayDoes()
    {
        Assert.False(EditorSaving.AsksBeforeLeaving(EditorLeaving.PageChange));
        Assert.True(EditorSaving.AsksBeforeLeaving(EditorLeaving.SongGoesAway));
    }

    [Fact]
    public void TheApp_AsksNothingAtAPageChange_AndSavesATemporaryCopyUnderAChosenName()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("Editor.ConfirmLeave(EditorLeaving.PageChange)", AppSource.File("ViewModels", "MainViewModel.FrontPage.cs"));
        Assert.Contains("!EditorSaving.AsksBeforeLeaving(leaving) ||", editor);
        Assert.Contains("viewModel.Editor.ConfirmLeaveAtSessionEnd() || !ConfirmLeaveAudio()", AppSource.File("MainWindow.xaml.cs"));
        Assert.Contains("SaveTo(EditorSaving.PlainSavePath(openSong), isCopy: false)", editor);
        Assert.Contains("SongPlace.TemporaryCopy => \"Temporary copy\"", editor);
        Assert.Contains("result.Song.Place != SongPlace.TemporaryCopy", editor);
        Assert.Contains("EditorSongs.OpeningNotice(result.Song)", editor);
    }
    [Theory]
    [InlineData("Song.gp", SaveStep.FolderMissing)]
    [InlineData("Song.mid", SaveStep.FolderMissing)]
    [InlineData("Song.gp5", SaveStep.ChooseFile)]
    public void StepFor_AFolderThatIsNotThere(string name, SaveStep expected)
    {
        using var folder = new TempFolder("gone-folder");

        Assert.Equal(expected, EditorSaving.StepFor(Path.Combine(folder.Path, "missing", name), isDemo: false));
    }

    [Fact]
    public void AFolderThatIsNotThere_IsNamed_AndTheFileWindowStartsInTheSongsFolder()
    {
        using var songs = new TempFolder("songs");
        string gone = Path.Combine(songs.Path, "missing");
        var song = SongAt(Path.Combine(gone, "Song.gp"), SongPlace.Elsewhere);

        Assert.Equal($"The folder of this song is not there: {gone}\n\nIf it is on a drive, connect the drive and save again. Or choose another place for the song.",
            EditorSaving.FolderMissingQuestion(song.FilePath));
        Assert.Equal(songs.Path, EditorSaving.StartFolder(song, songs.Path, @"C:\Documents"));
    }

    [Theory]
    [InlineData("Song.gp", "", "Song 2.gp")]
    [InlineData("Song.gp", "Song 2.gp", "Song 3.gp")]
    [InlineData("Song copy.gp", "", "Song copy 2.gp")]
    [InlineData("Song.mid", "", "Song 2.mid")]
    public void NextFreeName_NeverSuggestsTheRefusedName(string refused, string there, string expected)
    {
        string path = Path.Combine(@"C:\Songs", refused);

        Assert.Equal(expected, EditorSaving.NextFreeName(path, file => Path.GetFileName(file) == there));
    }

    [Fact]
    public void TheApp_SuggestsAFreeName_AndTheSaveWindowFollowsTheChosenType()
    {
        Assert.Contains("EditorSaving.NextFreeName(refusedPath, File.Exists)", AppSource.File("ViewModels", "EditorViewModel.cs"), StringComparison.Ordinal);
        Assert.Contains("DefaultExt = Path.GetExtension(suggestedName),", AppSource.Method(AppSource.File("Dialogs.cs"), "public static string? PickSavePath("), StringComparison.Ordinal);
    }

}

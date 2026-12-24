using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Editing;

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
        Assert.Equal("This song is in your songs folder. The old version goes to the Recycle Bin, so you can get it back from there.", body);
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
        Assert.EndsWith($"get it back from there. {Lost}", body);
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
        Assert.Equal($"Saved new.gp. Rounded. {lost}", EditorSaving.SavedNotice(target, isCopy: false, "Rounded.", lost));
        Assert.Equal($"Saved a copy as new.gp. {lost}", EditorSaving.SavedNotice(target, isCopy: true, "", lost));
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
        Assert.Equal("The Demo Editor does not save. The full version saves your songs.", EditorSaving.DemoLine);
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
}

using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Help;

[Collection(AlphaTabCollection.Name)]
public sealed class WindowsAndKeysFixTests
{
    [Theory]
    [InlineData(true, true, false, true, GuideLink.SettingsChapter)]
    [InlineData(true, false, false, false, GuideLink.SettingsChapter)]
    [InlineData(false, true, false, false, GuideLink.EditorChapter)]
    [InlineData(false, true, false, true, GuideLink.PianoRollChapter)]
    [InlineData(false, false, true, false, GuideLink.AudioChapter)]
    [InlineData(false, false, false, false, "")]
    public void F1_OpensTheChapterOfWhatIsOnShow(bool isSettingsOpen, bool isEditor, bool isAudio, bool rollHasKeyboard, string chapter)
    {
        Assert.Equal(chapter, GuideLink.ChapterFor(isSettingsOpen, isEditor, isAudio, rollHasKeyboard));
        Assert.Contains("GuideLink.ChapterFor(", AppSource.File("ViewModels", "MainViewModel.Help.cs"));
    }

    [Fact]
    public void AHeldArrowKey_EndsWithTheKeyboard_AndItsWaitingPlaceIsSent()
    {
        var held = new HeldSeek();
        held.KeyDown(isRepeat: false);
        Assert.True(held.FollowsPlayback);

        held.KeyDown(isRepeat: true);
        held.HoldBack();
        Assert.False(held.FollowsPlayback);

        Assert.True(held.EndHeldKey());
        Assert.True(held.FollowsPlayback);
        Assert.Contains("OnLostKeyboardFocus", AppSource.File("PartPreview.cs"));
    }

    [Fact]
    public void ALoopOnItsWay_StartsTheSoundAgain_WhenTheButtonGoesOff()
    {
        Assert.True(PracticeLoopCheck.MustStartAgain(hasAskedLoop: true, isLooping: false));
        Assert.True(PracticeLoopCheck.MustStartAgain(hasAskedLoop: false, isLooping: true));
        Assert.False(PracticeLoopCheck.MustStartAgain(hasAskedLoop: false, isLooping: false));
        Assert.Contains("askedLoop = IsLooping ? MarkedBars : null;", AppSource.File("ViewModels", "MainViewModel.Play.cs"));
    }

    [Theory]
    [InlineData(2, false, false, true)]
    [InlineData(1, false, false, false)]
    [InlineData(2, true, false, false)]
    [InlineData(2, false, true, false)]
    public void ADoubleClickOnAPartRow_OpensIt(int clickCount, bool isOnOwnControl, bool isSongRow, bool opens)
    {
        Assert.Equal(opens, ResultsClick.Opens(clickCount, isOnOwnControl, isSongRow));
        Assert.Contains("ResultsClick.Opens(eventArgs.ClickCount, isOwnClick, row.IsSongRow)", AppSource.File("MainWindow.xaml.cs"));
    }

    [Theory]
    [InlineData(0, "Tick at least one part to print.", 1, 40)]
    [InlineData(1, "Choose bars from 1 to 40, with the first bar before the last.", 30, 400)]
    [InlineData(1, "", 30, 40)]
    public void ThePrintWindow_SaysWhatCannotBePrinted(int parts, string sentence, int firstBar, int lastBar)
    {
        var score = TestSongs.FromAlphaTex("\\title \"P\" . " + string.Join(" | ", Enumerable.Repeat(":4 3.6 r r r", 40)));
        var request = new PrintRequest(Enumerable.Repeat<SongPart?>(null, parts).ToList(), ExportRange.BarRange, firstBar, lastBar);

        Assert.Equal(sentence, EditorPrint.Check(score, [], request, out _));
        Assert.Contains("check(Request)", AppSource.File("PrintWindow.xaml.cs"));
    }

    [Fact]
    public void ThePartTicks_DropAllTracks_WhenAPartIsTickedFirst()
    {
        var ticks = new PartTicks([SongParts.AllTracksName], onScreen: null);
        Assert.True(ticks.IsTicked(SongParts.AllTracksName));

        ticks.Set("Guitar", true);
        Assert.False(ticks.IsTicked(SongParts.AllTracksName));
        Assert.True(ticks.IsTicked("Guitar"));

        ticks.Set(SongParts.AllTracksName, true);
        Assert.True(ticks.IsTicked(SongParts.AllTracksName));
        Assert.True(ticks.IsTicked("Guitar"));
    }

    [Fact]
    public void ThePartTicks_KeepARememberedChoice_ButThePartOnScreenComesFirst()
    {
        var remembered = new PartTicks([SongParts.AllTracksName, "Guitar"], onScreen: null);
        remembered.Set("Bass", true);
        Assert.True(remembered.IsTicked(SongParts.AllTracksName));

        var shown = new PartTicks([SongParts.AllTracksName, "Guitar"], new SongPart("Bass", []));
        Assert.True(shown.IsTicked("Bass"));
        Assert.False(shown.IsTicked("Guitar"));
        Assert.False(shown.IsTicked(SongParts.AllTracksName));
    }

    [Theory]
    [InlineData(null, "Lessons", false)]
    [InlineData("Lessons", "Lessons", false)]
    [InlineData("Lessons", "Bass lessons", true)]
    public void EnterRenames_OnlyWhileAPickedPresetHasAnotherName(string? picked, string typed, bool isRename)
    {
        Assert.Equal(isRename, PresetNameRules.IsRenameDefault(picked, typed));
        Assert.Contains("PresetNameRules.IsRenameDefault(", AppSource.File("PresetNameWindow.xaml.cs"));
    }

    [Fact]
    public void ARun_TakesTheKeyboardOnlyInTheActiveWindow()
    {
        Assert.Contains("!IsKeyboardFocusWithin && IsActive)", AppSource.File("MainWindow.xaml.cs"));
    }

    [Fact]
    public void ASignKey_IsShownWithTheCharacterOfTheKeyboard()
    {
        var before = KeyCharacters.OfKeyboard;
        KeyCharacters.OfKeyboard = keyName => keyName == "Oem1" ? ";" : "";
        try
        {
            Assert.Equal(";", EditorKeys.DisplayName("Oem1", true));
            Assert.Equal("Oem8", EditorKeys.DisplayName("Oem8", true));
            Assert.Equal("P", EditorKeys.DisplayName("P", true));
        }
        finally
        {
            KeyCharacters.OfKeyboard = before;
        }

        Assert.Contains("DeadCharProcessedKey", AppSource.File("PressedKey.cs"));
    }

    [Fact]
    public void TheClosingQuestion_AndTheCountInTooltip_SayWhatHappens()
    {
        Assert.Contains("The run stops {MainViewModel.AfterThePartBeingWritten}. Files already written and the report are kept.", AppSource.File("MainWindow.xaml.cs"));
        Assert.Contains("Clicks before the music, from the next Play: one or two bars, as set in the Editor under More.", AppSource.File("MainWindow.xaml"));
    }

    [Theory]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, false)]
    public void TheMusic_TakesTheKeyboardFromAGoneButton_OnceTheKeyIsUp(bool isVisible, bool isEnabled, bool isKeyDown, bool takesIt)
    {
        Assert.Equal(takesIt, GoneButtonFocus.MusicTakesIt(isVisible, isEnabled, isKeyDown));
        Assert.Contains("GoneButtonFocus.MusicTakesIt(", AppSource.File("EditorView.xaml.cs"));
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(1, 3, 1)]
    [InlineData(3, 3, 2)]
    [InlineData(0, 0, null)]
    public void AfterARowIsRemoved_TheKeyboardGoesToTheRowInItsPlace(int removed, int rowsLeft, int? place)
    {
        Assert.Equal(place, GoneButtonFocus.RowAfterRemove(removed, rowsLeft));
        Assert.Contains("RowFocus.AfterRemove(", AppSource.File("SettingsPage.xaml.cs"));
        Assert.Contains("RowFocus.AfterRemove(", AppSource.File("PianoRollView.xaml.cs"));
    }

    [Theory]
    [InlineData("Major", "None", 3)]
    [InlineData("Dominant 7", "None", 4)]
    [InlineData("Major", "9", 4)]
    public void AChordRow_OffersAsManyInversionsAsTheChordHasNotes(string kind, string added, int count)
    {
        Assert.Equal(count, ChordInversions.CountOf(kind, added));
        Assert.Contains("ChordInversions.CountOf(", AppSource.File("ToolDialog.Chords.cs"));
    }

    [Fact]
    public void NamesInTheWindows_StandInATextBlockThatWraps()
    {
        Assert.Contains("TextWrapping = TextWrapping.Wrap", AppSource.File("NameText.cs"));
        Assert.Contains("NameText.Of(track.Name)", AppSource.File("PartsWindow.xaml.cs"));
        Assert.Contains("NameText.Of(choice)", AppSource.File("ToolDialog.xaml.cs"));
        Assert.Contains("NameText.Of(name)", AppSource.File("PartBoxes.cs"));
    }
}

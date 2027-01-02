using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Go to (Ctrl+G) takes a bar number or a section's letter or name, and Ctrl+Alt+Left and Ctrl+Alt+Right go to the previous and next section marker.</summary>
[Collection(AlphaTabCollection.Name)]
public class SectionGoToTests
{
    private const string SixBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static EditorScreen Open(bool withMarkers = true)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(SixBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        if (withMarkers)
        {
            Assert.True(screen.Apply(new SetSectionCommand(1, new SectionMarker("A", "Verse"))).Success);
            Assert.True(screen.Apply(new SetSectionCommand(3, new SectionMarker("B", "Chorus"))).Success);
            Assert.True(screen.Apply(new SetSectionCommand(4, new SectionMarker("", "Verse two"))).Success);
        }

        return screen;
    }

    [Theory]
    [InlineData("3", 2)]
    [InlineData("b", 3)]
    [InlineData("A", 1)]
    [InlineData("chorus", 3)]
    [InlineData(" Verse ", 1)]
    [InlineData("two", 4)]
    public void ANumberGoesToTheBar_ALetterOrANameToItsMarker_AndTheCursorIsOnTheFirstBeat(string text, int bar)
    {
        var screen = Open();
        screen.Selection.SelectSong(screen.Score);

        var result = EditorGoTo.Run(screen, text);

        Assert.True(result.Success, result.Message);
        Assert.Equal((bar, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.True(screen.Selection.IsEmpty);
    }

    [Theory]
    [InlineData("chorus", 2)]
    [InlineData("[Chorus]", 2)]
    [InlineData("pre", 1)]
    [InlineData("outro", 4)]
    [InlineData("bridge", 5)]
    public void BracketsAndColonsAroundANameDoNotCountForTheWholeName(string text, int bar)
    {
        var screen = Open(withMarkers: false);
        string[] names = ["[Pre-Chorus]", "[Chorus]", "Outro Chorus:", "Outro:", "Bridge:"];
        for (int index = 0; index < names.Length; index++)
        {
            Assert.True(screen.Apply(new SetSectionCommand(index + 1, new SectionMarker("", names[index]))).Success);
        }

        var result = EditorGoTo.Run(screen, text);

        Assert.True(result.Success, result.Message);
        Assert.Equal(bar, screen.Cursor.Bar);
    }

    [Theory]
    [InlineData("ρεφρεν", 2)]
    [InlineData("ΡΕΦΡΕΝ", 2)]
    [InlineData("προ", 1)]
    [InlineData("cafe", 3)]
    public void ANameIsFoundWithoutItsAccents_TheWholeNameFirst(string text, int bar)
    {
        var screen = Open(withMarkers: false);
        string[] names = ["Προ-Ρεφρέν", "[Ρεφρέν]", "Café"];
        for (int index = 0; index < names.Length; index++)
        {
            Assert.True(screen.Apply(new SetSectionCommand(index + 1, new SectionMarker("", names[index]))).Success);
        }

        var result = EditorGoTo.Run(screen, text);

        Assert.True(result.Success, result.Message);
        Assert.Equal(bar, screen.Cursor.Bar);
    }

    [Fact]
    public void ATextThatIsNoBarAndNoMarker_IsRefusedWithAPlainSentence_AndTheCursorStays()
    {
        var screen = Open();
        screen.Cursor.GoToBar(2);

        Assert.Equal("Write a bar number from 1 to 6, or the letter or name of a section.", EditorGoTo.Run(screen, "Bridge").Message);
        Assert.Equal("Write a bar number from 1 to 6.", EditorGoTo.Run(screen, "7").Message);
        Assert.Equal(2, screen.Cursor.Bar);
        Assert.Equal("Write a bar number from 1 to 6.", EditorGoTo.Run(Open(withMarkers: false), "Verse").Message);
    }

    [Fact]
    public void TheSections_AreListedInSongOrder()
    {
        var screen = Open();
        Assert.True(screen.Apply(new SetSectionCommand(0, new SectionMarker("Z", "Intro"))).Success);

        Assert.Equal(["Intro", "Verse", "Chorus", "Verse two"], EditorGoTo.Sections(screen.Score).Select(section => section.Name));
        Assert.Equal([0, 1, 3, 4], EditorGoTo.Sections(screen.Score).Select(section => section.Bar));
    }

    [Fact]
    public void TheSectionKeys_AreInTheKeyList_AndMoveToThePreviousAndNextMarker()
    {
        Assert.Equal(EditorAction.PreviousSection, EditorKeys.Find("Left", true, false, alt: true)?.Action);
        Assert.Equal(EditorAction.NextSection, EditorKeys.Find("Right", true, false, alt: true)?.Action);
        Assert.Equal(EditorAction.PreviousBeat, EditorKeys.Find("Left", false, false)?.Action);
        Assert.Null(EditorKeys.Find("Left", true, false));
        Assert.Equal("Ctrl+Alt+Left", EditorKeys.ShortcutOf(EditorAction.PreviousSection));
        Assert.Equal("Ctrl+Alt+Right", EditorKeys.ShortcutOf(EditorAction.NextSection));
        var screen = Open();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));

        Assert.True(keys.Do(EditorAction.NextSection).Success);
        Assert.Equal((1, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.True(keys.Do(EditorAction.NextSection).Success);
        Assert.Equal(3, screen.Cursor.Bar);
        Assert.True(keys.Do(EditorAction.NextSection).Success);
        var last = keys.Do(EditorAction.NextSection);
        Assert.Equal("There is no section after this bar.", last.Message);
        Assert.Equal(4, screen.Cursor.Bar);
        Assert.True(keys.Do(EditorAction.PreviousSection).Success);
        Assert.Equal(3, screen.Cursor.Bar);
        screen.Cursor.GoToBar(1);
        Assert.Equal("There is no section before this bar.", keys.Do(EditorAction.PreviousSection).Message);
    }

    [Fact]
    public void WithNoMarkers_TheSectionKeysSayThePlainSentence()
    {
        var screen = Open(withMarkers: false);
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));

        Assert.Equal("The song has no section markers.", keys.Do(EditorAction.NextSection).Message);
        Assert.Equal("The song has no section markers.", keys.Do(EditorAction.PreviousSection).Message);
        Assert.Equal(0, screen.Cursor.Bar);
    }

    [Fact]
    public void EveryMenuLineTheWindowDoesNotRun_HasAKeyRowTheLookupFindsAgainWithItsModifiers()
    {
        var actions = EditorMenuBar.Menus.SelectMany(menu => menu.Lines)
            .Select(line => line.Action)
            .OfType<EditorAction>()
            .Where(action => !EditorKeys.IsRunAsMenuLine(action));

        Assert.All(actions, action =>
        {
            var row = EditorKeys.All.First(candidate => candidate.Action == action);
            Assert.Equal(row, EditorKeys.Find(EditorKeys.KeysOf(row).First(), row.Ctrl, row.Shift, row.Scope, row.Alt));
        });
    }

    [Fact]
    public void TheViewMenu_HasTheTwoLines_WithTheirKeys()
    {
        var view = EditorMenuBar.Menus.First(menu => menu.Title == "View");

        Assert.Equal("Ctrl+Alt+Left", view.Lines.Single(item => item.Action == EditorAction.PreviousSection).KeyText);
        Assert.Equal("Ctrl+Alt+Right", view.Lines.Single(item => item.Action == EditorAction.NextSection).KeyText);
    }
}

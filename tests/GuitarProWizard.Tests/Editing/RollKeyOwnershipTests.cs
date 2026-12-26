using System.Text.RegularExpressions;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Who owns a key pressed in the piano roll: the list or box the keyboard is on, or the notes (SS-QB-C14-B19).</summary>
public class RollKeyOwnershipTests
{
    [Theory]
    [InlineData(KeyboardPlace.Other, false)]
    [InlineData(KeyboardPlace.TextBox, true)]
    [InlineData(KeyboardPlace.List, true)]
    [InlineData(KeyboardPlace.Popup, true)]
    [InlineData(KeyboardPlace.Menu, true)]
    public void ABoxAListAndAPopup_TakeTheKeysThemselves(KeyboardPlace place, bool expected) =>
        Assert.Equal(expected, KeyOwnership.TakesKeysItself(place));

    [Theory]
    [InlineData(MusicViewKind.Split, true, false, RollTabTarget.Score)]
    [InlineData(MusicViewKind.Split, true, true, RollTabTarget.RollLists)]
    [InlineData(MusicViewKind.Split, false, false, RollTabTarget.Usual)]
    [InlineData(MusicViewKind.Split, false, true, RollTabTarget.Usual)]
    [InlineData(MusicViewKind.Roll, true, false, RollTabTarget.Usual)]
    [InlineData(MusicViewKind.Roll, true, true, RollTabTarget.Usual)]
    public void Tab_LeavesForTheScoreOnlyFromTheNotesOfTheSplitView_AndShiftTabGoesToTheLists(MusicViewKind view, bool isOnRollItself, bool shift, RollTabTarget expected) =>
        Assert.Equal(expected, KeyOwnership.TabInRoll(view, isOnRollItself, shift));

    [Fact]
    public void TheRollAndTheWindowKeys_AskTheSameRule()
    {
        string editor = AppSource.File("EditorView.xaml.cs");
        string roll = AppSource.File("PianoRollView.xaml.cs");

        Assert.Contains("FocusedControl.TakesKeysItself()", AppSource.Method(editor, "private bool RunRollKey("));
        Assert.Contains("FocusedControl.TakesKeysItself()", AppSource.Method(editor, "private bool RunWindowKey("));
        Assert.Contains("FocusedControl.TakesKeysItself()", AppSource.Method(roll, "public bool HandleKey("));
        Assert.Contains("KeyOwnership.TabInRoll(", editor);
    }

    [Fact]
    public void EveryListOfTheRoll_GivesTheKeyboardBackToTheNotesWhenItCloses()
    {
        var lists = Regex.Matches(AppSource.File("PianoRollView.xaml"), @"<ComboBox\s[^>]*>");

        Assert.NotEmpty(lists);
        Assert.All(lists, list => Assert.Contains("DropDownClosed=\"OnRollChoiceClosed\"", list.Value));
        Assert.Contains("x:Name=\"ToolBar\"", AppSource.File("PianoRollView.xaml"));
    }

    [Fact]
    public void AnOpenOrFocusedMenu_GivesNoKeyToTheTools()
    {
        string editor = AppSource.File("EditorView.xaml.cs");

        Assert.Contains("!IsAnyMenuOpen()", AppSource.Method(editor, "private void OnEditorKeyDown("));
        Assert.Contains("return KeyboardPlace.Menu;", AppSource.File("FocusedControl.cs"));
    }

}

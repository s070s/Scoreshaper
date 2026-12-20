using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

public class AppKeysTests
{
    [Fact]
    public void AppKeys_UseNoKeyTwice()
    {
        var used = AppKeys.All.Select(key => (key.KeyName, key.Ctrl)).ToList();

        Assert.Equal(used.Count, used.Distinct().Count());
    }

    [Fact]
    public void EverywhereKeys_AreNotEditorKeys()
    {
        // The Editor shows the Everywhere keys too, so the two lists must not share a key.
        foreach (AppKey key in AppKeys.All.Where(key => key.Group == AppKeys.EverywhereGroup))
        {
            Assert.Null(EditorKeys.Find(key.KeyName, key.Ctrl, false));
        }
    }

    [Fact]
    public void EveryAction_HasOneKey_AndFindGivesItBack()
    {
        Assert.All(Enum.GetValues<AppKeyAction>(), action => Assert.Single(AppKeys.All, key => key.Action == action));
        Assert.All(AppKeys.All, key => Assert.Equal(key, AppKeys.Find(key.KeyName, key.Ctrl)));
    }

    [Fact]
    public void Find_AcceptsWpfsNameForEnter_WhichIsReturn()
    {
        // WPF's Key.Enter.ToString() is "Return"; the window passes that name.
        Assert.Equal(AppKeyAction.Process, AppKeys.Find("Return", true)?.Action);
        Assert.Equal(AppKeyAction.OpenInEditor, AppKeys.Find("Return", false)?.Action);
    }

    [Fact]
    public void NoEditorKey_UsesF6_BecauseTheEditorWindowTakesF6ForMovingBetweenParts()
    {
        // The Editor window handles F6 (any Shift) before the key lists, so a row on F6 would never run.
        Assert.DoesNotContain(EditorKeys.All, key => key.Keys == "F6" && !key.Ctrl); // Ctrl+F6 goes on to the key lists (OnEditorKeyDown)
        Assert.Null(EditorKeys.Find("F6", false, false));
        Assert.Null(EditorKeys.Find("F6", false, true));
    }

    [Fact]
    public void Captions_AreTheKeysAsMusiciansReadThem()
    {
        var captions = AppKeys.All.ToDictionary(key => key.Action, AppKeys.Caption);

        Assert.Equal("F1", captions[AppKeyAction.Guide]);
        Assert.Equal("Ctrl+,", captions[AppKeyAction.Settings]);
        Assert.Equal("Ctrl+F1", captions[AppKeyAction.Shortcuts]);
        Assert.Equal("Ctrl+/", AppKeys.Caption(AppKeys.ShortcutsSecondKey));
        Assert.Equal(AppKeyAction.Shortcuts, AppKeys.ShortcutsSecondKey.Action);
        Assert.Null(EditorKeys.Find(AppKeys.ShortcutsSecondKey.KeyName, AppKeys.ShortcutsSecondKey.Ctrl, false));
        Assert.Equal("Ctrl+1", captions[AppKeyAction.StartArea]);
        Assert.Equal("Ctrl+Enter", captions[AppKeyAction.Process]);
        Assert.Equal("Space", captions[AppKeyAction.PlayOrStop]);
    }

    [Fact]
    public void Rows_ListTheTableAndStripKeys_AndNameTheSearchKeyFindASongOrPart()
    {
        var startRows = AppKeys.Rows().Where(row => row.Group == AppKeys.StartGroup).ToList();

        Assert.Contains(startRows, row => row.Caption == "Right");
        Assert.Contains(startRows, row => row.Caption == "Left");
        Assert.Contains(startRows, row => row.Caption == "Left / Right");
        Assert.Contains(startRows, row => row.Caption == "Shift+Left / Shift+Right");
        Assert.Contains(startRows, row => row.Caption == "Esc");
        Assert.Contains(startRows, row => row.Caption == "Ctrl+F" && row.Words == "Find a song or part");
    }

    [Fact]
    public void Rows_HaveTheMainWindowGroupsThenTheEditorGroups_AndEveryEditorKey()
    {
        var rows = AppKeys.Rows();

        Assert.Equal(AppKeys.Groups(), rows.Select(row => row.Group).Distinct());
        Assert.Equal([AppKeys.EverywhereGroup, AppKeys.StartGroup], AppKeys.Groups().Take(2));
        Assert.Equal(EditorKeys.All.Count(EditorKeys.HasKey) + 1 + AppKeys.EditorPartRows.Count + RollHelp.CtrlKeyRows.Count + RollHelp.MouseRows.Count, rows.Count(row => !AppKeys.All.Any(key => key.Group == row.Group)));
        Assert.Contains(rows, row => row.Caption == "F6");
        Assert.Contains(rows, row => row.Caption == "Shift+F6");
        Assert.Contains(rows, row => row.Group == "File" && row.Caption == "Ctrl+S");
        Assert.Contains(rows, row => row.Group == "File" && row.Caption == "F2");
        Assert.Contains(rows, row => row.Group == "Check" && row.Caption == "F8");
        Assert.Contains(rows, row => row.Group == "Check" && row.Caption == "Shift+F8");
        Assert.Contains(rows, row => row.Group == "Track" && row.Caption == "Ctrl+Shift+Insert");
        Assert.Contains(rows, row => row.Group == "Track" && row.Caption == "Ctrl+Up");
    }

    [Fact]
    public void Rows_SayWhatTheKeyDoes_WithoutReferringToAnotherKeyOrRepeatingTheName()
    {
        var rows = AppKeys.Rows();

        Assert.DoesNotContain(rows, row => row.Words.Contains("the other way") || row.Words.Contains("as Delete does"));
        Assert.Contains(rows, row => row.Caption == "F3" && row.Words == "Switch between the score and the piano roll");
    }

    [Fact]
    public void Groups_PutThePianoRollLast_AndEachGroupHasItsSection()
    {
        var groups = AppKeys.Groups();

        Assert.Equal([EditorKeys.RollGroup, RollHelp.MouseGroup], groups.TakeLast(2));
        Assert.Equal("", AppKeys.SectionOf(AppKeys.StartGroup));
        Assert.Equal("In the Editor", AppKeys.SectionOf("Notes"));
        Assert.Equal("In the Editor", AppKeys.SectionOf(EditorTools.KeyGroup));
        Assert.Equal("In the piano roll (click the roll first)", AppKeys.SectionOf(EditorKeys.RollGroup));
        Assert.Equal("In the piano roll (click the roll first)", AppKeys.SectionOf(RollHelp.MouseGroup));
    }

    [Fact]
    public void Filter_FindsAToolByItsMenuName()
    {
        var rows = AppKeys.Rows();

        Assert.Contains(AppKeys.Filter(rows, "quantize"), row => row.Caption == "Ctrl+Shift+0");
        Assert.Contains(AppKeys.Filter(rows, "TRANSPOSE"), row => row.Caption == "Ctrl+Shift+J");
    }

    [Fact]
    public void Filter_FindsByActionOrKey_InAnyCase()
    {
        var rows = AppKeys.Rows();

        Assert.Equal(rows.Count, AppKeys.Filter(rows, "  ").Count);
        Assert.Contains(AppKeys.Filter(rows, "SETTINGS"), row => row.Caption == "Ctrl+,");
        Assert.Contains(AppKeys.Filter(rows, "f5"), row => row.Words == "Preview");
        Assert.Empty(AppKeys.Filter(rows, "no such shortcut"));
    }

    [Fact]
    public void Words_HaveNoAccessKeyUnderscore()
    {
        Assert.All(AppKeys.Rows(), row => Assert.DoesNotContain('_', row.Words));
    }

    [Fact]
    public void SpaceRow_SaysItAlsoOpensAndClosesASong()
    {
        Assert.Contains(AppKeys.Rows(), row => row.Caption == "Space" && row.Words == "Play or pause a part; open or close a song");
    }
}

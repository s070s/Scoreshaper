using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public sealed class ToolSearchTests
{
    // A song is open with something to undo and redo, a file, a selection and a stringed track.
    private static readonly EditorMenuState Working = new(true, true, true, true, true, true, true, true, true, HasSelection: true);

    // The tools among the lines of the box, in its order.
    private static List<string> Labels(string text) => [.. ToolSearch.FindItems(EditorTools.Registry, text, Working, [])
        .Select(item => EditorTools.Registry.All.FirstOrDefault(tool => tool.Action == item.Line.Action)).OfType<EditorTool>().Select(tool => tool.Label)];

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyText_GivesEveryTool_InMenuOrder(string text) =>
        Assert.Equal(EditorTools.Registry.All.Select(tool => tool.Label), Labels(text));

    [Fact]
    public void NameStartingWithTheText_ComesFirst_ThenOtherNamesHoldingIt()
    {
        var found = Labels("transpose");

        Assert.Equal(["Transpose", "Transpose diatonically"], found.Take(2));
    }

    [Fact]
    public void EveryTypedWord_MustStartAWordOfTheName_InAnyOrderAndCase()
    {
        Assert.Equal("Select by pitch", Labels("PITCH sel")[0]);
        Assert.Equal("Select by pitch", Labels("select by pitch…")[0]);
    }

    [Fact]
    public void AToolIsFoundByItsGroup_AfterToolsFoundByName()
    {
        var found = Labels("velocity");
        var byName = EditorTools.Registry.All.Where(tool => tool.Label.Contains("Velocity", StringComparison.OrdinalIgnoreCase)).Select(tool => tool.Label).ToList();

        Assert.NotEmpty(byName);
        Assert.Equal(byName.Order(), found.Take(byName.Count).Order());
        Assert.All(found, label => Assert.Contains("velocity", Describe(label), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TextNowhere_FindsNothing() => Assert.Empty(Labels("zzzz"));

    private static string Describe(string label)
    {
        var tool = EditorTools.Registry.All.Single(candidate => candidate.Label == label);
        return $"{tool.Label} {tool.Group} {tool.Key.Words}";
    }
}

/// <summary>"Find a tool" with the menu lines too. In the live keys collection because one test rebinds a key.</summary>
[Collection(LiveKeysCollection.Name)]
public sealed class ToolSearchItemsTests
{
    // A song is open with something to undo and redo, a file, a selection and a stringed track.
    private static readonly EditorMenuState Working = new(true, true, true, true, true, true, true, true, true, HasSelection: true);

    private static List<FoundItem> Find(string text, EditorMenuState? state = null, string[]? recent = null) =>
        [.. ToolSearch.FindItems(EditorTools.Registry, text, state ?? Working, recent ?? [])];

    private static FoundItem Single(string label, EditorMenuState? state = null) =>
        Find(label, state).First(item => item.Label.TrimEnd('…') == label || item.Label == label);

    [Fact]
    public void EveryMenuLineThatDoesSomething_IsListed_WithItsKey()
    {
        var listed = Find("").Select(item => ToolSearch.IdOf(item.Line)).ToHashSet();
        var lines = EditorMenuBar.Menus.SelectMany(menu => menu.Lines).Where(line => line.Action != EditorAction.FindTool && line.Setting != MenuSetting.PartChoice).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, line => Assert.Contains(ToolSearch.IdOf(line), listed));
        Assert.All(EditorTools.Registry.All, tool => Assert.Contains(tool.Action.ToString(), listed));
        Assert.Equal("Ctrl+P", Single("Print").KeyText);
        Assert.Equal("View", Single("Zoom in").Group);
        Assert.Equal(EditorKeys.ShortcutOf(EditorAction.ZoomIn), Single("Zoom in").KeyText);
    }

    [Fact]
    public void ALineIsFoundByItsName_AndRunsAsItsMenuLine()
    {
        var found = Find("undo")[0];

        Assert.Equal("Undo", found.Label);
        Assert.Equal(EditorAction.Undo, found.Line.Action);
    }

    [Fact]
    public void NameStartingWithTheText_ComesBeforeNameHoldingIt_ComesBeforeRecent()
    {
        var found = Find("track", recent: ["NextTrack"]).Select(item => item.Label).ToList();
        int TierOf(string label) => label.StartsWith("track", StringComparison.OrdinalIgnoreCase) ? 0 : label.Contains("track", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

        Assert.Equal(found.OrderBy(TierOf), found);
        Assert.True(found.FindIndex(label => label.StartsWith("Track clef", StringComparison.Ordinal)) < found.IndexOf("Next track"), "a name that starts with the text beats a recent name that only holds it");
        Assert.True(found.IndexOf("Next track") < found.IndexOf("Previous track"), "among equal matches the recent one comes first");
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("paste")]
    [InlineData("delete")]
    [InlineData("repeat")]
    [InlineData("tie")]
    [InlineData("loop")]
    [InlineData("metronome")]
    [InlineData("record")]
    [InlineData("transpose")]
    [InlineData("delete bar")]
    public void TheWholeName_GivesItsLineFirst_AlsoWhenALongerNameWasUsedLately(string name)
    {
        string[] longer = [.. Find(name).Where(item => item.Label.StartsWith(name, StringComparison.OrdinalIgnoreCase) && item.Label.TrimEnd('…').Length > name.Length).Select(item => ToolSearch.IdOf(item.Line))];

        Assert.NotEmpty(longer);
        Assert.Equal(name, Find(name)[0].Label.TrimEnd('…'), ignoreCase: true);
        Assert.Equal(name, Find(name, recent: longer)[0].Label.TrimEnd('…'), ignoreCase: true);
    }

    [Fact]
    public void EmptyText_ListsTheRecentItemsFirst()
    {
        var found = Find("", recent: ["Redo", "Undo"]);

        Assert.Equal(["Redo", "Undo"], found.Take(2).Select(item => item.Label));
    }

    [Fact]
    public void ALineThatCannotRunNow_IsListedGreyedWithItsReason()
    {
        var nothingToUndo = Working with { CanUndo = false, CanRedo = false };

        var undo = Single("Undo", nothingToUndo);
        var redo = Single("Redo", nothingToUndo);
        Assert.False(undo.IsEnabled);
        Assert.Equal(EditorMenuBar.NothingToUndoReason, undo.OffReason);
        Assert.False(redo.IsEnabled);
        Assert.Equal(EditorMenuBar.NothingToRedoReason, redo.OffReason);
        Assert.True(Single("Undo").IsEnabled);
        Assert.Equal("", Single("Undo").OffReason);

        var demo = Working with { CanSave = false };
        Assert.Equal(EditorMenuBar.DemoDoesNotSaveReason, Single("Save", demo).OffReason);

        var noSong = new EditorMenuState(false, false, false, false, false, false, false, false, false);
        Assert.Equal(EditorMenuBar.NeedsSongReason, Single("Zoom in", noSong).OffReason);
        Assert.False(Single("Zoom in", noSong).IsEnabled);
    }

    [Fact]
    public void ARowsText_ForScreenReaders_IsItsWordsGroupAndKey_AndWhyItIsOff()
    {
        // The list item of a row takes this text as its name; the record's own text ("FoundItem { Line = ... }") was read out before.
        var undo = Single("Undo");
        var offUndo = Single("Undo", Working with { CanUndo = false });

        Assert.Equal($"Undo, Edit, {undo.KeyText}", undo.ToString());
        Assert.Equal($"Undo, Edit, {undo.KeyText}, off: {EditorMenuBar.NothingToUndoReason}", offUndo.ToString());
    }

    [Fact]
    public void AToolThatNeedsAnySelection_IsGreyed_WithTheSelectionReason()
    {
        var quantize = Find("quantize", Working with { HasSelection = false }).First(item => item.Line.Action == EditorAction.Quantize);

        Assert.False(quantize.IsEnabled);
        Assert.Equal(EditorMenuBar.NeedsSelectionReason, quantize.OffReason);
    }

    [Fact]
    public void NothingIsListedTwice_AToolAndItsMenuLineAreOneRow()
    {
        var ids = Find("").Select(item => ToolSearch.IdOf(item.Line)).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Single(Find(""), item => item.Line.Action == EditorAction.Section);
        Assert.DoesNotContain(Find(""), item => item.Line.Action == EditorAction.FindTool);
    }

    [Fact]
    public void AReboundKey_ShowsInTheList_ForALineAndForATool()
    {
        try
        {
            EditorKeys.UseOverrides(new Dictionary<string, string> { ["Print"] = "Alt+X", ["Transpose"] = "Alt+Y" });

            Assert.Equal("Alt+X", Single("Print").KeyText);
            Assert.Equal("Alt+Y", Find("transpose").First(item => item.Line.Action == EditorAction.Transpose).KeyText);
        }
        finally
        {
            EditorKeys.UseOverrides(new Dictionary<string, string>());
        }
    }

    [Theory]
    [InlineData("pdf", "Export")]
    [InlineData("png", "Export")]
    [InlineData("picture", "Export")]
    [InlineData("image", "Export")]
    [InlineData("wav", "Export as audio")]
    [InlineData("txt", "Export as text tab")]
    [InlineData("musescore", "Export as MusicXML")]
    [InlineData("colour", "Green")]
    [InlineData("bpm", "Tempo")]
    [InlineData("fullscreen", "Full screen")]
    [InlineData("backing", "Add audio file")]
    [InlineData("bigger", "Zoom in")]
    [InlineData("smaller", "Zoom out")]
    [InlineData("quieter", "Decrease velocity")]
    [InlineData("volume of the notes", "Change velocity")]
    [InlineData("add bar", "Insert bar before")]
    [InlineData("new bar", "Insert bars")]
    [InlineData("remove bar", "Delete bar")]
    [InlineData("copy track", "Duplicate track")]
    [InlineData("chord diagram", "Chord box")]
    [InlineData("drop d", "Tuning")]
    [InlineData("half step down", "Tuning")]
    [InlineData("meter", "Time signature")]
    [InlineData("whole step", "Transpose")]
    [InlineData("half step", "Bend")]
    [InlineData("shuffle", "Apply swing")]
    [InlineData("triplet feel", "Groove and swing")]
    [InlineData("strumming", "Chord to strum")]
    [InlineData("power chord", "Chord builder")]
    [InlineData("upbeat", "Pickup bar")]
    [InlineData("copy to track", "Move to track")]
    [InlineData("copy to another track", "Move to track")]
    [InlineData("change instrument", "Sound")]
    [InlineData("sing", "Lyrics")]
    public void AnEverydayWord_FindsItsLine(string word, string label) =>
        Assert.Contains(label, Find(word).Select(item => item.Label.TrimEnd('…')));

    [Theory]
    [InlineData("add bar", "Insert bar before", "Add voice")]
    [InlineData("drop d", "Tuning", "Make note plain")]
    public void ALineThatHoldsTheTextInOnePiece_ComesBeforeOneThatHoldsItsWordsApart(string text, string first, string later)
    {
        var labels = Find(text).Select(item => item.Label.TrimEnd('…')).ToList();
        int laterPlace = labels.IndexOf(later);

        Assert.Contains(first, labels);
        Assert.True(laterPlace < 0 || labels.IndexOf(first) < laterPlace, string.Join(", ", labels));
    }
}

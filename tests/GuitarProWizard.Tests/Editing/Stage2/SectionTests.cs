using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The section marker of a bar (Section window): letter, name and signs are kept by a Guitar Pro save, one undo step, moved by a bar number, deleted, and a duplicate letter only warns.</summary>
[Collection(AlphaTabCollection.Name)]
public class SectionTests
{
    private const string FourBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(FourBars);

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    /// <summary>Bar, letter, name and signs of every bar that has a marker.</summary>
    private static string Markers(Score score) => string.Join(";", score.MasterBars.Where(bar => !SectionMarker.Of(bar).IsEmpty).Select(bar =>
    {
        var marker = SectionMarker.Of(bar);
        return $"bar {bar.Index + 1}: {marker.Letter}/{marker.Name}/{(marker.Segno ? "S" : "")}{(marker.Coda ? "C" : "")}{(marker.Fine ? "F" : "")}{(marker.DoubleCoda ? "D" : "")}";
    }));

    private static ToolValues Typed(EditorScreen screen, params (string Key, string Text)[] changes)
    {
        var tool = EditorTools.Registry.ForAction(EditorAction.Section)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        return changes.Aggregate(values, (now, change) => now.With(change.Key, change.Text));
    }

    [Fact]
    public void LetterNameAndBar_AreKeptByASave_AndUndoPutsTheFileBack()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetSectionCommand(2, new SectionMarker("B", "Verse")), Markers);

        Assert.Equal("bar 3: B/Verse/", applied);
    }

    public static TheoryData<string, string, IEditCommand> ChangesOfASection => new()
    {
        { "", "", new TimeSignatureCommand(1, 2, 4) },
        { " B ", " Verse ", new TimeSignatureCommand(1, 2, 4) },
        { "", "", new SetSectionCommand(2, new SectionMarker("B", "Verse")) },
        { " B ", " Verse ", new SetSectionCommand(2, null) },
        { " B ", " Verse ", new SetSectionCommand(3, new SectionMarker("B", "Verse"), 2) },
    };

    [Theory]
    [MemberData(nameof(ChangesOfASection), DisableDiscoveryEnumeration = true)]
    public void AnEmptySection_OrANameWithBlanks_OfAnOpenedFile_IsTheSameAfterUndo(string letter, string name, IEditCommand command)
    {
        var score = Song();
        score.MasterBars[2].Section = new Section { Marker = letter, Text = name };
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        command.Undo(score);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void OneOfEachSign_IsKept_WithTheLetterAndName()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetSectionCommand(1, new SectionMarker("A", "Outro", true, true, true, true)), Markers);

        Assert.Equal("bar 2: A/Outro/SCFD", applied);
    }

    [Fact]
    public void ASignWithNoLetterOrName_IsKept()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetSectionCommand(3, new SectionMarker("", "", Fine: true)), Markers);

        Assert.Equal("bar 4: //F", applied);
    }

    [Fact]
    public void TheSplitterReads_TheEditedName_AndTheLetterWhenThereIsNoName()
    {
        var score = Song();
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Intro")).Apply(score).Success);
        Assert.True(new SetSectionCommand(2, new SectionMarker("B", "")).Apply(score).Success);

        var bars = BarInfoReader.Read(TestSongs.RoundTrip(score));

        Assert.Equal(["A Intro", null, "B", null], bars.Select(bar => bar.Marker));
    }

    [Fact]
    public void TheNextFreeLetter_GoesAToZ_ThenAAAndAB()
    {
        Assert.Equal("A B Z AA AB AZ BA", string.Join(" ", SectionLetters.At(1), SectionLetters.At(2), SectionLetters.At(26), SectionLetters.At(27), SectionLetters.At(28), SectionLetters.At(52), SectionLetters.At(53)));
        var score = Song();
        Assert.Equal("A", SectionLetters.NextFree(score));
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "")).Apply(score).Success);
        Assert.True(new SetSectionCommand(1, new SectionMarker("C", "")).Apply(score).Success);
        Assert.Equal("B", SectionLetters.NextFree(score));
        score.MasterBars[0].Section!.Marker = "Z";
        score.MasterBars[1].Section!.Marker = "A";
        score.MasterBars[2].Section = new Section { Marker = "B" };
        Assert.Equal("C", SectionLetters.NextFree(score));
    }

    [Fact]
    public void ALetterOf4Characters_IsKept_AndOneOf5_OrALineBreak_IsRefusedWithAPlainSentence()
    {
        var score = Song();

        Assert.True(new SetSectionCommand(0, new SectionMarker("ABCD", "")).Apply(score).Success);
        var tooLong = new SetSectionCommand(1, new SectionMarker("ABCDE", "")).Apply(score);
        var lineBreak = new SetSectionCommand(1, new SectionMarker("A", "two\nlines")).Apply(score);

        Assert.Equal("The letter can have at most 4 characters; this one has 5.", tooLong.Message);
        Assert.False(lineBreak.Success);
        Assert.Equal("bar 1: ABCD//", Markers(score));
    }

    [Fact]
    public void ADuplicateLetter_IsAllowed_AndASaveOnlyWarns()
    {
        using var folder = new TempFolder("sectionduplicate");
        var score = Song();
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);
        Assert.True(new SetSectionCommand(2, new SectionMarker("a", "Verse 2")).Apply(score).Success);

        string problem = VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.gp"), out string warning);

        Assert.Equal("", problem);
        Assert.Contains("section letter A is on bars 1, 3", warning);
        Assert.Equal([], SectionLetters.DuplicateParts(TestSongs.RoundTrip(Song())));
    }

    [Fact]
    public void TheTool_AddsOpensWithTheMarker_ChangesAndDeletes_WithNamedUndoSteps()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Section)!;
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.Equal("A", Typed(screen).Text("letter"));

        Assert.True(tool.Run(screen, Typed(screen, ("name", "Verse"))).Success);
        Assert.Equal("Undo Add section Verse", screen.History.UndoText);
        Assert.Equal("bar 1: A/Verse/", Markers(screen.Score));

        var reopened = Typed(screen);
        Assert.Equal(("1", "A", "Verse"), (reopened.Text("bar"), reopened.Text("letter"), reopened.Text("name")));
        Assert.True(tool.Run(screen, reopened.With("name", "Chorus").With("segno", "true")).Success);
        Assert.Equal("Undo Change section Chorus", screen.History.UndoText);
        Assert.Equal("bar 1: A/Chorus/S", Markers(screen.Score));

        Assert.True(tool.Run(screen, Typed(screen).With("delete", "true")).Success);
        Assert.Equal("Undo Delete section Chorus", screen.History.UndoText);
        Assert.Equal("", Markers(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("bar 1: A/Chorus/S", Markers(screen.Score));
    }

    [Fact]
    public void ABarNumber_MovesTheMarker_AndABarWithAMarkerRefusesIt()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Section)!;
        Assert.True(screen.Apply(new SetSectionCommand(0, new SectionMarker("A", "Verse", Coda: true))).Success);
        Assert.True(screen.Apply(new SetSectionCommand(3, new SectionMarker("B", "Bridge"))).Success);

        var refused = tool.Run(screen, Typed(screen, ("bar", "4")));
        Assert.False(refused.Success);
        Assert.Equal("Bar 4 has a marker already: delete it first, or move this one to another bar.", refused.Message);

        Assert.True(tool.Run(screen, Typed(screen, ("bar", "3"))).Success);
        Assert.Equal("Undo Move section Verse", screen.History.UndoText);
        Assert.Equal("bar 3: A/Verse/C;bar 4: B/Bridge/", Markers(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("bar 1: A/Verse/C;bar 4: B/Bridge/", Markers(screen.Score));
    }

    [Fact]
    public void ADeleteOnABarWithNoMarker_IsRefused_AndABarOutOfRangeToo()
    {
        var score = Song();

        Assert.Equal("Bar 2 has no marker to delete.", new SetSectionCommand(1, null).Apply(score).Message);
        Assert.Equal("The song has bars 1 to 4.", new SetSectionCommand(4, new SectionMarker("A", "")).Apply(score).Message);
    }

    [Fact]
    public void TheBarMenu_HasTheLine_WithNoKey()
    {
        var bar = EditorMenuBar.Menus.First(menu => menu.Title == "Bar");

        var line = bar.Lines.Single(item => item.Action == EditorAction.Section);

        Assert.Equal("Section…", line.Label);
        Assert.Equal("", line.KeyText);
    }

    [Fact]
    public void ANewMarkerForAnotherBarThatHasOne_IsRefused_AndAnEmptyBarTakesIt()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Section)!;
        Assert.True(screen.Apply(new SetSectionCommand(3, new SectionMarker("B", "Exercise 2"))).Success);

        var refused = tool.Run(screen, Typed(screen, ("bar", "4"), ("name", "Exercise 3")));

        Assert.False(refused.Success);
        Assert.Equal("Bar 4 has a marker already: put the cursor in that bar to change it.", refused.Message);
        Assert.Equal("bar 4: B/Exercise 2/", Markers(screen.Score));
        Assert.True(tool.Run(screen, Typed(screen, ("bar", "2"), ("letter", "C"), ("name", "Exercise 3"))).Success);
        Assert.Equal("bar 2: C/Exercise 3/;bar 4: B/Exercise 2/", Markers(screen.Score));
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Two barres of a chord box, Save in a tool window, the Chord box and Chord library windows, Selection to new song and template names.</summary>
[Collection(AlphaTabCollection.Name)]
public class ToolWindowSmallRepairsTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 0.6 5.6 r r |";

    private static Beat FirstBeat(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

    private static SetChordBoxCommand Put(Score score, ChordBox box) => new([new SelectedItem(BeatPosition.Of(FirstBeat(score)), null)], box);

    private static Score WithTwoBarres()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var box = new ChordBox("F", [5, 7, 7, 6, 5, 5], 5, 5) { OtherBarres = [7] };
        Assert.True(Put(score, box).Apply(score).Success);
        return score;
    }

    // A saved file lists a barre of three strings more than once when it is read back.
    private static List<int> Barres(Score score) => [.. FirstBeat(score).Chord!.BarreFrets.Select(fret => (int)fret).Distinct()];

    [Fact]
    public void ABoxWithTwoBarres_KeepsBoth_AfterANewName_AndASave()
    {
        var score = WithTwoBarres();
        var state = new ChordBoxWindowState(FirstBeat(score)) { Name = "F6" };

        Assert.Equal([5, 7], state.DrawnBarres);
        var command = Put(score, state.ToBox());
        EditTestHelper.AssertUndoRestoresBytes(WithTwoBarres(), Put(WithTwoBarres(), state.ToBox()));
        Assert.True(command.Apply(score).Success);
        Assert.Equal([5, 7], Barres(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TheDotsOffTheSecondBarre_TakeItAway_AndNoBarreTakesBoth()
    {
        var score = WithTwoBarres();
        var state = new ChordBoxWindowState(FirstBeat(score));

        state.Click(1, 3);
        state.Click(2, 3);
        Assert.True(Put(score, state.ToBox()).Apply(score).Success);
        Assert.Equal([5], Barres(score));

        var other = new ChordBoxWindowState(FirstBeat(WithTwoBarres()));
        other.SetBarre(null);
        Assert.Null(other.ToBox().Barre);
        Assert.Empty(other.ToBox().OtherBarres);
        Assert.Empty(other.DrawnBarres);
    }

    [Fact]
    public void ASavedItem_GetsTheDefault_ForAHiddenSettingThatDoesNotSuit()
    {
        var fields = PolymeterTool.Fields;
        var source = fields.Single(field => field.Key == "source");
        var density = fields.Single(field => field.Key == "density");
        var hidden = ToolValues.Defaults(fields).With("density", "0");
        Assert.False(density.IsShown(hidden));

        Assert.Equal(density.Default, hidden.WithDefaultsForHiddenFaults(fields).Text("density"));

        var shown = source.CurrentChoices().Select(choice => hidden.With("source", choice)).First(density.IsShown);
        Assert.Equal("0", shown.WithDefaultsForHiddenFaults(fields).Text("density"));
    }

    [Fact]
    public void Save_ChecksTheSettings_BeforeItAsksAndBeforeItSaves()
    {
        string save = AppSource.Method(AppSource.File("ToolDialog.Saved.cs"), "private void SaveSaved(");
        int check = save.IndexOf("ShowsFirstFault(values)", StringComparison.Ordinal);

        Assert.InRange(check, 0, save.IndexOf("Dialogs.Ask(", StringComparison.Ordinal));
        Assert.InRange(check, 0, save.IndexOf("saved.Save(name, values.WithDefaultsForHiddenFaults(", StringComparison.Ordinal));
        Assert.Contains("ShowsFirstFault(values)", AppSource.Method(AppSource.File("ToolDialog.xaml.cs"), "private void OnOkClick("));
    }

    [Fact]
    public void TheTooltipOfTheChordBoxGrid_StandsBesideIt() =>
        Assert.Contains("AutomationProperties.Name=\"Chord box grid\" ToolTipService.Placement=\"Right\"", AppSource.File("ChordBoxWindow.xaml"));

    [Theory]
    [InlineData(new[] { -1, 3, 2, 0, 1, 0 }, 1, "x 3 2 0 1 0, frets 1 to 3")]
    [InlineData(new[] { -1, -1, 10, 12, 12, -1 }, 10, "x x 10 12 12 x, frets 10 to 12")]
    [InlineData(new[] { 0, 0, 0, 0, 0, 0 }, 0, "0 0 0 0 0 0, open strings only")]
    public void AFingering_IsSpokenFretByFret(int[] frets, int lowest, string spoken) =>
        Assert.Equal(spoken, new ChordFingering(frets, [], 2, lowest).Spoken);

    [Fact]
    public void TheChordLibrary_HasAHearButtonForTheChosenLine_AndNamesTheButtonOfALine()
    {
        string xaml = AppSource.File("ChordLibraryWindow.xaml");
        int listEnd = xaml.IndexOf("</ListBox>", StringComparison.Ordinal);

        Assert.True(xaml.IndexOf("x:Name=\"HearButton\"", StringComparison.Ordinal) > listEnd);
        Assert.Contains("IsTabStop=\"False\" AutomationProperties.Name=\"{Binding Spoken, StringFormat='Hear {0}'}\"", xaml);
        Assert.Contains("FingeringList.SelectedIndex = state.Rows.Count > 0 ? 0 : -1;", AppSource.File("ChordLibraryWindow.xaml.cs"));
    }

    private static readonly EditorMenuState Working = new(true, true, true, true, true, true, true, true, true, HasSelection: true);

    private static List<string> Found(string text) => [.. ToolSearch.FindItems(EditorTools.Registry, text, Working, []).Select(item => item.Label)];

    [Fact]
    public void SelectionToNewSong_IsFoundByItsOldName_AndDoesNotStandInFrontOfNewSong()
    {
        Assert.Contains("Selection to new song", Found("new part"));
        Assert.Contains("Selection to new song", Found("part"));
        Assert.Contains(Found("part"), label => label.StartsWith("Parts", StringComparison.Ordinal));
        Assert.StartsWith("New song", Found("new song")[0]);
        Assert.DoesNotContain(EditorTools.Registry.All, tool => tool.Label == "New part");
        Assert.Equal("new-part", EditorTools.Registry.ForAction(EditorAction.NewPart)!.Id);
    }

    [Theory]
    [InlineData("Band.gp")]
    [InlineData("band.GP")]
    [InlineData(" Band .gp ")]
    public void AReadyNameWithTheEnding_IsRefused(string typed) =>
        Assert.Contains("is the name of a ready template", TemplateStore.NameProblem(typed));

    [Fact]
    public void ATypedEnding_IsNotPartOfTheName_OnSaveAndRename()
    {
        using var folder = new TempFolder("templates-ending");
        var files = new SongFiles(moveToRecycleBin: path => "", hasRecycleBin: _ => true, isDemo: false);
        var store = new TemplateStore(folder.Path, files, false);
        Assert.Equal("", store.Save("Rock.gp", TestSongs.FromAlphaTex(Song)));
        Assert.Equal("Rock", store.Own().Single().Name);

        Assert.Contains("is the name of a ready template", store.Rename(store.Own().Single(), "Band.gp"));
        Assert.Equal("", store.Rename(store.Own().Single(), "Pop.GP"));
        Assert.Equal("Pop", store.Own().Single().Name);
        Assert.Equal("Jazz", TemplateStore.PlainName(" Jazz "));
    }
}

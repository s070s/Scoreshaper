using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class UnchangedChoiceTests
{
    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    private const string Quarters = "\\title \"T\" . :4 1.6 2.6 r r | r.1 |";
    private const string Full = "\\title \"T\" . :4 1.6 2.6 3.6 5.6 |";
    private const string Triplet = "\\title \"T\" . :8 3.6{tu 3} r{tu 3} r{tu 3} :4 r r r |";

    private static (EditorScreen Screen, EditorToolbar Toolbar) WithRedo(string song)
    {
        var screen = Open(song);
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        Assert.True(screen.Apply(new SetFretCommand(At(1), 1, 9)).Success);
        Assert.True(screen.Undo().Success);
        return (screen, new EditorToolbar(screen));
    }

    private static void AssertNothingHappened(EditorScreen screen)
    {
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.False(screen.History.IsModified);
        Assert.True(screen.Redo().Success);
    }

    [Fact]
    public void TheLengthThatIsThere_AddsNoStep_AtTheCursorAndOnASelection()
    {
        var (screen, toolbar) = WithRedo(Quarters);
        screen.Cursor.GoToBar(0);

        Assert.True(toolbar.SetLength(Duration.Quarter).Success);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var result = toolbar.SetLength(Duration.Quarter);

        Assert.Equal("The selected notes have this length already.", result.Message);
        AssertNothingHappened(screen);
    }

    [Theory]
    [InlineData("rest")]
    [InlineData("clear")]
    public void RestOnRests_AndClearOnAnEmptyBar_AreRefused(string choice)
    {
        var (screen, toolbar) = WithRedo(Quarters);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);

        var result = choice == "rest" ? toolbar.Rest() : toolbar.ClearBar();

        Assert.Equal(choice == "rest" ? "The selected beats are rests already." : "The bar is empty already.", result.Message);
        AssertNothingHappened(screen);
    }

    [Fact]
    public void ClearBar_OnARestWithAText_StillClearsIt()
    {
        var (screen, toolbar) = WithRedo(Quarters);
        BeatAt(screen.Score, 0, 1).Text = "Solo";
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);

        Assert.True(toolbar.ClearBar().Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Delete_OnARestOfATriplet_IsRefused_ButTakesTheNotesSelectedWithIt()
    {
        var score = TestSongs.FromAlphaTex(Triplet);

        var alone = new DeleteSelectionCommand([new SelectedItem(At(1), null)]).Apply(score);
        var withNote = new DeleteSelectionCommand([new SelectedItem(At(0), null), new SelectedItem(At(1), null)]).Apply(score);

        Assert.Equal("A rest inside a tuplet stays: it keeps the group whole.", alone.Message);
        Assert.True(withNote.Success, withNote.Message);
        Assert.Empty(BeatAt(score, 0).Notes);
    }

    [Fact]
    public void TheViewThatIsShown_IsRefused()
    {
        var (screen, toolbar) = WithRedo(Quarters);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        var staff = screen.Score.Tracks[0].Staves[0];
        string shown = staff.ShowStandardNotation && staff.ShowTablature ? "Staff and tab" : staff.ShowTablature ? "Tab only" : "Staff only";

        var result = menu.Items(MenuTarget.Track).Single(item => item.Label == "Show").Children!.Single(item => item.Label == shown).Run!();

        Assert.Equal("The track is shown like that already.", result.Message);
        AssertNothingHappened(screen);
    }

    [Fact]
    public void ArrangeIntoBars_OnMusicThatFits_IsRefused_ByTheToolOnly()
    {
        var (screen, _) = WithRedo(Full);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = EditorTools.Registry.ForAction(EditorAction.ArrangeBars)!.Run(screen, ToolValues.Defaults(EditorTools.Registry.ForAction(EditorAction.ArrangeBars)!.Fields));

        Assert.Equal("The music fits its bars already.", result.Message);
        Assert.True(new ArrangeIntoBarsCommand(screen.Selection.Items).Apply(TestSongs.FromAlphaTex(Full)).Success);
        AssertNothingHappened(screen);
    }

    [Fact]
    public void TappingTheTempoTheBarHas_IsRefused_AndAnotherOneIsSet()
    {
        var screen = Open(Quarters);
        Assert.True(screen.Apply(new TempoCommand(0, 90)).Success);
        var applied = new List<TempoCommand>();

        var same = TempoAlready.Unless(screen.Score, 0, 90, applied.Add);
        var other = TempoAlready.Unless(screen.Score, 0, 95, applied.Add);

        Assert.Equal("Bar 1 has this tempo already.", same.Message);
        Assert.True(other.Success);
        Assert.Single(applied);
        Assert.Contains("TempoAlready.Unless(", AppSource.File("ViewModels", "PianoRollViewModel.Play.cs"));
    }

    [Theory]
    [InlineData("Acoustic guitar", "Acoustic Guitar (steel)")]
    [InlineData("Piano", "Acoustic Grand Piano")]
    public void EachSoundStandsInTheListOnce_AndItsOtherNameIsRefusedWithoutAQuestion(string shortName, string longName)
    {
        var (screen, toolbar) = WithRedo(Quarters);
        var panel = new EditorSidePanel(screen, toolbar);
        string listed = Assert.Single(EditorSidePanel.InstrumentNames, name => name.Equals(longName, StringComparison.OrdinalIgnoreCase));
        Assert.True(panel.Set(PanelField.Instrument, listed, confirm: _ => true).Success);
        int steps = screen.History.UndoSteps;
        var questions = new List<string>();

        var result = panel.Set(PanelField.Instrument, shortName, confirm: question =>
        {
            questions.Add(question);
            return true;
        });

        Assert.DoesNotContain(shortName, EditorSidePanel.InstrumentNames);
        Assert.Empty(questions);
        Assert.Equal(steps, screen.History.UndoSteps);
        Assert.Equal("This track has this sound already.", result.Message);
    }

    [Fact]
    public void TheTempoTheBarHas_IsRefused_InTheSidePanelTheListAndTheWindow_ButANewMarkOf120Goes()
    {
        var (screen, toolbar) = WithRedo("\\title \"T\" . :4 1.6 2.6 r r |");
        Assert.True(new TempoChangesWindowState(screen).Edit(1, "120").Success);
        int steps = screen.History.UndoSteps;

        var listed = new TempoChangesWindowState(screen).Edit(1, "120");
        var typed = new EditorSidePanel(screen, toolbar).Set(PanelField.Tempo, "120.0");
        var window = TempoTool.Run(screen, ToolValues.Defaults(TempoTool.Fields).With("tempo", "120"));

        Assert.Equal(1, steps);
        Assert.All(new[] { listed, typed, window }, result => Assert.Equal("Bar 1 has this tempo already.", result.Message));
        Assert.Equal(steps, screen.History.UndoSteps);
    }
}

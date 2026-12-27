using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Chord box window's grid state: dots and marks by click and by key, the first fret, the barre, From notes and From name, "Looks like", Hear, one undo step and no write on Cancel.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordBoxWindowTests
{
    // Track 1: a 6-string guitar, beat 1 is E minor, beat 2 a rest. Track 2: a 4-string bass with one note.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 (0.6 2.5 2.4 0.3 0.2 0.1) r r r | \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 3.4 r r r |";

    private static EditorScreen Open(int track = 0)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Notes), "", SongPlace.New, [], []));
        screen.Selection.SelectBeat(screen.Score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[0]);
        return screen;
    }

    private static ChordBoxWindowState StateOf(EditorScreen screen) => ChordBoxTool.Open(screen, out _)!;

    private static ChordBoxWindowState Blank() => new(Open().Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]) { Name = "" };

    [Fact]
    public void TheGrid_FollowsTheTracksStrings_SixOnAGuitarAndFourOnABass()
    {
        Assert.Equal(6, StateOf(Open(0)).StringCount);
        Assert.Equal(4, StateOf(Open(1)).StringCount);
    }

    [Fact]
    public void AClickOnACell_SetsTheDot_AClickOnTheDotTakesItOff_AndAnotherFretMovesIt()
    {
        var state = Blank();
        state.Click(1, 3);

        Assert.Equal(3, state.DotRow(1));
        Assert.Equal(3, state.ToBox().Frets[1]);

        state.Click(1, 3);
        Assert.Null(state.DotRow(1));
        Assert.Equal(-1, state.ToBox().Frets[1]);

        state.Click(1, 3);
        state.Click(1, 5);
        Assert.Equal(5, state.DotRow(1));
        Assert.Equal(5, state.ToBox().Frets[1]);
    }

    [Fact]
    public void AClickAboveTheNut_CyclesNoneOpenMuted_AndABoxStoresNoneAndMutedAsNotPlayed()
    {
        var state = new ChordBoxWindowState(Open(1).Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0]) { Name = "C" };
        var seen = new List<NutMark>();
        for (int click = 0; click < 3; click++)
        {
            state.Click(2, ChordBoxWindowState.NutRow);
            seen.Add(state.MarkOf(2));
        }

        Assert.Equal([NutMark.Open, NutMark.Muted, NutMark.None], seen);
        state.Click(2, ChordBoxWindowState.NutRow);
        Assert.Equal(0, state.ToBox().Frets[2]);
        state.Click(2, ChordBoxWindowState.NutRow);
        Assert.Equal(-1, state.ToBox().Frets[2]);
    }

    [Fact]
    public void TheCellSentence_SaysStringFretAndWhatIsThere()
    {
        // The strings are numbered as on the tab: 1 is the highest, so the grid's left column is string 6.
        var state = Blank();
        Assert.Equal("String 6, above the nut, no mark", state.CellSentence());
        state.ToggleCursorCell();
        Assert.Equal("String 6, above the nut, open", state.CellSentence());
        state.ToggleCursorCell();
        Assert.Equal("String 6, above the nut, muted", state.CellSentence());

        state.MoveCursor(3, 2);
        Assert.Equal("String 3, fret 2, no dot", state.CellSentence());
        state.ToggleCursorCell();
        Assert.Equal("String 3, fret 2, dot", state.CellSentence());
    }

    [Fact]
    public void TheWindow_SaysTheCellInALiveLine()
    {
        Assert.Contains("x:Name=\"CellText\"", AppSource.File("ChordBoxWindow.xaml"));
        Assert.Contains("LiveText.SayAgain(CellText, state.CellSentence())", AppSource.File("ChordBoxWindow.xaml.cs"));
    }

    [Fact]
    public void ArrowKeysMoveTheCell_StopAtTheEdges_AndSpaceTogglesADot()
    {
        var state = Blank();

        state.MoveCursor(-1, -1);
        Assert.Equal((0, ChordBoxWindowState.NutRow), (state.CursorString, state.CursorRow));
        state.MoveCursor(2, 2);
        Assert.Equal((2, 2), (state.CursorString, state.CursorRow));
        state.ToggleCursorCell();
        Assert.Equal(2, state.DotRow(2));
        Assert.Equal(2, state.ToBox().Frets[2]);
        state.ToggleCursorCell();
        Assert.Null(state.DotRow(2));
        state.MoveCursor(100, 100);
        Assert.Equal((state.StringCount - 1, ChordBox.ShownFrets), (state.CursorString, state.CursorRow));
        state.MoveCursor(0, -100);
        state.ToggleCursorCell();
        Assert.Equal(NutMark.Open, state.MarkOf(state.StringCount - 1));
    }

    [Fact]
    public void TheFirstFret_IsFrom1To24_AndTheRowsFollowIt()
    {
        var state = Blank();

        Assert.False(state.SetFirstFret(0).Success);
        Assert.False(state.SetFirstFret(25).Success);
        Assert.Equal("The first fret of a chord box is from 1 to 24.", state.SetFirstFret(25).Message);
        Assert.True(state.SetFirstFret(24).Success);
        Assert.Equal(24, state.FirstFret);
        Assert.True(state.SetFirstFret(7).Success);
        state.Click(3, 2);
        Assert.Equal(8, state.ToBox().Frets[3]);
        Assert.Equal([7, 8, 9, 10, 11], Enumerable.Range(1, 5).Select(state.FretOfRow));
    }

    [Fact]
    public void ADotOutsideTheShownFrets_IsNamedAtOK()
    {
        var state = Blank();
        state.Name = "Am";
        state.Click(3, 2);
        state.SetFirstFret(5);

        Assert.Equal("The dot on fret 2 is outside the 5 frets that start at fret 5: change the first fret.", state.Problem());
    }

    [Theory]
    [InlineData("(2.5 7.2)", 0, "The dots on fret 2 and fret 7 are too far apart: a chord box shows 5 frets. Take one of them off. The dot on fret 7 is on string 2.")]
    [InlineData("(3.5 7.2)", 0, "")]
    [InlineData("(3.5 7.2)", 5, "The dot on fret 3 is outside the 5 frets that start at fret 5: change the first fret.")]
    public void DotsThatNoFirstFretShows_SayThatTheyAreTooFarApart(string chord, int firstFret, string expected)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :4 {chord} r r r |"), "", SongPlace.New, [], []));
        var state = new ChordBoxWindowState(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]) { Name = "X" };
        state.FillFromNotes();
        if (firstFret > 0)
        {
            state.SetFirstFret(firstFret);
        }

        Assert.Equal(expected, state.Problem());
    }

    [Fact]
    public void TheBarre_IsOneOfTheShownFrets()
    {
        var state = Blank();
        state.SetFirstFret(5);

        Assert.Equal([5, 6, 7, 8, 9], state.BarreChoices);
        state.SetBarre(5);
        Assert.Equal(5, state.ToBox().Barre);
        state.SetBarre(null);
        Assert.Null(state.ToBox().Barre);
    }

    [Fact]
    public void ABarreLeftOutsideTheShownFrets_IsListed_SoThatItCanBeTakenOff()
    {
        var state = Blank();
        state.Name = "Am";
        state.SetBarre(3);
        state.SetFirstFret(5);

        Assert.Equal([3, 5, 6, 7, 8, 9], state.BarreChoices);
        Assert.StartsWith("The barre on fret 3 ", state.Problem());

        state.SetBarre(null);

        Assert.Equal([5, 6, 7, 8, 9], state.BarreChoices);
        Assert.Equal("", state.Problem());
    }

    [Fact]
    public void TheNameComesFirst_AnEmptyNameIsRefusedAtOK()
    {
        var state = Blank();
        state.Click(0, 1);

        Assert.Equal("A chord box needs a chord name: type the name first.", state.Problem());
        state.Name = "G";
        Assert.Equal("", state.Problem());
    }

    [Fact]
    public void FromNotesAndFromName_FillTheDots_AndLooksLikeNamesTheChord()
    {
        var state = Blank();

        state.FillFromNotes();
        Assert.Equal([0, 2, 2, 0, 0, 0], state.ToBox().Frets);
        Assert.Equal("Looks like: Em", state.LooksLike());

        state.Name = "Am";
        Assert.True(state.FillFromName().Success);
        Assert.Equal("Looks like: Am", state.LooksLike());
        var drawn = state.ToBox().Frets;
        state.Name = "Xyz";
        var refused = state.FillFromName();
        Assert.Equal((false, "No common shape is known for this name on this tuning."), (refused.Success, refused.Message));
        Assert.Equal(drawn, state.ToBox().Frets);
        Assert.Contains("ProblemText.Text = result.Success ? \"\" : result.Message;", AppSource.File("ChordBoxWindow.xaml.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Hear_PlaysThePlayedStrings_AndIsNothingWhenNoStringIsPlayed()
    {
        var state = Blank();
        Assert.Null(state.HearMidi());

        state.FillFromNotes();
        Assert.NotNull(state.HearMidi());
    }

    [Fact]
    public void OK_WritesTheBoxAsOneUndoStep_WithTheNameOnTheBeat_AndUndoTakesItOff()
    {
        using var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(Path.Combine(Path.GetTempPath(), "chordbox-" + Guid.NewGuid().ToString("N"))), _ => null)
        {
            ShowChordBox = state =>
            {
                state.Name = "em";
                state.FillFromNotes();
                return true;
            },
        };

        var result = runner.Run(EditorTools.Registry.ForAction(EditorAction.ChordBox)!, screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("Undo Add chord box Em", screen.History.UndoText);
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal("Em", beat.Chord!.Name);
        Assert.Equal([0, 2, 2, 0, 0, 0], ChordBox.Of(beat.Chord)!.Frets);
        screen.Undo();
        Assert.Null(beat.Chord);
    }

    [Fact]
    public void Cancel_WritesNothing_AndEmptySpaceIsRefusedWithASentence()
    {
        using var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(Path.Combine(Path.GetTempPath(), "chordbox-" + Guid.NewGuid().ToString("N"))), _ => null) { ShowChordBox = _ => false };
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordBox)!;

        Assert.True(runner.Run(tool, screen).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];
        beat.IsEmpty = true;
        screen.Selection.SelectBeat(beat);
        Assert.Equal("A chord box goes on a note or a rest.", runner.Run(tool, screen).Message);
    }

    [Theory]
    [InlineData("30")]
    [InlineData("abc")]
    [InlineData("")]
    public void SetFirstFretText_RefusesWhatIsNoFretFrom1To24_AndKeepsTheOldOne(string typed)
    {
        var state = Blank();

        var result = state.SetFirstFretText(typed);

        Assert.False(result.Success);
        Assert.Contains("from 1 to 24", result.Message);
        Assert.Equal(1, state.FirstFret);
    }

    [Fact]
    public void SetFirstFretText_TakesATypedNumber()
    {
        var state = Blank();

        Assert.True(state.SetFirstFretText("7").Success);

        Assert.Equal(7, state.FirstFret);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Select by criteria with a technique, and Clear techniques: each mark works over bars and tracks, and a clear is one undo step that leaves texts and lyrics alone.</summary>
public class SelectAndClearTechniqueTests
{
    private const string Plain = "3.6 3.6 3.6 3.6";

    /// <summary>Each technique, a first bar and a second bar that carry it in different places, and how many notes of a bar the filter finds (a hammer-on marks both notes of its pair).</summary>
    public static TheoryData<NoteTechnique, string, string, int> Marks => new()
    {
        { NoteTechnique.HammerOnOrPullOff, "5.6{h} 7.6 3.6 3.6", "3.6 3.6 5.6{h} 7.6", 2 },
        { NoteTechnique.Slide, "5.6{ss} 7.6 3.6 3.6", "3.6 3.6 5.6{ss} 7.6", 1 },
        { NoteTechnique.Bend, "3.6{b (0 4)} 3.6 3.6 3.6", "3.6 3.6 3.6{b (0 4)} 3.6", 1 },
        { NoteTechnique.Vibrato, "3.6{v} 3.6 3.6 3.6", "3.6 3.6 3.6{v} 3.6", 1 },
        { NoteTechnique.PalmMute, "3.6{pm} 3.6 3.6 3.6", "3.6 3.6 3.6{pm} 3.6", 1 },
        { NoteTechnique.LetRing, "3.6{lr} 3.6 3.6 3.6", "3.6 3.6 3.6{lr} 3.6", 1 },
        { NoteTechnique.Staccato, "3.6{st} 3.6 3.6 3.6", "3.6 3.6 3.6{st} 3.6", 1 },
        { NoteTechnique.Accent, "3.6{ac} 3.6 3.6 3.6", "3.6 3.6 3.6{ac} 3.6", 1 },
        { NoteTechnique.Ghost, "3.6{g} 3.6 3.6 3.6", "3.6 3.6 3.6{g} 3.6", 1 },
        { NoteTechnique.Dead, "x.6 3.6 3.6 3.6", "3.6 3.6 x.6 3.6", 1 },
        { NoteTechnique.Harmonic, "3.6{nh} 3.6 3.6 3.6", "3.6 3.6 3.6{nh} 3.6", 1 },
    };

    private static EditorScreen Open(string firstBar, string secondBar) =>
        new(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" :4 {firstBar} | {secondBar} | \\track \"B\" :4 {firstBar} | {secondBar} |"), "", SongPlace.New, [], []));

    private static int MarkedNotes(Score score, NoteTechnique technique) =>
        ScoreFacts.AllNotes(score).Count(note => (NoteFilter.TechniquesOf(note) & technique) != NoteTechnique.None);

    [Theory]
    [MemberData(nameof(Marks))]
    public void SelectByTechnique_FindsExactlyTheMarkedNotes_OfOneTrack_AndOfASelectedBarOnEveryTrack(NoteTechnique technique, string firstBar, string secondBar, int perBar)
    {
        var screen = Open(firstBar, secondBar);
        var criteria = new SelectByCriteria { Technique = technique };

        var inTrackTwo = SelectBy.Find(screen.Score, screen.Selection, 1, criteria, PitchSelectScope.ActiveTrack);

        Assert.Equal(2 * perBar, inTrackTwo.Count);
        Assert.All(inTrackTwo, item => Assert.Equal(1, item.Position.Track));
        Assert.Equal([0, 1], inTrackTwo.Select(item => item.Position.Bar).Distinct());

        screen.Selection.SelectBars(screen.Score, 0, 1, 1, 1);
        var inSecondBar = SelectBy.Find(screen.Score, screen.Selection, 0, criteria, PitchSelectScope.Selection);

        Assert.Equal(2 * perBar, inSecondBar.Count);
        Assert.All(inSecondBar, item => Assert.Equal(1, item.Position.Bar));
        Assert.Equal([0, 1], inSecondBar.Select(item => item.Position.Track).Distinct());
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void ClearTechniques_TakesTheMarkOffEveryBarAndTrack_AsOneUndoStep(NoteTechnique technique, string firstBar, string secondBar, int perBar)
    {
        var screen = Open(firstBar, secondBar);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 1);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.Equal(4 * perBar, MarkedNotes(screen.Score, technique));

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, MarkedNotes(screen.Score, technique));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("Undo Clear techniques", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(4 * perBar, MarkedNotes(screen.Score, technique));
    }

    [Fact]
    public void ClearTechniques_OnlyTouchesTheSelection_AndLeavesTextsAndLyricsAlone()
    {
        var screen = Open("3.6{pm} 3.6{g} 3.6 3.6", "3.6{ac} 3.6 3.6 3.6");
        var firstBeat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        firstBeat.Text = "riff";
        firstBeat.Lyrics = ["la"];
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        var firstBar = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(0, firstBar.Count(beat => beat.Notes.Any(note => NoteFilter.TechniquesOf(note) != NoteTechnique.None)));
        Assert.Equal("riff", firstBar[0].Text);
        Assert.Equal(["la"], firstBar[0].Lyrics);
        Assert.Equal(AccentuationType.Normal, screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].Accentuated);
        // Track B has the same bars and was not selected: its palm mute and accent stay, and so does the accent of bar 2 of track A.
        Assert.Equal(3, MarkedNotes(screen.Score, NoteTechnique.PalmMute | NoteTechnique.Accent));
    }

    [Fact]
    public void ClearTechniques_KeepsABeatsLetRingOnTheNotesThatWereNotSelected()
    {
        var screen = Open("(3.6 4.5) 3.6 3.6 3.6", Plain);
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        chord.Notes[0].IsLetRing = true;
        chord.Notes[1].IsLetRing = true;
        screen.Selection.SelectNote(chord.Notes[0]);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true], chord.Notes.Select(note => note.IsLetRing));
    }

    [Fact]
    public void ClearTechniques_WithNothingToClear_SaysSo_AndChangesNothing()
    {
        var screen = Open(Plain, Plain);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 1);

        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));

        Assert.False(result.Success);
        Assert.Equal("The selected notes have no technique marks.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ClearTechniques_IsAToolWithALineInTheEditMenu()
    {
        var tool = EditorTools.Registry.ForId("clear-techniques");

        Assert.NotNull(tool);
        Assert.Equal(EditorAction.ClearTechniques, tool.Action);
        var edit = EditorMenuBar.Menus.First(menu => menu.Title == "Edit");
        Assert.Contains(edit.Lines, line => line.Action == EditorAction.ClearTechniques && line.Label == "Clear techniques");
    }
}

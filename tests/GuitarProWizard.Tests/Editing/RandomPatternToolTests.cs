using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RandomPatternToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 {ch \"Am\"} 2.6 3.6 5.6 | 0.6 {ch \"F\"} 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    private static readonly int[] AmClasses = [9, 0, 4];
    private static readonly int[] FClasses = [5, 9, 0];
    private static readonly int[] CMajorClasses = [0, 2, 4, 5, 7, 9, 11];

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(RandomPatternTool.Fields).With("grid", "Quarter").With("density", "100").With("longest", "1").With("root", "C").With("seed", "5"),
            (values, change) => values.With(change.Key, change.Value));

    private static EditorScreen Open(int firstBar = 1, int lastBar = 2)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, firstBar, lastBar);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen, int track, int bar) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Count > 0 ? (int)beat.Notes[0].RealValue : -1)];

    [Fact]
    public void Replace_WritesRandomNotesOverTheSelectedBarsOnly_InRangeAndScale_AndTheRestStays()
    {
        var screen = Open();
        var firstBar = Pitches(screen, 0, 0);
        var lastBar = Pitches(screen, 0, 3);

        var result = RandomPatternTool.Run(screen, Values(("lowest", "C3"), ("highest", "C4")));

        Assert.True(result.Success, result.Message);
        Assert.Equal(firstBar, Pitches(screen, 0, 0));
        Assert.Equal(lastBar, Pitches(screen, 0, 3));
        Assert.Equal([53, 59, 55, 60], Pitches(screen, 0, 1));
        Assert.Equal([59, 52, 52, 59], Pitches(screen, 0, 2));
    }

    [Fact]
    public void Replace_IsOneUndoStep_ThatRestoresTheSavedFileExactly()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(RandomPatternTool.Run(screen, Values()).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void NewTrack_HasTheSameBars_NotesOnlyInTheSelectedOnes_AndUndoRemovesIt()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = RandomPatternTool.Run(screen, Values(("target", "New track")));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal(4, screen.Score.Tracks[1].Staves[0].Bars.Count);
        Assert.Equal([-1], Pitches(screen, 1, 0));
        Assert.Equal([-1], Pitches(screen, 1, 3));
        Assert.Equal(4, Pitches(screen, 1, 1).Count(pitch => pitch >= 0));
        Assert.Equal(4, Pitches(screen, 1, 2).Count(pitch => pitch >= 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ChordTones_FollowTheTypedChordsOfEachBar_AndAnyNoteStaysInTheRange()
    {
        var screen = Open();

        Assert.True(RandomPatternTool.Run(screen, Values(("source", "Chord tones only"), ("chords", "Am F"), ("lowest", "C3"), ("highest", "C5"))).Success);

        Assert.All(Pitches(screen, 0, 1), pitch => Assert.Contains(pitch % 12, AmClasses));
        Assert.All(Pitches(screen, 0, 2), pitch => Assert.Contains(pitch % 12, FClasses));

        var any = Open();
        Assert.True(RandomPatternTool.Run(any, Values(("source", "Any note"), ("lowest", "C3"), ("highest", "C4"), ("density", "100"))).Success);
        Assert.All(Pitches(any, 0, 1).Concat(Pitches(any, 0, 2)), pitch => Assert.InRange(pitch, 48, 60));
    }

    [Fact]
    public void ChordTones_ReadTheChordNamesOfTheSongWhenNoneAreTyped()
    {
        var screen = Open(0, 1);

        Assert.True(RandomPatternTool.Run(screen, Values(("source", "Chord tones only"), ("lowest", "C3"), ("highest", "C5"))).Success);

        Assert.All(Pitches(screen, 0, 0), pitch => Assert.Contains(pitch % 12, AmClasses));
        Assert.All(Pitches(screen, 0, 1), pitch => Assert.Contains(pitch % 12, FClasses));
    }

    [Fact]
    public void Scale_KeepsEveryNoteInTheChosenScale_AndTheSameSeedGivesTheSameNotes()
    {
        var first = Open();
        var second = Open();

        Assert.True(RandomPatternTool.Run(first, Values(("density", "70"), ("longest", "2"), ("grid", "Eighth"))).Success);
        Assert.True(RandomPatternTool.Run(second, Values(("density", "70"), ("longest", "2"), ("grid", "Eighth"))).Success);

        Assert.Equal(Pitches(first, 0, 1), Pitches(second, 0, 1));
        Assert.All(Pitches(first, 0, 1).Concat(Pitches(first, 0, 2)).Where(pitch => pitch >= 0), pitch => Assert.Contains(pitch % 12, CMajorClasses));
    }

    [Fact]
    public void Refused_ForNoNotes_ARangeTheWrongWayRound_OrAChordNameThatIsNoChord()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal("The density gives no notes: raise it.", RandomPatternTool.Run(screen, Values(("density", "0"))).Message);
        Assert.Equal("The lowest pitch must not be above the highest pitch.", RandomPatternTool.Run(screen, Values(("lowest", "E4"), ("highest", "E2"))).Message);
        Assert.Equal("Xyz is not a chord: type names such as Am7, F#m or C/E, or - for no chord.", RandomPatternTool.Fields.Single(field => field.Key == "chords").Problem("Am Xyz"));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal("8 random notes over 2 bars go into the selected bars.", RandomPatternTool.Preview(screen, Values()));
    }
}

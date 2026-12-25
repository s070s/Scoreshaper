using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Shift with an arrow or a click goes on from the two ends of a selection made with the mouse.</summary>
public class SelectionExtendTests
{
    private const string ThreeBars = "1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | 9.6 10.6 11.6 12.6 |";

    private static (EditorScreen Screen, EditorKeyActions Keys) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song(ThreeBars)), "", SongPlace.New, [], []));
        return (screen, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    private static Beat BeatAt(EditorScreen screen, int number) => screen.Score.Tracks[0].Staves[0].Bars[number / 4].Voices[0].Beats[number % 4];

    /// <summary>The selected beats as their numbers in the song, from 1.</summary>
    private static List<int> Selected(EditorScreen screen) =>
        [.. screen.Selection.Items.Select(item => (item.Position.Bar * 4) + item.Position.Beat + 1).Distinct().Order()];

    private static List<int> Range(int first, int last) => [.. Enumerable.Range(first, last - first + 1)];

    /// <summary>What a drag from beat 1 to beat 8 leaves: that range, and the cursor still on the pressed beat.</summary>
    private static void DragOneToEight(EditorScreen screen)
    {
        screen.Cursor.MoveTo(BeatAt(screen, 0), StaffKind.Tab, null, null);
        screen.Selection.SelectRange(BeatAt(screen, 0), BeatAt(screen, 7));
    }

    private static void BoxRoundBeatsTwoAndThree(EditorScreen screen)
    {
        screen.Cursor.MoveTo(BeatAt(screen, 0), StaffKind.Tab, null, null);
        screen.Selection.SelectNotes([.. BeatAt(screen, 2).Notes, .. BeatAt(screen, 1).Notes]);
    }

    [Theory]
    [InlineData(EditorAction.ExtendRight, 9)]
    [InlineData(EditorAction.ExtendLeft, 7)]
    public void ShiftArrow_AfterADrag_GoesOnFromTheDraggedEnd(EditorAction action, int last)
    {
        var (screen, keys) = Open();
        DragOneToEight(screen);

        keys.Do(action);

        Assert.Equal(Range(1, last), Selected(screen));
    }

    [Fact]
    public void ShiftClick_AfterABox_SelectsFromTheFirstNoteOfTheBoxToTheClick()
    {
        var (screen, _) = Open();
        BoxRoundBeatsTwoAndThree(screen);

        screen.Selection.ExtendTo(BeatAt(screen, 9));

        Assert.Equal(Range(2, 10), Selected(screen));
    }

    [Fact]
    public void ShiftRight_AfterABox_GoesOnFromTheLastNoteOfTheBox()
    {
        var (screen, keys) = Open();
        BoxRoundBeatsTwoAndThree(screen);

        keys.Do(EditorAction.ExtendRight);

        Assert.Equal(Range(2, 4), Selected(screen));
    }

    [Fact]
    public void ShiftRight_OnTheLastBeat_DoesNotMoveTheCursorBehindIt()
    {
        var (screen, keys) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 10), BeatAt(screen, 11));
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();

        keys.Do(EditorAction.ExtendRight);

        Assert.False(screen.Cursor.IsAtEnd);
        Assert.Equal(Range(11, 12), Selected(screen));
    }

    [Fact]
    public void ShiftLeft_WithNothingSelectedAtTheEnd_SelectsTheLastBeat()
    {
        var (screen, keys) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();

        var result = keys.Do(EditorAction.ExtendLeft);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Range(12, 12), Selected(screen));
    }
}

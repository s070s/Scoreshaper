using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Typing on a drum track: Up and Down choose the drum of the kit, any number key puts its hit in or takes it out.</summary>
public class DrumEntryTests
{
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 | r r r r |";
    private const int Kick = 36;

    private static (EditorScreen Screen, EditorKeyActions Keys) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Drums), "", SongPlace.New, [], []));
        return (screen, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    private static List<int> SoundsAt(EditorScreen screen, int bar, int beat) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.Select(MusicReader.SoundingPitch).Order()];

    private static IReadOnlyList<int> Kit(EditorScreen screen) => [.. DrumKit.PiecesOf(screen.Score.Tracks[0].Staves[0]).Select(piece => piece.Sound)];

    [Fact]
    public void UpAndDown_StepThroughTheDrumsOfTheKit_StartingAtTheKick()
    {
        var (screen, keys) = Open();
        var kit = Kit(screen);

        Assert.Equal(Kick, kit[0]);
        Assert.Equal(Kick, screen.Cursor.Pitch);
        keys.Do(EditorAction.Up);
        Assert.Equal(kit[1], screen.Cursor.Pitch);
        keys.Do(EditorAction.Up);
        Assert.Equal(kit[2], screen.Cursor.Pitch);
        keys.Do(EditorAction.Down);
        keys.Do(EditorAction.Down);
        keys.Do(EditorAction.Down);
        Assert.Equal(Kick, screen.Cursor.Pitch);
    }

    [Fact]
    public void ANumberKey_PutsTheChosenDrumIn_AndTakesItOutAgain_EachOneUndoStep()
    {
        var (screen, keys) = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.GoToBar(1);
        keys.Do(EditorAction.Up);
        int chosen = Kit(screen)[1];

        Assert.True(keys.Do(EditorAction.Fret).Success);
        Assert.Equal([chosen], SoundsAt(screen, 1, 0));
        Assert.Equal((1, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(chosen, screen.Cursor.MatchingNote is { } note ? MusicReader.SoundingPitch(note) : 0);

        Assert.True(keys.Do(EditorAction.Fret).Success);
        Assert.Empty(SoundsAt(screen, 1, 0));
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ALetter_OnADrumTrack_SaysHowDrumsAreTyped()
    {
        var (screen, _) = Open();

        var result = screen.Entry.TypeLetter('C');

        Assert.False(result.Success);
        Assert.Equal("This is a drum track: choose the drum with Up and Down and press a number key, or click it in the Percussion pane.", result.Message);
    }

    [Fact]
    public void TheCursorBox_OnTheDrumStaff_SitsWhereThatDrumIsDrawn()
    {
        var score = TestSongs.FromAlphaTex(Drums);
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        var line = page.DrawWindow(0)[0];
        int checkedNotes = 0;

        foreach (var spot in line.Notes.Where(spot => spot.Kind == StaffKind.Standard))
        {
            var note = spot.Note;
            var staff = line.Staves.First(candidate => candidate.Bar == note.Beat.Voice.Bar && candidate.Kind == StaffKind.Standard);
            double centerX = spot.Box.X + (spot.Box.Width / 2);

            var box = HitTest.CursorBox(staff, centerX, 1, MusicReader.SoundingPitch(note));

            Assert.NotNull(box);
            double drawnY = spot.Box.Y + (spot.Box.Height / 2);
            double cursorY = box.Value.Y + (box.Value.Height / 2);
            Assert.True(Math.Abs(drawnY - cursorY) < box.Value.Height / 2, $"sound {MusicReader.SoundingPitch(note)}: drawn at {drawnY:F1}, cursor at {cursorY:F1}");
            checkedNotes++;
        }

        Assert.Equal(4, checkedNotes);
    }
}

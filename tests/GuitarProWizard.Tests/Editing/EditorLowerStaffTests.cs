using System.Globalization;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.LowerStaffSongs;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C09-006, part A: the cursor goes to the lower staff, and typing and the panels work there.</summary>
public class EditorLowerStaffTests
{
    private const string Rests = "\\title \"R\" . \\track \"Piano\" \\instrument 0 :4 r r r r | r r r r |";

    // Six strings above and five below, each staff with its own tab.
    private const string TwoTabs =
        "\\title \"S\" . \\track \"G\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 r r r r | \\staff{tabs} \\tuning G2 D2 A1 E1 B0 :4 0.5 r r r |";

    private static (EditorScreen Screen, PlacedLine Line) Drawn()
    {
        var screen = OpenPiano();
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, screen.Placed[0]);
    }

    private static void ClickLowerStaff(EditorScreen screen, PlacedLine line, int bar, int beat)
    {
        var spot = line.Line.Beats.First(candidate => candidate.Beat == BeatAt(screen, Lower, bar, beat));
        var staff = line.Line.Staves.First(candidate => candidate.Bar == spot.Beat.Voice.Bar);
        double x = line.X + ((spot.Box.X + (spot.Box.Width / 2)) * EditorSheet.BaseScale);
        double y = line.Y + ((staff.Box.Y + (staff.Box.Height / 2)) * EditorSheet.BaseScale);
        var mouse = new EditorMouse(screen);
        mouse.Press(x, y, false, false);
        mouse.Release();
    }

    private static double TopOfLowerStaff(EditorScreen screen, PlacedLine line, int bar)
    {
        var staff = line.Line.Staves.First(spot => spot.Bar == BeatAt(screen, Lower, bar, 0).Voice.Bar);
        return line.Y + (staff.Box.Y * screen.DrawScale);
    }

    private static OverlayShape CursorColumn(EditorScreen screen) => Assert.Single(EditorOverlay.Build(screen), shape => shape.Kind == OverlayKind.CursorColumn);

    [Fact]
    public void AClickOnTheLowerStaff_PutsTheCursorThere_AndTheColumnIsDrawnThereOnly()
    {
        var (screen, line) = Drawn();

        ClickLowerStaff(screen, line, 0, 1);

        Assert.Equal(new BeatPosition(0, Lower, 0, 0, 1), screen.Cursor.Position);
        Assert.Equal(TopOfLowerStaff(screen, line, 0), CursorColumn(screen).Y, 3);
    }

    [Fact]
    public void TheColumnAtTheEndOfTheSong_StandsAfterTheLowerStaffOnly()
    {
        var (screen, line) = Drawn();
        GoLower(screen, 1, 3);

        screen.Cursor.NextBeat();

        Assert.Equal(TopOfLowerStaff(screen, line, 1), CursorColumn(screen).Y, 3);
    }

    [Fact]
    public void ShowCursor_BringsTheLowerStaffIntoALowArea()
    {
        var screen = OpenPiano();
        screen.SetViewport(1100, 110, 1);
        screen.Draw().Dispose();
        GoLower(screen);

        screen.ShowCursor();
        screen.Draw().Dispose();

        var column = CursorColumn(screen);
        Assert.InRange(column.Y, 0, 110 - column.Height);
    }

    [Theory]
    // The A nearest the note before it in the lower staff: none before the first beat (middle C), C3 before the third beat of bar 2.
    [InlineData(0, 0, "57")]
    [InlineData(1, 2, "45")]
    public void ATypedLetter_GoesToTheLowerStaff_AndOneUndoGivesTheSongBack(int bar, int beat, string pitch)
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        string upper = Notes(screen, Upper, bar);
        GoLower(screen, bar, beat);

        var result = screen.Finish(screen.Entry.TypeLetter('a'));

        Assert.True(result.Success, result.Message);
        Assert.Equal(upper, Notes(screen, Upper, bar));
        Assert.Equal(pitch, Notes(screen, Lower, bar).Split(' ')[beat]);
        Assert.Equal(Lower, screen.Cursor.Position!.Staff);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ALetterAtTheEndOfTheSong_AddsABarAndGoesToTheLowerStaff()
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen, 1, 3);
        screen.Cursor.NextBeat();

        var result = screen.Finish(screen.Entry.TypeLetter('a'));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("45", Notes(screen, Upper, 2));
        Assert.StartsWith("45", Notes(screen, Lower, 2));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AVoiceTwoNoteAndAnInsertedNote_StayInTheLowerStaff(bool isInsert)
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen, 0, 1);
        screen.Entry.IsInsertMode = isInsert;
        if (!isInsert)
        {
            Assert.True(screen.Cursor.SetVoice(2).Success);
        }

        var result = screen.Finish(screen.Entry.TypeLetter('a'));

        Assert.True(result.Success, result.Message);
        Assert.Equal("72 - 64 -", Notes(screen, Upper, 0));
        var lowerVoices = screen.Score.Tracks[0].Staves[Lower].Bars[0].Voices;
        Assert.True(isInsert ? Notes(screen, Lower, 0).StartsWith("- 57 48", StringComparison.Ordinal) : lowerVoices.Count > 1 && !lowerVoices[1].IsEmpty);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void UpAndDown_GoThroughTheStaves_AndAnotherTrackStartsAtItsUpperStaff()
    {
        var screen = OpenPiano("\\title \"T\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | \\track \"Guitar\" :4 0.6 0.6 0.6 0.6 |");
        var cursor = screen.Cursor;
        (int Track, int Staff) Spot() => (cursor.Position!.Track, cursor.Position!.Staff);

        cursor.NextTrack();
        Assert.Equal((0, Lower), Spot());
        cursor.NextTrack();
        Assert.Equal((1, Upper), Spot());
        cursor.NextTrack();
        Assert.Equal((1, Upper), Spot());
        cursor.PreviousTrack();
        Assert.Equal((0, Lower), Spot());
        cursor.PreviousTrack();
        Assert.Equal((0, Upper), Spot());
        cursor.PreviousTrack();
        Assert.Equal((0, Upper), Spot());

        GoLower(screen);
        screen.ActiveTrack = 1;
        screen.ActiveTrack = 0;
        Assert.Equal((0, Upper), Spot());
    }

    [Fact]
    public void UndoOfTheDoubleStaff_BringsTheCursorBackToTheUpperStaff()
    {
        var screen = Open(TestSongs.FromAlphaTex(Piano));
        Assert.True(screen.Apply(new SetStavesCommand(0, true)).Success);
        GoLower(screen, 0, 1);
        Assert.Equal(Lower, screen.Cursor.Position!.Staff);

        Assert.True(screen.Undo().Success);

        Assert.Equal(Upper, screen.Cursor.Position!.Staff);
        Assert.NotNull(screen.Cursor.CurrentBeat);
    }

    [Fact]
    public void TheSidePanel_ShowsAndChangesTheNoteOfTheLowerStaff()
    {
        var screen = OpenPiano();
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));
        GoLower(screen, 0, 1);
        screen.Cursor.Restore(screen.Cursor.Place with { Pitch = 48 });

        Assert.Equal(("C", "3"), (panel.Value(PanelField.Pitch), panel.Value(PanelField.Octave)));
        Assert.True(panel.Set(PanelField.Octave, "2").Success);

        Assert.Equal("- 36 - 43", Notes(screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(screen, Upper, 0));
    }

    [Fact]
    public void TheSentence_NamesTheLowerStaffOnce_AlsoBetweenEqualRests()
    {
        var screen = OpenPiano(Rests);
        var toolbar = new EditorToolbar(screen);
        Assert.DoesNotContain("staff", toolbar.Status().Spoken, StringComparison.OrdinalIgnoreCase);

        screen.Cursor.NextTrack();
        Assert.StartsWith("Lower staff, Bar 1", toolbar.Status().Spoken);
        screen.Cursor.NextBeat();
        Assert.DoesNotContain("staff", toolbar.Status().Spoken, StringComparison.OrdinalIgnoreCase);
        screen.Cursor.PreviousTrack();
        Assert.StartsWith("Upper staff, Bar 1", toolbar.Status().Spoken);
    }

    [Fact]
    public void TheStringsAreCountedOnTheStaffOfTheCursor()
    {
        var screen = Open(TestSongs.FromAlphaTex(TwoTabs));
        var toolbar = new EditorToolbar(screen);

        screen.Cursor.MoveTo(BeatAt(screen, Lower, 0, 0), StaffKind.Tab, 1, null);

        var status = toolbar.Status();
        Assert.Equal("String 5, fret 0", status.Position);
        Assert.Contains("string 5, fret 0", status.Spoken);
    }

    [Fact]
    public void ATypedFret_GoesToTheStringsOfTheLowerStaff_AndUndoGivesTheSongBack()
    {
        var screen = Open(TestSongs.FromAlphaTex(TwoTabs));
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.MoveTo(BeatAt(screen, Lower, 0, 1), StaffKind.Tab, 5, null);

        var result = screen.Finish(screen.Entry.TypeFret(3));

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, (int)Assert.Single(BeatAt(screen, Lower, 0, 1).Notes).Fret);
        Assert.Empty(BeatAt(screen, Upper, 0, 1).Notes);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AChordOfTheLibrary_UsesTheStringsOfTheLowerStaff_AndUndoGivesTheSongBack()
    {
        var screen = Open(TestSongs.FromAlphaTex(TwoTabs));
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.MoveTo(BeatAt(screen, Lower, 0, 1), StaffKind.Tab, 1, null);
        var library = ChordLibraryTool.Open(screen, out string problem)!;
        library.Refresh();
        var fingering = library.Rows[0];

        var result = library.Write(fingering);

        Assert.True(result.Success, problem + result.Message);
        Assert.Equal(fingering.Pitches.Order(), BeatAt(screen, Lower, 0, 1).Notes.Select(note => (int)note.RealValue).Order());
        Assert.Empty(BeatAt(screen, Upper, 0, 1).Notes);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void CopyVoiceWithNothingSelected_CopiesTheLowerStaff_AndUndoGivesTheSongBack()
    {
        var screen = OpenPiano();
        var before = EditTestHelper.SavedContent(screen.Score);
        GoLower(screen);
        var values = new ToolValues(new Dictionary<string, string>
        {
            [VoiceMoveTool.FromKey] = 1.ToString(CultureInfo.InvariantCulture),
            [VoiceMoveTool.ToKey] = 2.ToString(CultureInfo.InvariantCulture),
            [VoiceMoveTool.ModeKey] = VoiceMoveTool.CopyChoice,
            [VoiceMoveTool.FirstBarKey] = "0",
            [VoiceMoveTool.LastBarKey] = "0",
        });

        var result = VoiceMoveTool.CopyRun(screen, values);

        Assert.True(result.Success, result.Message);
        bool HasVoiceTwo(int staff) => screen.Score.Tracks[0].Staves[staff].Bars[0].Voices is { Count: > 1 } voices && !voices[1].IsEmpty;
        Assert.True(HasVoiceTwo(Lower));
        Assert.False(HasVoiceTwo(Upper));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}

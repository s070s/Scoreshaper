using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class StatusPickTests
{
    private const string TwoTracks = "\\title \"Pick\" . \\track \"Lead\" :4 2.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 |";

    private static EditorScreen OpenScreen()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoTracks), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static string CurrentOf(EditorScreen screen, StatusPickKind kind) => StatusPicks.Choices(screen, kind).Single(choice => choice.IsCurrent).Label;

    [Fact]
    public void Choices_Typing_TabOrStaff_WithTheOneThatIsOnMarked()
    {
        var screen = OpenScreen();

        Assert.Equal(["Typing goes to the tab", "Typing goes to the staff"], StatusPicks.Choices(screen, StatusPickKind.Typing).Select(choice => choice.Label));
        Assert.Equal("Typing goes to the tab", CurrentOf(screen, StatusPickKind.Typing));

        screen.Cursor.SwitchStaff();
        Assert.Equal("Typing goes to the staff", CurrentOf(screen, StatusPickKind.Typing));
    }

    [Fact]
    public void Choices_UseTheWordsOfTheStatusLine()
    {
        var screen = OpenScreen();
        var status = new EditorToolbar(screen).Status();

        Assert.Equal(status.Typing, CurrentOf(screen, StatusPickKind.Typing));
        Assert.Equal(status.Mode, CurrentOf(screen, StatusPickKind.Mode));
        Assert.Equal(status.Voice, CurrentOf(screen, StatusPickKind.Voice));
        Assert.Equal(status.Track, CurrentOf(screen, StatusPickKind.Track));
    }

    [Fact]
    public void Pick_Typing_SwitchesBetweenTabAndStaff_AndPickingTheCurrentOneChangesNothing()
    {
        var screen = OpenScreen();

        Assert.True(StatusPicks.Pick(screen, StatusPickKind.Typing, 1).Success);
        Assert.Equal(StaffKind.Standard, screen.Cursor.Kind);
        Assert.True(StatusPicks.Pick(screen, StatusPickKind.Typing, 1).Success);
        Assert.Equal(StaffKind.Standard, screen.Cursor.Kind);
        Assert.True(StatusPicks.Pick(screen, StatusPickKind.Typing, 0).Success);
        Assert.Equal(StaffKind.Tab, screen.Cursor.Kind);
    }

    [Fact]
    public void Pick_Mode_SetsOverwriteOrInsert()
    {
        var screen = OpenScreen();
        Assert.Equal(["Overwrite mode", "Insert mode"], StatusPicks.Choices(screen, StatusPickKind.Mode).Select(choice => choice.Label));
        Assert.Equal("Overwrite mode", CurrentOf(screen, StatusPickKind.Mode));

        StatusPicks.Pick(screen, StatusPickKind.Mode, 1);
        Assert.True(screen.Entry.IsInsertMode);
        Assert.Equal("Insert mode", CurrentOf(screen, StatusPickKind.Mode));

        StatusPicks.Pick(screen, StatusPickKind.Mode, 1);
        Assert.True(screen.Entry.IsInsertMode);

        StatusPicks.Pick(screen, StatusPickKind.Mode, 0);
        Assert.False(screen.Entry.IsInsertMode);
    }

    [Fact]
    public void Pick_Voice_ChoosesVoice1To4_LikeTheKey()
    {
        var screen = OpenScreen();
        Assert.Equal(["Voice 1", "Voice 2", "Voice 3", "Voice 4"], StatusPicks.Choices(screen, StatusPickKind.Voice).Select(choice => choice.Label));

        for (int index = 0; index < 4; index++)
        {
            Assert.True(StatusPicks.Pick(screen, StatusPickKind.Voice, index).Success);
            Assert.Equal(index, screen.Cursor.ActiveVoice);
            Assert.Equal($"Voice {index + 1}", CurrentOf(screen, StatusPickKind.Voice));
        }
    }

    [Fact]
    public void Pick_Track_ListsTheSongsTracks_AndMovesTheCursorToTheChosenOne()
    {
        var screen = OpenScreen();
        Assert.Equal(["Lead", "Bass"], StatusPicks.Choices(screen, StatusPickKind.Track).Select(choice => choice.Label));
        Assert.Equal("Lead", CurrentOf(screen, StatusPickKind.Track));

        Assert.True(StatusPicks.Pick(screen, StatusPickKind.Track, 1).Success);

        Assert.Equal(1, screen.Cursor.Track);
        Assert.Equal("Bass", CurrentOf(screen, StatusPickKind.Track));
    }

    [Theory]
    [InlineData(StatusPickKind.Typing, -1)]
    [InlineData(StatusPickKind.Typing, 2)]
    [InlineData(StatusPickKind.Mode, 2)]
    [InlineData(StatusPickKind.Voice, 4)]
    [InlineData(StatusPickKind.Track, 2)]
    [InlineData(StatusPickKind.Bar, 0)]
    public void Pick_ALineOutsideTheList_IsRefused_AndNothingChanges(StatusPickKind kind, int index)
    {
        var screen = OpenScreen();
        var before = screen.Cursor.Place;

        Assert.False(StatusPicks.Pick(screen, kind, index).Success);

        Assert.Equal(before, screen.Cursor.Place);
        Assert.False(screen.Entry.IsInsertMode);
        Assert.Equal(0, screen.Cursor.ActiveVoice);
    }

    [Fact]
    public void Choices_Bar_HasNoList_BecauseItOpensGoToBar()
    {
        Assert.Empty(StatusPicks.Choices(OpenScreen(), StatusPickKind.Bar));
    }

    // ----- A track that shows one staff (R5-F19-002) -----

    private const string NoTab = "This track has no tab, so typing goes to the staff.";
    private const string OnlyTab = "This track shows only the tab, so typing goes there.";

    // A guitar with both staves, a piano, drums and a guitar shown as tab only.
    private static EditorScreen OpenOneStaffTracks()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . \\track \"G\" :4 0.6 r r r | \\track \"P\" \\instrument 0 :4 r r r r | \\track \"D\" \\instrument percussion :4 36 r r r | \\track \"T\" :4 0.6 r r r |");
        score.Tracks[3].Staves[0].ShowStandardNotation = false;
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
    }

    [Theory]
    [InlineData(1, 0, NoTab)]
    [InlineData(2, 0, NoTab)]
    [InlineData(3, 1, OnlyTab)]
    public void Pick_Typing_OnATrackWithOneStaff_IsRefused_AndTheChoiceOfTheGuitarStays(int track, int line, string sentence)
    {
        var screen = OpenOneStaffTracks();
        // On the guitar typing goes to the other staff than the one the refused line names.
        Assert.True(StatusPicks.Pick(screen, StatusPickKind.Typing, 1 - line).Success);
        var chosen = screen.Cursor.Kind;
        screen.ActiveTrack = track;

        var result = StatusPicks.Pick(screen, StatusPickKind.Typing, line);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        screen.ActiveTrack = 0;
        Assert.Equal(chosen, screen.Cursor.Kind);
    }

    [Fact]
    public void TheTabKey_OnAPiano_SaysWhy_AndLeavesTheSelection()
    {
        var screen = OpenOneStaffTracks();
        screen.ActiveTrack = 1;
        screen.Selection.SelectBars(screen.Score, 1, 1, 0, 0);
        int selected = screen.Selection.Items.Count;
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));

        var result = keys.Do(EditorKeys.Find("Tab", false, false)!, "Tab");

        Assert.False(result.Success);
        Assert.Equal(NoTab, result.Message);
        Assert.Equal(selected, screen.Selection.Items.Count);
    }

    [Fact]
    public void AClickInAPiano_DoesNotChangeTheChoiceOfTheGuitar()
    {
        var screen = OpenOneStaffTracks();
        var pianoBeat = screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0];

        screen.Cursor.MoveTo(pianoBeat, StaffKind.Standard, null, null);
        screen.ActiveTrack = 0;

        Assert.Equal(StaffKind.Tab, screen.Cursor.Kind);
    }

    [Fact]
    public void TheTabStaffSwitch_ShowsTheSentenceOfARefusal()
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.cs");
        string setter = AppSource.Method(source, "public int TypingIndex");

        Assert.Contains("ShowMessage(result.Message)", setter, StringComparison.Ordinal);
    }
}

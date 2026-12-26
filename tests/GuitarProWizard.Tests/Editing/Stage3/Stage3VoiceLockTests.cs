using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// Edit one voice, Hide empty rests, Delete empty rests and the voice clicks (SS-ED3-VOICE-LOCK): the View lines are a screen look only (a Guitar Pro save keeps none,
/// STAGE3-WRITER-PROBE VOI-006), Delete empty rests changes the song (VOI-007 is kept by a save), and the piano roll edits the active voice.
/// Rest placement, merged rests and shared stems and noteheads are alphaTab's own automatic rules (VOI-008, VOI-009, VOI-010 and LAY-050 cannot be stored), so nothing is built for them.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3VoiceLockTests
{
    private const double PageWidth = 1200;
    private const int DarkBelow = 60;
    private const int SecondVoice = 1;
    private const int BarTicks = 3840;

    // Bar 1: four voices (frets 5, 7, 9, 11 on one string each); bar 2: voice 1 and rests of voices 2 to 4.
    private const string FourVoices =
        "\\title \"T\" . \\track \"G\" :1 5.6 | :4 5.6 6.6 7.6 8.6 | \\voice :1 7.5 | r.1 | \\voice :1 9.4 | r.1 | \\voice :1 11.3 | r.1 |";

    private static Score Song(string alphaTex = FourVoices) => TestSongs.FromAlphaTex(alphaTex);

    private static EditorScreen DrawnScreen()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static BeatPosition Start(int bar) => new(0, 0, bar, 0, 0);

    private static string Read(Score score) => string.Join(" / ", score.Tracks[0].Staves[0].Bars.Select(bar =>
        $"{bar.Index + 1}: " + string.Join(" ; ", bar.Voices.Select((voice, index) => (voice, index)).Where(entry => !entry.voice.IsEmpty).Select(entry =>
            $"v{entry.index + 1} {(entry.voice.CalculateDuration() == bar.MasterBar.CalculateDuration() ? "full" : "short")} " +
            string.Join(",", entry.voice.Beats.Select(beat => beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret))))))));

    private static (double X, double Y) TabNoteOfVoice(EditorScreen screen, int voice)
    {
        var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Tab && item.spot.Note.Beat.Voice.Bar.Index == 0 && item.spot.Note.Beat.Voice.Index == voice);
        return (placed.X + ((spot.Box.X + (spot.Box.Width / 2)) * screen.DrawScale), placed.Y + ((spot.Box.Y + (spot.Box.Height / 2)) * screen.DrawScale));
    }

    private static int DarkPixels(Score score, int? editedVoice = null, bool hideEmptyRests = false)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, editedVoice: editedVoice, hideEmptyRests: hideEmptyRests);
        using var bitmap = EditorPage.ToBitmap(page.DrawWindow(0, 2)[0], 1);
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                count += pixel.Red < DarkBelow && pixel.Green < DarkBelow && pixel.Blue < DarkBelow ? 1 : 0;
            }
        }

        return count;
    }

    [Fact]
    public void BothViewLines_AreOffByDefault_AndSeparateLinesOfTheViewMenu()
    {
        Assert.False(new EditorSettings().EditOneVoice);
        Assert.False(new EditorSettings().HideEmptyRests);

        var view = EditorMenuBar.Menus.Single(menu => menu.Title == "View");
        Assert.Equal(MenuSetting.EditOneVoice, view.Items.Single(item => item.Label == "Edit one voice").Setting);
        Assert.Equal(MenuSetting.HideEmptyRests, view.Items.Single(item => item.Label == "Hide empty rests").Setting);
    }

    [Fact]
    public void AClickOnANoteOfVoiceTwo_MovesTheCursorThere_AndMakesVoiceTwoActive()
    {
        using var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var note = TabNoteOfVoice(screen, SecondVoice);

        mouse.Press(note.X, note.Y, false, false);

        Assert.Equal(SecondVoice, screen.Cursor.ActiveVoice);
        Assert.Equal(SecondVoice, screen.Cursor.Position!.Voice);
        Assert.Equal(7, screen.Cursor.CurrentBeat!.Notes[0].Fret);
        Assert.Equal([SecondVoice], screen.Selection.Items.Select(item => item.Position.Voice).Distinct());
    }

    [Fact]
    public void AClickOnANoteOfVoiceOne_BringsTheActiveVoiceBackToOne()
    {
        using var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        screen.Cursor.SetVoice(3);

        var note = TabNoteOfVoice(screen, 0);
        mouse.Press(note.X, note.Y, false, false);

        Assert.Equal(0, screen.Cursor.ActiveVoice);
        Assert.Equal(5, screen.Cursor.CurrentBeat!.Notes[0].Fret);
    }

    [Fact]
    public void WithEditOneVoiceOn_AClickPicksOnlyTheLockedVoice_AndNotesOfOtherVoicesCannotBeClicked()
    {
        using var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        Assert.True(screen.Cursor.SetVoice(2).Success);
        screen.SetEditOneVoice(true);
        screen.Draw().Dispose();

        var voiceOne = TabNoteOfVoice(screen, 0);
        mouse.Press(voiceOne.X, voiceOne.Y, false, false);

        Assert.Equal(SecondVoice, screen.Cursor.ActiveVoice);
        Assert.DoesNotContain(screen.Selection.Items, item => item.Position.Voice == 0);
        Assert.Equal(SecondVoice, screen.Cursor.Position!.Voice);
        mouse.Release();

        var voiceTwo = TabNoteOfVoice(screen, SecondVoice);
        mouse.Press(voiceTwo.X, voiceTwo.Y, false, false);

        Assert.Equal([(SecondVoice, 7)], screen.Selection.Items.Select(item => (item.Position.Voice, screen.Score.Tracks[0].Staves[0].Bars[item.Position.Bar].Voices[item.Position.Voice].Beats[item.Position.Beat].Notes[0].Fret)));
    }

    [Fact]
    public void ChangingTheActiveVoice_WithEditOneVoiceOn_AsksForAFreshDrawing_AndOffItDoesNot()
    {
        using var screen = DrawnScreen();

        screen.Cursor.SetVoice(2);
        Assert.False(screen.IsRedrawDue);

        screen.SetEditOneVoice(true);
        screen.Draw().Dispose();
        screen.Cursor.SetVoice(3);

        Assert.True(screen.IsRedrawDue);
        screen.Draw().Dispose();
        Assert.False(screen.IsRedrawDue);
    }

    [Fact]
    public void Score_FadesTheVoicesThatAreNotEdited_AndTheSongKeepsNoStyle()
    {
        var score = Song();
        int everything = DarkPixels(score);

        int voiceOneOnly = DarkPixels(score, editedVoice: 0);
        int voiceTwoOnly = DarkPixels(score, editedVoice: SecondVoice);

        Assert.True(voiceOneOnly < everything, $"{voiceOneOnly} < {everything}");
        Assert.True(voiceTwoOnly < everything, $"{voiceTwoOnly} < {everything}");
        Assert.All(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats), beat =>
        {
            Assert.Null(beat.Style);
            Assert.All(beat.Notes, note => Assert.Null(note.Style));
        });
    }

    [Fact]
    public void Score_EditingVoiceTwoInABarWithoutIt_ShowsVoiceOneInFull()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |");

        Assert.Equal(DarkPixels(score), DarkPixels(score, editedVoice: SecondVoice));
    }

    [Fact]
    public void HideEmptyRests_HidesOnlyTheWholeBarRestsOfVoicesTwoToFour_AndTheSongStaysWhole()
    {
        var score = Song();
        string before = Read(score);
        var bars = score.Tracks[0].Staves[0].Bars;

        Assert.All(Enumerable.Range(1, 3), voice => Assert.True(VoiceRests.IsRestOnly(bars[1].Voices[voice])));
        Assert.All(Enumerable.Range(0, 4), voice => Assert.False(VoiceRests.IsRestOnly(bars[0].Voices[voice])));
        Assert.False(VoiceRests.IsRestOnly(bars[1].Voices[0]));

        int shown = DarkPixels(score);
        int hidden = DarkPixels(score, hideEmptyRests: true);

        Assert.True(hidden < shown, $"{hidden} < {shown}");
        Assert.Equal(before, Read(score));
        Assert.Equal("1: v1 full 5 ; v2 full 7 ; v3 full 9 ; v4 full 11 / 2: v1 full 5,6,7,8 ; v2 full r ; v3 full r ; v4 full r", Read(score));
        Assert.All(bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats), beat => Assert.Null(beat.Style));
    }

    [Fact]
    public void HideEmptyRests_ARestOfVoiceOne_IsStillDrawn()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :1 5.6 | r.1 | \\voice :1 7.5 | 7.5 |");

        Assert.Equal(DarkPixels(score), DarkPixels(score, hideEmptyRests: true));
    }

    [Fact]
    public void DeleteEmptyRests_TakesTheRestOnlyVoicesOut_VoiceOneKeepsTheFullBar_KeptByASave_AndUndoneByUndo()
    {
        var score = Song();

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new DeleteEmptyRestsCommand([new SelectedItem(Start(0), null), new SelectedItem(Start(1), null)]), Read);

        Assert.Equal("1: v1 full 5 ; v2 full 7 ; v3 full 9 ; v4 full 11 / 2: v1 full 5,6,7,8", applied);
        Assert.Equal("1: v1 full 5 ; v2 full 7 ; v3 full 9 ; v4 full 11 / 2: v1 full 5,6,7,8 ; v2 full r ; v3 full r ; v4 full r", Read(score));
    }

    [Fact]
    public void DeleteEmptyRests_WithNothingToDelete_IsRefusedWithAPlainSentence_AndTheSongStays()
    {
        var score = Song();
        var before = EditTestHelper.SavedContent(score);

        var refused = new DeleteEmptyRestsCommand([new SelectedItem(Start(0), null)]).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("The selected bars have no voice 2, 3 or 4 that holds only rests.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeleteEmptyRests_IsAVoiceMenuLineAndATool_OneUndoStep()
    {
        using var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        Assert.Contains("Delete empty rests", EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle).Lines.Select(line => line.Label));
        Assert.DoesNotContain("Delete empty rests", EditorMenuBar.Menus.Single(menu => menu.Title == "Bar").Lines.Select(line => line.Label));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = VoiceTool.DeleteEmptyRestsRun(screen, new ToolValues());

        Assert.True(result.Success, result.Message);
        Assert.Equal("Undo Delete empty rests", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Contains("v4 full r", Read(screen.Score));
    }

    [Fact]
    public void ThePianoRoll_FollowsTheActiveVoice_AndItsEditsGoToThatVoice()
    {
        using var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        using var sync = new RollSync(screen) { FollowsActiveVoice = true };
        Assert.Equal(0, sync.VoiceIndex);
        Assert.Equal([(int?)5], RollKeyEdits.EditedNotes(sync.Model!).Where(note => note.Start < BarTicks).Select(note => note.Fret));

        Assert.True(screen.Cursor.SetVoice(2).Success);
        sync.Refresh();

        Assert.Equal(SecondVoice, sync.VoiceIndex);
        Assert.Equal(SecondVoice, sync.Model!.EditedVoice);
        var edited = RollKeyEdits.EditedNotes(sync.Model!).Where(note => note.Start < BarTicks).ToList();
        Assert.Equal([(int?)7], edited.Select(note => note.Fret));

        var context = new RollKeyContext(0, 0, sync.VoiceIndex, false, 240, false);
        var edit = RollKeyEdits.MoveInPitch(sync.Model!, edited.Select(note => note.Item), context, 1);
        Assert.True(edit.Command is not null, edit.Message);
        Assert.True(sync.Run(() => screen.Apply(edit.Command!)).Success);

        var bar = screen.Score.Tracks[0].Staves[0].Bars[0];
        Assert.Equal(5, bar.Voices[0].Beats[0].Notes[0].Fret);
        Assert.Equal(8, bar.Voices[SecondVoice].Beats[0].Notes[0].Fret);
        Assert.Equal(9, bar.Voices[2].Beats[0].Notes[0].Fret);
    }

    [Fact]
    public void ThePianoRoll_WithAnActiveVoiceTheBarsDoNotHave_StillReadsWithoutAFailure()
    {
        using var screen = new EditorScreen(new EditorSong(Song("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |"), "", SongPlace.New, [], []));
        using var sync = new RollSync(screen) { FollowsActiveVoice = true };

        Assert.True(screen.Cursor.SetVoice(4).Success);

        Assert.Empty(RollKeyEdits.EditedNotes(sync.Model!));
    }
}

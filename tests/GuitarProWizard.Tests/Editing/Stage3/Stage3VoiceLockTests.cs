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

    // ----- The lock holds for every way of selecting (R17-W07-002) -----

    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 8.5 9.5 10.5 | r.1 | :1 9.5 |";

    // Bar 2 has no voice 2 at all; voice 2 is chosen.
    private static EditorScreen LockedOnVoiceTwo(bool locked = true)
    {
        var score = Song(TwoVoices);
        var bar = score.Tracks[0].Staves[0].Bars[1];
        bar.Voices[SecondVoice].Beats[0].IsEmpty = true;
        BarRules.Finish([bar]);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        Assert.True(screen.Cursor.SetVoice(2).Success);
        screen.SetEditOneVoice(locked);
        screen.Draw().Dispose();
        return screen;
    }

    private static Beat BeatOf(EditorScreen screen, int bar, int voice, int beat = 0) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    // "bar:voice" of every selected item, each once.
    private static string SelectedPlaces(EditorScreen screen) => string.Join(
        " ",
        screen.Selection.Items.Select(item => (item.Position.Bar, item.Position.Voice)).Distinct().Order().Select(place => $"{place.Bar + 1}:{place.Voice + 1}"));

    private static (double X, double Y) TabNoteAt(EditorScreen screen, int bar, int voice, int beat)
    {
        var note = BeatOf(screen, bar, voice, beat).Notes[0];
        var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Tab && item.spot.Note == note);
        return (placed.X + ((spot.Box.X + (spot.Box.Width / 2)) * screen.DrawScale), placed.Y + ((spot.Box.Y + (spot.Box.Height / 2)) * screen.DrawScale));
    }

    [Fact]
    public void ADrag_TakesOnlyTheActiveVoice()
    {
        using var screen = LockedOnVoiceTwo();
        var mouse = new EditorMouse(screen);
        var from = TabNoteAt(screen, 0, SecondVoice, 0);
        var to = TabNoteAt(screen, 0, SecondVoice, 3);
        // The notes of voice 1 lie under these on the tab.

        mouse.Press(from.X, from.Y, false, false);
        mouse.Drag(to.X, to.Y);
        mouse.Release();

        Assert.Equal(4, screen.Selection.Items.Count);
        Assert.Equal("1:2", SelectedPlaces(screen));
    }

    [Fact]
    public void AFrame_TakesOnlyTheActiveVoice()
    {
        using var screen = LockedOnVoiceTwo();
        var mouse = new EditorMouse(screen);

        // A box from the first note of voice 2 down to the right holds the notes of voice 1 under it too.
        var from = TabNoteAt(screen, 0, SecondVoice, 0);
        mouse.Press(from.X - 1, from.Y - 1, false, true);
        mouse.Drag(1099, 699);
        mouse.Release();

        Assert.False(screen.Selection.IsEmpty);
        Assert.Equal("1:2 3:2", SelectedPlaces(screen));
    }

    [Fact]
    public void SelectBarsSelectTrackSelectAllAndInvert_TakeOnlyTheActiveVoice_AlsoOverABarWithoutIt()
    {
        using var screen = LockedOnVoiceTwo();

        screen.Selection.SelectBarsByMode(screen.Score, 0, 0, 0, 2);
        Assert.Equal("1:2 3:2", SelectedPlaces(screen));

        screen.Selection.Clear();
        screen.Selection.SelectTrack(screen.Score.Tracks[0]);
        Assert.Equal("1:2 3:2", SelectedPlaces(screen));

        screen.Selection.SelectSong(screen.Score);
        Assert.Equal("1:2 3:2", SelectedPlaces(screen));

        screen.Selection.SelectNotes([BeatOf(screen, 0, SecondVoice).Notes[0], BeatOf(screen, 0, SecondVoice, 3).Notes[0]]);
        Assert.Equal("", screen.Selection.Invert(screen.Score, 0));
        Assert.Equal("1:2", SelectedPlaces(screen));
        Assert.Equal(2, screen.Selection.Items.Count);

        screen.Selection.Clear();
        Assert.Equal("", screen.Selection.Invert(screen.Score, 0));
        Assert.Equal("1:2 3:2", SelectedPlaces(screen));
    }

    [Fact]
    public void ShiftAndRight_TakeOnlyTheActiveVoice()
    {
        using var screen = LockedOnVoiceTwo();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        screen.Cursor.MoveToBeat(BeatOf(screen, 0, SecondVoice));
        var right = EditorKeys.Find("Right", ctrl: false, shift: true)!;

        Assert.True(keys.Do(right, "Right").Success);
        Assert.True(keys.Do(right, "Right").Success);

        Assert.Equal(3, screen.Selection.Items.Count);
        Assert.Equal("1:2", SelectedPlaces(screen));
    }

    [Fact]
    public void ABarWithoutTheActiveVoice_SelectedAlone_GivesVoiceOne()
    {
        using var screen = LockedOnVoiceTwo();

        screen.Selection.SelectBarsByMode(screen.Score, 0, 0, 1, 1);

        Assert.Equal("2:1", SelectedPlaces(screen));
    }

    [Fact]
    public void Delete_LeavesTheOtherVoiceAsItWas()
    {
        using var screen = LockedOnVoiceTwo();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        screen.Selection.SelectSong(screen.Score);

        Assert.True(keys.Do(EditorKeys.Find("Delete", ctrl: false, shift: false)!, "Delete").Success);

        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        int[] frets = [5, 6, 7, 8];
        Assert.All(bars, bar => Assert.Equal(frets, bar.Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.Fret)));
        Assert.All(bars, bar => Assert.Empty(bar.Voices[SecondVoice].Beats.SelectMany(beat => beat.Notes)));
    }

    [Fact]
    public void WithTwoTracks_ATrackWithoutTheActiveVoiceAddsNothing()
    {
        var score = Song("\\title \"T\" . \\track \"A\" :1 5.6 | r.1 | \\voice :1 7.5 | 7.5 | \\track \"B\" :1 3.6 | r.1 |");
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Cursor.SetVoice(2);
        screen.SetEditOneVoice(true);

        screen.Selection.SelectSong(screen.Score);

        Assert.Equal([(0, SecondVoice)], screen.Selection.Items.Select(item => (item.Position.Track, item.Position.Voice)).Distinct());
    }

    [Fact]
    public void SwitchingTheSettingOnOrChangingTheVoice_TakesTheOtherVoicesOutOfTheSelection_AndOffAllStay()
    {
        using var screen = LockedOnVoiceTwo(locked: false);
        screen.Selection.SelectSong(screen.Score);
        Assert.Equal("1:1 1:2 2:1 3:1 3:2", SelectedPlaces(screen));

        screen.SetEditOneVoice(true);
        Assert.Equal("1:2 3:2", SelectedPlaces(screen));

        screen.Cursor.SetVoice(1);
        Assert.Equal("", SelectedPlaces(screen));
    }

    [Fact]
    public void TheSelectTools_LeaveOutTheOtherVoices_AndSayWhenOnlyTheyMatch()
    {
        using var screen = LockedOnVoiceTwo();
        Assert.True(screen.Cursor.SetVoice(1).Success);
        // Below F#3: the notes of voice 1 (A2 to C3) and the E3 and higher of voice 2.
        var found = PitchSelect.Find(screen.Score, screen.Selection, 0, PitchSelectKind.Above, 52, 52, true, PitchSelectScope.ActiveTrack);
        var message = PitchSelect.Run(screen.Score, screen.Selection, 0, PitchSelectKind.Above, 52, 52, true, PitchSelectScope.ActiveTrack);

        Assert.Empty(found);
        Assert.Equal("No note of voice 1 matches.", message);
        Assert.True(screen.Selection.IsEmpty);

        var odd = GridSelect.Find(screen.Score, screen.Selection, 0, GridUnit.Beat, GridParity.Odd, NoteFilterTarget.Notes);
        Assert.Equal([0], odd.Select(item => item.Position.Voice).Distinct());
        var third = GridSelect.FindEvery(screen.Score, screen.Selection, 0, GridUnit.Beat, NoteFilterTarget.Notes, every: 3);
        Assert.Equal([0], third.Select(item => item.Position.Voice).Distinct());

        screen.Cursor.SetVoice(2);
        var oddOfTwo = GridSelect.Find(screen.Score, screen.Selection, 0, GridUnit.Beat, GridParity.Odd, NoteFilterTarget.Notes);
        Assert.Equal([SecondVoice], oddOfTwo.Select(item => item.Position.Voice).Distinct());

        screen.SetEditOneVoice(false);
        Assert.NotEmpty(PitchSelect.Find(screen.Score, screen.Selection, 0, PitchSelectKind.Above, 52, 52, true, PitchSelectScope.ActiveTrack));
    }

    [Fact]
    public void SelectByCriteria_LeavesOutTheOtherVoices_AndSaysSo()
    {
        using var screen = LockedOnVoiceTwo();
        Assert.True(screen.Cursor.SetVoice(1).Success);
        var criteria = new SelectByCriteria { LowestPitch = 52 };

        Assert.Empty(SelectBy.Find(screen.Score, screen.Selection, 0, criteria, PitchSelectScope.ActiveTrack));
        Assert.Equal("No note of voice 1 matches.", SelectBy.Run(screen.Score, screen.Selection, 0, criteria, PitchSelectScope.ActiveTrack));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoAndRedo_AfterEditOneVoiceWasSwitchedOn_GiveBackNotesOfThatVoiceOnly(bool isRollStep)
    {
        using var screen = DrawnScreen();
        var voices = screen.Score.Tracks[0].Staves[0].Bars[0].Voices;
        screen.Selection.SelectNotes([voices[0].Beats[0].Notes[0], voices[1].Beats[0].Notes[0]]);
        var items = screen.Selection.Items;
        IEditCommand edit = isRollStep
            ? RollOperations.Transpose(screen.Score, RollModel.Build(screen.Score, 0, 0), items, 1).Command!
            : new DeleteSelectionCommand(items);
        Assert.True(screen.Apply(edit).Success);
        screen.SetEditOneVoice(true);

        Assert.True(screen.Undo().Success);
        Assert.Equal([0], screen.Selection.Items.Select(item => item.Position.Voice).Distinct());

        Assert.True(screen.Redo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal([0], screen.Selection.Items.Select(item => item.Position.Voice).Distinct());
    }

    private static Score VoiceTwoOfRests(int bars)
    {
        string voiceOne = string.Concat(Enumerable.Repeat(":1 5.6 | ", bars));
        string voiceTwo = string.Concat(Enumerable.Repeat(":1 r | ", bars));
        return Song($"\\title \"T\" . \\track \"G\" {voiceOne}\\voice {voiceTwo}");
    }

    private static Beat SecondVoiceRest(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[SecondVoice].Beats[0];

    private static DeleteEmptyRestsCommand DeleteIn(int bars) => new([.. Enumerable.Range(0, bars).Select(bar => new SelectedItem(Start(bar), null))]);

    private static bool HasSecondVoice(Score score, int bar) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices.Count > SecondVoice && !score.Tracks[0].Staves[0].Bars[bar].Voices[SecondVoice].IsEmpty;

    [Fact]
    public void DeleteEmptyRests_KeepsAVoiceWithATextASoundChangeOrADeadSlap_NamesTheBars_AndTakesThePlainOne()
    {
        var score = VoiceTwoOfRests(4);
        SecondVoiceRest(score, 0).Text = "Hold";
        SecondVoiceRest(score, 1).Automations.Add(new Automation { Type = AutomationType.Volume, Value = 9 });
        SecondVoiceRest(score, 2).DeadSlapped = true;
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(DeleteIn(4));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Voice 2 stays in bars 1, 2, 3: texts, chord names or sound changes stand on its rests.", result.Message);
        Assert.Equal([true, true, true, false], Enumerable.Range(0, 4).Select(bar => HasSecondVoice(score, bar)));
        Assert.False(VoiceRests.IsRestOnly(score.Tracks[0].Staves[0].Bars[2].Voices[SecondVoice]));
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeleteEmptyRests_WhenEveryVoiceOfRestsSaysSomething_IsRefusedWithFiveBarsNamed()
    {
        var score = VoiceTwoOfRests(7);
        Enumerable.Range(0, 7).ToList().ForEach(bar => SecondVoiceRest(score, bar).Text = "Hold");
        var before = EditTestHelper.SavedContent(score);

        var result = DeleteIn(7).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Voice 2 stays in bars 1, 2, 3, 4, 5 and 2 more: texts, chord names or sound changes stand on its rests.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}

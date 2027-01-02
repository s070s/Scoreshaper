using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing;

public class EditorTransportTests : IDisposable
{
    // Bars of four quarter notes: 120 beats per minute (500 ms a beat) in bar 1, 60 (1000 ms) in bar 2, a rest bar, then 200.
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | r r r r | \\tempo 200 3.6 3.6 3.6 3.6 |";
    private const string TwoTracks = "\\track \"One\" :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | \\track \"Two\" :4 2.5 2.5 2.5 2.5 | 2.5 2.5 2.5 2.5 |";
    private const double TheSameMillisecond = 1;

    private readonly List<IDisposable> opened = [];

    public void Dispose()
    {
        opened.ForEach(item => item.Dispose());
        GC.SuppressFinalize(this);
    }

    private (EditorScreen Screen, EditorTransport Transport) Open(string alphaTex = Tempos)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var transport = new EditorTransport(screen);
        opened.Add(transport);
        opened.Add(screen);
        return (screen, transport);
    }

    [Fact]
    public void Begin_StartsAtTheCursorsBeat()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(1);
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();

        var (start, problem) = transport.Begin();

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - (2000 + 1000 + 1000)), 0, TheSameMillisecond);
        Assert.True(transport.IsPlaying);
        Assert.NotEmpty(start.Sound.Events);
    }

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    [Fact]
    public void Begin_WithTheCursorAtTheEnd_StartsAtTheStartOfTheLastBar_AndTheCursorStays()
    {
        var (screen, transport) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);

        var (start, problem) = transport.Begin();

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - (2000 + 4000 + 4000)), 0, TheSameMillisecond);
        Assert.True(screen.Cursor.IsAtEnd);
        Assert.True(transport.IsPlaying);
    }

    [Fact]
    public void Begin_SelectionOnly_PlaysFromTheFirstSelectedBeatToTheEndOfTheLast()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 1, 1), BeatAt(screen, 1, 2));

        var (start, problem) = transport.Begin(selectionOnly: true);

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 3000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(start.Until!.Value - 5000), 0, TheSameMillisecond);
        Assert.Null(start.Loop);
        Assert.Null(start.CountIn);
    }

    [Fact]
    public void Begin_SelectionOnly_WithNothingSelectedSaysWhy()
    {
        var (_, transport) = Open();

        var (start, problem) = transport.Begin(selectionOnly: true);

        Assert.Null(start);
        Assert.Equal("Select the notes to play first.", problem);
        Assert.False(transport.IsPlaying);
    }

    [Fact]
    public void PlaysSelection_IsRememberedSoARestartPlaysTheSelectionAgain()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 0, 2), BeatAt(screen, 1, 0));

        transport.Begin(selectionOnly: true);
        Assert.True(transport.PlaysSelection);

        transport.Begin();
        Assert.False(transport.PlaysSelection);
    }

    [Fact]
    public void Loop_WithoutASelectionGoesRoundTheWholeSong_AndWithOneRoundTheSelection()
    {
        var (screen, transport) = Open();
        transport.Loops = true;

        var (whole, _) = transport.Begin();
        transport.Pause();
        screen.Selection.SelectRange(BeatAt(screen, 0, 2), BeatAt(screen, 1, 0));
        var (selected, _) = transport.Begin(selectionOnly: true);

        Assert.Equal((0, whole!.Sound.LengthMilliseconds), whole.Loop);
        Assert.Null(whole.Until);
        Assert.InRange(Math.Abs(selected!.Loop!.Value.Start - 1000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(selected.Loop.Value.End - 3000), 0, TheSameMillisecond);
        Assert.Null(selected.Until);
    }

    [Fact]
    public void Metronome_ClicksEveryBeatOfEveryBar_AndCountIn_IsTheBarWherePlayingStarts()
    {
        var (screen, transport) = Open();
        transport.HasMetronome = true;
        transport.HasCountIn = true;
        screen.Cursor.GoToBar(1);

        var (start, _) = transport.Begin();

        var clicks = start!.Sound.Events.Where(message => message.IsNoteOn && message.Chunk == ClickTrack.ClickChunk).ToList();
        Assert.Equal(16, clicks.Count);
        Assert.InRange(Math.Abs(clicks[4].Milliseconds - 2000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(start.CountIn!.LengthMilliseconds - 4000), 0, TheSameMillisecond);
        Assert.Equal(4, start.CountIn.Clicks.Count(click => click.IsNoteOn));
        transport.HasMetronome = false;
        Assert.DoesNotContain(transport.SoundNow().Events, message => message.Chunk == ClickTrack.ClickChunk);
    }

    [Fact]
    public void MetronomeSound_WoodBlock_AndTwoBarCountIn_ReachTheClicksAndTheCountIn()
    {
        var (screen, transport) = Open();
        transport.HasMetronome = true;
        transport.HasCountIn = true;
        transport.MetronomeSound = ClickSound.WoodBlock;
        transport.CountInBars = ClickSounds.TwoBars;
        screen.Cursor.GoToBar(1);

        var (start, _) = transport.Begin();

        var clicks = start!.Sound.Events.Where(message => message.IsNoteOn && message.Chunk == ClickTrack.ClickChunk).ToList();
        Assert.Equal(16, clicks.Count);
        Assert.All(clicks, click => Assert.Equal(ClickSounds.ClavesKey, (int)click.Data1));
        // Bar 2 plays at 60 beats per minute: a bar is 4000 ms, so two bars of count-in are 8000 ms and eight clicks.
        Assert.InRange(Math.Abs(start.CountIn!.LengthMilliseconds - 8000), 0, TheSameMillisecond);
        Assert.Equal(8, start.CountIn.Clicks.Count(click => click.IsNoteOn));
        Assert.All(start.CountIn.Clicks, click => Assert.Equal(ClickSounds.ClavesKey, (int)click.Data1));
        transport.MetronomeSound = ClickSound.Click;
        Assert.Contains(transport.SoundNow().Events, message => message.Chunk == ClickTrack.ClickChunk && message.Data1 == ClickTrack.FirstBeatKey);
    }

    [Fact]
    public void BeatDot_FollowsTheMetronomeBeats_AlsoAtVolumeOff_AndIsDarkWithoutTheMetronome()
    {
        var (_, transport) = Open();
        transport.HasMetronome = true;
        transport.MetronomeVolumePercent = ClickTrack.SilentVolumePercent;
        transport.Begin();

        Assert.Equal(ClickBeat.FirstBeat, transport.BeatDotAt(10));
        Assert.Equal(ClickBeat.Beat, transport.BeatDotAt(510));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(300));
        // Bar 2 plays at 60 beats per minute: its beats are 1000 ms apart.
        Assert.Equal(ClickBeat.FirstBeat, transport.BeatDotAt(2010));
        Assert.Equal(ClickBeat.Beat, transport.BeatDotAt(3010));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(3500));
        transport.HasMetronome = false;
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(10));
        transport.HasMetronome = true;
        transport.Pause();
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(10));
    }

    [Fact]
    public void BeatDot_DuringTheCountIn_FollowsItsClicks_AlsoAtVolumeOff_AndIsDarkAfterwardsWithoutTheMetronome()
    {
        var (screen, transport) = Open();
        transport.HasCountIn = true;
        transport.MetronomeVolumePercent = ClickTrack.SilentVolumePercent;
        screen.Cursor.GoToBar(1);

        var (start, _) = transport.Begin();

        // Playing starts at 2000 ms (bar 2, at 60 beats per minute). Bar 1 has another tempo, so the count-in is four even beats of bar 2 before the start:
        // at -2000, -1000, 0 and 1000 ms, the first one high.
        Assert.Empty(start!.CountIn!.Clicks);
        Assert.Equal(ClickBeat.FirstBeat, transport.BeatDotAt(-1990));
        Assert.Equal(ClickBeat.Beat, transport.BeatDotAt(10));
        Assert.Equal(ClickBeat.Beat, transport.BeatDotAt(1010));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(510));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(-2010));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(start.Milliseconds + 10));
    }

    [Fact]
    public void Steps_MoveTheCursorByBarAndByBeat()
    {
        var (screen, transport) = Open();
        var cursor = screen.Cursor;

        transport.Step(PlayStep.LastBar);
        Assert.Equal((3, 3), (cursor.Bar, cursor.Beat));
        transport.Step(PlayStep.PreviousBar);
        Assert.Equal((2, 0), (cursor.Bar, cursor.Beat));
        transport.Step(PlayStep.PreviousBeat);
        Assert.Equal((1, 3), (cursor.Bar, cursor.Beat));
        transport.Step(PlayStep.NextBeat);
        Assert.Equal((2, 0), (cursor.Bar, cursor.Beat));
        transport.Step(PlayStep.NextBar);
        Assert.Equal((3, 0), (cursor.Bar, cursor.Beat));
        transport.Step(PlayStep.FirstBar);
        Assert.Equal((0, 0), (cursor.Bar, cursor.Beat));
    }

    [Fact]
    public void BarKeysAndTransportKeysAreInTheKeyList()
    {
        Assert.Equal(EditorAction.PlayPause, EditorKeys.Find("Space", false, false)?.Action);
        Assert.Equal(EditorAction.StopPlay, EditorKeys.Find("Space", false, true)?.Action);
        Assert.Equal(EditorAction.PreviousBar, EditorKeys.Find("PageUp", true, false)?.Action);
        Assert.Equal(EditorAction.NextBar, EditorKeys.Find("PageDown", true, false)?.Action);

        var (screen, _) = Open();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        keys.Do(EditorAction.NextBar);
        Assert.Equal(1, screen.Cursor.Bar);
        keys.Do(EditorAction.PreviousBar);
        Assert.Equal(0, screen.Cursor.Bar);
    }

    [Fact]
    public void Tick_MovesTheCursorAndTheHighlightToTheSoundingBeat_AndSaysWhenItChanged()
    {
        var (screen, transport) = Open();
        transport.Begin();

        Assert.True(transport.Tick(2000 + 1000 + 10));
        Assert.Equal((1, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(1, transport.Highlight!.Bar);
        Assert.False(transport.Tick(2000 + 1000 + 500));
        Assert.True(transport.Tick(2000 + 2000 + 10));
        Assert.Equal((1, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void Tick_WhileTheCursorIsHeld_MovesTheHighlightOnly_AndAfterwardsTheCursorFollowsAgain()
    {
        var (screen, transport) = Open();
        transport.Begin();
        var hold = transport.HoldCursor();

        Assert.True(transport.Tick(2000 + 1000 + 10));

        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(1, transport.Highlight!.Bar);

        hold.Dispose();
        transport.Tick(2000 + 2000 + 10);
        Assert.Equal((1, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void Tick_WithTwoHoldsAndOneGivenBackTwice_StillLeavesTheCursor()
    {
        var (screen, transport) = Open();
        transport.Begin();
        var first = transport.HoldCursor();
        var second = transport.HoldCursor();

        first.Dispose();
        first.Dispose();
        transport.Tick(2000 + 1000 + 10);
        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));

        second.Dispose();
        transport.Tick(2000 + 2000 + 10);
        Assert.Equal((1, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void Stop_WhileTheCursorIsHeld_LeavesTheCursorWhereItWasPut()
    {
        var (screen, transport) = Open();
        transport.Begin();
        var hold = transport.HoldCursor();
        screen.Cursor.GoToBar(3);

        transport.Stop();
        hold.Dispose();

        Assert.Equal(3, screen.Cursor.Bar);
        Assert.False(transport.IsPlaying);
    }

    [Fact]
    public void Pause_WhileTheCursorIsHeld_LeavesItAndTheSelection_AndPlayGoesOnFromThere()
    {
        const int ThirdBar = 2000 + 4000;
        const int ThirdBarLength = 4000;
        var (screen, transport) = Open();
        transport.Begin();
        using var hold = transport.HoldCursor();
        screen.Cursor.GoToBar(2);
        screen.Selection.SelectRange(BeatAt(screen, 2, 0), BeatAt(screen, 2, 1));
        var chosen = screen.Selection.ItemsInMusicOrder.ToList();
        transport.Tick(ThirdBar + ThirdBarLength + 10);
        Assert.Equal(3, transport.Highlight!.Bar);

        transport.Pause();

        Assert.NotEmpty(chosen);
        Assert.Equal(chosen, screen.Selection.ItemsInMusicOrder);
        Assert.Equal((2, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(ThirdBar, transport.Begin().Start!.Milliseconds);
    }

    [Theory]
    [InlineData("ViewModels/EditorViewModel.Panes.cs", "private void HearInWindow(", "PauseForWindow();", "entryPlayer.Play(")]
    [InlineData("ViewModels/EditorViewModel.Panes.cs", "private void PauseForWindow(", "transport?.IsPlaying == true", "EndSound(backToStart: false);")]
    [InlineData("ViewModels/EditorViewModel.Panes.cs", "private string ShowTuner(", "if (IsTakeRunning)", "PauseForWindow();")]
    [InlineData("ViewModels/EditorViewModel.Panes.cs", "private string ShowTuner(", "PauseForWindow();", "Dialogs.ShowTuner(")]
    public void AShortSoundFromAWindowAndTheTuner_PauseTheSongFirst(string file, string method, string first, string then)
    {
        string body = AppSource.Method(AppSource.File(file), method);

        Assert.Contains(first, body);
        Assert.Contains(then, body);
        Assert.True(body.IndexOf(first, StringComparison.Ordinal) < body.IndexOf(then, StringComparison.Ordinal));
    }

    [Fact]
    public void ASoundTakenAway_PausesTheSong_AndNoWindowHasAPlayerOfItsOwn()
    {
        Assert.Contains("player.TakenAway += () => EndSound(backToStart: false);", AppSource.File("ViewModels/EditorViewModel.cs"));
        string[] windows = ["TuningWindow", "ChordBoxWindow", "AddTrackWindow", "ChordLibraryWindow", "TunerWindow"];
        Assert.All(windows, window => Assert.DoesNotContain("SongPlayer", AppSource.File(window + ".xaml.cs")));
    }

    [Fact]
    public void Follow_WhileTheCursorIsHeld_ShowsTheBarThatSounds()
    {
        var (screen, transport) = Open(string.Join(" | ", Enumerable.Repeat(":4 1.6 1.6 1.6 1.6", 45)) + " |");
        transport.Begin();
        screen.Cursor.GoToBar(2);
        using var hold = transport.HoldCursor();

        transport.Tick(39 * 2000 + 10);

        Assert.True(transport.Follow());
        Assert.InRange(screen.FirstBar, 20, 39);
        Assert.Equal(2, screen.Cursor.Bar);
    }

    [Fact]
    public void AHoldGivenBackAfterTheSongIsClosed_DoesNothing()
    {
        var (_, transport) = Open();
        var hold = transport.HoldCursor();

        transport.Dispose();

        Assert.Null(Record.Exception(hold.Dispose));
    }

    [Fact]
    public void Stop_PutsTheCursorBackWhereItStartedButPauseLeavesItWhereItIs()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(1);
        transport.Begin();
        transport.Tick(2000 + 2000 + 10);

        transport.Pause();
        Assert.Equal((1, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Null(transport.Highlight);

        transport.Begin();
        transport.Tick(2000 + 3000 + 10);
        transport.Stop();
        Assert.Equal((1, 2), (screen.Cursor.Bar, screen.Cursor.Beat)); // where the last play began
        Assert.False(transport.IsPlaying);

        screen.Cursor.GoToBar(3);
        transport.Begin();
        transport.Tick(10);
        transport.Stop();
        Assert.Equal(3, screen.Cursor.Bar);
    }

    /// <summary>What an edit while playing does: the sound stops with the change, and the window starts the same play again.</summary>
    private static void EditAndRestart(EditorScreen screen, EditorTransport transport, IEditCommand edit)
    {
        var result = screen.Apply(edit);
        Assert.True(result.Success, result.Message);
        Assert.False(transport.IsPlaying);
        Assert.NotNull(transport.Begin(continues: true).Start);
    }

    [Fact]
    public void ARestartAfterAnEdit_KeepsThePlaceWherePlayingBegan()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(1);
        transport.Begin();
        transport.Tick(10000 + 10);

        EditAndRestart(screen, transport, new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, null)]));
        transport.Stop();

        Assert.Equal((1, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void ARestartOfAStretchAfterAnEdit_KeepsThePlaceWherePlayingBegan()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(1);
        var stretch = new RollTimeRange(3840, 4 * 3840);
        transport.BeginTicks(stretch, loops: false, fromRangeStart: true);
        transport.Tick(10000 + 10);
        Assert.True(screen.Apply(new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, null)])).Success);

        transport.BeginTicks(stretch, loops: false, fromRangeStart: false, continues: true);
        transport.Stop();

        Assert.Equal((1, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void ARestartAfterAnEdit_FromTheEndOfTheSong_StopsAtTheNewEnd()
    {
        var (screen, transport) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        transport.Begin();
        transport.Tick(10000 + 10);

        EditAndRestart(screen, transport, new InsertBarsCommand(4, 1));
        transport.Tick(10000 + 10);
        transport.Stop();

        Assert.True(screen.Cursor.IsAtEnd);
        Assert.Equal(5, screen.Cursor.Bar);
    }

    [Fact]
    public void ARestartAfterTheStartPlaceWasDeleted_LeavesTheCursorOnStop()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(3);
        transport.Begin();
        screen.Cursor.GoToBar(0);

        EditAndRestart(screen, transport, new DeleteBarsCommand(3, 3));
        transport.Stop();

        Assert.Equal(0, screen.Cursor.Bar);
    }

    [Fact]
    public void Following_StopsWhenTheUserScrollsAndGoesOnWhenResumed()
    {
        var (screen, transport) = Open(string.Join(" | ", Enumerable.Repeat(":4 1.6 1.6 1.6 1.6", 40)) + " |");
        transport.Begin();
        screen.Cursor.GoToBar(30);
        screen.Cursor.Refresh();

        transport.UserScrolled();
        Assert.True(transport.IsFollowPaused);
        Assert.False(transport.Follow());
        Assert.Equal(0, screen.FirstBar);

        transport.ResumeFollowing();
        Assert.True(transport.Follow());
        Assert.True(screen.FirstBar > 0);
    }

    [Fact]
    public void UserScrollingWhileNotPlayingDoesNotPauseFollowing()
    {
        var (_, transport) = Open();

        transport.UserScrolled();

        Assert.False(transport.IsFollowPaused);
    }

    [Theory]
    [InlineData(PlayLineStyle.Line, OverlayKind.PlayLine, OverlayKind.PlayBar)]
    [InlineData(PlayLineStyle.Bar, OverlayKind.PlayBar, OverlayKind.PlayLine)]
    public void Overlay_LightsThePlayingNotesAndDrawsTheLineOrTheBar(PlayLineStyle style, OverlayKind drawn, OverlayKind notDrawn)
    {
        var (screen, transport) = Open();
        transport.LineStyle = style;
        transport.Begin();
        transport.Tick(10);
        screen.Draw().Dispose();

        var shapes = EditorOverlay.Build(screen, playing: transport.Highlight);

        Assert.Contains(shapes, shape => shape.Kind == drawn);
        Assert.DoesNotContain(shapes, shape => shape.Kind == notDrawn);
        Assert.Equal(2, shapes.Count(shape => shape.Kind == OverlayKind.PlayingNote)); // the one note of the beat, on the tab and on the staff
    }

    [Fact]
    public void Overlay_HasNoPlayShapesWhenNothingPlays()
    {
        var (screen, _) = Open();

        var shapes = EditorOverlay.Build(screen);

        Assert.DoesNotContain(shapes, shape => shape.Kind is OverlayKind.PlayingNote or OverlayKind.PlayLine or OverlayKind.PlayBar);
    }

    [Fact]
    public void HiddenTracks_AreSilentOnlyWhenMuted()
    {
        var (screen, transport) = Open(TwoTracks);
        screen.SetTracks([0]);
        transport.MutesHiddenTracks = true;

        Assert.Equal((1, 0), SoundingNotesOfTrack(transport, screen));

        transport.Stop();
        transport.MutesHiddenTracks = false;
        Assert.Equal((1, 1), SoundingNotesOfTrack(transport, screen));
    }

    [Fact]
    public void MutedAndSoloedTracks_AreSilentWhenPlayed()
    {
        var (screen, transport) = Open(TwoTracks);

        screen.Mixer.SetMuted(1, true);
        Assert.Equal((1, 0), SoundingNotesOfTrack(transport, screen));

        transport.Stop();
        screen.Mixer.SetSoloed(1, true);
        Assert.Equal((0, 1), SoundingNotesOfTrack(transport, screen));
    }

    // Whether track 0 and track 1 sound (1) or are silent (0) in what Begin hands to the player; each track has notes of its own MIDI track.
    private static (int First, int Second) SoundingNotesOfTrack(EditorTransport transport, EditorScreen screen)
    {
        var (start, problem) = transport.Begin();
        Assert.NotNull(start);
        Assert.Equal("", problem);
        Assert.Equal(screen.Score.Tracks.Count, start.Sound.Events.Where(message => message.IsNoteOn).Select(message => message.Chunk).Distinct().Count());
        return (start.SilentChunks.Contains(PlaybackMix.ChunkOf(0)) ? 0 : 1, start.SilentChunks.Contains(PlaybackMix.ChunkOf(1)) ? 0 : 1);
    }

    [Fact]
    public void EntrySound_IsTheEnteredBeatsNotes_AndSilentWhenOffPlayingOrAnotherKey()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(0);
        var before = screen.Cursor.Position;

        Assert.NotNull(transport.EntrySound(EditorAction.Fret, before));
        Assert.NotNull(transport.EntrySound(EditorAction.Letter, before));
        Assert.NotNull(transport.EntrySound(EditorAction.EnterNote, before));
        Assert.Null(transport.EntrySound(EditorAction.Delete, before));

        transport.HearsEntries = false;
        Assert.Null(transport.EntrySound(EditorAction.Fret, before));

        transport.HearsEntries = true;
        transport.Begin();
        Assert.Null(transport.EntrySound(EditorAction.Fret, before));
    }

    [Fact]
    public void EntrySound_ARestHasNoSound_AndTheEndOfTheSongMeansTheLastNote()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(2);
        Assert.Null(transport.EntrySound(EditorAction.Fret, screen.Cursor.Position));

        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);
        Assert.NotNull(transport.EntrySound(EditorAction.Fret, null));
    }

    private const string TwoBars = ":4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";

    private static byte[]? SoundOfVoice(EditorScreen screen, int bar, int voice) =>
        EditorPlayback.PreviewMidi(screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats.First(beat => beat.Notes.Count > 0));

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void EntrySound_ANoteThatMakesANewVoice_IsTheTypedOne(int beatsAlong)
    {
        var (screen, transport) = Open(TwoBars);
        screen.Cursor.GoToBar(0);
        for (int beat = 0; beat < beatsAlong; beat++)
        {
            screen.Cursor.NextBeat();
        }

        screen.Cursor.SetVoice(2);
        var before = screen.Cursor.Position;
        Assert.True(screen.Entry.TypeFret(7).Success);

        Assert.Equal(SoundOfVoice(screen, 0, 1), transport.EntrySound(EditorAction.Fret, before));
    }

    [Fact]
    public void EntrySound_ANoteInVoiceTwoAtTheEndOfTheSong_IsHeard()
    {
        var (screen, transport) = Open(TwoBars);
        screen.Cursor.GoToBar(1);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        screen.Cursor.SetVoice(2);
        Assert.True(screen.Cursor.IsAtEnd);
        Assert.True(screen.Entry.TypeFret(7).Success);

        var sound = transport.EntrySound(EditorAction.Fret, null);

        Assert.NotNull(sound);
        Assert.Equal(SoundOfVoice(screen, 2, 1), sound);
    }

    [Fact]
    public void EntrySound_AChangeInAnotherBarAfterAnEntry_IsTheSoundOfThatBar()
    {
        var (screen, transport) = Open(TwoBars);
        screen.Cursor.GoToBar(0);
        Assert.True(screen.Entry.TypeFret(7).Success);
        screen.Cursor.GoToBar(1);

        Assert.Equal(SoundOfVoice(screen, 1, 0), transport.EntrySound(EditorAction.Fret, screen.Cursor.Position));
    }

    [Fact]
    public void EntrySound_AfterADrumHitIsTakenOff_IsWhatStaysOnTheBeat()
    {
        var (screen, transport) = Open("\\track \"Drums\" \\instrument percussion :4 36 42 38 46 | (36 42) 42 38 42 |");
        screen.Cursor.GoToBar(1);
        var before = screen.Cursor.Position!;
        Assert.True(screen.Apply(new RemoveDrumHitCommand(before, 42)).Success);

        Assert.Equal(SoundOfVoice(screen, 1, 0), transport.EntrySound(EditorAction.EnterNote, before));
    }

    [Fact]
    public void AnEditWhilePlayingStopsThePlayingAndTellsTheWindow()
    {
        var (screen, transport) = Open();
        int told = 0;
        transport.SongChanged += () => told++;
        transport.Begin();

        var edit = screen.Apply(new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, null)]));

        Assert.True(edit.Success, edit.Message);
        Assert.False(transport.IsPlaying);
        Assert.Equal(1, told);
    }

    [Fact]
    public void RestartsPlay_OnlyForKeysThatMoveTheCursor()
    {
        Assert.True(EditorTransport.RestartsPlay(EditorAction.NextBar));
        Assert.True(EditorTransport.RestartsPlay(EditorAction.PreviousBeat));
        Assert.False(EditorTransport.RestartsPlay(EditorAction.Fret));
        Assert.False(EditorTransport.RestartsPlay(EditorAction.PlayPause));
    }


    [Fact]
    public void Counter_ReadsBarBeatAndRealTimeAtTheChosenSpeed_AndTheTempoOfTheBar()
    {
        var (_, transport) = Open();
        transport.Begin();

        // Bar 2 runs at 60 beats a minute from 2000 ms: its third beat sounds at 4000 ms.
        var atHundred = transport.CounterAt(4001, 100);
        var atFifty = transport.CounterAt(4001, 50);

        Assert.Equal("Bar 2 beat 3  0:04", atHundred.Text);
        Assert.Equal("60 BPM", atHundred.Tempo);
        Assert.Equal("Bar 2 beat 3  0:08", atFifty.Text);
        Assert.Equal("60 BPM", atFifty.Tempo);
        Assert.Equal("Bar 1 beat 1  0:00", transport.CounterAt(0, 100).Text);
        Assert.Equal("Bar 2 beat 3  1:06", EditorTransport.CounterOf(RollTimeMap.From(TestSongs.FromAlphaTex(Tempos)), TestSongs.FromAlphaTex(Tempos), 3840 + (2 * 960), 99_000, 150).Text);
    }

    [Fact]
    public void Counter_WhileNothingPlays_ReadsTheCursorsBarAndBeat()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(1);

        Assert.StartsWith("Bar 2 beat 1  ", transport.CounterAtCursor(100).Text);
        Assert.Equal("60 BPM", transport.CounterAtCursor(100).Tempo);
    }

    // One whole note a bar in voice 1 over eighth notes (250 ms each) in voice 2.
    private const string TwoVoices =
        "\\tempo 120 . \\track \"G\" :1 5.6 | 5.6 | \\voice :8 1.1 2.1 3.1 4.1 5.1 6.1 7.1 8.1 | 1.1 2.1 3.1 4.1 5.1 6.1 7.1 8.1 |";

    [Fact]
    public void Play_WithTheCursorInVoiceTwo_StartsAtThatBeat_FollowsItsBeats_AndGoesOnFromThere()
    {
        var (screen, transport) = Open(TwoVoices);
        screen.Cursor.SetVoice(2);
        screen.Cursor.GoToBar(0);
        for (int step = 0; step < 5; step++)
        {
            screen.Cursor.NextBeat();
        }

        var (start, problem) = transport.Begin();

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 1250), 0, TheSameMillisecond);

        // Bar 2 starts at 2000 ms: its fourth eighth sounds from 2750 ms.
        transport.Tick(2760);

        Assert.Equal(new BeatPosition(0, 0, 1, 1, 3), screen.Cursor.Position);
        Assert.Equal(new BeatPosition(0, 0, 1, 1, 3), transport.Highlight!.LineBeat);
        Assert.Contains(new BeatPosition(0, 0, 1, 0, 0), transport.Highlight.Beats);
        Assert.Contains(new BeatPosition(0, 0, 1, 1, 3), transport.Highlight.Beats);

        transport.Pause();
        var (again, _) = transport.Begin();

        Assert.InRange(Math.Abs(again!.Milliseconds - 2750), 0, TheSameMillisecond);
    }

    [Theory]
    [InlineData("\\tempo 120 . \\track \"G\" :4 r r r r | 5.6 r r r | \\voice :4 r r 3.5 r | r r r r |", 1000)]
    [InlineData("\\tempo 120 . \\track \"G\" :4 r r r r | 5.6 r r r |", 2000)]
    public void Play_FromTheFirstNote_TakesTheEarliestNoteOfAnyVoice(string song, double milliseconds)
    {
        var (_, transport) = Open(song);

        var (start, problem) = transport.Begin(fromFirstNote: true);

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - milliseconds), 0, TheSameMillisecond);
    }

    [Fact]
    public void Play_FromTheFirstNote_AlsoFindsTheLowerStaff()
    {
        // Split at middle C: the low note of bar 1 goes to the lower staff, the high one of bar 3 stays in the upper.
        var score = TestSongs.FromAlphaTex("\\tempo 120 . \\track \"P\" \\instrument 0 :4 r r c3 r | r r r r | c5 r r r |");
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var transport = new EditorTransport(screen);
        opened.Add(transport);
        opened.Add(screen);

        var (start, problem) = transport.Begin(fromFirstNote: true);

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 1000), 0, TheSameMillisecond);
    }

    [Fact]
    public void AVolumeChangeAndItsUndoWhilePlaying_KeepThePlayLineAndTheTimes()
    {
        var (screen, transport) = Open();
        transport.Begin();
        long? tick = transport.WrittenTickAt(3100);
        var counter = transport.CounterAt(3100, 100);

        Assert.True(screen.Apply(new SetTrackVolumeCommand(screen.Mixer, 0, 50)).Success);
        AssertSamePlace();
        Assert.True(screen.Undo().Success);
        AssertSamePlace();

        void AssertSamePlace()
        {
            Assert.True(transport.IsPlaying);
            Assert.NotNull(tick);
            Assert.Equal(tick, transport.WrittenTickAt(3100));
            Assert.Equal(counter, transport.CounterAt(3100, 100));
            transport.Tick(3100);
            Assert.Equal(new BeatPosition(0, 0, 1, 0, 1), transport.Highlight?.LineBeat);
        }
    }

    [Fact]
    public void DeletingTheLastTrackWhilePlaying_DrawsTheOverlayWithTheCursorAndTheSelectionInTheSong()
    {
        var (screen, transport) = Open(TwoTracks);
        screen.ActiveTrack = 1;
        screen.Selection.SelectTrack(screen.Score.Tracks[1]);
        screen.Draw().Dispose();
        int selectedWhenHeard = -1;
        transport.SongChanged += () =>
        {
            selectedWhenHeard = screen.Selection.Items.Count;
            EditorOverlay.Build(screen, loopBars: transport.LoopBars());
        };
        transport.Begin();

        var result = screen.Apply(new DeleteTrackCommand(1));

        Assert.True(result.Success);
        Assert.False(transport.IsPlaying);
        Assert.Equal(0, selectedWhenHeard);
        Assert.Equal(0, screen.Cursor.Track);
    }

    [Fact]
    public void UndoingAddTrackWhilePlaying_DrawsTheOverlayWithTheCursorInAnExistingTrack()
    {
        var (screen, transport) = Open(TwoTracks);
        screen.Apply(new AddTrackCommand(InstrumentFamily.Guitars, 25, "Three"));
        screen.SetTracks([0, 1, 2]);
        screen.ActiveTrack = 2;
        screen.Draw().Dispose();
        int shapesWhenHeard = 0;
        transport.SongChanged += () => shapesWhenHeard = EditorOverlay.Build(screen, loopBars: transport.LoopBars()).Count;
        transport.Begin();

        var result = screen.Undo();

        Assert.True(result.Success);
        Assert.False(transport.IsPlaying);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.InRange(screen.Cursor.Track, 0, 1);
        Assert.Equal(0, shapesWhenHeard);
    }

    // ----- The speed trainer's stretch -----

    private static readonly string TwelveBars = string.Concat(Enumerable.Repeat(":4 1.6 1.6 1.6 1.6 | ", 12));

    [Fact]
    public void TrainerRange_IsTheLoop_ElseTheSelection_ElseTheWholeSong_AlsoWithTheCursorInTheMiddle()
    {
        var (screen, transport) = Open(TwelveBars);
        screen.Cursor.GoToBar(5);
        screen.Selection.Clear();
        Assert.Equal(Bars(0, 12), transport.TrainerRange(null));

        screen.Selection.SelectBars(screen.Score, 0, 0, 4, 7);
        Assert.Equal(Bars(4, 4), transport.TrainerRange(null));
        Assert.Equal(Bars(4, 4), transport.TrainerRange(null));
        Assert.Null(screen.Loop);

        screen.SetLoop(Bars(8, 4));
        Assert.Equal(Bars(8, 4), transport.TrainerRange(null));
    }

    [Fact]
    public void TrainerRange_ALoopOverTheWholeSongGivesWayToASelection_AndTheRollsTimeSelectionCounts()
    {
        var (screen, transport) = Open(TwelveBars);
        screen.Selection.Clear();
        screen.SetLoop(Bars(0, 12));
        Assert.Equal(Bars(0, 12), transport.TrainerRange(null));

        screen.Selection.SelectBars(screen.Score, 0, 0, 4, 7);
        Assert.Equal(Bars(4, 4), transport.TrainerRange(null));
        Assert.Equal(Bars(1, 2), transport.TrainerRange(Bars(1, 2)));
    }

    [Fact]
    public void TrainerRange_OneSelectedBeatIsTheWholeSong_AndAGraceNoteShortensNothing()
    {
        var (screen, transport) = Open(":4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 3.6{gr} 1.6 |");
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        screen.Selection.SelectNotes([beats[1].Notes[0]]);
        Assert.Equal(Bars(0, 2), transport.TrainerRange(null));

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.Equal(Bars(0, 1), transport.TrainerRange(null));
    }

    [Fact]
    public void TheSpeedTrainer_SwitchesLoopOnWithoutStoringALoop()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void OpenSpeedTrainer(");

        Assert.Contains("TrainerRange(", method);
        Assert.DoesNotContain("PlayLoops = true;\n        Play(", method);
    }

    // ----- Playing again after an edit -----

    private static RollTimeRange Bars(int first, int count) => new(first * 3840L, (first + count) * 3840L);

    [Fact]
    public void Replay_OfAStretchStartsAtTheCursorInsideItAndAtItsStartOutside()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(0);
        transport.BeginTicks(Bars(1, 2), loops: false, fromRangeStart: true, isTimeSelection: true);
        transport.Pause();

        var outside = transport.Replay();
        screen.Cursor.GoToBar(2);
        var inside = transport.Replay();

        Assert.Equal((Bars(1, 2), true), (outside!.Stretch, outside.FromRangeStart));
        Assert.Equal((Bars(1, 2), false), (inside!.Stretch, inside.FromRangeStart));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Replay_OfAStretchStillEndsOrLoopsAtItsEnd(bool loops)
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(2);
        transport.BeginTicks(Bars(1, 2), loops, fromRangeStart: true, isTimeSelection: true);
        transport.Pause();

        var replay = transport.Replay()!;
        var (start, _) = transport.BeginTicks(replay.Stretch, loops, replay.FromRangeStart, isTimeSelection: true);

        double endOfBarThree = 2000 + 4000 + 4000;
        Assert.InRange(Math.Abs(start!.Milliseconds - (2000 + 4000)), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs((loops ? start.Loop!.Value.End : start.Until!.Value) - endOfBarThree), 0, TheSameMillisecond);
    }

    [Fact]
    public void Replay_OfSelectedBeatsKeepsTheirWrittenStretchAfterADelete()
    {
        var (screen, transport) = Open();
        screen.Selection.Combine(screen.Score, [new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 1, 0, 1), null)], SelectionCombine.Add);
        transport.Begin(selectionOnly: true);
        transport.Pause();

        screen.Selection.Clear();

        Assert.Equal(new RollTimeRange(3840, 3840 + 1920), transport.Replay()!.Stretch);
    }

    [Fact]
    public void Replay_AfterAPlainPlayIsAPlainPlayAtTheCursor()
    {
        var (_, transport) = Open();
        transport.Begin();
        transport.Pause();

        Assert.Null(transport.Replay());
    }

    [Fact]
    public void Replay_OfAStretchStaysOnTheSameMusicWhenABarIsPutIn()
    {
        var (screen, transport) = Open();
        using var sync = new RollSync(screen);
        screen.RollSync = sync;
        transport.BeginTicks(Bars(1, 2), loops: false, fromRangeStart: true, isTimeSelection: true);
        transport.Pause();

        screen.Apply(new InsertBarsCommand(0, 1));

        Assert.Equal(Bars(2, 2), transport.Replay()!.Stretch);
    }

    // ----- A clicked note after a pause somewhere else (R15-U09-001) -----

    private static Beat BeatOf(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>Plays from the cursor to the second beat of bar 2, pauses and does what the window does when the person paused.</summary>
    private static void PlayToBarTwoAndPause(EditorScreen screen, EditorTransport transport)
    {
        transport.Begin();
        transport.Tick(2000 + 1000 + 10);
        transport.Pause();
        screen.LetGoOfOneBeatElsewhere();
    }

    [Fact]
    public void Pause_LetsGoOfAClickedNoteElsewhere_SoTheKeysWorkAtTheCursor()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectNote(BeatOf(screen, 0, 0).Notes[0]);

        PlayToBarTwoAndPause(screen, transport);

        Assert.True(screen.Selection.IsEmpty);
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        keys.Do(EditorAction.Delete);
        Assert.Single(BeatOf(screen, 0, 0).Notes);
        Assert.Empty(BeatOf(screen, 1, 1).Notes);
        keys.Do(EditorAction.ExtendRight);
        Assert.Equal(2, screen.Selection.Items.Select(item => item.Position).Distinct().Count());
    }

    [Fact]
    public void Pause_OnTheClickedBeat_KeepsTheNoteSelected()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectNote(BeatOf(screen, 0, 0).Notes[0]);
        transport.Begin();
        transport.Pause();

        screen.LetGoOfOneBeatElsewhere();

        Assert.Single(screen.Selection.Items);
    }

    [Fact]
    public void Pause_LetsGoOfAClickedRest_ButKeepsASelectionOfTwoBars()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectBeat(BeatOf(screen, 2, 0));
        PlayToBarTwoAndPause(screen, transport);
        Assert.True(screen.Selection.IsEmpty);

        screen.Cursor.GoToBar(0);
        screen.Selection.SelectRange(BeatOf(screen, 0, 0), BeatOf(screen, 2, 0));
        var marked = screen.Selection.Items.ToList();
        PlayToBarTwoAndPause(screen, transport);
        Assert.Equal(marked, screen.Selection.Items);
    }

    [Fact]
    public void Stop_GoesBackToTheClickedNoteAndKeepsIt()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectNote(BeatOf(screen, 0, 0).Notes[0]);
        transport.Begin();
        transport.Tick(2000 + 1000 + 10);

        transport.Stop();

        Assert.Single(screen.Selection.Items);
        Assert.Equal(0, screen.Cursor.Bar);
    }

    [Fact]
    public void TheApp_LetsGoOnlyWhereThePersonEndsTheSound()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("screen?.LetGoOfOneBeatElsewhere();", AppSource.Method(editor, "private void PauseByPerson("));
        Assert.Contains("if (!ShowsRoll)", AppSource.Method(editor, "private void PauseByPerson("));
        Assert.Contains("PauseByPerson();", AppSource.Method(editor, "private void PlayPause("));
        Assert.Contains("PauseByPerson();", AppSource.Method(editor, "public void PauseOutOfReach("));
        Assert.Contains("PauseByPerson();", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs"), "public void StopAllSound("));
        Assert.DoesNotContain("LetGoOfOneBeat", AppSource.Method(editor, "private void EndSound("));
    }

    [Fact]
    public void Follow_WhileSomethingIsHeld_DoesNotTurnThePage_AndTheNextTickAfterLettingGoDoes()
    {
        var (screen, transport) = Open(string.Join(" | ", Enumerable.Repeat(":4 1.6 1.6 1.6 1.6", 45)) + " |");
        transport.Begin();
        transport.Tick(39 * 2000 + 10);

        Assert.False(transport.Follow(isHolding: true));
        Assert.Equal(0, screen.FirstBar);

        Assert.True(transport.Follow(isHolding: false));
        Assert.True(screen.FirstBar > 0);
    }

    [Fact]
    public void FollowsNow_IsFalseWhileHeld_AndWhileFollowingIsPausedByHand()
    {
        var (_, transport) = Open();
        transport.Begin();

        Assert.True(transport.FollowsNow(isHolding: false));
        Assert.False(transport.FollowsNow(isHolding: true));

        transport.UserScrolled();
        Assert.False(transport.FollowsNow(isHolding: false));
    }

    [Fact]
    public void AHeldCursorPutOnBarThree_StaysThereWhileBarFourSounds_UntilTheHoldIsGivenBack()
    {
        var (screen, transport) = Open();
        transport.Begin();
        var hold = transport.HoldCursor();
        screen.Cursor.GoToBar(2);

        transport.Tick(2000 + 4000 + 4000 + 100);
        Assert.Equal(2, screen.Cursor.Bar);

        hold.Dispose();
        transport.Tick(2000 + 4000 + 4000 + 100);
        Assert.Equal(3, screen.Cursor.Bar);
    }

    private static void GoToTheEnd(EditorScreen screen)
    {
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);
    }

    private static void AssertTheNextFretStartsANewBar(EditorScreen screen)
    {
        Assert.True(screen.Cursor.IsAtEnd);
        int bars = screen.Score.MasterBars.Count;
        Assert.True(screen.Finish(screen.Entry.TypeFret(7)).Success);
        Assert.Equal(bars + 1, screen.Score.MasterBars.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stop_AfterPlayingFromTheEnd_GoesBackToTheEnd_AlsoAfterAPause(bool pausesFirst)
    {
        var (screen, transport) = Open();
        GoToTheEnd(screen);
        transport.Begin();
        transport.Tick(10000 + 10);
        Assert.False(screen.Cursor.IsAtEnd);

        if (pausesFirst)
        {
            transport.Pause();
        }

        transport.Stop();

        AssertTheNextFretStartsANewBar(screen);
    }

    [Fact]
    public void Stop_AfterALoopedStretchStartedAtTheEnd_GoesBackToTheEnd()
    {
        var (screen, transport) = Open();
        GoToTheEnd(screen);
        transport.BeginTicks(new RollTimeRange(0, 4 * 3840), loops: true, fromRangeStart: false);
        transport.Tick(10);
        Assert.False(screen.Cursor.IsAtEnd);

        transport.Stop();

        AssertTheNextFretStartsANewBar(screen);
    }

    [Fact]
    public void Stop_AtTheEnd_KeepsTheStringChosenWhileItPlayed()
    {
        var (screen, transport) = Open();
        GoToTheEnd(screen);
        transport.Begin();
        transport.Tick(10000 + 10);
        int before = screen.Cursor.StringNumber;
        screen.Cursor.StringUp();

        transport.Stop();

        Assert.True(screen.Cursor.IsAtEnd);
        Assert.NotEqual(before, screen.Cursor.StringNumber);
    }

    [Fact]
    public void Stop_GoesBackToTheEndOfTheTrackThePlayBeganIn()
    {
        var (screen, transport) = Open(TwoTracks);
        GoToTheEnd(screen);
        transport.Begin();
        transport.Tick(10);
        screen.Cursor.GoToTrack(1);

        transport.Stop();

        Assert.Equal(0, screen.Cursor.Track);
        Assert.True(screen.Cursor.IsAtEnd);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlayAndStopInAPianoTrack_KeepTheTabForTheGuitar(bool startsAtTheEnd)
    {
        const string GuitarAndKeys = "\\track \"One\" :4 1.6 1.6 1.6 1.6 | \\track \"Keys\" \\instrument piano :4 C4 C4 C4 C4 |";
        var (screen, transport) = Open(GuitarAndKeys);
        screen.Cursor.MoveTo(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], StaffKind.Tab, 6, null);
        screen.Cursor.GoToTrack(1);
        if (startsAtTheEnd)
        {
            GoToTheEnd(screen);
        }

        transport.Begin();
        transport.Tick(10);
        transport.Stop();
        screen.Cursor.GoToTrack(0);

        Assert.Equal((StaffKind.Tab, 6), (screen.Cursor.Kind, screen.Cursor.StringNumber));
    }

    // ----- A move while playing (R5-F12-002) -----

    [Fact]
    public void AMoveAfterPlayingTheSelection_PlaysFromTheNewPlaceToTheEndOfTheSong()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 2));
        transport.Begin(selectionOnly: true);
        transport.Step(PlayStep.NextBar);

        var again = transport.PlayAfter(hasMoved: true);
        var (start, problem) = transport.Begin(again.SelectionOnly, fromFirstNote: !again.AtCursor);

        Assert.Equal(new PlayChoice(SelectionOnly: false, TimeSelection: null, AtCursor: true), again);
        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 2000), 0, TheSameMillisecond);
        Assert.Null(start.Until);
    }

    [Fact]
    public void AMoveAfterPlayingAStretch_LeavesTheStretch_AndAChangedSettingKeepsIt()
    {
        var (_, transport) = Open();
        var stretch = new RollTimeRange(0, 1920);
        transport.BeginTicks(stretch, loops: false, fromRangeStart: true, isTimeSelection: true);

        Assert.Equal(new PlayChoice(false, stretch, AtCursor: false), transport.PlayAfter(hasMoved: false));
        Assert.Equal(new PlayChoice(false, null, AtCursor: true), transport.PlayAfter(hasMoved: true));
    }

    [Fact]
    public void AChangedSetting_KeepsTheSelectionPlaying()
    {
        var (screen, transport) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 2));
        transport.Begin(selectionOnly: true);

        Assert.Equal(new PlayChoice(true, null, AtCursor: false), transport.PlayAfter(hasMoved: false));
    }

    [Fact]
    public void EveryMoveOfTheCursor_PlaysFromTheNewPlace()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");
        string roll = AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs");
        string review = AppSource.File("ViewModels", "EditorViewModel.Review.cs");

        // A click, the overview strip, Go to bar, a cursor key, another track and a step button.
        Assert.Equal(6, editor.Split("PlayFromNewPlace();").Length - 1);
        Assert.Contains("PlayFromNewPlace();", AppSource.Method(roll, "public void MovePlayPosition("));
        Assert.Contains("PlayFromNewPlace();", review);
    }

    private const string FourBarsOfTwoTracks =
        "\\track \"One\" :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | " +
        "\\track \"Two\" :4 2.5 2.5 2.5 2.5 | 2.5 2.5 2.5 2.5 | 2.5 2.5 2.5 2.5 | 2.5 2.5 2.5 2.5 |";

    private (EditorScreen Screen, EditorTransport Transport, EditorKeyActions Keys) OpenWithSections()
    {
        var (screen, transport) = Open(FourBarsOfTwoTracks);
        Assert.True(screen.Apply(new SetSectionCommand(1, new SectionMarker("A", "Verse"))).Success);
        Assert.True(screen.Apply(new SetSectionCommand(3, new SectionMarker("B", "Chorus"))).Success);
        return (screen, transport, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    [Fact]
    public void RestartsPlay_ForEveryMoveKeyThatPutsTheCursorIntoAnotherBar()
    {
        var (screen, _, keys) = OpenWithSections();
        var moveKeys = EditorKeys.All.Where(key => key.Scope == EditorKeyScope.Editor && key.Group is "Move" or "Track").ToList();
        var leftTheBar = new List<EditorAction>();
        foreach (var key in moveKeys)
        {
            // From the first and from the last beat of bar 3, so a step of one beat can leave the bar too.
            for (int beat = 0; beat < 4; beat += 3)
            {
                screen.Cursor.GoToBar(2);
                for (int step = 0; step < beat; step++)
                {
                    screen.Cursor.NextBeat();
                }

                keys.Do(key.Action);
                if (screen.Cursor.Bar != 2)
                {
                    Assert.True(EditorTransport.RestartsPlay(key.Action), key.Action.ToString());
                    leftTheBar.Add(key.Action);
                }
            }
        }

        Assert.Contains(EditorAction.PreviousSection, leftTheBar);
        Assert.Contains(EditorAction.NextSection, leftTheBar);
    }

    [Theory]
    [InlineData(EditorAction.NextSection, 0, 1)]
    [InlineData(EditorAction.NextSection, 1, 3)]
    [InlineData(EditorAction.PreviousSection, 3, 1)]
    public void ASectionKeyWhileALoopPlays_GoesOnFromTheSection(EditorAction action, int from, int to)
    {
        var (screen, transport, keys) = OpenWithSections();
        transport.Loops = true;
        screen.Cursor.GoToBar(from);
        transport.Begin();

        Assert.True(keys.Do(action).Success);
        var (start, problem) = transport.Begin(continues: true);

        Assert.True(EditorTransport.RestartsPlay(action));
        Assert.Equal("", problem);
        Assert.Equal(to, screen.Cursor.Bar);
        // A bar of four quarter notes at 120 beats a minute lasts two seconds.
        Assert.InRange(Math.Abs(start!.Milliseconds - (to * 2000)), 0, TheSameMillisecond);
        Assert.NotNull(start.Loop);
    }

    [Fact]
    public void ASectionKeyWithNoSectionThatWay_IsRefused_AndTheCursorStays()
    {
        var (screen, _, keys) = OpenWithSections();
        screen.Cursor.GoToBar(1);
        Assert.False(keys.Do(EditorAction.PreviousSection).Success);
        screen.Cursor.GoToBar(3);
        Assert.False(keys.Do(EditorAction.NextSection).Success);
        Assert.Equal(3, screen.Cursor.Bar);

        var (plain, _) = Open(FourBarsOfTwoTracks);
        var plainKeys = new EditorKeyActions(plain, new EditorToolbar(plain));
        Assert.False(plainKeys.Do(EditorAction.NextSection).Success);
        Assert.Equal(0, plain.Cursor.Bar);
    }

    [Fact]
    public void AClickOnALineOfTheSongCheck_PlaysFromThatPlace()
    {
        string check = AppSource.File("ViewModels", "EditorViewModel.SongCheck.cs");

        Assert.DoesNotContain("ShowSongCheck(state, ShowCursorMove,", check);
        Assert.Contains("PlayFromNewPlace();", AppSource.Method(check, "private void ShowSongCheckPlace("));
    }

    [Fact]
    public void TheLoopTip_SaysThatTheSelectionLoopsOnlyWithPlaySelection()
    {
        const string words = "Loop: play the loop you set, or the whole song, again and again. Play selection loops the selection";

        Assert.Contains(words, AppSource.File("ViewModels", "EditorViewModel.cs"));
        Assert.Contains(words, AppSource.File("EditorView.xaml"));
    }

    // ----- Saving while the music plays (R5-F12-001) -----

    [Fact]
    public void MarkSaved_WhilePlaying_LetsTheMusicGoOn_AlsoAfterARefusedChange()
    {
        var (screen, transport) = Open();
        int told = 0;
        transport.SongChanged += () => told++;
        transport.Begin();

        screen.History.MarkSaved();
        Assert.True(transport.IsPlaying);
        Assert.False(screen.History.IsModified);

        Assert.False(screen.Apply(new SetFretCommand(screen.Cursor.Position!, 1, 99)).Success);
        screen.History.MarkSaved();

        Assert.True(transport.IsPlaying);
        Assert.Equal(0, told);
    }

    [Fact]
    public void ChangesOfTheUndoListOnly_WhilePlaying_LetTheMusicGoOn()
    {
        var (screen, transport) = Open();
        Assert.True(screen.Apply(new SetFretCommand(screen.Cursor.Position!, 6, 4)).Success);
        Assert.True(screen.Apply(new SetFretCommand(screen.Cursor.Position!, 6, 5)).Success);
        int told = 0;
        transport.SongChanged += () => told++;
        transport.Begin();

        screen.History.JoinLast(2);
        screen.History.MarkUnsaved();
        screen.History.RestoreRedo(screen.History.HoldRedo());

        Assert.True(transport.IsPlaying);
        Assert.Equal(0, told);
    }

    [Fact]
    public void UndoRedoAndWithdraw_WhilePlaying_StillStopTheMusic()
    {
        var (screen, transport) = Open();
        Assert.True(screen.Apply(new SetFretCommand(screen.Cursor.Position!, 6, 4)).Success);
        int told = 0;
        transport.SongChanged += () => told++;

        transport.Begin();
        Assert.True(screen.Undo().Success);
        transport.Begin();
        Assert.True(screen.Redo().Success);
        transport.Begin();
        screen.Withdraw(1);

        Assert.False(transport.IsPlaying);
        Assert.Equal(3, told);
    }

    // ----- The counter past the last beat (R5-F08-002) -----

    [Fact]
    public void Counter_WithTheCursorPastTheLastBeat_ShowsWhenTheLastBarStarts()
    {
        var (screen, transport) = Open();
        Assert.True(transport.PrepareAhead());
        GoToTheEnd(screen);

        Assert.Equal("Bar 4 beat 1  0:10", transport.CounterAtCursor(100).Text);
    }

    // ----- Stop after a pause and a move (R6-G06-004) -----

    /// <summary>Play, one tick, then pause: what the window does when the person presses Space.</summary>
    private static void PlayFromBarOneAndPauseInBarTwo(EditorTransport transport)
    {
        transport.Begin();
        transport.Tick(2000 + 1000 + 10);
        transport.Pause();
    }

    /// <summary>Stop as the window does it: it pauses first, also when nothing plays.</summary>
    private static void StopAsTheWindowDoes(EditorTransport transport)
    {
        transport.Pause();
        transport.Stop();
    }

    [Fact]
    public void Stop_AfterAPauseAndAMove_LeavesTheCursorWhereItWasPut()
    {
        var (screen, transport) = Open();
        PlayFromBarOneAndPauseInBarTwo(transport);
        screen.Cursor.GoToBar(3);

        StopAsTheWindowDoes(transport);

        Assert.Equal((3, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void Stop_AfterAPauseWithoutAMove_GoesBack_AlsoWithAnotherStringChosen()
    {
        var (screen, transport) = Open();
        PlayFromBarOneAndPauseInBarTwo(transport);
        screen.Cursor.StringUp();

        StopAsTheWindowDoes(transport);

        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void Stop_WhileItPlays_AfterAnEarlierPauseAndMove_GoesBack()
    {
        var (screen, transport) = Open();
        PlayFromBarOneAndPauseInBarTwo(transport);
        screen.Cursor.GoToBar(3);
        transport.Begin();
        transport.Tick(10000 + 1000);

        StopAsTheWindowDoes(transport);

        Assert.Equal(3, screen.Cursor.Bar);
        Assert.Equal(0, screen.Cursor.Beat);
    }

    [Fact]
    public void Stop_AfterAPauseAndAMoveToTheEndOfTheSong_StaysAtTheEnd()
    {
        var (screen, transport) = Open();
        PlayFromBarOneAndPauseInBarTwo(transport);
        GoToTheEnd(screen);

        StopAsTheWindowDoes(transport);

        Assert.True(screen.Cursor.IsAtEnd);
    }

    // ----- A selection that ends in an empty bar or a repeat of the bar before (R7-VU08-002) -----

    private const string OneBarAndAShortRest = ":4 1.6 1.6 1.6 1.6 | :16 r |";

    private (EditorScreen Screen, EditorTransport Transport) OpenWithBothBarsSelected(bool isSimile)
    {
        var (screen, transport) = Open(OneBarAndAShortRest);
        var bar = screen.Score.Tracks[0].Staves[0].Bars[1];
        if (isSimile)
        {
            bar.SimileMark = SimileMark.Simple;
        }
        else
        {
            bar.Voices[0].Beats[0].IsEmpty = true;
            BarRules.Finish([bar]);
        }

        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 1, 0));
        return (screen, transport);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlaySelection_WithAShortStandInInTheLastBar_PlaysAndLoopsToTheEndOfThatBar(bool isSimile)
    {
        var (_, transport) = OpenWithBothBarsSelected(isSimile);

        var (once, _) = transport.Begin(selectionOnly: true);
        transport.Loops = true;
        var (looped, _) = transport.Begin(selectionOnly: true);

        Assert.InRange(Math.Abs(once!.Until!.Value - 4000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(looped!.Loop!.Value.End - 4000), 0, TheSameMillisecond);
        Assert.Equal(new RollTimeRange(0, 2 * 3840), transport.Replay()!.Stretch);
    }
    // ----- SS-QB15-C09-C06: every track with notes is silent -----

    private const string ThreeTracks = "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"B\" :4 0.5 0.5 0.5 0.5 | \\track \"C\" :4 0.4 0.4 0.4 0.4 |";
    private const string NotesAndAnEmptyTrack = "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"B\" :4 r r r r |";

    [Fact]
    public void NothingHeard_IsSaidForTheOnlyTrackMuted_AndNotBefore()
    {
        var (screen, transport) = Open("\\track \"A\" :4 0.6 0.6 0.6 0.6 |");
        Assert.Equal("", transport.NothingHeardSentence());

        screen.Mixer.SetMuted(0, true);

        Assert.Equal(EditorTransport.EveryTrackMutedSentence, transport.NothingHeardSentence());
    }

    [Fact]
    public void NothingHeard_IsSaidWhenAllThreeTracksAreMuted_NotWhenOneIsSoloed()
    {
        var (screen, transport) = Open(ThreeTracks);
        screen.Mixer.SetSoloed(1, true);
        Assert.Equal("", transport.NothingHeardSentence());

        screen.Mixer.SetSoloed(1, false);
        screen.Mixer.SetMuted(0, true);
        screen.Mixer.SetMuted(1, true);
        screen.Mixer.SetMuted(2, true);

        Assert.Equal(EditorTransport.EveryTrackMutedSentence, transport.NothingHeardSentence());
    }

    [Fact]
    public void NothingHeard_IsSaidForAnEmptyTrackOnSolo_AndNeverForASongWithoutNotes()
    {
        var (screen, transport) = Open(NotesAndAnEmptyTrack);
        screen.Mixer.SetSoloed(1, true);
        Assert.Equal(EditorTransport.EveryTrackMutedSentence, transport.NothingHeardSentence());

        var (emptyScreen, emptyTransport) = Open("\\track \"A\" :4 r r r r |");
        emptyScreen.Mixer.SetMuted(0, true);

        Assert.Equal("", emptyTransport.NothingHeardSentence());
    }

    [Fact]
    public void NothingHeard_NamesTheHiddenTracks_OnlyWhileHiddenTracksAreMuted()
    {
        var (screen, transport) = Open(ThreeTracks);
        screen.Mixer.SetSoloed(0, true);
        screen.SetTracks([1, 2]);
        Assert.Equal("", transport.NothingHeardSentence());

        transport.MutesHiddenTracks = true;

        Assert.Equal(EditorTransport.MutedOrHiddenSentence, transport.NothingHeardSentence());
    }

    [Theory]
    [InlineData("private void UpdateSilentTracks()")]
    [InlineData("private void Play(")]
    [InlineData("public void RunMenu(MenuEntry entry)")]
    public void TheWindow_SaysThatNothingIsHeard_WhereAPlayStartsOrATrackIsSilenced(string method)
    {
        Assert.Contains("ShowNothingHeard();", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), method));
    }
    [Fact]
    public void Counter_AtRestInABarThatIsTooLong_NamesTheCursorsBarAndItsTempo()
    {
        var (screen, transport) = Open("\\tempo 120 . \\ts 2 4 :4 1.6 1.6 1.6 | \\ts 4 4 \\tempo 60 2.6 2.6 2.6 2.6 |");
        screen.Cursor.GoToBar(0);
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();

        var counter = transport.CounterAtCursor(100);

        Assert.StartsWith("Bar 1 beat 3  ", counter.Text);
        Assert.Equal("120 BPM", counter.Tempo);
    }



    [Fact]
    public void Counter_AtTheEndOfTheSound_NamesTheLastBarThatWasPlayed()
    {
        // Played: bars 1, 2, 3, then from the start again up to Fine in bar 2; five bars of 2.4 seconds.
        var score = TestSongs.FromAlphaTex("\\tempo 100 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |");
        score.MasterBars[1].AddDirection(AlphaTab.Model.Direction.TargetFine);
        score.MasterBars[2].AddDirection(AlphaTab.Model.Direction.JumpDaCapoAlFine);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        using var transport = new EditorTransport(screen);
        Assert.True(transport.PrepareAhead());

        var counter = transport.CounterAt(12_000, 100);

        Assert.Equal("Bar 2 beat 4  0:12", counter.Text);
        Assert.Equal("100 BPM", counter.Tempo);
    }

    [Fact]
    public void Counter_AtTheLengthOfTheSound_NamesTheLastBeatWithTheTempoOfThatBar()
    {
        var (_, transport) = Open();
        Assert.True(transport.PrepareAhead());

        // 2 + 4 + 4 seconds, then 1.2 seconds of bar 4.
        var counter = transport.CounterAt(11_200, 100);

        Assert.StartsWith("Bar 4 beat 4", counter.Text, StringComparison.Ordinal);
        Assert.Equal("200 BPM", counter.Tempo);
    }

    // Bar 1 is five beats of 500 ms; bar 2 starts with a grace note before its first beat, so it sounds shortly before 2500 ms.
    private const string GraceAtABar = "\\ts 5 4 :4 1.6 1.6 1.6 1.6 1.6 | \\ts 2 4 :4 3.6{gr} 5.6 5.6 |";

    [Fact]
    public void Begin_AtABarThatStartsWithAGraceNote_PlaysAndShowsThatBar_AlsoAfterAPause()
    {
        var (screen, transport) = Open(GraceAtABar);
        screen.Cursor.GoToBar(1);

        var (start, _) = transport.Begin();
        double from = start!.Milliseconds;
        transport.Tick(from);

        Assert.InRange(from, 2300, 2499);
        Assert.Equal(1, screen.Cursor.Bar);
        Assert.StartsWith("Bar 2 beat 1", transport.CounterAt(from, 100).Text, StringComparison.Ordinal);
        transport.Pause();
        var (again, _) = transport.Begin();
        Assert.InRange(Math.Abs(again!.Milliseconds - from), 0, TheSameMillisecond);
        transport.Tick(from - 5);
        Assert.Equal(0, screen.Cursor.Bar);
        Assert.StartsWith("Bar 1 beat 5", transport.CounterAt(from - 5, 100).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void CountIn_AtABarThatStartsWithAGraceNote_IsTheClicksOfThatBar_ShortByTheGraceNote()
    {
        var (screen, transport) = Open(GraceAtABar);
        transport.HasCountIn = true;
        screen.Cursor.GoToBar(1);

        var (start, _) = transport.Begin();

        Assert.Equal(2, start!.CountIn!.Clicks.Count(click => click.IsNoteOn));
        Assert.InRange(Math.Abs(start.CountIn.LengthMilliseconds - (1000 - (2500 - start.Milliseconds))), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_AtABarWithoutAGraceNote_StartsAndCountsInAsBefore()
    {
        var (screen, transport) = Open();
        transport.HasCountIn = true;
        screen.Cursor.GoToBar(1);

        var (start, _) = transport.Begin();

        Assert.InRange(Math.Abs(start!.Milliseconds - 2000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(start.CountIn!.LengthMilliseconds - 4000), 0, TheSameMillisecond);
    }

    [Theory]
    [InlineData(3, 6000, 3, "Bar 2 beat 4")]
    [InlineData(1, 4000, 1, "Bar 2 beat 2")]
    public void APlayedSelection_ThatReachedItsEnd_StaysOnItsLastBeat_AndTheDotIsDark(int lastBeat, double end, int shownBeat, string counter)
    {
        var (screen, transport) = Open();
        transport.HasMetronome = true;
        screen.Selection.SelectRange(BeatAt(screen, 1, 0), BeatAt(screen, 1, lastBeat));
        var (start, _) = transport.Begin(selectionOnly: true);
        Assert.InRange(Math.Abs(start!.Until!.Value - end), 0, TheSameMillisecond);

        transport.Tick(end + 1);

        Assert.Equal((1, shownBeat), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(shownBeat, transport.Highlight!.LineBeat!.Beat);
        Assert.StartsWith(counter, transport.CounterAt(end + 1, 100).Text, StringComparison.Ordinal);
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(end + 1));
    }

    [Fact]
    public void CountIn_WithALoop_LightsTheDotBeforeTheStartOnly_NotWhenTheLoopComesByAgain()
    {
        var (screen, transport) = Open();
        transport.HasCountIn = true;
        transport.Loops = true;
        screen.Cursor.GoToBar(2);
        var (start, _) = transport.Begin();
        Assert.InRange(Math.Abs(start!.Milliseconds - 6000), 0, TheSameMillisecond);

        Assert.Equal(ClickBeat.FirstBeat, transport.BeatDotAt(2010));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(6010));
        Assert.Equal(ClickBeat.None, transport.BeatDotAt(3010));
        transport.HasMetronome = true;
        Assert.Equal(ClickBeat.Beat, transport.BeatDotAt(3010));
    }

    [Fact]
    public void AGraceNoteAtABar_BelongsToThatBar_AlsoInTheSecondRoundOfARepeat()
    {
        var (screen, transport) = Open("\\ts 5 4 \\ro :4 1.6 1.6 1.6 1.6 1.6 | \\ts 2 4 \\rc 2 :4 3.6{gr} 5.6 5.6 |");
        screen.Cursor.GoToBar(1);
        var (start, _) = transport.Begin();
        // A round is 2500 ms of bar 1 and 1000 ms of bar 2.
        double secondRound = start!.Milliseconds + 3500;

        transport.Tick(secondRound);
        Assert.Equal(1, screen.Cursor.Bar);
        Assert.StartsWith("Bar 2 beat 1", transport.CounterAt(secondRound, 100).Text, StringComparison.Ordinal);
        transport.Tick(secondRound - 5);
        Assert.Equal(0, screen.Cursor.Bar);
    }

    [Fact]
    public void AtTheEndOfTheSong_TheLastBeatStaysLit()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(3);
        transport.Begin();

        // The song ends at 11,200 ms.
        transport.Tick(11_300);

        Assert.Equal((3, 3), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.NotNull(transport.Highlight);
    }

    [Fact]
    public void ALoop_GoesToItsFirstBeatAgain()
    {
        var (screen, transport) = Open();
        transport.Loops = true;
        transport.Begin();
        transport.Tick(11_100);

        transport.Tick(10);

        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
    }
    private const string ShortNotes = "\\tempo 200 . :32 3.5 3.5 :16 r :8 r :4 r r r |";

    [Fact]
    public void Loop_OverANoteTooShortToGoRound_PlaysItOnce()
    {
        var (screen, transport) = Open(ShortNotes);
        transport.Loops = true;
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 0));

        var (selected, _) = transport.Begin(selectionOnly: true);
        transport.Stop();
        var (stretch, _) = transport.BeginTicks(new RollTimeRange(0, 120), loops: true, fromRangeStart: true);

        Assert.Null(selected!.Loop);
        Assert.InRange(selected.Until!.Value, 37, 38);
        Assert.Null(stretch!.Loop);
        Assert.InRange(stretch.Until!.Value, 37, 38);
    }

    [Fact]
    public void Loop_OverANoteOfSixtyMilliseconds_StillGoesRound()
    {
        var (screen, transport) = Open("\\tempo 250 . :16 3.5 r :8 r :4 r r r |");
        transport.Loops = true;
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 0));

        var (selected, _) = transport.Begin(selectionOnly: true);
        transport.Stop();
        var (stretch, _) = transport.BeginTicks(new RollTimeRange(0, 240), loops: true, fromRangeStart: true);

        Assert.NotNull(selected!.Loop);
        Assert.NotNull(stretch!.Loop);
    }

    [Fact]
    public void Loop_OverOneGraceNote_PlaysItOnce()
    {
        // The grace note stands in bar 2: at the start of a song it takes time from its note instead. Its note alone is picked.
        var (screen, transport) = Open(":4 5.5 r r r | 3.5{gr} 5.5 r r r |");
        transport.Loops = true;
        screen.Selection.SelectNotes([BeatAt(screen, 1, 0).Notes[0]]);

        var (start, problem) = transport.Begin(selectionOnly: true);

        Assert.Equal("", problem);
        Assert.Null(start!.Loop);
        Assert.True(start.Until > start.Milliseconds);
    }

    [Theory]
    [InlineData("keep", true)]
    [InlineData("acceptAll", true)]
    [InlineData("delete", false)]
    public void CheckingUnsureNotes_StopsTheMusicOnlyWhenANoteIsTakenOut(string answer, bool playsOn)
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var mark = new GuitarProWizard.Core.Audio.NoteMark(0, 0, 0, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: (int)note.RealValue, AfterBend: false);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], new GuitarProWizard.Core.Audio.AudioCheck(Checked: false, [mark])));
        using var transport = new EditorTransport(screen);
        int stops = 0;
        transport.SongChanged += () => stops++;
        transport.Begin();
        var review = screen.Review!;

        var result = answer switch
        {
            "keep" => review.Keep(review.UnsureNotes[0]),
            "delete" => review.Delete(review.UnsureNotes[0]),
            _ => review.AcceptAll(),
        };

        Assert.True(result.Success);
        Assert.Equal(playsOn, transport.IsPlaying);
        Assert.Equal(playsOn ? 0 : 1, stops);
    }

    [Fact]
    public void TheApp_TakesTheMusicToTheNextUnsureNote()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.Review.cs"), "private void RunReview(");

        Assert.Contains("PlayFromNewPlace();", method, StringComparison.Ordinal);
    }

}

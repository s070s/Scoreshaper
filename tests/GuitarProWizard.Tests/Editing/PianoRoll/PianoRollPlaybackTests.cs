using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollPlaybackTests : IDisposable
{
    private const int Bar = 960 * 4;
    private const double TheSameMillisecond = 1;

    // 120 beats per minute: a beat is 500 ms, a bar 2000 ms. Bar 1 is rests, the first note is the 3rd beat of bar 2.
    private const string LateFirstNote = "\\tempo 120 . :4 r r r r | r r 1.6 1.6 |";
    private const string TwoNoteBars = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |";
    private const string EmptyBars = "\\tempo 120 . :4 r r r r | r r r r | r r r r | r r r r | r r r r | r r r r |";

    private readonly List<IDisposable> opened = [];

    public void Dispose()
    {
        opened.ForEach(item => item.Dispose());
        GC.SuppressFinalize(this);
    }

    private (EditorScreen Screen, EditorTransport Transport) Open(string alphaTex)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var transport = new EditorTransport(screen);
        opened.Add(transport);
        opened.Add(screen);
        return (screen, transport);
    }

    private static EditResult RunTool(EditorScreen screen, string id, ToolValues values)
    {
        var tool = EditorTools.Registry.ForId(id)!;
        return tool.Run(screen, values);
    }

    // ----- FR-M09: start at a typed bar -----

    [Theory]
    [InlineData(1, 3, "")]
    [InlineData(3, 3, "")]
    [InlineData(0, 3, "Type a bar from 1 to 3.")]
    [InlineData(4, 3, "Type a bar from 1 to 3.")]
    [InlineData(1, 0, "The song has no bars.")]
    public void BarProblem_SaysWhyATypedBarCannotBePlayedFrom(int typed, int barCount, string expected) =>
        Assert.Equal(expected, RollPlaybackRules.BarProblem(typed, barCount));

    [Fact]
    public void PlayFromBar_AsksTheRollToPlayFromTheBarCountedFromZero()
    {
        var (screen, _) = Open(TwoNoteBars);
        var roll = new FakeRoll();
        screen.RollView = roll;

        var result = RunTool(screen, "play-from-bar", ToolValues.Defaults(RollViewTools.BarFields).With(RollViewTools.BarKey, "3"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([2], roll.PlayedBars);
    }

    [Fact]
    public void PlayFromBar_PastTheLastBar_IsRefusedAndNothingPlays()
    {
        var (screen, _) = Open(TwoNoteBars);
        var roll = new FakeRoll();
        screen.RollView = roll;

        var result = RunTool(screen, "play-from-bar", ToolValues.Defaults(RollViewTools.BarFields).With(RollViewTools.BarKey, "4"));

        Assert.False(result.Success);
        Assert.Contains("1 to 3", result.Message, StringComparison.Ordinal);
        Assert.Empty(roll.PlayedBars);
    }

    // ----- FR-M12: metronome volume -----

    [Theory]
    [InlineData(100, 110)]
    [InlineData(50, 55)]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    [InlineData(250, 110)]
    public void VelocityAt_ScalesTheClickAndNeverGoesSilentOrPastTheLimit(int percent, int expected) =>
        Assert.Equal(expected, ClickTrack.VelocityAt(ClickTrack.FirstBeatVelocity, percent));

    [Fact]
    public void Clicks_FollowTheVolume_AndAreGoneAtZero()
    {
        var bars = new[] { new PlayedBar(0, 2000, 4, 4) };

        var quiet = ClickTrack.For(bars, 50).Where(click => click.IsNoteOn).Select(click => (int)click.Data2).ToList();
        var usual = ClickTrack.For(bars).Where(click => click.IsNoteOn).Select(click => (int)click.Data2).ToList();

        Assert.Equal(usual.Select(velocity => (int)Math.Round(velocity / 2.0)), quiet);
        Assert.Empty(ClickTrack.For(bars, 0));
        Assert.Empty(ClickTrack.CountInBefore(bars, 0, 0)!.Clicks);
    }

    [Fact]
    public void TheTransportsSound_UsesTheMetronomeVolume_AndTheCountInToo()
    {
        var (_, transport) = Open(TwoNoteBars);
        transport.HasMetronome = true;
        transport.HasCountIn = true;
        transport.MetronomeVolumePercent = 50;

        var (start, _) = transport.Begin();

        int firstClick = start!.Sound.Events.First(message => message.IsNoteOn && message.Chunk == ClickTrack.ClickChunk).Data2;
        Assert.Equal(ClickTrack.VelocityAt(ClickTrack.FirstBeatVelocity, 50), firstClick);
        Assert.Equal(ClickTrack.VelocityAt(ClickTrack.FirstBeatVelocity, 50), start.CountIn!.Clicks.First(message => message.IsNoteOn).Data2);
    }

    [Fact]
    public void MetronomeVolumeTool_PassesThePercentToTheRoll()
    {
        var (screen, _) = Open(TwoNoteBars);
        var roll = new FakeRoll();
        screen.RollView = roll;

        RunTool(screen, "metronome-volume", ToolValues.Defaults(RollViewTools.VolumeFields).With(RollViewTools.VolumeKey, "40"));

        Assert.Equal([40], roll.Volumes);
    }

    // ----- FR-M21: playing from the first note -----

    [Fact]
    public void Begin_FromTheFirstNote_SkipsTheRestsBeforeIt()
    {
        var (_, transport) = Open(LateFirstNote);

        var (start, problem) = transport.Begin(fromFirstNote: true);

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - (2000 + 1000)), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_WithoutAsking_StartsAtTheCursorAsBefore()
    {
        var (_, transport) = Open(LateFirstNote);

        var (start, _) = transport.Begin();

        Assert.InRange(Math.Abs(start!.Milliseconds), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_FromTheFirstNote_KeepsACursorThatIsAlreadyPastIt()
    {
        var (screen, transport) = Open(LateFirstNote);
        screen.Cursor.GoToBar(1);
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();

        var (start, _) = transport.Begin(fromFirstNote: true);

        Assert.InRange(Math.Abs(start!.Milliseconds - (2000 + 1500)), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_FromTheFirstNote_OnASongWithoutNotes_StartsAtTheCursor()
    {
        var (_, transport) = Open(EmptyBars);

        var (start, _) = transport.Begin(fromFirstNote: true);

        Assert.InRange(Math.Abs(start!.Milliseconds), 0, TheSameMillisecond);
    }

    // ----- R11-U01-001: the whole band sounds, so only real silence is skipped -----

    // Track A comes in with bar 3, track B plays in bar 1.
    private const string LateFirstTrack =
        "\\tempo 120 . \\track \"A\" :4 r r r r | r r r r | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 1.6 1.6 1.6 1.6 | r r r r | r r r r |";

    [Fact]
    public void Begin_FromTheFirstNote_WhenAnotherTrackPlaysAtTheCursor_StartsAtTheCursor()
    {
        var (_, transport) = Open(LateFirstTrack);

        var (start, _) = transport.Begin(fromFirstNote: true);

        Assert.InRange(Math.Abs(start!.Milliseconds), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_FromTheFirstNote_WithOnlyTheLaterTrackHeard_StartsAtItsFirstNote()
    {
        var (screen, transport) = Open(LateFirstTrack);
        screen.Mixer.SetSoloed(0, true);

        var (start, _) = transport.Begin(fromFirstNote: true);

        Assert.InRange(Math.Abs(start!.Milliseconds - 4000), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_FromTheFirstNote_WithEveryTrackMuted_StartsAtTheCursor()
    {
        var (screen, transport) = Open(LateFirstTrack);
        screen.Mixer.SetMuted(0, true);
        screen.Mixer.SetMuted(1, true);

        var (start, _) = transport.Begin(fromFirstNote: true);

        Assert.InRange(Math.Abs(start!.Milliseconds), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_FromTheFirstNote_TakesTheStartOfTheOtherTracksNote_NotItsBeatNumber()
    {
        var (screen, transport) = Open(
            "\\tempo 120 . \\track \"A\" :4 r r r r | 1.6 1.6 1.6 1.6 | \\track \"B\" :8 r r r r 1.6 1.6 1.6 1.6 | r.1 |");
        screen.Cursor.NextBeat();

        var (start, _) = transport.Begin(fromFirstNote: true);

        Assert.InRange(Math.Abs(start!.Milliseconds - 1000), 0, TheSameMillisecond);
    }

    [Fact]
    public void Begin_AgainAfterAnEdit_GoesOnFromTheCursor_NotFromTheFirstNote()
    {
        var (_, transport) = Open(LateFirstNote);

        var (start, _) = transport.Begin(fromFirstNote: true, continues: true);

        Assert.InRange(Math.Abs(start!.Milliseconds), 0, TheSameMillisecond);
    }

    [Fact]
    public void TheEditor_DoesNotSkipToTheFirstNote_WhenPlayingStartsAgainOrARecordingPlaysAlong()
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("bool skipsSilence = ShowsRoll && !atCursor && !startsAgain && !HasBackingAudio;", viewModel);
        Assert.Contains("atCursor: again.AtCursor, startsAgain: true);", viewModel);
    }

    // ----- FR-M23: tap tempo -----

    [Fact]
    public void Tap_NeedsTwoTaps_ThenGivesTheTempoOfTheirGap()
    {
        var tap = new RollTapTempo();

        Assert.Null(tap.Tap(1000));
        Assert.Equal(120, tap.Tap(1500));
        Assert.Equal(120, tap.Tap(2000));
    }

    [Theory]
    [InlineData(500, 1200)]
    [InlineData(1000, 1500)]
    [InlineData(1500, 2250)]
    [InlineData(2500, 3000)]
    public void Settle_WaitsMoreThanOneBeatOfSilence_AtLeast1200AndAtMostTheForgetTime(double gapMilliseconds, double expected)
    {
        var tap = new RollTapTempo();
        tap.Tap(0);
        tap.Tap(gapMilliseconds);

        Assert.Equal(expected, tap.SettleAfterMilliseconds);
    }

    [Fact]
    public void Settle_BeforeTheSecondTap_IsTheLeastWait() => Assert.Equal(RollTapTempo.LeastSettleMilliseconds, new RollTapTempo().SettleAfterMilliseconds);

    [Fact]
    public void Tap_AveragesTheLastTaps_SoOneUnevenTapMovesTheTempoLittle()
    {
        var tap = new RollTapTempo();
        tap.Tap(0);
        tap.Tap(500);
        tap.Tap(1000);
        double? tempo = tap.Tap(1550);

        Assert.InRange(tempo!.Value, 114, 118);
    }

    [Fact]
    public void Tap_AfterALongPause_StartsANewCount()
    {
        var tap = new RollTapTempo();
        tap.Tap(0);
        tap.Tap(500);

        double secondCount = 500 + RollTapTempo.ForgetAfterMilliseconds + 1;
        Assert.Null(tap.Tap(secondCount));
        Assert.Equal(60, tap.Tap(secondCount + 1000));
    }

    [Fact]
    public void Tap_AtAMovingBar_KeepsTheBarOfTheFirstTap_AndANewCountTakesItsOwn()
    {
        var tap = new RollTapTempo();
        tap.Tap(0, bar: 0);
        tap.Tap(500, bar: 1);
        double? tempo = tap.Tap(1000, bar: 2);

        Assert.Equal(120, tempo);
        Assert.Equal(0, tap.FirstBar);
        tap.Tap(1000 + RollTapTempo.ForgetAfterMilliseconds + 1, bar: 4);
        Assert.Equal(4, tap.FirstBar);
    }

    [Fact]
    public void Tap_CountsOneTapAsTheBeatOfTheFirstBar()
    {
        var tap = new RollTapTempo();
        // A 6/8 beat is a dotted quarter (1440 ticks): a beat every second is 90 quarter notes a minute.
        tap.Tap(0, bar: 0, beatTicks: 1440);

        Assert.Equal(90, tap.Tap(1000, bar: 1, beatTicks: 960));
    }

    [Fact]
    public void Tap_StaysInsideTheTemposABarMayHave()
    {
        var fast = new RollTapTempo();
        fast.Tap(0);

        Assert.Equal(TempoCommand.HighestTempo, fast.Tap(10));
    }

    [Fact]
    public void Tap_ATempoThatTheTempoCommandAccepts()
    {
        var (screen, _) = Open(TwoNoteBars);
        var tap = new RollTapTempo();
        tap.Tap(0);
        double tempo = tap.Tap(461)!.Value;

        Assert.True(screen.Apply(new TempoCommand(0, tempo)).Success);
    }

    [Fact]
    public void TapTempoTool_IsOneTapOfTheRoll()
    {
        var (screen, _) = Open(TwoNoteBars);
        var roll = new FakeRoll();
        screen.RollView = roll;

        RunTool(screen, "tap-tempo", new ToolValues());

        Assert.Equal(1, roll.Taps);
    }

    [Fact]
    public void TapTempo_HasTheRollKeyT_SoARhythmCanBeTapped()
    {
        var key = EditorTools.Registry.ForAction(EditorAction.TapTempo)!.Key;

        Assert.Equal(("T", EditorKeyScope.Roll), (key.Keys, key.Scope));
    }

    // ----- FR-M25: a new loop on an empty song -----

    [Fact]
    public void WhenSwitchedOn_OnAnEmptySong_CoversTheFirstFourBars()
    {
        var score = TestSongs.FromAlphaTex(EmptyBars);
        var time = RollTimeMap.From(score);

        var loop = RollLoopRules.WhenSwitchedOn(null, null, time, RollLoopRules.IsEmptySong(score));

        Assert.Equal(new RollTimeRange(0, 4 * Bar), loop);
    }

    [Fact]
    public void WhenSwitchedOn_OnAnEmptySongOfTwoBars_CoversBoth()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :4 r r r r | r r r r |");
        var time = RollTimeMap.From(score);

        Assert.Equal(new RollTimeRange(0, 2 * Bar), RollLoopRules.WhenSwitchedOn(null, null, time, songIsEmpty: true));
    }

    [Fact]
    public void WhenSwitchedOn_OnASongWithNotes_StillTakesTheWholeSong()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 |");
        var time = RollTimeMap.From(score);

        Assert.False(RollLoopRules.IsEmptySong(score));
        Assert.Equal(new RollTimeRange(0, 5 * Bar), RollLoopRules.WhenSwitchedOn(null, null, time, RollLoopRules.IsEmptySong(score)));
    }

    [Fact]
    public void WhenSwitchedOn_OnAnEmptySong_KeepsTheFlagsAndTheSelection()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(EmptyBars));
        var flags = new RollTimeRange(Bar, 2 * Bar);
        var selection = new RollTimeRange(0, Bar / 2);

        Assert.Equal(flags, RollLoopRules.WhenSwitchedOn(null, flags, time, songIsEmpty: true));
        Assert.Equal(selection, RollLoopRules.WhenSwitchedOn(selection, flags, time, songIsEmpty: true));
    }

    private sealed class FakeRoll : IRollViewHost
    {
        public List<int> PlayedBars { get; } = [];

        public List<int> Volumes { get; } = [];

        public int Taps { get; private set; }

        public EditResult PlayFromBar(int bar)
        {
            PlayedBars.Add(bar);
            return EditResult.Done([]);
        }

        public EditResult SetMetronomeVolume(int percent)
        {
            Volumes.Add(percent);
            return EditResult.Done([]);
        }

        public EditResult TapTempo()
        {
            Taps++;
            return EditResult.Done([]);
        }

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);
    }

    [Theory]
    [InlineData(6, 8, 1000, 90, "Tap tempo: 60 dotted quarters a minute (90 BPM). Stop tapping to set it.")]
    [InlineData(12, 8, 1000, 90, "Tap tempo: 60 dotted quarters a minute (90 BPM). Stop tapping to set it.")]
    [InlineData(2, 2, 750, 160, "Tap tempo: 80 half notes a minute (160 BPM). Stop tapping to set it.")]
    [InlineData(7, 8, 250, 120, "Tap tempo: 240 eighth notes a minute (120 BPM). Stop tapping to set it.")]
    [InlineData(3, 8, 500, 60, "Tap tempo: 120 eighth notes a minute (60 BPM). Stop tapping to set it.")]
    [InlineData(4, 4, 500, 120, "Tap tempo: 120 BPM. Stop tapping to set it.")]
    [InlineData(4, 4, 2500, 24, "Tap tempo: 24 BPM. Stop tapping to set it.")]
    public void Tap_CountsTheFeltBeatOfTheMeter_AndNamesItWhenItIsNoQuarter(int numerator, int denominator, int gap, double expected, string notice)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\ts {numerator} {denominator} r |");
        int beatTicks = RollModel.Build(score, 0, 0).Time.BeatTicks(0);
        var tap = new RollTapTempo();
        tap.Tap(0, bar: 0, beatTicks);

        double? tempo = tap.Tap(gap, bar: 0, beatTicks);

        Assert.Equal(expected, tempo);
        Assert.Equal(notice, tap.NoticeOf(tempo!.Value));
    }

    [Fact]
    public void Tap_ThatBeginsInSixEightAndEndsInFourFour_NamesTheBeatOfTheFirstBar()
    {
        var tap = new RollTapTempo();
        tap.Tap(0, bar: 0, beatTicks: 1440);

        double? tempo = tap.Tap(1000, bar: 1, beatTicks: 960);

        Assert.Equal("Tap tempo: 60 dotted quarters a minute (90 BPM). Stop tapping to set it.", tap.NoticeOf(tempo!.Value));
    }
    // ----- SS-QB11-C13-C01: a copy of the score is pasted where the roll's menu was opened -----

    [Fact]
    public void MoveCursorToTick_PutsTheCursorOnTheBeatAtTheClickedPlace()
    {
        var (screen, _) = Open(TwoNoteBars);
        var time = RollTimeMap.From(screen.Score);

        RollPlayLine.MoveCursorToTick(screen, time, track: 0, tick: (2 * Bar) + 960, staff: 0);

        Assert.Equal(new BeatPosition(0, 0, 2, 0, 1), screen.Cursor.Position);
    }

    [Fact]
    public void MoveCursorToTick_CountsTheBeatsOfTheActiveVoice()
    {
        var (screen, _) = Open("\\title \"T\" . :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | \\voice :2 3.5 3.5 | 3.5 3.5 |");
        screen.Cursor.SetVoice(2);

        RollPlayLine.MoveCursorToTick(screen, RollTimeMap.From(screen.Score), track: 0, tick: Bar + (3 * 960), staff: 0);

        Assert.Equal(new BeatPosition(0, 0, 1, 1, 1), screen.Cursor.Position);
    }

    [Fact]
    public void TheRollsPaste_MovesTheCursorBeforeTheScorePasteRuns()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs"), "private void PasteScoreCopy(");

        int move = method.IndexOf("RollPlayLine.MoveCursorToTick(", StringComparison.Ordinal);
        Assert.True(move >= 0 && move < method.IndexOf("host.RunEditorAction(EditorAction.Paste);", StringComparison.Ordinal));
        Assert.Contains("PasteScoreCopy(atTick);", AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs"));
    }

    // ----- SS-QB16-C13-C03: the roll's tools hand their sentence back -----

    [Fact]
    public void DoneSaying_IsASuccessThatCarriesItsSentence()
    {
        var result = EditResult.DoneSaying("Keyboard piano is off.");

        Assert.Equal((true, "Keyboard piano is off.", 0), (result.Success, result.Message, result.ChangedBars.Count));
    }

    [Theory]
    [InlineData("PianoRollViewModel.Play.cs", "EditResult IRollViewHost.TapTempo()", "DoneSaying(KeySentences.TapTempoHint)")]
    [InlineData("PianoRollViewModel.Play.cs", "EditResult IRollViewHost.TapTempo()", "DoneSaying(tapTempo.NoticeOf(tempo))")]
    [InlineData("PianoRollViewModel.Input.cs", "EditResult IRollViewHost.ToggleComputerKeyboard()", "DoneSaying(isKeyboardPiano ?")]
    [InlineData("PianoRollViewModel.Input.cs", "EditResult IRollViewHost.ToggleKeyboardEntry()", "DoneSaying(EntersKeyboardNotes")]
    [InlineData("PianoRollViewModel.Input.cs", "EditResult IRollViewHost.SetKeyboardVelocity(", "DoneSaying($\"Computer keyboard velocity:")]
    [InlineData("PianoRollViewModel.Guitar.cs", "EditResult IRollViewHost.SetTimeSelectionEnd(", "DoneSaying($\"Time selection:")]
    public void TheToolsOfTheRoll_HandTheirSentenceBack(string file, string method, string handedBack)
    {
        string body = AppSource.Method(AppSource.File("ViewModels", file), method);

        Assert.Contains(handedBack, body, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowNotice", body, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTapButtonAndTheMenuLines_ShowTheSentenceTheyGet()
    {
        Assert.Contains("RunKeyTool(((IRollViewHost)this).TapTempo)", AppSource.File("ViewModels", "PianoRollViewModel.Play.cs"), StringComparison.Ordinal);
        string runner = AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.KeysAndScales.cs"), "private void RunKeyTool(");
        Assert.Contains("host.ShowNotice(result.Message);", runner, StringComparison.Ordinal);
    }
}

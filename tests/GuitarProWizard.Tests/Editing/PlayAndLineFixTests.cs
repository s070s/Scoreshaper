using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Playing, the lines above the music and the Editor's small refusals: the sound made ahead and a drawing, spoiled backups, following, the lines a
/// restart keeps, the save notice, another track, played keys, a lost sound output and Save a copy onto the song's own file.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class PlayAndLineFixTests
{
    private const string FourBars = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";
    private const string TwoTracks = "\\tempo 120 . \\track \"A\" :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | \\track \"B\" :4 3.5 3.5 3.5 3.5 | 4.5 4.5 4.5 4.5 |";
    private const string NoOutput = "Windows has no MIDI sound output now.";
    private const int SoundIsMadeByNowMilliseconds = 1000;

    private static EditorScreen OpenScreen(string alphaTex)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    // ----- The sound made ahead -----

    [Fact]
    public void ADrawingAfterTheSoundWasMadeAhead_KeepsTheSound()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        var history = new EditHistory(score);
        var playback = new EditorPlayback(score, history.ReadGate);
        playback.PrepareInBackground();
        Thread.Sleep(SoundIsMadeByNowMilliseconds);

        history.ReadGate.MarkTouched();

        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        // One touch of the preparation and one of the drawing: a second reading would have added a third.
        Assert.Equal(2, history.ReadGate.Touches);
    }

    [Fact]
    public async Task ADrawingWhileTheSoundIsRead_MakesTheSoundAgain()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        var history = new EditHistory(score);
        var playback = new EditorPlayback(score, history.ReadGate);
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = Task.Run(() => history.ReadGate.Read(() =>
        {
            holding.Set();
            release.Wait();
            return 0;
        }));
        holding.Wait();
        playback.PrepareInBackground();

        history.ReadGate.MarkTouched();
        release.Set();
        await holder;

        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        Assert.Equal(3, history.ReadGate.Touches);
    }

    // ----- Backup copies -----

    [Fact]
    public void CopiesSpoiledByDrawingsOnly_NeverLeadToTheWindowThread()
    {
        var spoiled = new SpoiledBackups();

        for (int copy = 1; copy <= SpoiledBackups.MostSpoiledInARow; copy++)
        {
            spoiled.Spoiled(byEdit: false);
        }

        Assert.False(spoiled.IsNextMadeOnWindowThread);
    }

    [Fact]
    public void ADrawingBetweenEdits_NeitherCountsNorStartsTheCountAgain()
    {
        var spoiled = new SpoiledBackups();

        spoiled.Spoiled(byEdit: true);
        spoiled.Spoiled(byEdit: true);
        spoiled.Spoiled(byEdit: false);
        Assert.False(spoiled.IsNextMadeOnWindowThread);
        spoiled.Spoiled(byEdit: true);

        Assert.True(spoiled.IsNextMadeOnWindowThread);
    }

    [Fact]
    public void TheApp_AsksWhetherAnEditSpoiledTheCopy()
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.Backups.cs");

        Assert.Contains("start.Edits != gate.MarkNow().Edits", source);
        Assert.Contains("byEdit ? SpoiledBackupRetry : DrawnOverBackupRetry", source);
    }

    // ----- Follow -----

    [Fact]
    public void ShowingTheCursorAgainWhileNothingPlays_BringsItsBarBackAndLeavesItThere()
    {
        using var screen = OpenScreen(string.Join(" | ", Enumerable.Repeat(":4 1.6 1.6 1.6 1.6", 60)) + " |");
        screen.Cursor.GoToBar(2);
        screen.ShowBar(39);
        screen.Draw().Dispose();

        Assert.True(screen.ShowCursor());

        Assert.InRange(screen.FirstBar, 0, 2);
        Assert.Equal(2, screen.Cursor.Bar);
    }

    [Fact]
    public void TheApp_FollowShowsTheCursorWhileNothingPlays()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void FollowPlay()");

        Assert.Contains("transport?.IsPlaying == false", method);
        Assert.Contains("ShowCursorMove();", method);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlayThatGoesOnAfterAnEdit_StaysWhereThePersonScrolled_AndANewPlayFollowsAgain(bool playsStretch)
    {
        using var screen = OpenScreen(FourBars);
        using var transport = new EditorTransport(screen);
        var stretch = new RollTimeRange(0, 2 * 3840);
        (PlayStart? Start, string Problem) Begin(bool continues) => playsStretch
            ? transport.BeginTicks(stretch, loops: false, fromRangeStart: true, continues: continues)
            : transport.Begin(continues: continues);
        Begin(continues: false);
        transport.UserScrolled();
        Assert.True(screen.Apply(new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, null)])).Success);

        Begin(continues: true);
        Assert.True(transport.IsFollowPaused);

        Begin(continues: false);
        Assert.False(transport.IsFollowPaused);
    }

    [Fact]
    public void TheApp_ARestartForAChangedSettingGoesOn_AndOneForAMoveDoesNot()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void PlayAgain(bool hasMoved)");

        Assert.Contains("continues: !hasMoved", method);
        Assert.Contains("keepsMessage: !hasMoved", method);
    }

    // ----- The message line -----

    [Theory]
    [InlineData("", true, false)]
    [InlineData("", false, true)]
    [InlineData("This place cannot be played.", true, true)]
    [InlineData("This place cannot be played.", false, true)]
    public void AStartOfTheMusic_WritesTheLineForAProblem_AndKeepsAnotherActionsSentence(string problem, bool keepsMessage, bool writes)
    {
        Assert.Equal(writes, StatusLines.PlayWrites(problem, keepsMessage));
    }

    [Theory]
    [InlineData("Audio file not found.", "", "Audio file not found.")]
    [InlineData("Audio file not found.", "A copy is damaged.", "Audio file not found. A copy is damaged.")]
    [InlineData("", "A copy is damaged.", "A copy is damaged.")]
    [InlineData("A copy is damaged.", "A copy is damaged.", "A copy is damaged.")]
    public void TheNoticeAboutUnreadableCopies_StandsBehindTheSentenceThatIsThere(string standing, string notice, string line)
    {
        Assert.Equal(line, StatusLines.WithNotice(standing, notice));
    }

    [Fact]
    public void TheApp_KeepsTheSentenceAfterAnEditAndAfterARestoredSong()
    {
        Assert.Contains("continues: true, keepsMessage: true", AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs"));
        Assert.Contains("StatusLines.PlayWrites(problem, keepsMessage)", AppSource.File("ViewModels", "EditorViewModel.cs"));
        // The notice about copies that cannot be read is a window of its own, so no later line can take its place.
        Assert.Contains("ShowUnreadableCopies(unreadableNames", AppSource.File("ViewModels", "EditorViewModel.Backups.cs"));
    }

    // ----- The save notice at the first change -----

    [Theory]
    [InlineData("Saved Song.gp.", "Saved Song.gp.", true, "")]
    [InlineData("Saved Song.gp. Text on empty beats is left out in bars 3 and 9.", "Saved Song.gp.", false, "Text on empty beats is left out in bars 3 and 9.")]
    [InlineData("The text tab was read with these limits.", "", false, "The text tab was read with these limits.")]
    [InlineData("Exported. Some notes are left out.", "", false, "Exported. Some notes are left out.")]
    public void TheFirstChange_TakesOffWhatIsNoLongerTrue_AndLeavesAWarning(string notice, string savedSentence, bool isPassing, string left)
    {
        Assert.Equal(left, StatusLines.SaveNoticeAfterChange(notice, savedSentence, isPassing));
    }

    [Fact]
    public void TheApp_KeepsTheWarningOfASave_AndAnyNewNoticeClearsIt()
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("StatusLines.SaveNoticeAfterChange(SaveNoticeText, savedSentence, isPassing)", source);
        Assert.Contains("savedSentence = saved.Line;", source);
        Assert.Contains("savedSentence = \"\";", AppSource.Method(source, "private void ShowSaveNotice("));
    }

    // ----- Another track while the song plays -----

    [Theory]
    [InlineData(EditorAction.PreviousTrack)]
    [InlineData(EditorAction.NextTrack)]
    public void AnotherTrack_StartsTheMusicAgainOnlyDuringATake(EditorAction action)
    {
        Assert.False(EditorTransport.RestartsPlay(action));
        Assert.True(EditorTransport.RestartsPlay(action, isTakeRunning: true));
    }

    [Fact]
    public void AfterAnotherTrackIsChosen_TheCursorGoesOnAtThePlaceThatSounds()
    {
        using var screen = OpenScreen(TwoTracks);
        using var transport = new EditorTransport(screen);
        transport.Begin();

        screen.ActiveTrack = 1;
        transport.Tick(2000 + 1000 + 10);

        Assert.Equal((1, 1, 2), (screen.Cursor.Track, screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void TheApp_ChoosingATrackStartsTheMusicAgainOnlyDuringATake()
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("if (IsTakeRunning)", AppSource.Method(source, "private void GoToTrack("));
        Assert.Contains("RestartsPlay(key.Action, IsTakeRunning)", source);
    }

    // ----- A take that is written while the music plays -----

    [Fact]
    public void TheApp_ATakeWrittenWhileTheSongPlays_StartsTheMusicAgain()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs"), "public bool ApplyRollTake(");

        Assert.Contains("bool wasPlaying = transport?.IsPlaying == true;", method);
        Assert.Contains("PlayAgainIfWasPlaying(wasPlaying);", method);
    }

    // ----- The box of the only shown track -----

    [Fact]
    public void TheBoxOfTheOnlyShownTrack_SaysWhyItStaysTicked()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void OnTrackShownChanged(");

        Assert.Equal("At least one track stays on screen.", StatusLines.LastTrackStays);
        Assert.Contains("changed.IsShown = true;\n            ShowMessage(StatusLines.LastTrackStays);", method);
        Assert.Contains("ToolTip=\"Show or hide this track. At least one track always stays shown.\"", AppSource.File("EditorView.xaml"));
        Assert.Contains("at least one track always stays shown", Guide());
    }

    // ----- Played keys -----

    [Theory]
    [InlineData(false, "", "notes of the chosen length")]
    [InlineData(false, "No MIDI keyboard is connected.", "notes of the chosen length")]
    [InlineData(true, "", "notes of the grid step")]
    [InlineData(true, "No MIDI keyboard is connected.", "notes of the grid step")]
    public void SwitchingPlayedKeysOn_NamesTheLengthOfTheView_AndWhatPlayingAlongDoes(bool isRollShown, string whyNoKeyboard, string length)
    {
        string sentence = KeySentences.MidiEntryOnFor(isRollShown, whyNoKeyboard);

        Assert.Contains(length, sentence);
        Assert.Contains(KeySentences.PlayAlongHint, sentence);
        Assert.EndsWith(whyNoKeyboard.Length == 0 ? "only play along." : whyNoKeyboard, sentence);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void AChordThatStoppedTheMusic_SaysSo(bool wasPlaying, bool wasEntered, bool says)
    {
        Assert.Equal(says ? KeySentences.PlayedKeysStoppedSentence : "", KeySentences.AfterPlayedChord(wasPlaying, wasEntered));
    }

    [Fact]
    public void TheAppAndTheGuide_NameTheSwitchForPlayingAlong()
    {
        string score = AppSource.File("ViewModels", "EditorViewModel.MidiKeyboard.cs");

        Assert.Contains("KeySentences.MidiEntryOnFor(ShowsRoll, MidiInputHub.WhyNoKeyboard())", score);
        Assert.Contains("KeySentences.AfterPlayedChord(", score);
        Assert.Contains("KeySentences.MidiEntryOnFor(isRollShown: true", AppSource.File("ViewModels", "PianoRollViewModel.Input.cs"));
        Assert.Equal(3, Guide().Split("switch it off to only play along").Length - 1);
    }

    private static string Guide() => File.ReadAllText(RepositoryFile.Path("docs", "manual", "guide.md")).ReplaceLineEndings("\n");

    // ----- The sound output goes away during a recording -----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATakeThatLosesTheSoundOutput_SaysWhy(bool isKeyPlayed)
    {
        var session = new RollRecordingSession();
        session.Start(RollTempoMap.Steady(120), 0, 0, 0, 1000, 100, new RollRecordingTarget(0, 0, 0, 240, false), 0, RollTidying.Light);
        if (isKeyPlayed)
        {
            session.Feed(MidiInputEvent.NoteOn(52, 90, 1500));
            session.Feed(MidiInputEvent.NoteOff(52, 2000));
        }

        var result = session.Stop(3000, TakeRules.ReasonOfSoundEnd(NoOutput));

        Assert.StartsWith($"{NoOutput} Recording stopped.", result.Message);
        Assert.Equal(isKeyPlayed ? 1 : 0, result.NoteCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData(PlaybackEngine.AsleepSentence)]
    public void ANormalEndOfTheSound_GivesTheTakeNoReason(string problem)
    {
        Assert.Equal("", TakeRules.ReasonOfSoundEnd(problem));
    }

    [Fact]
    public void TheApp_HandsTheProblemOfTheSoundToTheTakeThatEnds()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void OnSoundFinished(");

        Assert.Contains("PianoRoll.PlaybackStopped(takeReason);", method);
        Assert.Contains("ScorePlaybackStopped(takeReason);", method);
    }

    // ----- Save a copy onto the song's own file -----

    [Theory]
    [InlineData(@"C:\Music\Songs\Song.gp", @"C:\Music\Songs\Song.gp", true)]
    [InlineData(@"C:\MUSIC\Songs\song.GP", @"C:\Music\Songs\Song.gp", true)]
    [InlineData(@"C:\Music\\Songs\Song.gp", @"C:\Music\Songs\Song.gp", true)]
    [InlineData(@"C:\Music\Songs\Song copy.gp", @"C:\Music\Songs\Song.gp", false)]
    [InlineData(@"C:\Music\Made\Song.gp", @"C:\Music\Songs\Song.gp", false)]
    [InlineData(@"C:\Music\Songs\Song.gp", "", false)]
    public void OnlyTheSongsOwnFile_IsItsOwnFile(string path, string openSongPath, bool isOwnFile)
    {
        Assert.Equal(isOwnFile, EditorSaving.IsOwnFile(path, openSongPath));
    }

    [Fact]
    public void TheApp_SaveACopyOntoTheOwnFileIsASave()
    {
        string method = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private bool Write(");

        Assert.Contains("isCopy = isCopy && !EditorSaving.IsOwnFile(path, openSong!.FilePath);", method);
    }
}

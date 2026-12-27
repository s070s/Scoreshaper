using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class EditorPlaybackTests
{
    private const double OneMillisecond = 1;

    // Every bar holds four quarter notes, each bar on its own fret, so every beat is one note in the MIDI.
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 200 3.6 3.6 3.6 3.6 |";
    private const string Repeats = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 3 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";
    private const string Endings = "\\tempo 90 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\ae 1 \\rc 2 3.6 3.6 3.6 3.6 | \\ae 2 4.6 4.6 4.6 4.6 | 5.6 5.6 5.6 5.6 |";

    // The note starts of the sound in milliseconds, timed with DryWetMIDI's own tempo map (not ScoreShaper's clock).
    private static List<double> Prepared(EditorPlayback playback, out SoundTimeline sound)
    {
        Assert.True(playback.TryPrepare(out var made, out string problem), problem);
        sound = made!;
        return sound.Events.Where(message => message.IsNoteOn).Select(message => message.Milliseconds).ToList();
    }

    [Theory]
    [InlineData(Tempos, 12)]
    [InlineData(Repeats, 32)]
    [InlineData(Endings, 24)]
    public void CursorTimeMatchesMidiTimeWithinOneMillisecond(string alphaTex, int playedBeats)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var playback = new EditorPlayback(score);
        var midiStarts = Prepared(playback, out _);

        var cursorStarts = score.Tracks[0].Staves[0].Bars
            .SelectMany((bar, barIndex) => Enumerable.Range(0, bar.Voices[0].Beats.Count).Select(beat => new PlayPosition(barIndex, beat)))
            .SelectMany(position => playback.StartsInMilliseconds(0, position))
            .OrderBy(start => start)
            .ToList();

        Assert.Equal(playedBeats, midiStarts.Count);
        Assert.Equal(midiStarts.Count, cursorStarts.Count);
        for (int index = 0; index < midiStarts.Count; index++)
        {
            Assert.InRange(Math.Abs(midiStarts[index] - cursorStarts[index]), 0, OneMillisecond);
        }
    }

    [Theory]
    [InlineData(Tempos)]
    [InlineData(Repeats)]
    [InlineData(Endings)]
    public void PositionAtFindsTheBeatOfEveryStart(string alphaTex)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var playback = new EditorPlayback(score);
        Prepared(playback, out _);

        for (int bar = 0; bar < score.MasterBars.Count; bar++)
        {
            for (int beat = 0; beat < 4; beat++)
            {
                var position = new PlayPosition(bar, beat);
                foreach (double start in playback.StartsInMilliseconds(0, position))
                {
                    Assert.Equal(position, playback.PositionAt(0, start + OneMillisecond));
                }
            }
        }
    }

    [Fact]
    public void RepeatedBarHasOneStartPerTimePlayedAndTheFirstStartComesFirst()
    {
        var playback = new EditorPlayback(TestSongs.FromAlphaTex(Repeats));
        Prepared(playback, out _);

        var starts = playback.StartsInMilliseconds(0, new PlayPosition(1, 0));
        Assert.Equal(3, starts.Count);
        Assert.Equal(starts.OrderBy(start => start), starts);
        Assert.Single(playback.StartsInMilliseconds(0, new PlayPosition(3, 0)));
    }

    [Fact]
    public void UnknownPositionHasNoTimeAndNoTimeBeforeStartOrAfterEnd()
    {
        var playback = new EditorPlayback(TestSongs.FromAlphaTex(Tempos));
        Prepared(playback, out _);

        Assert.Empty(playback.StartsInMilliseconds(0, new PlayPosition(9, 0)));
        Assert.Empty(playback.StartsInMilliseconds(5, new PlayPosition(0, 0)));
        Assert.Null(playback.PositionAt(0, -1));
        Assert.Null(playback.PositionAt(0, 1_000_000));
    }

    [Fact]
    public void MidiIsMadeAgainOnlyAfterAChange()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out var first, out _));
        Assert.True(playback.TryPrepare(out var second, out _));
        Assert.Same(first, second);

        playback.MarkChanged();
        Assert.True(playback.TryPrepare(out var third, out _));
        Assert.NotSame(first, third);
    }

    [Fact]
    public void PreparedInTheBackground_IsTheSameSoundAsPreparedAtOnce()
    {
        var atOnce = new EditorPlayback(TestSongs.FromAlphaTex(Tempos));
        var inBackground = new EditorPlayback(TestSongs.FromAlphaTex(Tempos));

        Assert.True(atOnce.TryPrepare(out var expected, out _));
        inBackground.PrepareInBackground();
        Assert.True(inBackground.TryPrepare(out var made, out string problem), problem);
        Assert.True(inBackground.TryPrepare(out var again, out _));

        Assert.Equal(expected!.Events, made!.Events);
        Assert.Same(made, again);
        Assert.Equal(atOnce.StartsInMilliseconds(0, new PlayPosition(1, 2)), inBackground.StartsInMilliseconds(0, new PlayPosition(1, 2)));
    }

    [Fact]
    public void PreparedInTheBackgroundWithTheMetronome_HasTheSoundWithClicksReady_TheSameAsMadeOnDemand()
    {
        var inBackground = new EditorPlayback(TestSongs.FromAlphaTex(Tempos));
        var onDemand = new EditorPlayback(TestSongs.FromAlphaTex(Tempos));
        const int volume = 60;

        inBackground.PrepareInBackground(volume);
        Assert.True(inBackground.TryPrepare(out _, out string problem), problem);
        var ready = inBackground.WithClicks(volume);
        Assert.True(onDemand.TryPrepare(out _, out _));

        Assert.Same(ready, inBackground.WithClicks(volume));
        Assert.Equal(onDemand.WithClicks(volume).Events, ready.Events);
        Assert.Contains(ready.Events, message => message.Chunk == ClickTrack.ClickChunk);
    }

    [Fact]
    public void APreparationStartedBeforeAnEdit_IsNotUsedAfterIt()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var playback = new EditorPlayback(score);
        playback.PrepareInBackground();

        var firstNote = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        int keyBefore = (int)firstNote.RealValue;
        firstNote.Fret += 2;
        playback.MarkChanged();

        Assert.True(playback.TryPrepare(out var sound, out string problem), problem);
        var firstKey = sound!.Events.First(message => message.IsNoteOn).Data1;
        Assert.Equal(keyBefore + 2, firstKey);
    }

    [Fact]
    public async Task AnEditWaitsForTheGateOfAReadingThatIsGoingOn()
    {
        var gate = new SongReadGate();
        var reading = new ManualResetEventSlim();
        bool editRanDuringReading = false;
        bool isReading = true;
        var reader = Task.Run(() => gate.Read(() =>
        {
            reading.Set();
            Thread.Sleep(300);
            isReading = false;
            return 0;
        }));
        reading.Wait();

        gate.Edit(() => editRanDuringReading = isReading);
        await reader;

        Assert.False(editRanDuringReading);
    }

    [Fact]
    public async Task AReadingWithoutHolding_KeepsNoEditWaiting_AndIsThrownAwayWhenAnEditRanBesideIt()
    {
        var gate = new SongReadGate();
        using var reading = new ManualResetEventSlim();
        using var editDone = new ManualResetEventSlim();
        bool editRanDuringReading = false;
        bool isReading = true;
        var reader = Task.Run(() => gate.ReadWithoutHolding(() =>
        {
            reading.Set();
            editDone.Wait();
            isReading = false;
            return "read";
        }));
        reading.Wait();

        // The reading waits for the edit: an edit that waited for the reading would give up after its longest wait and count as a touch.
        gate.Edit(() => editRanDuringReading = isReading);
        editDone.Set();

        Assert.True(editRanDuringReading);
        Assert.Null(await reader);
        Assert.Equal(0, gate.Touches);
    }

    [Fact]
    public void PreparingTheSound_MarksTheSongTouched_BecauseItsTidyingCanChangeTheSongWithoutAnEdit()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var history = new EditHistory(score);
        var playback = new EditorPlayback(score, history.ReadGate);

        playback.PrepareInBackground();

        Assert.Equal(1, history.ReadGate.Touches);
    }

    [Fact]
    public void AReadingWithoutHolding_GivesItsResultForAnUnchangedSong_AndNoneAfterAMarkTouched()
    {
        var gate = new SongReadGate();

        Assert.Equal("read", gate.ReadWithoutHolding(() => "read"));
        Assert.Null(gate.ReadWithoutHolding(() =>
        {
            gate.MarkTouched();
            return "read";
        }));
    }

    [Fact]
    public async Task AReadingWithoutHolding_FromAMarkTakenBeforeItsThreadStarted_IsThrownAwayAfterAChangeInBetween()
    {
        var gate = new SongReadGate();
        var markBeforeChange = gate.MarkNow();
        gate.MarkTouched();
        var markAfterChange = gate.MarkNow();

        Assert.Null(await Task.Run(() => gate.ReadWithoutHolding(markBeforeChange, () => "read")));
        Assert.Equal("read", await Task.Run(() => gate.ReadWithoutHolding(markAfterChange, () => "read")));
    }

    [Fact]
    public void AReadingWithoutHolding_ThatFailsOnAnUnchangedSong_ThrowsItsOwnError_AndOneSpoiledByAnEditGivesNull()
    {
        var gate = new SongReadGate();

        Assert.Throws<InvalidOperationException>(() => gate.ReadWithoutHolding<string>(() => throw new InvalidOperationException("its own")));
        Assert.Null(gate.ReadWithoutHolding<string>(() =>
        {
            gate.Edit(() => { });
            throw new InvalidOperationException("half old, half new");
        }));
    }

    [Fact]
    public async Task AnEditThatRanBesideAStuckReading_CountsAsATouch_AndTheSoundIsMadeAgain()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var history = new EditHistory(score);
        var playback = new EditorPlayback(score, history.ReadGate);
        var firstNote = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        int keyBefore = (int)firstNote.RealValue;
        using var holding = new ManualResetEventSlim();
        var stuckReader = Task.Run(() => history.ReadGate.Read(() =>
        {
            holding.Set();
            Thread.Sleep(SongReadGate.LongestEditWaitMilliseconds + 500);
            return 0;
        }));
        holding.Wait();
        playback.PrepareInBackground();
        int touchesBeforeEdit = history.ReadGate.Touches;

        // The command waits for the gate for its longest time, then changes the song beside the reading.
        Assert.True(history.Do(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 0), (int)firstNote.String, (int)firstNote.Fret + 3)).Success);
        await stuckReader;

        Assert.Equal(touchesBeforeEdit + 1, history.ReadGate.Touches);
        Assert.True(playback.TryPrepare(out var sound, out string problem), problem);
        Assert.Equal(keyBefore + 3, sound!.Events.First(message => message.IsNoteOn).Data1);
    }

    [Fact]
    public void AnEditWithNoReadingGoingOn_IsNoTouch_AndMarkTouchedCountsWithoutWaiting()
    {
        var gate = new SongReadGate();

        gate.Edit(() => { });

        Assert.Equal(0, gate.Touches);
        gate.MarkTouched();
        Assert.Equal(1, gate.Touches);
    }

    [Fact]
    public void ASoundPreparedInTheBackgroundWhileEditsAreMade_IsTheSoundOfTheSongAfterTheLastEdit()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var history = new EditHistory(score);
        var playback = new EditorPlayback(score, history.ReadGate);
        var firstNote = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        int keyBefore = (int)firstNote.RealValue;

        playback.PrepareInBackground();
        Assert.True(history.Do(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 0), (int)firstNote.String, (int)firstNote.Fret + 3)).Success);
        playback.MarkChanged();

        Assert.True(playback.TryPrepare(out var sound, out string problem), problem);
        Assert.Equal(keyBefore + 3, sound!.Events.First(message => message.IsNoteOn).Data1);
    }

    [Fact]
    public void PreviewHoldsExactlyThePitchesOfTheBeatOnTheTracksInstrument()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 \\track \"G\" \\instrument 29 . :4 (0.6 2.5) 3.4 r 5.3 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;

        byte[]? chord = EditorPlayback.PreviewMidi(beats[0]);
        byte[]? single = EditorPlayback.PreviewMidi(beats[1]);

        Assert.Null(EditorPlayback.PreviewMidi(beats[2]));
        Assert.Equal(beats[0].Notes.Select(note => (int)note.RealValue).Order(), PreviewKeys(chord!).Order());
        Assert.Equal([(int)beats[1].Notes[0].RealValue], PreviewKeys(single!));
        using var stream = new MemoryStream(single!);
        Assert.Equal(29, MidiFile.Read(stream).GetTrackChunks().Single().Events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
    }

    [Fact]
    public void PreviewPitchEqualsThePitchTheMidiOfTheSongPlays()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var playback = new EditorPlayback(score);
        Prepared(playback, out var sound);
        var playedKeys = sound.Events.Where(message => message.IsNoteOn).Select(message => (int)message.Data1).Take(4).ToList();

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(playedKeys, beats.SelectMany(beat => PreviewKeys(EditorPlayback.PreviewMidi(beat)!)).ToList());
    }

    [Fact]
    public void PreviewPitches_PlayAllPitchesTogetherOnTheTracksChannel()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var track = score.Tracks[0];

        byte[]? chord = EditorPlayback.PreviewPitchesMidi(track, [64, 60, 67, 60]);

        Assert.Equal([60, 64, 67], PreviewKeys(chord!).Order());
        using var stream = new MemoryStream(chord!);
        var notes = MidiFile.Read(stream).GetNotes().ToList();
        Assert.All(notes, note => Assert.Equal((int)track.PlaybackInfo.PrimaryChannel, (int)note.Channel));
        Assert.All(notes, note => Assert.Equal(0, note.Time));
    }

    [Fact]
    public void PreviewPitches_OnDrumsUseChannelTenAndTheGivenLoudness()
    {
        var score = TestSongs.FromAlphaTex(Tempos);

        score.Tracks[0].PlaybackInfo.Volume = 16;

        byte[]? hit = EditorPlayback.PreviewPitchesMidi(score.Tracks[0], [38], isDrums: true, velocity: 111);

        using var stream = new MemoryStream(hit!);
        var note = MidiFile.Read(stream).GetNotes().Single();
        Assert.Equal(38, (int)note.NoteNumber);
        Assert.Equal(9, (int)note.Channel);
        Assert.Equal(111, (int)note.Velocity);
    }

    /// <summary>The controllers a preview sets before its first note, as (number, value).</summary>
    private static List<(int Number, int Value)> LevelsBeforeTheNotes(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream).GetTrackChunks().Single().Events
            .TakeWhile(midiEvent => midiEvent is not NoteOnEvent)
            .OfType<ControlChangeEvent>()
            .Select(change => ((int)change.ControlNumber, (int)change.ControlValue))
            .ToList();
    }

    [Theory]
    [InlineData(2, 0, 16, 0)]
    [InlineData(13, 16, 104, 127)]
    [InlineData(0, 8, 100, 64)]
    public void EveryPreview_SetsTheVolumeAndPanOfItsTrackBeforeTheNotes(int volume, int balance, int sentVolume, int sentPan)
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var track = score.Tracks[0];
        track.PlaybackInfo.Volume = volume;
        track.PlaybackInfo.Balance = balance;
        var expected = new List<(int Number, int Value)> { (7, sentVolume), (10, sentPan) };

        Assert.Equal(expected, LevelsBeforeTheNotes(EditorPlayback.PreviewMidi(track.Staves[0].Bars[0].Voices[0].Beats[0])!));
        Assert.Equal(expected, LevelsBeforeTheNotes(EditorPlayback.PreviewPitchesMidi(track, [60])!));
        Assert.Equal(expected, LevelsBeforeTheNotes(EditorPlayback.PreviewRunMidi(track, [60, 62], 480, 480, TrackLevels.Of(track))!));
    }

    [Theory]
    [InlineData(8, 50)]
    [InlineData(0, 79)]
    public void ADrumPreview_KeepsTheChannelAtFull_AndPutsTheVolumeIntoTheVelocity(int volume, int velocity)
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        score.Tracks[0].PlaybackInfo.Volume = volume;

        byte[] hit = EditorPlayback.PreviewPitchesMidi(score.Tracks[0], [38], isDrums: true, velocity: 100)!;

        Assert.Contains((7, 127), LevelsBeforeTheNotes(hit));
        using var stream = new MemoryStream(hit);
        Assert.Equal(velocity, (int)MidiFile.Read(stream).GetNotes().Single().Velocity);
    }

    [Fact]
    public void ADrumPad_WritesTheChannelAtFull_AndIsSilentAtVolumeZero()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        score.Tracks[0].PlaybackInfo.Volume = 8;

        Assert.Contains((7, 127), LevelsBeforeTheNotes(EditorPlayback.PadMidi(score.Tracks[0], 38, 100)!));
        score.Tracks[0].PlaybackInfo.Volume = 0;
        Assert.Null(EditorPlayback.PadMidi(score.Tracks[0], 38, 100));
    }

    [Fact]
    public void PreviewPitches_LeaveOutNonMidiKeysAndGiveNullWhenNoneIsLeft()
    {
        var score = TestSongs.FromAlphaTex(Tempos);
        var track = score.Tracks[0];

        Assert.Null(EditorPlayback.PreviewPitchesMidi(track, [-1, 128]));
        Assert.Null(EditorPlayback.PreviewPitchesMidi(track, []));
        Assert.Equal([0, 127], PreviewKeys(EditorPlayback.PreviewPitchesMidi(track, [0, 127, 200])!).Order());
    }

    [Fact]
    public void TheLastTrackOfAFiveTrackOldSong_CanBeHeard()
    {
        var tracks = Enumerable.Range(1, 5).Select(number => new Stage2.OldTrack($"P{number}", (2 * number) - 1, 2 * number, 25, 5)).ToArray();
        var score = Core.Loading.ScoreReader.Load(Stage2.OldGuitarProFile.Make(true, tracks));
        var track = score.Tracks[4];
        var beat = track.Staves[0].Bars[0].Voices[0].Beats[0];
        beat.Notes[0].AddBendPoint(new AlphaTab.Model.BendPoint(0, 0));
        beat.Notes[0].AddBendPoint(new AlphaTab.Model.BendPoint(60, 4));
        score.Finish(Core.Loading.ScoreReader.CreateAlphaTabSettings());

        Assert.NotEmpty(PreviewKeys(EditorPlayback.PreviewMidi(beat)!));
        Assert.Equal([45], PreviewKeys(new TunerState(track).ReferenceMidi(new TunerString("A2", 45))!));
        Assert.Equal([60, 62], PreviewKeys(EditorPlayback.PreviewRunMidi(track, [60, 62], 480, 480, TrackLevels.Of(track))!));
        Assert.NotEmpty(PreviewKeys(BendPreview.Midi(score, beat)!));
    }

    private static List<int> PreviewKeys(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream).GetNotes().Select(note => (int)note.NoteNumber).ToList();
    }

    // ----- The loop ends where the selection or the bars end, rests included -----

    // 120 BPM: a bar is 2000 ms; each bar has one note and three rests.
    private const string NoteThenRests = "\\tempo 120 . :4 1.6 r r r | 2.6 r r r | 3.6 r r r |";
    private const double BarMilliseconds = 2000;

    private static EditorScreen OpenScreen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    [Fact]
    public void LoopOfASelectionEndingInRests_EndsAtTheSelectionsEnd()
    {
        var screen = OpenScreen(NoteThenRests);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        screen.Selection.SelectRange(beats[0], beats[3]);
        using var transport = new EditorTransport(screen) { Loops = true };

        var (start, problem) = transport.Begin(selectionOnly: true);

        Assert.True(start is not null, problem);
        Assert.Equal(BarMilliseconds, start!.Loop!.Value.Start, OneMillisecond);
        Assert.Equal(2 * BarMilliseconds, start.Loop.Value.End, OneMillisecond);
    }

    [Fact]
    public void LoopOfWholeBarsEndingInRests_EndsAtTheLastBarsEnd()
    {
        var screen = OpenScreen(NoteThenRests);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        using var transport = new EditorTransport(screen) { Loops = true };

        var (start, problem) = transport.Begin(selectionOnly: true);

        Assert.True(start is not null, problem);
        Assert.Equal(0, start!.Loop!.Value.Start, OneMillisecond);
        Assert.Equal(2 * BarMilliseconds, start.Loop.Value.End, OneMillisecond);
    }

    [Fact]
    public void LoopOfTheWholeSongEndingInRests_EndsAtTheLastBarsEnd()
    {
        var screen = OpenScreen(NoteThenRests);
        using var transport = new EditorTransport(screen) { Loops = true };

        var (start, problem) = transport.Begin();

        Assert.True(start is not null, problem);
        Assert.Equal(0, start!.Loop!.Value.Start, OneMillisecond);
        Assert.Equal(3 * BarMilliseconds, start.Loop.Value.End, OneMillisecond);
    }


    // Four 4/4 bars at 100 beats a minute: 2400 ms a bar. Bars 1 to 2 repeat three times, so the bars sound in the order 0 1 2 1 2 1 2 3.
    [Theory]
    [InlineData(0, 1, 0, 4800)]
    [InlineData(1, 1, 2400, 4800)]
    [InlineData(1, 2, 2400, 16800)]
    [InlineData(2, 3, 14400, 19200)]
    public void LoopOfBars_PlaysTheRepeatsInsideItAsWritten(int firstBar, int lastBar, double from, double until)
    {
        var score = TestSongs.FromAlphaTex(Repeats);
        var playback = new EditorPlayback(score);
        Prepared(playback, out _);
        var loop = RollLoopRules.Bars(RollTimeMap.From(score), firstBar, lastBar)!;

        var span = playback.RangeOfLoopTicks(loop.Start, loop.End);

        Assert.Equal(from, span!.Value.From, OneMillisecond);
        Assert.Equal(until, span.Value.Until, OneMillisecond);
    }

    // ----- Only the chosen bars play (R2-B10-004) -----

    private const string NeverPlayed = "These bars are not played one after the other because of the endings or jumps. Choose other bars, or switch Play repeats off.";
    private const long WrittenBarTicks = 3840;

    /// <summary>Bars of four quarters at 100 beats a minute, each with the signs written before it.</summary>
    private static EditorScreen Signs(params string[] signsOfBars) =>
        OpenScreen("\\tempo 100 . " + string.Join(" | ", signsOfBars.Select(signs => signs + " :4 1.6 1.6 1.6 1.6")) + " |");

    /// <summary>The numbers of the bars that are played from the start of the play to its end.</summary>
    private static string BarsPlayed(EditorPlayback playback, double from, double until) => string.Join(" ", playback.PlayedBars()
        .Where(bar => bar.StartMilliseconds >= from - OneMillisecond && bar.EndMilliseconds <= until + OneMillisecond)
        .Select(bar => (bar.WrittenStartTick / WrittenBarTicks) + 1));

    private static string Looped(EditorScreen screen, int firstBar, int lastBar)
    {
        var playback = new EditorPlayback(screen.Score);
        Prepared(playback, out _);
        var bars = RollLoopRules.Bars(RollTimeMap.From(screen.Score), firstBar - 1, lastBar - 1)!;
        var span = playback.RangeOfLoopTicks(bars.Start, bars.End)!.Value;
        return BarsPlayed(playback, span.From, span.Until);
    }

    /// <summary>What Export as audio and Play selection play of the selected bars.</summary>
    private static (string Exported, string Selection) ExportedAndPlayed(EditorScreen screen, int firstBar, int lastBar)
    {
        var playback = new EditorPlayback(screen.Score);
        Prepared(playback, out _);
        screen.Selection.SelectBars(screen.Score, 0, 0, firstBar - 1, lastBar - 1);
        using var transport = new EditorTransport(screen);
        var (export, exportProblem) = transport.ExportStart(selectedBarsOnly: true);
        var (selection, selectionProblem) = transport.Begin(selectionOnly: true);
        Assert.True(export is not null, exportProblem);
        Assert.True(selection is not null, selectionProblem);
        return (BarsPlayed(playback, export!.Milliseconds, export.Until!.Value), BarsPlayed(playback, selection!.Milliseconds, selection.Until!.Value));
    }

    [Fact]
    public void ARepeatThatGoesBackPastTheSelection_IsNotPlayed_ByAnyOfTheFour()
    {
        var screen = Signs("\\ro", "\\rc 2", "");

        Assert.Equal("2 3", Looped(screen, 2, 3));
        Assert.Equal(("2 3", "2 3"), ExportedAndPlayed(screen, 2, 3));
        var bars = RollLoopRules.Bars(RollTimeMap.From(screen.Score), 1, 2)!;
        using var transport = new EditorTransport(screen);
        var (start, problem) = transport.BeginTicks(bars, loops: false, fromRangeStart: true, isTimeSelection: true);
        Assert.True(start is not null, problem);
        Assert.Equal((7200, 12000), (Math.Round(start!.Milliseconds), Math.Round(start.Until!.Value)));
    }

    [Theory]
    [InlineData(1, 2, "1 2", "1 2")]
    [InlineData(1, 3, "1 2 1 3", "1 2 1 3")]
    [InlineData(2, 2, "2", "2")]
    [InlineData(2, 3, "2 1 3", "2 1 3")]
    public void WithAFirstAndSecondEnding_TheChosenBarsPlay(int firstBar, int lastBar, string looped, string selection)
    {
        var screen = Signs("\\ro", "\\ae 1 \\rc 2", "\\ae 2", "");

        Assert.Equal(looped, Looped(screen, firstBar, lastBar));
        Assert.Equal((looped, selection), ExportedAndPlayed(screen, firstBar, lastBar));
    }

    [Fact]
    public void AFirstEndingForTwoOfThreeRounds_LoopsBothRounds_AndPlaysOnce()
    {
        var screen = Signs("\\ro", "\\ae (1 2) \\rc 3", "\\ae 3", "");

        Assert.Equal(("1 2 1 2", "1 2"), ExportedAndPlayed(screen, 1, 2));
    }

    [Theory]
    [InlineData(1, 4, 4, "1 2 3 4 1 2")]
    [InlineData(1, 3, 4, "1 2 3")]
    [InlineData(2, 4, 4, "2 3 4")]
    [InlineData(1, 5, 5, "1 2 3 4 1 2")]
    public void ALoopOfTheWholeSong_PlaysItsJumps(int firstBar, int lastBar, int bars, string looped)
    {
        var screen = Signs(Enumerable.Repeat("", bars).ToArray());
        screen.Score.MasterBars[1].AddDirection(Direction.TargetFine);
        screen.Score.MasterBars[3].AddDirection(Direction.JumpDaCapoAlFine);

        Assert.Equal(looped, Looped(screen, firstBar, lastBar));
    }

    [Theory]
    [InlineData(1, 5, "1 2 3 4 5 2 3")]
    [InlineData(2, 5, "2 3 4 5 2 3")]
    public void ALoopThatReachesTheEndOfTheMusic_EndsThere(int firstBar, int lastBar, string looped)
    {
        var screen = Signs("", "", "", "", "");
        screen.Score.MasterBars[1].AddDirection(Direction.TargetSegno);
        screen.Score.MasterBars[2].AddDirection(Direction.TargetFine);
        screen.Score.MasterBars[4].AddDirection(Direction.JumpDalSegnoAlFine);

        Assert.Equal(looped, Looped(screen, firstBar, lastBar));
    }

    [Fact]
    public void ALastBarThatIsAFirstEndingOfALaterRepeat_PlaysUpToTheBarBehindIt()
    {
        var screen = Signs("\\ro", "\\ae 1 \\rc 2", "\\ae 2", "\\ro", "\\ae 1 \\rc 2", "\\ae 2");

        Assert.Equal("2 1 3 4 5", Looped(screen, 2, 5));
        Assert.Equal(("2 1 3 4 5", "2 1 3 4 5"), ExportedAndPlayed(screen, 2, 5));
    }

    [Fact]
    public void ABarThatIsNeverPlayed_IsRefusedWithTheReason()
    {
        var screen = Signs("", "", "", "");
        screen.Score.MasterBars[1].AddDirection(Direction.TargetFine);
        screen.Score.MasterBars[2].AddDirection(Direction.JumpDaCapoAlFine);
        screen.Selection.SelectBars(screen.Score, 0, 0, 3, 3);
        using var transport = new EditorTransport(screen);
        var bars = RollLoopRules.Bars(RollTimeMap.From(screen.Score), 3, 3)!;

        Assert.Equal(NeverPlayed, transport.ExportStart(selectedBarsOnly: true).Problem);
        Assert.Equal(NeverPlayed, transport.Begin(selectionOnly: true).Problem);
        Assert.Equal(NeverPlayed, transport.BeginTicks(bars, loops: true, fromRangeStart: true).Problem);
    }

    [Fact]
    public void LoopOfBars_IsNothingOutsideTheSong_AndBarsCanBeRead()
    {
        var score = TestSongs.FromAlphaTex(Repeats);
        var time = RollTimeMap.From(score);

        Assert.Null(RollLoopRules.Bars(time, 2, 9));
        Assert.Null(RollLoopRules.Bars(time, 3, 1));
        Assert.Equal((1, 2), RollLoopRules.BarsOf(RollLoopRules.Bars(time, 1, 2)!, time));
    }

    [Fact]
    public void LoopOfBars_SetOnTheScreen_PlaysAtTheLoopsStartWithACountIn_AndKeepsItsSongTimeAtAnySpeed()
    {
        var screen = OpenScreen(Repeats);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 2);
        using var transport = new EditorTransport(screen) { Loops = true, HasCountIn = true };
        Assert.True(screen.LoopTheseBars().Success);

        var (start, problem) = transport.BeginTicks(transport.LoopToPlay()!, loops: true, fromRangeStart: true);

        Assert.True(start is not null, problem);
        Assert.Equal(2400, start!.Loop!.Value.Start, OneMillisecond);
        Assert.Equal(16800, start.Loop.Value.End, OneMillisecond);
        Assert.Equal(2400, start.Milliseconds, OneMillisecond);
        Assert.NotNull(start.CountIn);
        Assert.Equal((1, 2), transport.LoopBars());
    }

    [Fact]
    public void LoopTheseBars_WithoutASelectionLoopsTheCursorsBar_AndClearTheLoopRefusesWithoutOne()
    {
        var screen = OpenScreen(Repeats);
        screen.Cursor.GoToBar(3);
        Assert.False(screen.ClearTheLoop().Success);
        int told = 0;
        screen.LoopChanged += () => told++;

        Assert.True(screen.LoopTheseBars().Success);
        Assert.Equal(RollLoopRules.Bars(RollTimeMap.From(screen.Score), 3, 3), screen.Loop);
        Assert.True(screen.ClearTheLoop().Success);

        Assert.Null(screen.Loop);
        Assert.Equal(2, told);
    }

    [Fact]
    public void ALoop_StaysAfterAnEditThatKeepsTheBars_AndFollowsItsMusicWhenBarsAreInsertedWithoutARoll()
    {
        var screen = OpenScreen(Repeats);
        screen.Cursor.GoToBar(1);
        screen.LoopTheseBars();

        screen.Apply(new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, null)]));
        Assert.NotNull(screen.Loop);

        screen.Cursor.GoToBar(0);
        Assert.True(screen.Apply(new InsertBarsCommand(0, 1)).Success);
        Assert.Equal(RollLoopRules.Bars(RollTimeMap.From(screen.Score), 2, 2), screen.Loop);
    }

    [Fact]
    public void ASongChangeWhileLooping_StopsThePlayingAndTellsTheWindow()
    {
        var screen = OpenScreen(Repeats);
        using var transport = new EditorTransport(screen) { Loops = true };
        screen.LoopTheseBars();
        int told = 0;
        transport.SongChanged += () => told++;
        transport.BeginTicks(transport.LoopToPlay()!, loops: true, fromRangeStart: true);
        Assert.True(transport.IsPlaying);

        screen.Apply(new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, null)]));

        Assert.False(transport.IsPlaying);
        Assert.Equal(1, told);
    }

    // The selected beat and the note of the MIDI file whose end it has to reach; the grace note starts where the first note of the pair ends.
    [Theory]
    [InlineData(2, 2)]
    [InlineData(0, 0)]
    public void PlaySelectionInASwungBarWithAGraceNote_EndsWhereTheNoteEndsInTheMidiFile(int beat, int note)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tf t8 :8 1.6 15.6{gr} 2.6 3.6 4.6 5.6 6.6 7.6 8.6 |");
        var file = MidiFile.Read(new MemoryStream(Core.Export.MidiWriter.ToBytes(score)));
        var notes = file.GetNotes().OrderBy(found => found.Time).ToList();
        var end = TimeConverter.ConvertTo<MetricTimeSpan>(notes[note].Time + notes[note].Length, file.GetTempoMap());
        var playback = new EditorPlayback(score);
        Prepared(playback, out _);

        var range = playback.RangeOf([new BeatPosition(0, 0, 0, 0, beat)]);

        Assert.Equal(end.TotalMicroseconds / 1000.0, range!.Value.End, OneMillisecond);
    }

    // In a swung bar the first note of a pair ends later and the second one starts later.
    [Theory]
    [InlineData("\\tf t8 ", 0)]
    [InlineData("\\tf t8 ", 1)]
    [InlineData("", 1)]
    public void PlaySelectionInABarWithoutGraceNotes_StartsAndEndsWhereTheNoteSounds(string feel, int beat)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + feel + ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 |");
        var file = MidiFile.Read(new MemoryStream(Core.Export.MidiWriter.ToBytes(score)));
        var note = file.GetNotes().OrderBy(found => found.Time).ElementAt(beat);
        var start = TimeConverter.ConvertTo<MetricTimeSpan>(note.Time, file.GetTempoMap());
        var end = TimeConverter.ConvertTo<MetricTimeSpan>(note.Time + note.Length, file.GetTempoMap());
        var playback = new EditorPlayback(score);
        Prepared(playback, out _);

        var range = playback.RangeOf([new BeatPosition(0, 0, 0, 0, beat)]);

        Assert.Equal(start.TotalMicroseconds / 1000.0, range!.Value.Start, OneMillisecond);
        Assert.Equal(end.TotalMicroseconds / 1000.0, range.Value.End, OneMillisecond);
    }

    [Fact]
    public void APlay_KnowsTheEndOfItsLastBar_AndTheCounterStaysThereAfterIt()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\tempo 120 . :4 1.6 r r r | r r r r |"), "", SongPlace.New, [], []));
        using var transport = new EditorTransport(screen);

        var (start, problem) = transport.Begin();

        Assert.True(start is not null, problem);
        Assert.Equal(4000, start!.EndOfMusic, 1.0);
        Assert.StartsWith("Bar 2 beat 4", transport.CounterAt(4000, 100).Text);
    }
    [Fact]
    public void LoopTheseBarsAndClearTheLoop_SetTheSwitchLoopWithTheLoop()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(":4 3.5 r r r | 3.5 r r r |"), "", SongPlace.New, [], []));
        bool isLooping = false;
        var told = new List<bool>();
        screen.SwitchLoop = isOn =>
        {
            bool moved = isLooping != isOn;
            isLooping = isOn;
            return moved;
        };
        screen.LoopChanged += () => told.Add(isLooping);

        Assert.True(screen.LoopTheseBars().Success);
        Assert.True(isLooping);
        isLooping = false;
        Assert.True(screen.LoopTheseBars().Success);
        Assert.True(isLooping);
        Assert.True(screen.ClearTheLoop().Success);

        Assert.False(isLooping);
        Assert.Equal([true, true, false], told);
    }

    [Fact]
    public void TheApp_SwitchesLoopForTheScoreAndTheRollAlike()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");
        string roll = AppSource.File("ViewModels", "PianoRollViewModel.Play.cs");

        Assert.Contains("screen.SwitchLoop = SwitchLoop;", editor, StringComparison.Ordinal);
        Assert.Contains("restarts: !isOn", AppSource.Method(editor, "private bool SwitchLoop("), StringComparison.Ordinal);
        Assert.Contains("screen!.SetLoopAndSwitch(range, isOn: true);", roll, StringComparison.Ordinal);
        Assert.Contains("screen!.SetLoopAndSwitch(null, isOn: false);", roll, StringComparison.Ordinal);
    }

}

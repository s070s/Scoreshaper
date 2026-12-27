using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Midi;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class BarCommandTests
{
    private const string Header = "\\title \"T\" . ";

    // Three tracks, three bars each: bar 0 and 2 of track C are rests.
    private const string ThreeTracks = Header +
        "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | " +
        "\\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | " +
        "\\track \"C\" :4 r r r r | 7.6 7.6 7.6 7.6 | r r r r |";

    private static Score WithDeadSlaps(string song, params int[] beats)
    {
        var score = TestSongs.FromAlphaTex(Header + song);
        foreach (int beat in beats)
        {
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].DeadSlapped = true;
        }

        return score;
    }

    private static int DeadSlapsOf(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Count(beat => beat.DeadSlapped);

    [Fact]
    public void ALongerBar_KeepsItsDeadSlaps()
    {
        var score = WithDeadSlaps(":4 r r r r |", 0, 1, 2, 3);

        var result = new TimeSignatureCommand(0, 5, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, DeadSlapsOf(score));
    }

    [Fact]
    public void AShorterBar_DoesNotCutADeadSlapAtItsEnd()
    {
        var score = WithDeadSlaps(":4 0.6 r r r |", 3);
        var voice = score.Tracks[0].Staves[0].Bars[0].Voices[0];

        TimeSignatureCommand.FitVoice(voice, 3 * BeatChunker.TicksPerWhole / 4, new IdSource(score));

        Assert.Equal(1, DeadSlapsOf(score));
    }

    [Fact]
    public void FixBarLengths_DoesNotTakeADeadSlapForARest()
    {
        var score = WithDeadSlaps("\\ts 3 4 :4 0.6 2.6 3.6 r |", 3);

        new FixBarLengthsCommand(SongCheck.BarLengths(score)).Apply(score);

        Assert.Equal(1, DeadSlapsOf(score));
    }

    private const string TwoEmptyEndBars = Header +
        "\\track \"A\" :4 0.6 0.6 0.6 0.6 | r r r r | r r r r | \\track \"B\" :4 2.6 2.6 2.6 2.6 | r r r r | r r r r |";

    /// <summary>Saved and reopened as expected, every track has the same bars, repeats are fine, MIDI saves, undo gives the same content.</summary>
    private static void Prove(string song, Func<IEditCommand> command, string expectedSong)
    {
        var score = TestSongs.FromAlphaTex(song);
        EditTestHelper.AssertSavedAs(score, command(), expectedSong);
        AssertAligned(score);
        Assert.Equal("", OutputValidator.CheckRepeats(score));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), command());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AnInsertedBar_KeepsTheSwingAndTheFreeTime_OfTheBarBefore(int beforeBar)
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |");
        foreach (var masterBar in score.MasterBars)
        {
            masterBar.TripletFeel = TripletFeel.Triplet8th;
            masterBar.IsFreeTime = true;
        }

        Assert.True(new InsertBarsCommand(beforeBar, 1).Apply(score).Success);

        var reopened = TestSongs.RoundTrip(score);
        Assert.All(reopened.MasterBars, masterBar => Assert.Equal((TripletFeel.Triplet8th, true), (masterBar.TripletFeel, masterBar.IsFreeTime)));
    }

    // alphaTab draws a time signature again where the C sign changes.
    [Fact]
    public void AnInsertedBar_KeepsTheCommonTimeSign()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |");
        foreach (var masterBar in score.MasterBars)
        {
            masterBar.TimeSignatureCommon = true;
        }

        Assert.True(new InsertBarsCommand(1, 1).Apply(score).Success);

        Assert.All(score.MasterBars, masterBar => Assert.True(masterBar.TimeSignatureCommon));
    }

    private static void AssertAligned(Score score)
    {
        double start = 0;
        foreach (var masterBar in score.MasterBars)
        {
            Assert.Equal(start, masterBar.Start);
            start += masterBar.CalculateDuration();
        }

        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            Assert.Equal(score.MasterBars.Count, staff.Bars.Count);
            Assert.All(staff.Bars, bar => Assert.Equal(score.MasterBars[(int)bar.Index], bar.MasterBar));
        }
    }

    [Fact]
    public void InsertBars_BeforeABarPutsWholeRestsInEveryTrack()
    {
        Prove(ThreeTracks, () => new InsertBarsCommand(1, 1), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | r.1 | 5.6.4 5.6.4 5.6.4 5.6.4 | 1.6.4 1.6.4 1.6.4 1.6.4 | " +
            "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | r.1 | 3.6.4 3.6.4 3.6.4 3.6.4 | 4.6.4 4.6.4 4.6.4 4.6.4 | " +
            "\\track \"C\" :4 r.4 r.4 r.4 r.4 | r.1 | 7.6.4 7.6.4 7.6.4 7.6.4 | r.4 r.4 r.4 r.4 |");
    }

    [Fact]
    public void InsertBars_AtTheEndAndSeveralBarsAtOnce()
    {
        Prove(TwoBars, () => new InsertBarsCommand(2, 2), Song("0.6.4 2.6.4 3.6.4 0.6.4 | 5.6.4 5.6.4 5.6.4 5.6.4 | r.1 | r.1 |"));
    }

    [Fact]
    public void InsertBars_CopyTheTimeSignatureOfTheBarBefore()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 | 5.6 5.6 5.6 |"));
        score.MasterBars.ToList().ForEach(masterBar => masterBar.TimeSignatureNumerator = 3);
        Assert.True(new InsertBarsCommand(2, 1).Apply(score).Success);

        Assert.Equal(3, score.MasterBars[2].TimeSignatureNumerator);
        Assert.Equal(2880, score.Tracks[0].Staves[0].Bars[2].Voices[0].CalculateDuration());
    }

    [Fact]
    public void InsertBars_AfterABarCopyItsTimeSignatureAndKey()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | \\ts 3 4 \\ks D 0.6 2.6 3.6 | 5.6 5.6 5.6 |"));
        var command = new InsertBarsCommand(2, 2);

        Assert.True(command.Apply(score).Success);

        Assert.Equal([4.0, 3.0, 3.0, 3.0, 3.0], score.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));
        Assert.Equal([0, 2, 2, 2, 2], score.MasterBars.Select(masterBar => (int)masterBar.KeySignature));
        Assert.Equal(2880, score.Tracks[0].Staves[0].Bars[3].Voices[0].CalculateDuration());
        command.Undo(score);
        Assert.Equal(3, score.MasterBars.Count);
    }

    [Fact]
    public void InsertBars_OutsideTheSongOrZeroBarsIsRefused()
    {
        AssertRefused(TwoBars, new InsertBarsCommand(3, 1), "The song has bars 1 to 2.");
        AssertRefused(TwoBars, new InsertBarsCommand(-1, 1), "The song has bars 1 to 2.");
        AssertRefused(TwoBars, new InsertBarsCommand(1, 0), "Insert at least one bar.");
    }

    [Fact]
    public void InsertBars_ThroughATieIsRefused()
    {
        AssertRefused(Song(TieOverTheBarLine), new InsertBarsCommand(1, 1), TieProblem);
    }

    private const string TieOverTheBarLine = "0.6 2.6 3.6 0.6 | -.6 2.6 3.6 0.6 |";
    private const string TieInsideBarTwo = "0.6 2.6 3.6 0.6 | 0.6 -.6 3.6 0.6 |";
    private const string TieProblem = "A tied note reaches into or out of these bars: remove the tie first.";

    [Fact]
    public void InsertAndDeleteBars_ATieInsideABarIsNoReasonToRefuse()
    {
        Prove(Song(TieInsideBarTwo), () => new InsertBarsCommand(1, 1), Song("0.6.4 2.6.4 3.6.4 0.6.4 | r.1 | 0.6.4 -.6.4 3.6.4 0.6.4 |"));
        Prove(Song(TieInsideBarTwo), () => new DeleteBarsCommand(1, 1), Song("0.6.4 2.6.4 3.6.4 0.6.4 |"));
        Prove(Song(TieInsideBarTwo), () => new DeleteBarsCommand(0, 0), Song("0.6.4 -.6.4 3.6.4 0.6.4 |"));
    }

    // Track A holds a note into bar 2 and one out of it; track B holds one note through all of bar 2.
    private const string HeldAroundBarTwo = Header +
        "\\track \"A\" :4 0.6 2.6 3.6 0.6 | -.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 | \\track \"B\" :4 0.5 0.5 0.5 7.5 | -.5.1 | -.5.4 1.5 1.5 1.5 |";

    [Fact]
    public void DeleteBars_HeldNotesAreCutAtTheEdges_AndTheSentenceNamesTheTracks()
    {
        var score = TestSongs.FromAlphaTex(HeldAroundBarTwo);

        var result = new DeleteBarsCommand(1, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("3 held notes were cut at the edge of the deleted bars (A, B).", result.Message);
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), note => note.IsTieDestination || note.TieOrigin is not null || note.TieDestination is not null);
        Prove(HeldAroundBarTwo, () => new DeleteBarsCommand(1, 1), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | 5.6.4 2.6.4 3.6.4 0.6.4 | \\track \"B\" :4 0.5.4 0.5.4 0.5.4 7.5.4 | 7.5.4 1.5.4 1.5.4 1.5.4 |");
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(HeldAroundBarTwo), new DeleteBarsCommand(1, 1));
    }

    [Fact]
    public void InsertBar_BetweenTwoTiedNotes_CutsTheTie()
    {
        string song = Song("0.6 2.6 3.6 0.6{h} | -.6 2.6 3.6 0.6 |");
        var score = TestSongs.FromAlphaTex(song);

        var result = new InsertBarsCommand(1, 1, cutsHeldNotes: true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("1 held note was cut where the new bar went in (", result.Message);
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), note => note.IsTieDestination || note.TieDestination is not null);
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(song), new InsertBarsCommand(1, 1, cutsHeldNotes: true));
    }

    /// <summary>One note held over three bars; the first piece has a velocity and an exact length of its own.</summary>
    private static Score LongHeldNote()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 5.6 | -.6.1 | -.6.4 2.6 3.6 0.6 |"));
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0], new NotePerformance(Velocity: 40, LengthTicks: 2800));
        return score;
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("insert")]
    public void ATieOfThreeNotesCutInTheMiddle_UndoGivesTheExactValuesBack(string change)
    {
        IEditCommand Command() => change == "delete" ? new DeleteBarsCommand(1, 1) : new InsertBarsCommand(1, 1, cutsHeldNotes: true);
        var score = LongHeldNote();
        var midiBefore = MidiWriter.ToBytes(score);
        var command = Command();

        Assert.True(command.Apply(score).Success);

        Assert.Null(NotePerformances.Get(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0])!.LengthTicks);
        command.Undo(score);
        Assert.Equal(midiBefore, MidiWriter.ToBytes(score));
        EditTestHelper.AssertUndoAndRedo(LongHeldNote(), Command());
    }

    /// <summary>A song of so many one-note bars with these repeats (0-based first and last bar).</summary>
    private static Score Repeated(int bars, params (int Start, int End)[] repeats)
    {
        var score = TestSongs.FromAlphaTex(Song(string.Concat(Enumerable.Repeat("1.6.1 | ", bars))));
        foreach (var (start, end) in repeats)
        {
            score.MasterBars[start].IsRepeatStart = true;
            score.MasterBars[end].RepeatCount = 2;
        }

        score.RebuildRepeatGroups();
        return score;
    }

    /// <summary>The bar numbers with a repeat start and those with a repeat end.</summary>
    private static string Signs(Score score)
    {
        string Bars(Func<MasterBar, bool> has) => string.Join(",", score.MasterBars.Where(has).Select(masterBar => masterBar.Index + 1));
        return $"start {Bars(masterBar => masterBar.IsRepeatStart)}; end {Bars(masterBar => masterBar.RepeatCount > 0)}";
    }

    [Theory]
    [InlineData(false, "start 9; end 15")]
    [InlineData(true, "start 1,9; end 4,15")]
    public void DeleteBars_TheFirstBarOfARepeat_ItsSignGoesToTheNextBar(bool hasEarlierRepeat, string expected)
    {
        Func<Score> song = () => hasEarlierRepeat ? Repeated(20, (0, 3), (8, 15)) : Repeated(20, (8, 15));

        var score = AssertUndoable(song, () => new DeleteBarsCommand(8, 8));

        Assert.Equal(expected, Signs(score));
        EditTestHelper.AssertUndoAndRedo(song(), new DeleteBarsCommand(8, 8));
    }

    [Fact]
    public void DeleteBars_HalfARepeatIsRefused_AndAWholeRepeatLeavesNoSign()
    {
        const string endLeft = "A repeat end would be left without its start: delete the whole repeat.";
        var two = Repeated(10, (0, 3), (4, 7));
        Assert.Equal("A repeat start would be left without its end: delete the whole repeat.", new DeleteBarsCommand(2, 5).Apply(two).Message);
        Assert.Equal("start 1,5; end 4,8", Signs(two));

        var nested = Repeated(10, (1, 7), (2, 4));
        Assert.Equal(endLeft, new DeleteBarsCommand(1, 1).Apply(nested).Message);

        var whole = Repeated(10, (4, 7));
        Assert.True(new DeleteBarsCommand(4, 7).Apply(whole).Success);
        Assert.Equal("start ; end ", Signs(whole));

        var onlyEnd = Repeated(10);
        onlyEnd.MasterBars[3].RepeatCount = 2;
        onlyEnd.RebuildRepeatGroups();
        Assert.True(new DeleteBarsCommand(6, 6).Apply(onlyEnd).Success);
        Assert.Equal("start ; end 4", Signs(onlyEnd));
    }

    [Theory]
    [InlineData(false, "start 2; end 3")]
    [InlineData(true, "start 2; end 3")]
    public void InsertBars_BeforeARepeatWithoutAStartSign_TheNewBarIsNotRepeated(bool hasStartSign, string expected)
    {
        Func<Score> song = () =>
        {
            var score = Repeated(4);
            score.MasterBars[0].IsRepeatStart = hasStartSign;
            score.MasterBars[1].RepeatCount = 2;
            score.RebuildRepeatGroups();
            return score;
        };

        var changed = AssertUndoable(song, () => new InsertBarsCommand(0, 1));

        Assert.Equal(expected, Signs(changed));
    }

    [Theory]
    [InlineData(4, 11)]
    [InlineData(2, 4)]
    public void PrintableBytes_OfBarsThatCutRepeats_AreNotRefused(int first, int last)
    {
        var score = first == 4 ? Repeated(16, (0, 7), (8, 15)) : Repeated(8, (0, 7), (2, 4));

        var printed = ScoreReader.Load(SongParts.PrintableBytes(score, null, (first + 1, last + 1)));

        Assert.Equal(last - first + 1, printed.MasterBars.Count);
    }

    [Fact]
    public void PrintableBytes_OfBarsBeforeATieInsideALaterBar_GivesThoseBars()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 0.6 -.6 3.6 0.6 |"));

        var printed = ScoreReader.Load(SongParts.PrintableBytes(score, null, (1, 2)));

        Assert.Equal(2, printed.MasterBars.Count);
    }

    private const string ThreeTempoBars = "0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    private static double? StartTempo(Score score, int bar) => BarInfoReader.TempoSetAtStart(score.MasterBars[bar]);

    private static Score WithTempos(params (int Bar, double Tempo)[] tempos)
    {
        var score = TestSongs.FromAlphaTex(Song(ThreeTempoBars));
        foreach (var (bar, tempo) in tempos)
        {
            Assert.True(new TempoCommand(bar, tempo).Apply(score).Success);
        }

        return score;
    }

    /// <summary>Applies the command, then undo gives the same bytes and redo the same song.</summary>
    private static Score AssertUndoable(Func<Score> song, Func<IEditCommand> command)
    {
        EditTestHelper.AssertUndoRestoresBytes(song(), command());
        EditTestHelper.AssertRedoRepeatsApply(song(), command());
        var score = song();
        Assert.True(command().Apply(score).Success);
        return score;
    }

    [Theory]
    [InlineData(90)]
    [InlineData(120)]
    public void DeleteBars_TheNewFirstBarShowsTheTempoInForce(double tempo)
    {
        var score = AssertUndoable(() => WithTempos((0, tempo)), () => new DeleteBarsCommand(0, 0));

        Assert.Equal(tempo, StartTempo(score, 0));
        Assert.True(score.MasterBars[0].TempoAutomations.Single().IsVisible);
        Assert.Equal(tempo, Reopened(score).MasterBars[0].TempoAutomations.Single().Value);
    }

    [Fact]
    public void DeleteBars_ATempoChangeInADeletedBarIsKeptOnTheBarThatFollows()
    {
        var one = AssertUndoable(() => WithTempos((1, 60)), () => new DeleteBarsCommand(1, 1));
        Assert.Equal(60, StartTempo(one, 1));
        Assert.True(one.MasterBars[1].TempoAutomations.Single().IsVisible);

        var two = AssertUndoable(() => WithTempos((1, 60), (2, 90)), () => new DeleteBarsCommand(1, 2));
        Assert.Equal(90, StartTempo(two, 1));

        var own = AssertUndoable(() => WithTempos((1, 60), (2, 80)), () => new DeleteBarsCommand(1, 1));
        Assert.Equal(80, StartTempo(own, 1));
        Assert.Single(own.MasterBars[1].TempoAutomations);

        Func<Score> midBar = () =>
        {
            var score = WithTempos();
            score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 75, RatioPosition = 0.5 });
            return score;
        };
        Assert.Equal(75, StartTempo(AssertUndoable(midBar, () => new DeleteBarsCommand(1, 1)), 1));
    }

    [Fact]
    public void DeleteBars_NoTempoMarkIsAddedWhenTheTempoStaysTheSame()
    {
        var score = AssertUndoable(() => WithTempos(), () => new DeleteBarsCommand(1, 1));

        Assert.Empty(score.MasterBars[1].TempoAutomations);
    }

    [Fact]
    public void DeleteBarsOfThePianoRoll_KeepsTheTempoToo()
    {
        using var screen = new EditorScreen(new EditorSong(WithTempos((1, 60)), "", SongPlace.New, [], []));
        var values = new ToolValues(new Dictionary<string, string> { [RollBarTools.DeleteFields[0].Key] = "2", [RollBarTools.DeleteFields[1].Key] = "1" });

        Assert.True(RollBarTools.DeleteBars(screen, values).Success);

        Assert.Equal(60, StartTempo(screen.Score, 1));
    }

    [Fact]
    public void NewPart_OfBarsAfterATempoChange_PlaysThatTempo()
    {
        var score = WithTempos((1, 60));
        var lastBar = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 2, 0, beat), null)).ToList();

        var part = NewPart.Build(score, lastBar, out string problem);

        Assert.Equal("", problem);
        Assert.Equal(60, StartTempo(part!, 0));
    }

    [Fact]
    public void InsertBars_BeforeTheFirstBar_TheTempoMarkMovesToTheNewFirstBar()
    {
        var score = AssertUndoable(() => WithTempos((0, 90)), () => new InsertBarsCommand(0, 1));

        Assert.Equal(90, StartTempo(score, 0));
        Assert.True(score.MasterBars[0].TempoAutomations.Single().IsVisible);
        Assert.Empty(score.MasterBars[1].TempoAutomations);
        Assert.True(new TempoCommand(0, 120).Apply(score).Success);
        Assert.Empty(score.MasterBars[1].TempoAutomations);
    }

    private const int DistortionGuitar = 30;

    /// <summary>Four bars; the second one changes to the distortion guitar, a volume of 8 and a pan of 4.</summary>
    private static Score WithSoundChange()
    {
        var score = TestSongs.FromAlphaTex(Song(ThreeTempoBars));
        Assert.True(new SetSoundChangeCommand(0, 1, DistortionGuitar).Apply(score).Success);
        var beat = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0];
        beat.Automations.Add(new Automation { Type = AutomationType.Volume, Value = 8 });
        beat.Automations.Add(new Automation { Type = AutomationType.Balance, Value = 4 });
        return score;
    }

    private static double? FirstBeatValue(Score score, int bar, AutomationType type) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.FirstOrDefault(automation => automation.Type == type)?.Value;

    [Fact]
    public void DeleteBars_TheSoundVolumeAndPanOfADeletedBarAreCarriedToTheBarThatFollows()
    {
        var score = AssertUndoable(WithSoundChange, () => new DeleteBarsCommand(1, 1));

        Assert.Equal(DistortionGuitar, FirstBeatValue(score, 1, AutomationType.Instrument));
        Assert.Equal(8, FirstBeatValue(score, 1, AutomationType.Volume));
        Assert.Equal(4, FirstBeatValue(score, 1, AutomationType.Balance));
        Assert.Equal(InstrumentFamilies.SoundName(DistortionGuitar), score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
    }

    [Fact]
    public void DeleteBars_FromTheStart_TheSoundInForceBecomesTheTracksOwn_AndPrintedBarsGetNoWords()
    {
        var score = AssertUndoable(WithSoundChange, () => new DeleteBarsCommand(0, 1));

        Assert.Equal(DistortionGuitar, score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(DistortionGuitar, FirstBeatValue(score, 0, AutomationType.Instrument));
        Assert.Equal(8, FirstBeatValue(score, 0, AutomationType.Volume));
        Assert.True(string.IsNullOrEmpty(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text));
        var printed = ScoreReader.Load(SongParts.PrintableBytes(WithSoundChange(), null, (3, 3)));
        Assert.Equal(DistortionGuitar, printed.Tracks[0].PlaybackInfo.Program);
        Assert.True(string.IsNullOrEmpty(printed.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text));
    }

    /// <summary>Quarter notes in four bars, a repeat around bars 1 and 2, and on bar 3 a tempo, a key, a section and (at its end) a double line.</summary>
    private static Score Marked()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |"));
        Assert.True(new[] { RepeatCommand.End(1, 2), RepeatCommand.Start(0, true) }.All(command => command.Apply(score).Success));
        Assert.True(new TempoCommand(2, 90).Apply(score).Success);
        Assert.True(new KeySignatureCommand(2, new MusicalKey(2, 2)).Apply(score).Success);
        Assert.True(new SetSectionCommand(2, new SectionMarker("B", "Chorus")).Apply(score).Success);
        Assert.True(new SetBarlineCommand(2, true).Apply(score).Success);
        return score;
    }

    /// <summary>The bar numbers that carry each mark.</summary>
    private static string Marks(Score score)
    {
        string Bars(Func<MasterBar, bool> has) => string.Join(",", score.MasterBars.Where(has).Select(masterBar => masterBar.Index + 1));
        string tempos = string.Join(",", score.MasterBars.SelectMany(masterBar => masterBar.TempoAutomations
            .Where(mark => mark.Value == 90).Select(mark => FormattableString.Invariant($"{masterBar.Index + 1}@{Math.Round(mark.RatioPosition, 2)}"))));
        string keys = Bars(masterBar => (int)masterBar.KeySignature == 2);
        string barKeys = string.Join(",", score.Tracks[0].Staves[0].Bars.Where(bar => (int)bar.KeySignature == 2).Select(bar => bar.Index + 1));
        return $"start {Bars(bar => bar.IsRepeatStart)}; end {Bars(bar => bar.RepeatCount > 0)}; ending {Bars(bar => bar.AlternateEndings != 0)}; tempo {tempos}; " +
            $"key {keys}/{barKeys}; section {Bars(bar => SectionMarker.Of(bar).HasSection)}; double {Bars(SetBarlineCommand.IsDouble)}";
    }

    [Fact]
    public void TimeSignature_Shorter_EveryMarkGoesWithItsMusic()
    {
        var score = Marked();
        var before = EditTestHelper.SavedContent(score);
        var command = new TimeSignatureCommand(0, 2, 4);

        var result = command.Apply(score);

        Assert.Equal("", result.Message);
        Assert.Equal("start 1; end 4; ending ; tempo 5@0; key 5,6,7,8/5,6,7,8; section 5; double 6", Marks(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TimeSignature_Longer_EveryMarkGoesWithItsMusic()
    {
        var score = Marked();
        var before = EditTestHelper.SavedContent(score);
        var command = new TimeSignatureCommand(0, 8, 4);

        var result = command.Apply(score);

        // Bar 4 became empty and goes; bar 3 keeps the double line that stayed on it, so it stays.
        Assert.Equal("The double line of bar 3 no longer falls on a bar line. Bar 3 has a double line of its own, so it and the empty bars before it stay.", result.Message);
        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal("start 1; end 1; ending ; tempo 2@0; key 2,3/2,3; section 2; double 3", Marks(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TimeSignature_AMarkThatFallsInsideABar_StaysOnItsBarAndIsNamed()
    {
        var score = Marked();

        var result = new TimeSignatureCommand(0, 3, 4).Apply(score);

        Assert.Equal("The repeat end of bar 2 no longer falls on a bar line. The key change of bar 3 no longer falls on a bar line.", result.Message);
        Assert.Equal("start 1; end 2; ending ; tempo 3@0.67; key 3,4,5,6/3,4,5,6; section 3; double 4", Marks(score));
    }

    [Fact]
    public void TimeSignature_ASecondEndingGoesWithItsMusic()
    {
        Func<Score> song = () =>
        {
            var score = Marked();
            score.MasterBars[1].AlternateEndings = 1;
            score.MasterBars[2].AlternateEndings = 2;
            return score;
        };
        var changed = song();
        var before = EditTestHelper.SavedContent(changed);
        var command = new TimeSignatureCommand(0, 2, 4);

        Assert.True(command.Apply(changed).Success);

        Assert.StartsWith("start 1; end 4; ending 3,4,5,6;", Marks(changed));
        Assert.Equal([1, 1, 2, 2], changed.MasterBars.Skip(2).Take(4).Select(masterBar => (int)masterBar.AlternateEndings));
        command.Undo(changed);
        Assert.Equal(before, EditTestHelper.SavedContent(changed));
    }

    [Fact]
    public void DeleteBars_TakesTheBarOutOfEveryTrack()
    {
        Prove(ThreeTracks, () => new DeleteBarsCommand(1, 1), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | 1.6.4 1.6.4 1.6.4 1.6.4 | " +
            "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | 4.6.4 4.6.4 4.6.4 4.6.4 | " +
            "\\track \"C\" :4 r.4 r.4 r.4 r.4 | r.4 r.4 r.4 r.4 |");
    }

    [Fact]
    public void DeleteBars_ARangeKeepsTheBarsAroundIt()
    {
        Prove(ThreeTracks, () => new DeleteBarsCommand(1, 2), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | \\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | \\track \"C\" :4 r.4 r.4 r.4 r.4 |");
    }

    [Fact]
    public void DeleteBars_ASelectionOverDeletedBarsShrinksToWhatIsLeft()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var selection = new Selection();
        selection.SelectBars(score, 0, 2, 1, 2);
        int before = selection.Items.Count;

        Assert.True(new DeleteBarsCommand(2, 2).Apply(score).Success);
        selection.Refresh(score);

        Assert.Equal(before / 2, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.Equal(1, item.Position.Bar));
    }

    [Fact]
    public void DeleteBars_NoSuchBarIsRefused()
    {
        AssertRefused(TwoBars, new DeleteBarsCommand(5, 5), "The song has bars 1 to 2.");
    }

    [Fact]
    public void DeleteBars_EveryBarLeavesTheFirstBarClearedToOneWholeRestInEveryTrack()
    {
        Prove(ThreeTracks, () => new DeleteBarsCommand(0, 2), Header +
            "\\track \"A\" :4 r.1 | \\track \"B\" :4 r.1 | \\track \"C\" :4 r.1 |");
    }

    [Fact]
    public void DeleteBars_TheOnlyBarIsClearedAndKeepsItsTimeSignatureKeyAndTempo_WithTheOtherVoicesEmptied()
    {
        const string song = "\\title \"T\" \\tempo 90 \\ts 3 4 \\ks D . \\track \"A\" :4 0.6 2.6 3.6 | 5.6 5.6 5.6 | \\voice 5.5.2 r.4 | r.2 r.4 | \\track \"B\" :4 2.6 2.6 2.6 | 3.6 3.6 3.6 |";
        var oneBar = TestSongs.FromAlphaTex(song);
        Assert.True(new DeleteBarsCommand(1, 1).Apply(oneBar).Success);
        var command = new DeleteBarsCommand(0, 0);

        var result = command.Apply(oneBar);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Single(oneBar.MasterBars);
        Assert.Equal((3.0, 4.0), (oneBar.MasterBars[0].TimeSignatureNumerator, oneBar.MasterBars[0].TimeSignatureDenominator));
        Assert.Equal(2, (int)oneBar.MasterBars[0].KeySignature);
        Assert.Equal(90, oneBar.MasterBars[0].TempoAutomations.Single().Value);
        Assert.Equal(0, ScoreFacts.CountNotes(oneBar));
        foreach (var bar in oneBar.Tracks.SelectMany(track => track.Staves).Select(staff => staff.Bars[0]))
        {
            Assert.Equal(2880, bar.Voices[0].CalculateDuration());
            Assert.All(bar.Voices[0].Beats, beat => Assert.True(beat.IsRest));
            Assert.All(bar.Voices.Skip(1), voice => Assert.True(voice.IsEmpty));
        }

        AssertAligned(oneBar);
        Assert.Equal("", OutputValidator.CheckMidi(MidiWriter.ToBytes(oneBar)));
        command.Undo(oneBar);
        Assert.Single(oneBar.MasterBars);
        Assert.Equal(7, ScoreFacts.CountNotes(oneBar));
    }

    [Fact]
    public void DeleteBars_EveryBarIsOneUndoStepThatRestoresEverything()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | \\voice 5.5.2 r.2 | r.1 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |";
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new DeleteBarsCommand(0, 1));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(song), new DeleteBarsCommand(0, 1));

        var score = TestSongs.FromAlphaTex(song);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        Assert.True(history.Do(new DeleteBarsCommand(0, 99)).Success);
        Assert.Equal(1, history.UndoSteps);
        Assert.Single(score.MasterBars);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeleteBars_EveryBarWithATieOrARepeatClearsTheSongToo()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | 0.6 -.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |"));
        score.MasterBars[0].IsRepeatStart = true;
        score.MasterBars[2].RepeatCount = 2;
        score.RebuildRepeatGroups();
        var before = EditTestHelper.SavedContent(score);
        var command = new DeleteBarsCommand(0, 2);

        Assert.True(command.Apply(score).Success);
        Assert.Single(score.MasterBars);
        Assert.Equal("", OutputValidator.CheckRepeats(score));
        Assert.False(score.MasterBars[0].IsRepeatStart);

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(score.MasterBars[0].IsRepeatStart);
        Assert.Equal(2, score.MasterBars[2].RepeatCount);
    }

    [Fact]
    public void DeleteBars_ARepeatEndWithoutItsStartIsRefusedAndTheWholeRepeatGoes()
    {
        static Score Repeated()
        {
            var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 |"));
            score.MasterBars[0].IsRepeatStart = true;
            score.MasterBars[1].RepeatCount = 2;
            score.RebuildRepeatGroups();
            return score;
        }

        var refused = Repeated();
        var result = new DeleteBarsCommand(1, 1).Apply(refused);
        Assert.False(result.Success);
        Assert.Equal("A repeat start would be left without its end: delete the whole repeat.", result.Message);
        Assert.Equal(3, refused.MasterBars.Count);

        var whole = Repeated();
        Assert.True(new DeleteBarsCommand(0, 1).Apply(whole).Success);
        Assert.Equal("", OutputValidator.CheckRepeats(whole));
        Assert.Single(whole.MasterBars);
    }

    [Fact]
    public void TrimEmptyEnd_RemovesTheEmptyBarsAtTheEndInOneStep()
    {
        Prove(TwoEmptyEndBars, () => TrimEmptyEndCommand.For(TestSongs.FromAlphaTex(TwoEmptyEndBars)), Header +
            "\\track \"A\" :4 0.6.4 0.6.4 0.6.4 0.6.4 | \\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 |");
    }

    [Fact]
    public void TrimEmptyEnd_OfASongWithOnlyEmptyBarsKeepsTheFirstBar()
    {
        const string song = Header + "\\track \"A\" :4 r r r r | r r r r | r r r r |";
        var score = TestSongs.FromAlphaTex(song);

        Assert.True(TrimEmptyEndCommand.For(score).Apply(score).Success);
        Assert.Single(score.MasterBars);
        const string oneEmptyBar = Header + "\\track \"A\" :4 r r r r |";
        AssertRefused(oneEmptyBar, TrimEmptyEndCommand.For(TestSongs.FromAlphaTex(oneEmptyBar)), "There are no empty bars at the end.");
    }

    [Fact]
    public void TrimEmptyEnd_WithNoEmptyBarAtTheEndIsRefused()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        AssertRefused(TwoBars, TrimEmptyEndCommand.For(score), "There are no empty bars at the end.");
    }

    [Fact]
    public void TimeSignature_LongerBarGetsRestsAtTheEndAndOnlyItsOwnRunChanges()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        EditTestHelper.AssertSavedAs(score, new TimeSignatureCommand(1, 5, 4), Song("0.6.4 2.6.4 3.6.4 0.6.4 | \\ts 5 4 5.6.4 5.6.4 5.6.4 5.6.4 r.4 |"));

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        Assert.Equal([4.0, 5.0], reopened.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));
        Assert.Equal(4800, reopened.Tracks[0].Staves[0].Bars[1].Voices[0].CalculateDuration());
        AssertAligned(score);
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(TwoBars), new TimeSignatureCommand(1, 5, 4));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), new TimeSignatureCommand(0, 5, 4));
    }

    [Fact]
    public void TimeSignature_RemovingTakesTheSignatureBefore()
    {
        string song = Song("0.6 2.6 3.6 0.6 | \\ts 3 4 0.6 2.6 3.6 |");
        var score = TestSongs.FromAlphaTex(song);
        EditTestHelper.AssertSavedAs(score, TimeSignatureCommand.Remove(1), Song("0.6.4 2.6.4 3.6.4 0.6.4 | 0.6.4 2.6.4 3.6.4 r.4 |"));
        Assert.Equal(4, score.MasterBars[1].TimeSignatureNumerator);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), TimeSignatureCommand.Remove(1));
    }

    [Fact]
    public void TimeSignature_ABarOfRestsIsMadeAgainForTheNewLength()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | r.1 |"));
        Assert.True(new TimeSignatureCommand(1, 3, 4).Apply(score).Success);
        Assert.Equal(2880, score.Tracks[0].Staves[0].Bars[1].Voices[0].CalculateDuration());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | r.1 |")), new TimeSignatureCommand(1, 3, 4));
    }

    [Fact]
    public void TimeSignature_OnABarWithNotes_LaysTheNotesIntoTheNewBarsAndAddsABar()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        var result = new TimeSignatureCommand(1, 3, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 1, 2], result.ChangedBars.Order());
        Assert.Equal([4.0, 3.0, 3.0], score.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));
        Assert.Empty(BarRules.FindLengthProblems(score));
        var bars = score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.Select(beat => beat.Notes.Count == 0 ? -1 : (int)beat.Notes[0].Fret).ToList()).ToList();
        Assert.Equal([[0, 2, 3, 0], [5, 5, 5], [5, -1]], bars);
    }

    [Fact]
    public void TimeSignature_ReflowedSongSavesAsGuitarProAndMidi()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new TimeSignatureCommand(1, 3, 4).Apply(score).Success);

        // Guitar Pro: the file reopens with every note on the same string and fret.
        var content = new ExpectedContent(3, 1, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out var reopened));
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(reopened!));
        Assert.Equal([4.0, 3.0, 3.0], reopened!.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));

        // MIDI: it opens and holds every note.
        byte[] midi = MidiWriter.ToBytes(score);
        Assert.Equal("", OutputValidator.CheckMidi(midi));
        using var stream = new MemoryStream(midi);
        int noteCount = MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<NoteOnEvent>().Count();
        Assert.Equal(ScoreFacts.CountNotes(score), noteCount);

        // The reopened song has no bar that is too long or too short.
        Assert.Empty(BarRules.FindLengthProblems(reopened));
    }

    [Fact]
    public void TimeSignature_MakesTheRestsAtTheEndAgainForTheNewBar()
    {
        var quarter = (Duration.Quarter, 0);
        var quarterRest = (Duration.Quarter, -1);
        var halfRest = (Duration.Half, -1);
        AssertBecomes3Over4(Song("0.6 2.6 r.4 r.4 |"), [quarter, quarter, quarterRest]);
        AssertBecomes3Over4(Song("0.6 r.2 r.4 |"), [quarter, halfRest]);
        // The rests after the last note are made again for the new bar.
        AssertBecomes3Over4(Song("0.6 r.4 r.2 |"), [quarter, halfRest]);
        // Notes are never cut: the fourth quarter note goes to a bar that is added.
        AssertBecomes3Over4(Song("0.6 2.6 3.6 0.6 |"), [quarter, quarter, quarter]);
    }

    /// <summary>One bar becomes 3/4: its beats are as expected (length, and 0 = a note or -1 = a rest), no bar is too long or too short, undo restores the song.</summary>
    private static void AssertBecomes3Over4(string song, (Duration Length, int Kind)[] expected)
    {
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new TimeSignatureCommand(0, 3, 4).Apply(score).Success);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(expected, beats.Select(beat => (beat.Duration, beat.Notes.Count == 0 ? -1 : 0)));
        Assert.All(beats, beat => Assert.Equal(0, (int)beat.Dots));
        Assert.Empty(BarRules.FindLengthProblems(score));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new TimeSignatureCommand(0, 3, 4));
    }

    [Fact]
    public void TimeSignature_ABadSignatureIsRefused()
    {
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 33, 4), "A time signature has 1 to 32 beats of 1/1, 1/2, 1/4, 1/8, 1/16 or 1/32.");
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 3, 3), "A time signature has 1 to 32 beats of 1/1, 1/2, 1/4, 1/8, 1/16 or 1/32.");
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 4, 4), "Bar 2 has this time signature already.");
        AssertRefused(TwoBars, TimeSignatureCommand.Remove(0), "The first bar needs a time signature.");
        AssertRefused(TwoBars, new TimeSignatureCommand(2, 3, 4), "The song has bars 1 to 2.");
    }

    [Fact]
    public void TimeSignature_ANoteOverANewBarLineIsCutAndTied_EveryTrackStaysAligned_AndUndoTakesTheAddedBarOut()
    {
        string song = Header + "\\track \"A\" :2 1.6 2.6 | 3.6 4.6 | \\track \"B\" :1 1.6 | 2.6 |";
        var score = TestSongs.FromAlphaTex(song);

        Assert.True(new TimeSignatureCommand(0, 3, 4).Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();
        Assert.Equal(["1/2", "2/4", "~2/4", "3/2", "4/2", "r/4"], beats.Select(beat => beat.Notes.Count == 0 ? $"r/{(int)beat.Duration}" : $"{(beat.Notes[0].IsTieDestination ? "~" : "")}{(int)beat.Notes[0].Fret}/{(int)beat.Duration}"));
        Assert.Equal(3, score.Tracks[1].Staves[0].Bars.Count);
        Assert.Empty(BarRules.FindLengthProblems(score));
        AssertAligned(score);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new TimeSignatureCommand(0, 3, 4));
    }

    [Fact]
    public void TimeSignature_ATripletAtTheStartOfABar_IsLaidOut_AndTheBarIsFull()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} r.4 r.2 |"));

        var result = new TimeSignatureCommand(0, 3, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Single(score.MasterBars);
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void TimeSignature_PresetsAreAllValid()
    {
        foreach (var (beats, unit) in TimeSignatureCommand.Presets)
        {
            var score = TestSongs.FromAlphaTex(Song("r.1 |"));
            bool isSame = beats == 4 && unit == 4;
            Assert.Equal(!isSame, new TimeSignatureCommand(0, beats, unit).Apply(score).Success);
        }
    }

    private const string FourBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";

    private static Score Reopened(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private static double MidiSeconds(Score score) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetDuration<MetricTimeSpan>().TotalMicroseconds / 1_000_000.0;

    [Fact]
    public void KeySignature_SetHoldsUntilTheNextKeyAndIsNamedByTheKeyRule()
    {
        string song = FourBars.Replace("| 1.6", "| \\ks D 1.6");
        var score = TestSongs.FromAlphaTex(song);
        var command = new KeySignatureCommand(1, new MusicalKey(7, 1), isMinor: true);
        Assert.True(command.Apply(score).Success);
        Assert.Equal("Set key G/Em", command.Description);
        Assert.Equal([0, 1, 2, 2], score.MasterBars.Select(masterBar => (int)masterBar.KeySignature));
        Assert.All(score.Tracks[0].Staves[0].Bars.Skip(1).Take(1), bar => Assert.Equal(KeySignatureType.Minor, bar.KeySignatureType));

        var reopened = Reopened(score);
        Assert.Equal([0, 1, 2, 2], reopened.MasterBars.Select(masterBar => (int)masterBar.KeySignature));
        Assert.Equal(KeySignatureType.Minor, reopened.MasterBars[1].KeySignatureType);
        Assert.Equal(EditTestHelper.NoteFacts(TestSongs.FromAlphaTex(song)), EditTestHelper.NoteFacts(reopened));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new KeySignatureCommand(1, new MusicalKey(7, 1), isMinor: true));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), new KeySignatureCommand(1, new MusicalKey(7, 1)));
    }

    private static List<AlphaTab.Model.Note> AllNotesOf(Score score) => [.. ScoreFacts.AllNotes(score)];

    /// <summary>The names the staff gives the notes, in song order.</summary>
    private static string NamesOf(Score score) => string.Join(" ", AllNotesOf(score).Select(note =>
    {
        var name = WrittenNoteNames.Spell((int)note.DisplayValueWithoutBend % 12, note.Beat.Voice.Bar.KeySignature, note.AccidentalMode);
        return name.Letter + (name.Alter > 0 ? "#" : name.Alter < 0 ? "b" : "");
    }));

    // D sharp, A sharp and an E flat spelled by hand, saved and opened again: the file fixes a sign on every note.
    private static Score ReopenedSpellings()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 4.2 6.1 11.1 r |");
        AllNotesOf(score)[2].AccidentalMode = NoteAccidentalMode.ForceFlat;
        return Reopened(score);
    }

    [Theory]
    [InlineData(10, -2, "Eb Bb Eb")]
    [InlineData(4, 4, "D# A# Eb")]
    public void KeySignature_ASignThatOnlySaysTheOldKeyGoes_AndAnotherSpellingStays(int tonic, int signature, string names)
    {
        var score = ReopenedSpellings();
        Assert.Equal("D# A# Eb", NamesOf(score));
        var signs = AllNotesOf(score).Select(note => note.AccidentalMode).ToList();
        var command = new KeySignatureCommand(0, new MusicalKey(tonic, signature));

        Assert.True(command.Apply(score).Success);

        Assert.Equal(names, NamesOf(score));
        Assert.Equal([NoteAccidentalMode.Default, NoteAccidentalMode.Default, NoteAccidentalMode.ForceFlat], AllNotesOf(score).Select(note => note.AccidentalMode));
        command.Undo(score);
        Assert.Equal(signs, AllNotesOf(score).Select(note => note.AccidentalMode));
    }

    [Fact]
    public void KeySignature_APianoNoteFromAMidiFileTakesTheNameOfTheNewKey()
    {
        var file = MidiTestFiles.BytesOf(MidiTestFiles.Chunk([MidiTestFiles.ProgramAt(0, 0), .. MidiTestFiles.NoteEvents(0, 480, 70)]));
        var score = MidiImporter.ToScore(file, []);
        Assert.Equal("A#", NamesOf(score));

        Assert.True(new KeySignatureCommand(0, new MusicalKey(5, -1)).Apply(score).Success);

        Assert.Equal("Bb", NamesOf(score));
        Assert.Equal(NoteAccidentalMode.Default, AllNotesOf(score)[0].AccidentalMode);
    }

    [Fact]
    public void KeySignature_RemovingTakesTheKeyBeforeAndBadRequestsAreRefused()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Assert.True(new KeySignatureCommand(2, new MusicalKey(2, 2)).Apply(score).Success);
        var remove = KeySignatureCommand.Remove(2);
        Assert.True(remove.Apply(score).Success);
        Assert.Equal([0, 0, 0, 0], score.MasterBars.Select(masterBar => (int)masterBar.KeySignature));
        remove.Undo(score);
        Assert.Equal([0, 0, 2, 2], score.MasterBars.Select(masterBar => (int)masterBar.KeySignature));

        AssertRefused(FourBars, KeySignatureCommand.Remove(0), "The first bar needs a key signature.");
        AssertRefused(FourBars, KeySignatureCommand.Remove(1), "Bar 2 has this key already.");
        AssertRefused(FourBars, new KeySignatureCommand(4, new MusicalKey(7, 1)), "The song has bars 1 to 4.");
        AssertRefused(FourBars, new KeySignatureCommand(1, new MusicalKey(0, 8)), "A key has 0 to 7 sharps or flats.");
    }

    [Fact]
    public void Tempo_ReachesGuitarProAndMidiAndUndoRestoresIt()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Assert.True(new TempoCommand(2, 90.5).Apply(score).Success);
        Assert.Equal(90.5, Reopened(score).MasterBars[2].TempoAutomations.Last().Value);
        var tempos = MidiFileReader.Read(MidiWriter.ToBytes(score)).Tempos;
        Assert.Equal(90.5, tempos.Last().BeatsPerMinute, 2);
        Assert.Equal(2 * 2.0 + 2 * 4 * 60 / 90.5, MidiSeconds(score), 1);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourBars), new TempoCommand(2, 90.5));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourBars), new TempoCommand(0, 150));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(33.33)]
    [InlineData(120.55)]
    [InlineData(400)]
    public void Tempo_EveryAllowedValueSurvivesSaveAndReopen(double tempo)
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Assert.True(new TempoCommand(0, tempo).Apply(score).Success);
        Assert.Equal(tempo, Reopened(score).MasterBars[0].TempoAutomations.Last().Value);
        Assert.Equal(tempo, Reopened(score).Tempo);
    }

    [Fact]
    public void Tempo_OutsideTheRangeOrWithMoreDecimalsIsRefused()
    {
        AssertRefused(FourBars, new TempoCommand(1, 19.99), "A tempo goes from 20 to 400 beats per minute.");
        AssertRefused(FourBars, new TempoCommand(1, 400.5), "A tempo goes from 20 to 400 beats per minute.");
        AssertRefused(FourBars, new TempoCommand(1, 100.123), "A tempo has at most 2 decimals.");
        AssertRefused(FourBars, new TempoCommand(4, 100), "The song has bars 1 to 4.");
    }

    private static double SecondsOf(byte[] midi) =>
        MidiFile.Read(new MemoryStream(midi)).GetDuration<MetricTimeSpan>().TotalMicroseconds / 1_000_000.0;

    /// <summary>The last tempo the MIDI file sets at its very start (the song's own tempo comes first, a bar 1 tempo after it).</summary>
    private static double MidiStartTempo(Score score) => MidiFileReader.Read(MidiWriter.ToBytes(score)).Tempos.Where(tempo => tempo.Tick == 0).Last().BeatsPerMinute;

    [Fact]
    public void Tempo_AtTheFirstBar_IsKeptInGuitarProAndMidi_AndUndoRestoresIt()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Assert.True(new TempoCommand(0, 150).Apply(score).Success);

        var reopened = Reopened(score);
        Assert.Equal(150, reopened.Tempo);
        Assert.Equal(150, reopened.MasterBars[0].TempoAutomations.Last().Value);
        Assert.Equal(150, MidiStartTempo(score), 2);
        Assert.Equal(4 * 4 * 60 / 150.0, MidiSeconds(score), 1);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourBars), new TempoCommand(0, 150));
    }

    [Fact]
    public void Tempo_ASetTempoIsAVisibleMark_SoAlphaTabDrawsItAboveTheBar()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Assert.True(new TempoCommand(2, 90).Apply(score).Success);

        Assert.True(score.MasterBars[2].TempoAutomations.Single().IsVisible);
        Assert.True(Reopened(score).MasterBars[2].TempoAutomations.Single().IsVisible);
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        var tempoBars = page.DrawWindow(0).SelectMany(line => line.Fields).Where(field => field.Kind == FieldKind.Tempo).Select(field => field.Bar).Order().ToList();
        Assert.Contains(2, tempoBars);
    }

    [Fact]
    public void Tempo_SameAsTheBarBeforeTakesTheMarkOff_InGuitarProAndMidi_AndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        double plain = MidiSeconds(score);
        Assert.True(new TempoCommand(2, 60).Apply(score).Success);
        Assert.Equal(2 * 2.0 + 2 * 4.0, MidiSeconds(score), 1);

        var remove = TempoCommand.Remove(2);
        Assert.True(remove.Apply(score).Success);
        Assert.Equal("Remove tempo", remove.Description);
        Assert.Empty(score.MasterBars[2].TempoAutomations);
        Assert.Empty(Reopened(score).MasterBars[2].TempoAutomations);
        Assert.Equal(plain, MidiSeconds(score), 1);

        remove.Undo(score);
        Assert.Equal(60, score.MasterBars[2].TempoAutomations.Single().Value);
        var withTempo = TestSongs.FromAlphaTex(FourBars);
        new TempoCommand(1, 80).Apply(withTempo);
        EditTestHelper.AssertUndoRestoresBytes(withTempo, TempoCommand.Remove(1));
    }

    [Fact]
    public void Tempo_TheFirstBarCannotBeTakenOff_AndABarWithoutATempoChangeSaysSo()
    {
        AssertRefused(FourBars, TempoCommand.Remove(0), "The first bar needs a tempo: type another tempo to change it.");
        AssertRefused(FourBars, TempoCommand.Remove(2), "Bar 3 has no tempo change: it plays the tempo of the bar before already.");
        AssertRefused(FourBars, TempoCommand.Remove(4), "The song has bars 1 to 4.");
    }

    [Fact]
    public void Tempo_ChangingAndRemoving_LeavesATempoInTheMiddleOfTheBarAlone()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 70, RatioPosition = 0.5, IsLinear = false, IsVisible = true });

        Assert.True(new TempoCommand(1, 100).Apply(score).Success);
        Assert.Equal([(100.0, 0.0), (70.0, 0.5)], score.MasterBars[1].TempoAutomations.Select(mark => (mark.Value, mark.RatioPosition)));
        Assert.True(TempoCommand.Remove(1).Apply(score).Success);
        Assert.Equal([(70.0, 0.5)], score.MasterBars[1].TempoAutomations.Select(mark => (mark.Value, mark.RatioPosition)));
    }

    [Fact]
    public void Tempo_SetAndRemove_AreOneUndoStepEach_AndRedoRepeatsThem()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new TempoCommand(1, 90)).Success);
        Assert.True(history.Do(TempoCommand.Remove(1)).Success);
        Assert.Equal(2, history.UndoSteps);
        Assert.True(history.Undo().Success);
        Assert.Equal(90, score.MasterBars[1].TempoAutomations.Single().Value);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.True(history.Redo().Success);
        Assert.Empty(score.MasterBars[1].TempoAutomations);
    }

    [Fact]
    public void Tempo_TheSpeedListScalesEveryTempo_OfTheSongAsWritten()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Assert.True(new TempoCommand(0, 120).Apply(score).Success);
        Assert.True(new TempoCommand(2, 60).Apply(score).Success);
        byte[] midi = MidiWriter.ToBytes(score);
        double full = SecondsOf(midi);
        Assert.Equal(2 * 2.0 + 2 * 4.0, full, 1);

        foreach (int percent in new[] { 50, 70, 150 })
        {
            Assert.True(PracticePlayback.TryMake(midi, new PracticeRequest(percent), out var result, out string problem), problem);
            Assert.Equal(full * 100 / percent, SecondsOf(result!.Midi), 1);
        }
    }

    [Fact]
    public void Tempo_ARepeatedBarPlaysItsTempoAsWrittenOnEveryPass()
    {
        var score = Repeated(_ => [new TempoCommand(1, 120), new TempoCommand(2, 60), RepeatCommand.End(2, 3), RepeatCommand.Start(1, true)]);
        Assert.Equal("", OutputValidator.CheckRepeats(score));

        // Bar 1 plays once (2 s at 120); bars 2 and 3 play three times: bar 2 at 120 (2 s), bar 3 at 60 (4 s); bar 4 follows the last pass at 60 (4 s).
        double expected = 2 + 3 * (2 + 4) + 4;
        Assert.Equal(expected, MidiSeconds(score), 1);
        Assert.True(PracticePlayback.TryMake(MidiWriter.ToBytes(score), new PracticeRequest(50), out var half, out string problem), problem);
        Assert.Equal(expected * 2, SecondsOf(half!.Midi), 1);
    }

    private static Score Repeated(Func<Score, IEditCommand[]> commands)
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        foreach (var command in commands(score))
        {
            var result = command.Apply(score);
            Assert.True(result.Success, result.Message);
        }

        return score;
    }

    [Fact]
    public void Repeat_SignsAndCountPlayTheBarsThatOften()
    {
        double plain = MidiSeconds(TestSongs.FromAlphaTex(FourBars));
        var score = Repeated(_ => [RepeatCommand.End(2, 3), RepeatCommand.Start(1, true)]);
        Assert.Equal("", OutputValidator.CheckRepeats(score));
        Assert.Equal(plain + 8, MidiSeconds(score), 1);

        var reopened = Reopened(score);
        Assert.True(reopened.MasterBars[1].IsRepeatStart);
        Assert.Equal(3, reopened.MasterBars[2].RepeatCount);
        Assert.Equal(EditTestHelper.NoteFacts(TestSongs.FromAlphaTex(FourBars)), EditTestHelper.NoteFacts(reopened));
        AssertAligned(score);
    }

    [Fact]
    public void Repeat_UndoRestoresTheSongAndTheRepeatGroups()
    {
        var score = Repeated(_ => [RepeatCommand.End(2, 2)]);
        var start = RepeatCommand.Start(1, true);
        Assert.True(start.Apply(score).Success);
        Assert.Equal("Set repeat start", start.Description);
        start.Undo(score);
        Assert.False(score.MasterBars[1].IsRepeatStart);
        Assert.True(score.MasterBars[2].IsRepeatEnd);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourBars), RepeatCommand.End(1, 2));
    }

    [Fact]
    public void Repeat_AStartWithoutEndABadCountOrABadBarIsRefused()
    {
        AssertRefused(FourBars, RepeatCommand.Start(1, true), "A repeat start has no end.");
        AssertRefused(FourBars, RepeatCommand.End(1, 1), "A repeat plays 2 to 99 times.");
        AssertRefused(FourBars, RepeatCommand.End(1, 100), "A repeat plays 2 to 99 times.");
        AssertRefused(FourBars, RepeatCommand.End(9, 2), "The song has bars 1 to 4.");

        var score = Repeated(_ => [RepeatCommand.End(1, 2), RepeatCommand.Start(0, true)]);
        Assert.True(RepeatCommand.End(1, 99).Apply(score).Success);
        Assert.Equal(99, score.MasterBars[1].RepeatCount);
        var remove = RepeatCommand.End(1, 0);
        Assert.False(remove.Apply(score).Success);
        Assert.Equal(99, score.MasterBars[1].RepeatCount);
    }

    [Fact]
    public void Ending_PlaysOnTheNamedPassesAndMustFitTheRepeatCount()
    {
        string song = FourBars;
        var score = Repeated(_ => [RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 2, 2)]);
        Assert.Equal("", OutputValidator.CheckRepeats(score));
        // bars 0, 1 (ending 1), 0, 2 (ending 2), 3: five bars of 2 seconds each
        Assert.Equal(MidiSeconds(TestSongs.FromAlphaTex(song)) + 2, MidiSeconds(score), 1);

        var reopened = Reopened(score);
        Assert.Equal([0, 1, 2, 0], reopened.MasterBars.Select(masterBar => (int)masterBar.AlternateEndings));
    }

    [Fact]
    public void Ending_RefusedWithoutARepeatOrForAPassTheRepeatDoesNotPlay()
    {
        AssertRefused(FourBars, new EndingCommand(1, 1, 1), "The ending at bar 2 needs a repeat end after it.");
        AssertRefused(FourBars, new EndingCommand(1, 5, 1), "The song has bars 1 to 4.");
        AssertRefused(FourBars, new EndingCommand(1, 1, 256), "An alternate ending plays on passes 1 to 8.");

        var score = Repeated(_ => [RepeatCommand.End(1, 3), new EndingCommand(0, 1, 4)]);
        Assert.Equal("The ending at bar 1 plays on pass 3, but the repeat plays only 2 times.", RepeatCommand.End(1, 2).Apply(score).Message);

        score = Repeated(_ => [RepeatCommand.End(1, 2)]);
        var ending = new EndingCommand(0, 1, 3);
        Assert.True(ending.Apply(score).Success);
        var lowerCount = RepeatCommand.End(1, 0);
        Assert.Equal("The ending at bar 1 needs a repeat end after it.", lowerCount.Apply(score).Message);
        ending.Undo(score);
        Assert.Equal(0, score.MasterBars[1].AlternateEndings);
        EditTestHelper.AssertUndoRestoresBytes(Repeated(_ => [RepeatCommand.End(1, 2)]), new EndingCommand(0, 1, 3));
    }

    /// <summary>Bars 1 to 3 are repeated, bar 3 is the first ending and bar 4 the second.</summary>
    private static Score TwoEndings()
    {
        var score = Repeated(5, (0, 2));
        score.MasterBars[2].AlternateEndings = 1;
        score.MasterBars[3].AlternateEndings = 2;
        score.RebuildRepeatGroups();
        return score;
    }

    [Theory]
    [InlineData(0, 2, "0,0")]
    [InlineData(3, 3, "0,0,1,0")]
    public void DeleteBars_AnEndingGoesWithItsRepeat_AndStaysWhenTheRepeatOnlyGetsShorter(int first, int last, string endings)
    {
        var score = TwoEndings();

        var result = new DeleteBarsCommand(first, last).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(endings, string.Join(",", score.MasterBars.Select(masterBar => (int)masterBar.AlternateEndings)));
        EditTestHelper.AssertUndoAndRedo(TwoEndings(), new DeleteBarsCommand(first, last));
    }

    [Theory]
    [InlineData(3, 3, "0")]
    [InlineData(2, 3, "0,0")]
    [InlineData(0, 3, "0,0,1,2")]
    public void NewPart_OfEndingBars_HasNoEndingWithoutItsRepeat(int first, int last, string endings)
    {
        var items = Enumerable.Range(first, last - first + 1).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)).ToList();

        var part = NewPart.Build(TwoEndings(), items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal(endings, string.Join(",", part!.MasterBars.Select(masterBar => (int)masterBar.AlternateEndings)));
    }

    /// <summary>A pickup of so many quarters; the last bar has another time signature and is held from the bar before.</summary>
    private static Score PickupBeforeAHeldNote(string pickup)
    {
        var score = TestSongs.FromAlphaTex(
            $"\\title \"T\" . \\ac :4 {pickup} | 3.6 2.6 1.6 1.6 | :8 3.6{{tu 3}} 3.6{{tu 3}} 3.6{{tu 3}} :4 1.6 2.6 3.6 | \\ts 2 4 3.6 4.6 |");
        score.Tracks[0].Staves[0].Bars[3].Voices[0].Beats[0].Notes[0].IsTieDestination = true;
        BarRules.Finish(ScoreFacts.AllBars(score));
        return score;
    }

    [Fact]
    public void TimeSignature_BeforeAHeldNote_DoesNotFillThePickupBarUp()
    {
        var score = PickupBeforeAHeldNote("3.6");

        var result = new TimeSignatureCommand(0, 5, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats);
        Assert.Equal(960, score.MasterBars[0].CalculateDuration());
        EditTestHelper.AssertUndoAndRedo(PickupBeforeAHeldNote("3.6"), new TimeSignatureCommand(0, 5, 4));
    }

    [Fact]
    public void TimeSignature_WhoseBarIsNoLongerThanThePickup_IsRefused()
    {
        var score = PickupBeforeAHeldNote("3.6 3.6");
        var before = EditTestHelper.SavedContent(score);

        var result = new TimeSignatureCommand(0, 2, 4).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The pickup bar is not shorter than a 2/4 bar: take the pickup off or make it shorter first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    /// <summary>A band song of two guitars in one time signature; each track lists its bars.</summary>
    private static Score Duo(int beats, string first, string second) =>
        TestSongs.FromAlphaTex($"{Header}\\track \"A\" \\ts {beats} 4 :4 {first} | \\track \"B\" :4 {second} |");

    /// <summary>The bar holds nothing, as an empty bar of a Guitar Pro file: one stand-in beat of this length.</summary>
    private static Score Silent(Score score, int track, int bar, Duration standIn = Duration.Quarter)
    {
        var voice = score.Tracks[track].Staves[0].Bars[bar].Voices[0];
        voice.Beats.Clear();
        voice.AddBeat(new Beat { IsEmpty = true, Duration = standIn, Id = RhythmCommand.NextBeatId(score) });
        BarRules.Finish([voice.Bar]);
        return score;
    }

    /// <summary>The song position of every note of the track, a tied second part left out.</summary>
    private static List<double> NoteStarts(Score score, int track) =>
        [.. score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
            .Where(beat => beat.Notes.Any(note => !note.IsTieDestination))
            .Select(beat => beat.Voice.Bar.MasterBar.Start + beat.DisplayStart)];

    /// <summary>The change succeeds without a message, every note of both tracks keeps its place in time, and Undo and Redo give the same song.</summary>
    private static Score AssertLaidOutInTime(Func<Score> song, Func<IEditCommand> command)
    {
        var score = song();
        var before = Enumerable.Range(0, score.Tracks.Count).Select(track => NoteStarts(score, track)).ToList();

        var result = command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.All(before, (starts, track) => Assert.Equal(starts, NoteStarts(score, track)));
        Assert.Empty(BarRules.FindLengthProblems(score));
        AssertAligned(score);
        EditTestHelper.AssertUndoAndRedo(song(), command());
        return score;
    }

    private const string ThreeNotes = "0.6 2.6 3.6";
    private const string FourNotes = "0.6 2.6 3.6 5.6";

    [Theory]
    [InlineData(3, 4, 0, Duration.Quarter)]
    [InlineData(3, 4, 1, Duration.Sixteenth)]
    [InlineData(3, 4, 2, Duration.Quarter)]
    [InlineData(4, 3, 0, Duration.Sixteenth)]
    [InlineData(4, 3, 1, Duration.Quarter)]
    [InlineData(4, 3, 2, Duration.Sixteenth)]
    public void TimeSignature_ATrackWithAnEmptyBar_IsLaidOutWithTheOthers(int from, int to, int emptyBar, Duration standIn)
    {
        string bar = from == 3 ? ThreeNotes : FourNotes;
        string bars = string.Join(" | ", bar, bar, bar);

        AssertLaidOutInTime(() => Silent(Duo(from, bars, bars), 1, emptyBar, standIn), () => new TimeSignatureCommand(0, to, 4));
    }

    [Fact]
    public void TimeSignature_ASilentBarStaysEmpty()
    {
        string bars = string.Join(" | ", FourNotes, FourNotes, FourNotes);

        var score = AssertLaidOutInTime(() => Silent(Duo(4, bars, bars), 1, 1), () => new TimeSignatureCommand(0, 2, 4));

        var second = score.Tracks[1].Staves[0].Bars;
        Assert.Equal([false, false, true, true, false, false], second.Select(bar => bar.Voices[0].IsEmpty));
    }

    [Theory]
    [InlineData(3, 4)]
    [InlineData(4, 3)]
    public void TimeSignature_TracksThatAreEachSilentInAnotherBar_AreBothLaidOut(int from, int to)
    {
        string bar = from == 3 ? ThreeNotes : FourNotes;
        string bars = string.Join(" | ", bar, bar, bar);

        AssertLaidOutInTime(() => Silent(Silent(Duo(from, bars, bars), 0, 0), 1, 1), () => new TimeSignatureCommand(0, to, 4));
    }

    [Fact]
    public void TimeSignature_APickupInFrontAndATrackWithoutMusic()
    {
        Score Song()
        {
            var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" \\ac \\ts 3 4 :4 5.6 | 0.6 2.6 3.6 | 0.6 2.6 3.6 | \\track \"B\" :4 5.6 | 0.6 2.6 3.6 | 0.6 2.6 3.6 | \\track \"C\" :4 r | r r r | r r r |");
            return Silent(score, 1, 1);
        }

        var result = AssertLaidOutInTime(Song, () => new TimeSignatureCommand(0, 4, 4));

        Assert.DoesNotContain(ScoreFacts.AllNotes(result), note => note.Beat.Voice.Bar.Staff.Track.Index == 2);
    }

    [Theory]
    // A bar of two beats and a bar with a rest too much.
    [InlineData("0.6 2.6")]
    [InlineData("0.6 2.6 3.6 r")]
    public void TimeSignature_ABarThatIsShortOrHasARestTooMuch_KeepsTheTracksTogether(string oddBar)
    {
        var score = Duo(3, $"{ThreeNotes} | {ThreeNotes}", $"{oddBar} | {ThreeNotes}");
        var firstTrack = NoteStarts(score, 0);

        var result = new TimeSignatureCommand(0, 4, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(firstTrack[3..], NoteStarts(score, 1)[^3..]);
        Assert.Empty(BarRules.FindLengthProblems(score));
        EditTestHelper.AssertUndoAndRedo(Duo(3, $"{ThreeNotes} | {ThreeNotes}", $"{oddBar} | {ThreeNotes}"), new TimeSignatureCommand(0, 4, 4));
    }

    [Fact]
    public void TimeSignature_ABarWithANoteTooMuch_IsRefusedByName_AndChangesNothing()
    {
        var score = Duo(3, $"{ThreeNotes} | {ThreeNotes}", $"{FourNotes} | {ThreeNotes}");
        var before = EditTestHelper.SavedContent(score);

        var result = new TimeSignatureCommand(0, 4, 4).Apply(score);

        Assert.Equal("Bar 1 of B holds more than its time signature allows, so nothing was changed: shorten it first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ArrangeIntoBars_OverTwoTracks_FillsAShortBarFirst()
    {
        Score Song() => Duo(4, $"{FourNotes} | {FourNotes}", $"0.6 2.6 | {FourNotes}");
        var everything = Enumerable.Range(0, 2).SelectMany(track => Enumerable.Range(0, 2).Select(bar => new SelectedItem(new BeatPosition(track, 0, bar, 0, 0), null))).ToList();

        AssertLaidOutInTime(Song, () => new ArrangeIntoBarsCommand(everything));
    }

    /// <summary>Notes, a sign, a sign, notes, notes and a pair of two-bar signs on the first track; the second plays on.</summary>
    private static Score WithRepeatSigns(int beats)
    {
        string bar = beats == 4 ? FourNotes : ThreeNotes;
        var score = Duo(beats, string.Join(" | ", bar, "r", "r", bar, bar, "r", "r"), string.Join(" | ", Enumerable.Repeat(bar, 7)));
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[1].SimileMark = SimileMark.Simple;
        bars[2].SimileMark = SimileMark.Simple;
        bars[5].SimileMark = SimileMark.FirstOfDouble;
        bars[6].SimileMark = SimileMark.SecondOfDouble;
        return Silent(Silent(Silent(Silent(score, 0, 1), 0, 2), 0, 5), 0, 6);
    }

    /// <summary>The pitch and song position of every note as played: a marked bar plays the bar it repeats.</summary>
    private static List<(double Start, int Pitch)> Played(Score score, int track) =>
        [.. score.Tracks[track].Staves[0].Bars.SelectMany(bar => SimileWriter.PlayedBar(bar).Voices[0].Beats.SelectMany(beat =>
            beat.Notes.Where(note => !note.IsTieDestination).Select(note => (bar.MasterBar.Start + beat.DisplayStart, (int)note.RealValue))))];

    [Theory]
    [InlineData(4, 3)]
    [InlineData(3, 4)]
    public void TimeSignature_BarsWithRepeatSigns_AreWrittenOut_AndSoundAsBefore(int from, int to)
    {
        var score = WithRepeatSigns(from);
        var first = Played(score, 0);
        var second = Played(score, 1);

        var result = new TimeSignatureCommand(0, to, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(first, Played(score, 0));
        Assert.Equal(second, Played(score, 1));
        EditTestHelper.AssertUndoAndRedo(WithRepeatSigns(from), new TimeSignatureCommand(0, to, 4));
    }

    [Fact]
    public void TimeSignature_AMarkedBarAfterTheRun_SoundsAsBefore()
    {
        Score Song()
        {
            var score = TestSongs.FromAlphaTex($"{Header}:4 {FourNotes} | \\ts 2 2 r.1 | \\ts 2 4 0.6.4 0.6 |");
            score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;
            return Silent(score, 0, 1);
        }

        var score = Song();
        var before = Played(score, 0).Select(note => note.Pitch).ToList();

        var result = new TimeSignatureCommand(0, 3, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Played(score, 0).Select(note => note.Pitch));
        EditTestHelper.AssertUndoAndRedo(Song(), new TimeSignatureCommand(0, 3, 4));
    }

    /// <summary>A bar of four notes and two bars with the percent sign after it.</summary>
    private static Score NotesSignSign()
    {
        var score = TestSongs.FromAlphaTex($"{Header}:4 {FourNotes} | r.1 | r.1 |");
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[1].SimileMark = SimileMark.Simple;
        bars[2].SimileMark = SimileMark.Simple;
        return score;
    }

    /// <summary>The pitches each bar plays, bar by bar.</summary>
    private static List<string> PlayedBars(Score score, int track = 0) =>
        [.. score.Tracks[track].Staves[0].Bars.Select(bar => string.Join(" ", SimileWriter.PlayedBar(bar).Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)))];

    private static void AssertPlayedAfter(IEditCommand command, params string[] expected)
    {
        var score = NotesSignSign();

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, PlayedBars(score));
        Assert.Equal(expected, PlayedBars(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void RepeatSigns_InsertDeleteAndDuplicateTrack_LeaveTheMusicOfTheOldBars()
    {
        string notes = PlayedBars(NotesSignSign())[0];

        AssertPlayedAfter(new InsertBarsCommand(1, 1), notes, "", notes, notes);
        AssertPlayedAfter(new DeleteBarsCommand(0, 0), notes, notes);
        AssertPlayedAfter(new DuplicateTrackCommand(0), notes, notes, notes);
        var copied = NotesSignSign();
        Assert.True(new DuplicateTrackCommand(0).Apply(copied).Success);
        Assert.Equal([notes, notes, notes], PlayedBars(copied, 1));

        EditTestHelper.AssertUndoAndRedo(NotesSignSign(), new InsertBarsCommand(1, 1));
        EditTestHelper.AssertUndoAndRedo(NotesSignSign(), new DeleteBarsCommand(0, 0));
        EditTestHelper.AssertUndoAndRedo(NotesSignSign(), new DuplicateTrackCommand(0));
    }

    [Fact]
    public void RepeatSigns_NewPartAndPrintOfTheMarkedBars_KeepTheirMusic()
    {
        string notes = PlayedBars(NotesSignSign())[0];
        List<SelectedItem> marked = [new(new BeatPosition(0, 0, 1, 0, 0), null), new(new BeatPosition(0, 0, 2, 0, 0), null)];

        var part = NewPart.Build(NotesSignSign(), marked, out string problem);

        Assert.Equal("", problem);
        Assert.Equal([notes, notes], PlayedBars(part!));
        Assert.Equal([notes, notes], PlayedBars(ScoreReader.Load(SongParts.PrintableBytes(NotesSignSign(), null, (2, 3)))));
    }

    [Fact]
    public void RepeatSigns_DuplicateSectionThatStartsWithASign_WritesTheCopyOut()
    {
        Score Song()
        {
            var score = NotesSignSign();
            Assert.True(new SetSectionCommand(1, new SectionMarker("A", "Verse")).Apply(score).Success);
            return score;
        }

        var score = Song();
        string notes = PlayedBars(score)[0];

        var result = new DuplicateSectionCommand(1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([notes, notes, notes, notes, notes], PlayedBars(score));
        Assert.Equal(SimileMark.None, score.Tracks[0].Staves[0].Bars[3].SimileMark);
        EditTestHelper.AssertUndoAndRedo(Song(), new DuplicateSectionCommand(1));
    }

    [Fact]
    public void RepeatSigns_DuplicateSection_AWrittenOutCopyKeepsTheSoundChangeAndTextOfTheMarkedBar()
    {
        var score = NotesSignSign();
        Assert.True(new SetSectionCommand(1, new SectionMarker("A", "Verse")).Apply(score).Success);
        var marked = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0];
        marked.Automations.Add(new Automation { Type = AutomationType.Volume, Value = 8 });
        marked.Text = "softer";

        Assert.True(new DuplicateSectionCommand(1).Apply(score).Success);

        var copy = score.Tracks[0].Staves[0].Bars[4].Voices[0].Beats[0];
        Assert.Equal("softer", copy.Text);
        Assert.Equal(8, copy.Automations.Single(automation => automation.Type == AutomationType.Volume).Value);
    }

    [Fact]
    public void RepeatSigns_DoubleStaff_GivesTheSignsToTheNewStaff()
    {
        Score Song()
        {
            var score = TestSongs.FromAlphaTex($"{Header}\\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | r.1 | r.1 |");
            score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;
            score.Tracks[0].Staves[0].Bars[2].SimileMark = SimileMark.Simple;
            return score;
        }

        var score = Song();

        var result = new SetStavesCommand(0, true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([SimileMark.None, SimileMark.Simple, SimileMark.Simple], score.Tracks[0].Staves[1].Bars.Select(bar => bar.SimileMark));
        EditTestHelper.AssertUndoAndRedo(Song(), new SetStavesCommand(0, true));
    }

    private static Score EightFullBars(string after = "") =>
        TestSongs.FromAlphaTex($"{Header}:4 {string.Join(" | ", Enumerable.Repeat(FourNotes, 8))} |{after}");

    [Theory]
    [InlineData("", 9)]
    [InlineData(" \\ts 3 4 :4 0.6 0.6 0.6 |", 10)]
    public void TimeSignature_ShorterAgain_TakesOutOnlyTheBarsThatBecameEmpty(string after, int bars)
    {
        var score = EightFullBars(after);
        Assert.True(new TimeSignatureCommand(2, 2, 4).Apply(score).Success);
        var between = EditTestHelper.SavedContent(score);
        var back = new TimeSignatureCommand(3, 4, 4);

        var result = back.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(bars, score.MasterBars.Count);
        Assert.NotEmpty(score.Tracks[0].Staves[0].Bars[8].Voices[0].Beats.SelectMany(beat => beat.Notes));
        Assert.Equal("", OutputValidator.CheckRepeats(score));
        back.Undo(score);
        Assert.Equal(between, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("jump", "a jump or sign")]
    [InlineData("ending", "a repeat or ending")]
    [InlineData("swing", "a swing or free time change")]
    public void TimeSignature_AnEmptiedBarWithSomethingOfItsOwn_Stays_AndIsNamed(string own, string words)
    {
        var score = TestSongs.FromAlphaTex($"{Header}\\ts 2 4 :4 {string.Join(" | ", Enumerable.Repeat("0.6 2.6", 5))} |");
        var last = score.MasterBars[4];
        if (own == "jump")
        {
            last.AddDirection(Direction.JumpDaCapoAlFine);
        }
        else if (own == "ending")
        {
            last.AlternateEndings = 2;
        }
        else
        {
            last.TripletFeel = TripletFeel.Triplet8th;
        }

        var result = new TimeSignatureCommand(0, 4, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains($"Bar 5 has {words}", result.Message, StringComparison.Ordinal);
        Assert.Equal(5, score.MasterBars.Count);
    }

    [Fact]
    public void TimeSignature_EmptyBarsThePersonHadStay()
    {
        var score = TestSongs.FromAlphaTex($"{Header}\\ts 2 4 :4 0.6 2.6 | 0.6 2.6 | 0.6 2.6 | 0.6 2.6 | r r | r r |");

        var result = new TimeSignatureCommand(0, 4, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, score.MasterBars.Count);
    }

    [Fact]
    public void TimeSignature_ASoundChangeMovesWithItsNote_AndTheEmptiedBarsStillGo()
    {
        var score = TestSongs.FromAlphaTex($"{Header}\\ts 2 4 :4 {string.Join(" | ", Enumerable.Repeat("0.6 2.6", 5))} |");
        score.Tracks[0].Staves[0].Bars[4].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 8 });

        Assert.True(new TimeSignatureCommand(0, 4, 4).Apply(score).Success);

        Assert.Equal(3, score.MasterBars.Count);
        var moved = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0];
        Assert.Equal(8, moved.Automations.Single(automation => automation.Type == AutomationType.Volume).Value);
    }

    [Fact]
    public void DeleteBars_TheSoundGoesOnTheBeatThatIsHeard_WhenTheNextBarUsesOnlyVoiceTwo()
    {
        var score = TestSongs.FromAlphaTex($"{Header}:4 {FourNotes} | {FourNotes} | r.1 | \\voice r.1 | r.1 | {FourNotes} |");
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[1].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 8 });
        var unused = bars[2].Voices[0];
        unused.Beats.Clear();
        unused.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter, Id = RhythmCommand.NextBeatId(score) });
        BarRules.Finish([bars[2]]);

        Assert.True(new DeleteBarsCommand(1, 1).Apply(score).Success);

        var heard = score.Tracks[0].Staves[0].Bars[1].Voices[1].Beats[0];
        Assert.Equal(8, heard.Automations.Single(automation => automation.Type == AutomationType.Volume).Value);
    }

    // ----- A first ending belongs to a repeat -----

    private static readonly string TwelveBars = Header + ":4 " + string.Concat(Enumerable.Repeat("0.6 2.6 3.6 0.6 | ", 12));

    private static Score Applied(params IEditCommand[] commands)
    {
        var score = TestSongs.FromAlphaTex(TwelveBars);
        Assert.All(commands, command => Assert.True(command.Apply(score).Success));
        return score;
    }

    [Theory]
    [InlineData(false, "The ending at bar 5 needs a repeat end after it.")]
    [InlineData(true, "Bar 5 is in no repeat, so it cannot be a first ending.")]
    public void Ending_OnTheBarAfterARepeatWithAnEnding_IsRefused(bool hasLaterRepeat, string sentence)
    {
        var score = Applied(RepeatCommand.End(3, 2), RepeatCommand.Start(0, true), new EndingCommand(3, 3, 1));
        if (hasLaterRepeat)
        {
            Assert.True(RepeatCommand.End(11, 2).Apply(score).Success);
            Assert.True(RepeatCommand.Start(8, true).Apply(score).Success);
        }

        var before = EditTestHelper.SavedContent(score);

        var result = new EndingCommand(4, 4, 1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Ending_InsideEachOfTwoRepeats_AndMarkedBarByBar_Works()
    {
        var score = Applied(RepeatCommand.End(3, 2), RepeatCommand.Start(0, true), RepeatCommand.End(11, 2), RepeatCommand.Start(8, true));

        List<int> endingBars = [2, 3, 11];

        Assert.All(endingBars, bar => Assert.True(new EndingCommand(bar, bar, 1).Apply(score).Success));
    }

    [Fact]
    public void Repeat_CanStillBeAddedToASongWithFirstAndSecondEndings()
    {
        var score = Applied(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 2, 2));

        Assert.True(RepeatCommand.End(7, 2).Apply(score).Success);
        Assert.True(RepeatCommand.Start(5, true).Apply(score).Success);
    }

    // ----- A choice that is tried and then changed starts from the song before the first try -----

    private const string OtherMeter = Header + ":4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | \\ts 3 4 5.6 6.6 7.6 | 8.6 7.6 6.6 |";
    private const string OtherKey = Header + ":4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | \\ks D 5.6 6.6 7.6 8.6 | \\ks D 8.6 7.6 6.6 5.6 |";
    private const string TripletInTheStretch = Header + ":4 0.6 2.6 3.6 0.6 | :8 0.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 0.6 2.6 3.6 | 2.6 2.6 2.6 2.6 | " +
        "\\ts 3 4 5.6 6.6 7.6 | 8.6 7.6 6.6 |";

    private static EditorScreen ScreenOf(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static void Choose(EditorScreen screen, IEditCommand command)
    {
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
    }

    private static SelectedItem FirstBeatOfBar(int bar) => new(new BeatPosition(0, 0, bar, 0, 0), null);

    /// <summary>Loudness p from bar 4 on, f before it.</summary>
    private static Score SoftFromBarFour()
    {
        var score = TestSongs.FromAlphaTex(OtherMeter);
        Assert.True(new DynamicCommand([FirstBeatOfBar(3)], DynamicValue.P).Apply(score).Success);
        return score;
    }

    [Theory]
    [InlineData(OtherMeter, false)]
    [InlineData(OtherMeter, true)]
    [InlineData(TripletInTheStretch, false)]
    public void TimeSignature_TriedAndSetBack_GivesTheOldBytes(string song, bool isRemoved)
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(song));
        var before = EditTestHelper.SavedContent(screen.Score);
        Choose(screen, new TimeSignatureCommand(1, 3, 4));
        var tried = EditTestHelper.SavedContent(screen.Score);

        Choose(screen, isRemoved ? TimeSignatureCommand.Remove(1) : new TimeSignatureCommand(1, 4, 4));

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(tried, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.NotNull(screen.Cursor.CurrentBeat);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Key_TriedAndSetBack_GivesTheOldBytes(bool isRemoved)
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(OtherKey));
        var before = EditTestHelper.SavedContent(screen.Score);
        Choose(screen, new KeySignatureCommand(1, new MusicalKey(2, 2)));

        Choose(screen, isRemoved ? KeySignatureCommand.Remove(1) : new KeySignatureCommand(1, new MusicalKey(0, 0)));

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Loudness_TriedAndSetBack_GivesTheOldBytes(bool isRemoved)
    {
        using var screen = ScreenOf(SoftFromBarFour());
        var before = EditTestHelper.SavedContent(screen.Score);
        Choose(screen, new DynamicCommand([FirstBeatOfBar(1)], DynamicValue.P));

        Choose(screen, new DynamicCommand([FirstBeatOfBar(1)], isRemoved ? null : DynamicValue.F));

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AThirdChoice_StartsFromTheSongBeforeTheFirst_AndUndoAndRedoWalkThroughEach()
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(OtherMeter));
        var states = new List<Dictionary<string, string>> { EditTestHelper.SavedContent(screen.Score) };
        foreach (var (beats, unit) in new[] { (3, 4), (2, 4), (4, 4) })
        {
            Choose(screen, new TimeSignatureCommand(1, beats, unit));
            states.Add(EditTestHelper.SavedContent(screen.Score));
        }

        Assert.Equal(states[0], states[3]);
        for (int state = 2; state >= 0; state--)
        {
            Assert.True(screen.Undo().Success);
            Assert.Equal(states[state], EditTestHelper.SavedContent(screen.Score));
        }

        for (int state = 1; state <= 3; state++)
        {
            Assert.True(screen.Redo().Success);
            Assert.Equal(states[state], EditTestHelper.SavedContent(screen.Score));
        }
    }

    [Fact]
    public void AFirstChoiceThatRunsIntoALaterStretch_SaysWhichBarsNowBelongToIt()
    {
        using var meter = ScreenOf(TestSongs.FromAlphaTex(OtherMeter));
        using var key = ScreenOf(TestSongs.FromAlphaTex(OtherKey));

        var meterResult = meter.Apply(new TimeSignatureCommand(1, 3, 4));
        var keyResult = key.Apply(new KeySignatureCommand(1, new MusicalKey(2, 2)));

        Assert.Contains("Bars 2 to 6 are all in 3/4 now, because 3/4 stood at bar 4 already. A new time signature at bar 2 changes them all.", meterResult.Message);
        Assert.Equal("Bars 2 to 5 are all in D major now, because D major stood at bar 4 already. A new key at bar 2 changes them all.", keyResult.Message);
    }

    [Fact]
    public void AnEditBetweenTwoChoices_GivesTheResultOfAPlainChoice()
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(OtherMeter));
        Choose(screen, new TimeSignatureCommand(1, 3, 4));
        Choose(screen, new DynamicCommand([FirstBeatOfBar(0)], DynamicValue.PP));

        Choose(screen, new TimeSignatureCommand(1, 4, 4));

        Assert.All(screen.Score.MasterBars.Skip(1), masterBar => Assert.Equal(4, (int)masterBar.TimeSignatureNumerator));
        Assert.Equal(3, screen.History.UndoSteps);
    }

    [Fact]
    public void AChoiceAtAnotherBar_IsAPlainOne()
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(OtherKey));
        var plain = TestSongs.FromAlphaTex(OtherKey);
        Assert.True(new KeySignatureCommand(1, new MusicalKey(2, 2)).Apply(plain).Success);
        Assert.True(new KeySignatureCommand(2, new MusicalKey(0, 0)).Apply(plain).Success);

        Choose(screen, new KeySignatureCommand(1, new MusicalKey(2, 2)));
        Choose(screen, new KeySignatureCommand(2, new MusicalKey(0, 0)));

        // Two songs opened apart have other note ids, so the keys and the notes are compared and not the saved files.
        Assert.Equal(plain.MasterBars.Select(bar => bar.KeySignature), screen.Score.MasterBars.Select(bar => bar.KeySignature));
        Assert.Equal(EditTestHelper.NoteFacts(plain), EditTestHelper.NoteFacts(screen.Score));
    }

    [Fact]
    public void LoudnessOnOtherNotes_IsAPlainChoice()
    {
        using var screen = ScreenOf(SoftFromBarFour());
        var plain = SoftFromBarFour();
        Assert.True(new DynamicCommand([FirstBeatOfBar(1)], DynamicValue.P).Apply(plain).Success);
        Assert.True(new DynamicCommand([FirstBeatOfBar(2)], DynamicValue.F).Apply(plain).Success);

        Choose(screen, new DynamicCommand([FirstBeatOfBar(1)], DynamicValue.P));
        Choose(screen, new DynamicCommand([FirstBeatOfBar(2)], DynamicValue.F));

        // Compared by their marks and notes, because two songs opened apart have other note ids.
        Assert.Equal(ScoreFacts.AllNotes(plain).Select(note => note.Dynamics), ScoreFacts.AllNotes(screen.Score).Select(note => note.Dynamics));
        Assert.Equal(EditTestHelper.NoteFacts(plain), EditTestHelper.NoteFacts(screen.Score));
    }

    [Theory]
    [InlineData("time signature")]
    [InlineData("key")]
    [InlineData("clef")]
    [InlineData("loudness")]
    public void TheSameChoiceTwice_IsRefusedAsThereAlready_AndAddsNoStep(string kind)
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(OtherMeter));
        IEditCommand Choice() => kind switch
        {
            "time signature" => new TimeSignatureCommand(1, 3, 4),
            "key" => new KeySignatureCommand(1, new MusicalKey(2, 2)),
            "clef" => new SetClefCommand(0, 1, Clef.F4, Ottavia.Regular),
            _ => new DynamicCommand([FirstBeatOfBar(1)], DynamicValue.P),
        };
        Choose(screen, Choice());
        var tried = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Choice());

        Assert.False(result.Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(tried, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ARefusedSecondChoice_LeavesTheFirstChoiceThere()
    {
        using var screen = ScreenOf(TestSongs.FromAlphaTex(OtherMeter));
        var before = EditTestHelper.SavedContent(screen.Score);
        Choose(screen, new TimeSignatureCommand(1, 3, 4));
        var tried = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new TimeSignatureCommand(1, 5, 3));

        Assert.False(result.Success);
        Assert.Equal(tried, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATimeSignatureThatTookASlurOff_SetBack_BringsTheSlurBack()
    {
        var score = TestSongs.FromAlphaTex(OtherMeter);
        score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[3].IsLegatoOrigin = true;
        using var screen = ScreenOf(score);
        var before = EditTestHelper.SavedContent(screen.Score);
        Choose(screen, new TimeSignatureCommand(1, 3, 4));
        Assert.DoesNotContain(screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats), beat => beat.IsLegatoOrigin);

        Choose(screen, new TimeSignatureCommand(1, 4, 4));

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    // ----- Second and third endings -----

    private const string SixBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    private static Score SixBarsWith(params IEditCommand[] commands)
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        foreach (var command in commands)
        {
            var result = command.Apply(score);
            Assert.True(result.Success, result.Message);
        }

        return score;
    }

    private static string PlayedOrder(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    private static string EndingsAndCounts(Score score) =>
        $"{string.Join(",", score.MasterBars.Select(masterBar => (int)masterBar.AlternateEndings))} x {string.Join(",", score.MasterBars.Select(masterBar => (int)masterBar.RepeatCount))}";

    [Fact]
    public void Ending_ASecondEndingOfTwoBarsAfterAFirstOfOne_IsSavedAndPlayed()
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1));
        EditTestHelper.AssertUndoAndRedo(score, new EndingCommand(2, 3, 2));

        Assert.True(new EndingCommand(2, 3, 2).Apply(score).Success);

        var reopened = Reopened(score);
        Assert.Equal("0,1,2,2,0,0 x 0,2,0,0,0,0", EndingsAndCounts(reopened));
        Assert.Equal("1 2 1 3 4 5 6", PlayedOrder(reopened));
    }

    [Fact]
    public void Ending_ASecondEndingRightAfterARepeatEndWithoutAFirstMark_BelongsToThatRepeat()
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true));

        var result = new EndingCommand(2, 2, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0,0,2,0,0,0 x 0,2,0,0,0,0", EndingsAndCounts(Reopened(score)));
    }

    [Fact]
    public void Ending_ASecondEndingAfterAFirstThatIsMarkedOnItsFirstBarOnly_Works()
    {
        var score = SixBarsWith(RepeatCommand.End(2, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1));

        var result = new EndingCommand(3, 3, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 2 3 1 4 5 6", PlayedOrder(score));
    }

    [Fact]
    public void Ending_AThirdEndingRaisesEveryRepeatEndOfItsRepeat_InTheSameStep()
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 2, 2), RepeatCommand.End(2, 2));
        EditTestHelper.AssertUndoAndRedo(score, new EndingCommand(3, 3, 4));

        Assert.True(new EndingCommand(3, 3, 4).Apply(score).Success);

        var reopened = Reopened(score);
        Assert.Equal("0,1,2,4,0,0 x 0,3,3,0,0,0", EndingsAndCounts(reopened));
        Assert.Equal("1 2 1 3 1 4 5 6", PlayedOrder(reopened));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ending_RaisesNoCountOfAnotherRepeat(bool hasStartSign)
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), RepeatCommand.End(4, 2));
        if (hasStartSign)
        {
            Assert.True(RepeatCommand.Start(3, true).Apply(score).Success);
        }

        var result = new EndingCommand(2, 2, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0,0,4,0,0,0 x 0,3,0,0,2,0", EndingsAndCounts(score));
    }

    [Fact]
    public void Ending_KeepsACountAbove99()
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1));
        score.MasterBars[1].RepeatCount = 100;

        var result = new EndingCommand(2, 2, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(100, (int)score.MasterBars[1].RepeatCount);
    }

    [Fact]
    public void Ending_TakenOffAndPutBack_KeepsTheRepeatAndItsCount()
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 3, 2));
        var before = EditTestHelper.SavedContent(score);

        Assert.True(new EndingCommand(2, 3, 0).Apply(score).Success);

        Assert.Equal("0,1,0,0,0,0 x 0,2,0,0,0,0", EndingsAndCounts(score));
        Assert.True(score.MasterBars[0].IsRepeatStart);
        Assert.True(new EndingCommand(2, 3, 2).Apply(score).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Ending_ForALaterTimeOnABarInNoRepeat_BeforeAnotherRepeat_IsRefused()
    {
        var score = SixBarsWith(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), RepeatCommand.End(5, 2), RepeatCommand.Start(4, true));
        var before = EditTestHelper.SavedContent(score);

        var result = new EndingCommand(3, 3, 2).Apply(score);

        Assert.Equal("Bar 4 is in no repeat, so it cannot be an ending.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeletingEveryBarOfAPickupSong_LeavesOneFullBarOfRests()
    {
        const string song = Header + "\\track \"A\" \\ac :16 3.6 3.6 3.6 3.6 | :4 0.6 2.6 3.6 5.6 |";
        var score = TestSongs.FromAlphaTex(song);

        Assert.True(new DeleteBarsCommand(0, 1).Apply(score).Success);

        var masterBar = Assert.Single(score.MasterBars);
        Assert.False(masterBar.IsAnacrusis);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.All(beats, beat => Assert.Empty(beat.Notes));
        Assert.Equal(3840, beats.Sum(BarRules.WrittenLength));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new DeleteBarsCommand(0, 1));
    }

    /// <summary>A repeat from bar 1: bars 2 and 3 are the first ending, bars 4 and 5 the second.</summary>
    private static Score RepeatWithTwoLongEndings()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |");
        var bars = score.MasterBars;
        bars[0].IsRepeatStart = true;
        bars[1].AlternateEndings = 1;
        bars[2].AlternateEndings = 1;
        bars[2].RepeatCount = 2;
        bars[3].AlternateEndings = 2;
        bars[4].AlternateEndings = 2;
        score.RebuildRepeatGroups();
        return score;
    }

    private static string Endings(Score score) => string.Join(" ", score.MasterBars.Select(bar => (int)bar.AlternateEndings));

    [Theory]
    [InlineData(2, "0 1 1 1 2 2")]
    [InlineData(4, "0 1 1 2 2 2")]
    [InlineData(1, "0 0 1 1 2 2")]
    [InlineData(3, "0 1 1 0 2 2")]
    [InlineData(5, "0 1 1 2 2 0")]
    public void ABarInsertedInsideAnEnding_IsPartOfIt_AndOneAtItsEdgeIsNot(int beforeBar, string endings)
    {
        var score = RepeatWithTwoLongEndings();

        Assert.True(new InsertBarsCommand(beforeBar, 1).Apply(score).Success);

        Assert.Equal(endings, Endings(score));
        EditTestHelper.AssertUndoRestoresBytes(RepeatWithTwoLongEndings(), new InsertBarsCommand(beforeBar, 1));
    }

    [Fact]
    public void SplittingABarInsideAnEnding_LeavesBothPartsInIt()
    {
        var score = RepeatWithTwoLongEndings();

        var result = new SplitBarCommand(new BeatPosition(0, 0, 3, 0, 2)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0 1 1 2 2 2", Endings(score));
    }

    [Fact]
    public void TimeSignature_ADeadSlapPushedIntoANewBar_StaysThere_AndARealRestGoes()
    {
        const string song = ":4 0.6 r r r |";
        var score = WithDeadSlaps(song, 3);

        var result = new TimeSignatureCommand(0, 3, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, score.MasterBars.Count);
        Assert.True(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].DeadSlapped);
        EditTestHelper.AssertUndoRestoresBytes(WithDeadSlaps(song, 3), new TimeSignatureCommand(0, 3, 4));
        var rests = WithDeadSlaps(song);
        Assert.True(new TimeSignatureCommand(0, 3, 4).Apply(rests).Success);
        Assert.Single(rests.MasterBars);
    }

    [Fact]
    public void RepeatStart_InsideALaterEnding_IsRefused_AlsoWhenAnotherRepeatWasWrongBefore()
    {
        var score = TestSongs.FromAlphaTex(Header + string.Join(" ", Enumerable.Repeat(":4 0.6 2.6 3.6 5.6 |", 9)));
        var bars = score.MasterBars;
        bars[0].IsRepeatStart = true;
        bars[1].AlternateEndings = 1;
        bars[2].AlternateEndings = 1;
        bars[2].RepeatCount = 2;
        bars[3].AlternateEndings = 2;
        bars[4].AlternateEndings = 2;
        bars[6].RepeatCount = 2;
        // The older fault: an ending for a third pass of a repeat that plays twice.
        bars[7].IsRepeatStart = true;
        bars[8].AlternateEndings = 4;
        bars[8].RepeatCount = 2;
        score.RebuildRepeatGroups();
        var before = EditTestHelper.SavedContent(score);

        var result = RepeatCommand.Start(4, true).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("The repeat that starts at bar 5 begins inside the ending at bar 2", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeleteFirstBars_TheCarriedSoundKeepsTheWrittenOctaveThatWasChosen_AsChangeSoundDoes()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :1 r | r | r |");
        var staff = score.Tracks[0].Staves[0];
        // Written as it sounds: not the usual octave of a guitar.
        staff.DisplayTranspositionPitch = 0;
        staff.Bars[1].Voices[0].Beats[0].Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 0));
        var history = new EditHistory(score);

        Assert.True(history.Do(new DeleteBarsCommand(0, 1)).Success);

        Assert.Equal(0, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(0, (int)score.Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.True(history.Undo().Success);
        Assert.Equal(25, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(0, (int)score.Tracks[0].Staves[0].DisplayTranspositionPitch);
    }
}

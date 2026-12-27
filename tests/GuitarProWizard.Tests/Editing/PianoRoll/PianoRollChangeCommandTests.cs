using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollChangeCommandTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 3840;
    private const int LowestString = 1;
    private const int OpenLowE = 40;
    private const int OpenLowA = 45;
    private const int PitchOfB2 = 47;
    private const int TooHighPitch = 128;
    private const int NoStringCanPlay = 20;
    private const int MiddleC = 60;
    private const int E4 = 64;

    private static EditorScreen Screen(string bars, string header = "") =>
        new(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" {header} . " + (bars.StartsWith(':') ? bars : ":4 " + bars)), "", SongPlace.New, [], []));

    private static EditorScreen KeysScreen(string bars) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Keys\" \\instrument 0 " + bars), "", SongPlace.New, [], []));

    private static SelectedItem Item(int bar, int beat, int noteKey = LowestString) => new(new BeatPosition(0, 0, bar, 0, beat), noteKey);

    private static RollChangeCommand Command(IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions) =>
        new(0, 0, 0, removals, additions, "Test change");

    private static RollNoteChange NewNote(long start, int ticks, int pitch, int? velocity = null) => new(start, ticks, ticks, pitch, Velocity: velocity);

    private static RollNoteChange Copied(SelectedItem from, long start, int ticks, int pitch, int? velocity = null) =>
        new(start, ticks, ticks, pitch, from, Velocity: velocity);

    private static Voice VoiceOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0];

    /// <summary>The bar's beats as "start+length:pitches" (r = rest, ~ = tied from the note before), one text per beat, so a test checks note by note.</summary>
    private static string Describe(Score score, int bar)
    {
        var parts = new List<string>();
        int cursor = 0;
        foreach (var beat in VoiceOf(score, bar).Beats)
        {
            int length = (int)beat.DisplayDuration;
            string what = beat.Notes.Count == 0 ? "r" : string.Join(",", beat.Notes.Select(note => (note.IsTieDestination ? "~" : "") + (int)note.RealValue));
            parts.Add($"{cursor}+{length}:{what}");
            cursor += length;
        }

        return string.Join(" ", parts);
    }

    private static Beat BeatStartingAt(Score score, int bar, int start)
    {
        int cursor = 0;
        foreach (var beat in VoiceOf(score, bar).Beats)
        {
            if (cursor == start)
            {
                return beat;
            }

            cursor += (int)beat.DisplayDuration;
        }

        throw new InvalidOperationException($"No beat starts at {start} in bar {bar + 1}.");
    }

    private static Note NoteAt(Score score, int bar, int start, int pitch) =>
        BeatStartingAt(score, bar, start).Notes.Single(note => (int)note.RealValue == pitch);

    /// <summary>The note a selection item names (a guitar item's key is the string).</summary>
    private static Note NoteOf(Score score, SelectedItem item)
    {
        var position = item.Position;
        var beat = score.Tracks[position.Track].Staves[position.Staff].Bars[position.Bar].Voices[position.Voice].Beats[position.Beat];
        return beat.Notes.Single(note => (int)note.String == item.NoteKey);
    }

    private static void AssertDone(EditResult result) => Assert.True(result.Success, result.Message);

    [Fact]
    public void Add_ANote_IsOneUndoStepAndUndoAndRedoGiveTheSameSong()
    {
        var screen = Screen(":1 r |");
        var score = screen.Score;
        var before = EditTestHelper.SavedContent(score);

        AssertDone(screen.Apply(Command([], [NewNote(Quarter, Quarter, OpenLowA)])));
        var after = EditTestHelper.SavedContent(score);

        Assert.Equal("0+960:r 960+960:45 1920+1920:r", Describe(score, 0));
        AssertDone(screen.Undo());
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        AssertDone(screen.Redo());
        Assert.Equal(after, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Add_ANote_UndoRestoresTheSavedBytesAndRedoRepeatsTheApply()
    {
        EditTestHelper.AssertUndoRestoresBytes(Screen("0.6 r r r |").Score, Command([], [NewNote(Quarter, Quarter, OpenLowA)]));
        EditTestHelper.AssertRedoRepeatsApply(Screen("0.6 r r r | r r r r |").Score, Command([], [NewNote(BarTicks - Quarter, 2 * Quarter, OpenLowA)]));
    }

    [Fact]
    public void Add_TwoNotes_PlacedListsTheirItemsInTheOrderOfTheAdditions()
    {
        var screen = Screen(":1 r |");
        var command = Command([], [NewNote(2 * Quarter, Quarter, OpenLowA), NewNote(0, Quarter, OpenLowE)]);

        AssertDone(screen.Apply(command));

        Assert.Equal(2, command.Placed.Count);
        Assert.Equal(OpenLowA, (int)NoteOf(screen.Score, command.Placed[0]).RealValue);
        Assert.Equal(OpenLowE, (int)NoteOf(screen.Score, command.Placed[1]).RealValue);
        Assert.Equal(new BeatPosition(0, 0, 0, 0, 2), command.Placed[0].Position);
    }

    [Fact]
    public void Delete_ANote_LeavesARestAndNothingElseMoves()
    {
        var screen = Screen("0.6 2.6 3.6 0.6 |");

        AssertDone(screen.Apply(Command([Item(0, 1)], [])));

        Assert.Equal("0+960:40 960+960:r 1920+960:43 2880+960:40", Describe(screen.Score, 0));
    }

    [Fact]
    public void Delete_AWholeTieChain_ByItsFirstNote_EmptiesBothBars()
    {
        var screen = Screen(":1 r | r |");
        var score = screen.Score;
        AssertDone(screen.Apply(Command([], [NewNote(BarTicks - Quarter, 2 * Quarter, OpenLowA)])));
        Assert.Equal("0+2880:r 2880+960:45", Describe(score, 0));
        Assert.Equal("0+960:~45 960+960:r 1920+1920:r", Describe(score, 1));

        AssertDone(screen.Apply(Command([Item(0, 1, ChainString(score))], [])));

        Assert.Equal("0+3840:r", Describe(score, 0));
        Assert.Equal("0+3840:r", Describe(score, 1));
    }

    private static int ChainString(Score score) => (int)NoteAt(score, 0, BarTicks - Quarter, OpenLowA).String;

    [Fact]
    public void Move_ANoteInTimeAndPitch_TakesItsTechniqueAndExactVelocityAlong()
    {
        var screen = Screen("0.6 2.6 {pm} 3.6 0.6 |");
        var score = screen.Score;
        NotePerformances.Set(NoteAt(score, 0, Quarter, OpenLowE + 2), new NotePerformance(Velocity: 99));
        var from = Item(0, 1);

        AssertDone(screen.Apply(Command([from], [Copied(from, Quarter + Eighth, Eighth, PitchOfB2)])));

        Assert.Equal("0+960:40 960+480:r 1440+480:47 1920+960:43 2880+960:40", Describe(score, 0));
        var moved = NoteAt(score, 0, Quarter + Eighth, PitchOfB2);
        Assert.True(moved.IsPalmMute);
        Assert.Equal(99, NotePerformances.Get(moved)?.Velocity);
        Assert.Equal(2, (int)moved.String);
        Assert.Equal(2, (int)moved.Fret);
    }

    [Fact]
    public void Move_ANoteInTimeOnly_KeepsItsStringFretAndHammerOn()
    {
        var screen = Screen("0.6 {h} 2.6 3.6 0.6 |");
        var from = Item(0, 0);

        AssertDone(screen.Apply(Command([from], [Copied(from, Eighth, Eighth, OpenLowE)])));

        Assert.Equal("0+480:r 480+480:40 960+960:42 1920+960:43 2880+960:40", Describe(screen.Score, 0));
        var moved = NoteAt(screen.Score, 0, Eighth, OpenLowE);
        Assert.True(moved.IsHammerPullOrigin);
        Assert.Equal(LowestString, (int)moved.String);
        Assert.Equal(0, (int)moved.Fret);
    }

    [Fact]
    public void Resize_LongerAcrossABarLine_WritesTiedNotes()
    {
        var screen = Screen("r r r 0.6 | r r r r |");
        var from = Item(0, 3);

        AssertDone(screen.Apply(Command([from], [Copied(from, 3 * Quarter, 2 * Quarter, OpenLowE)])));

        Assert.Equal("0+2880:r 2880+960:40", Describe(screen.Score, 0));
        Assert.Equal("0+960:~40 960+960:r 1920+1920:r", Describe(screen.Score, 1));
        Assert.Same(NoteAt(screen.Score, 0, 3 * Quarter, OpenLowE), NoteAt(screen.Score, 1, 0, OpenLowE).TieOrigin);
    }

    [Fact]
    public void Resize_Shorter_FillsTheRestWithRests()
    {
        var screen = Screen(":2 0.6 r |");
        var from = Item(0, 0);

        AssertDone(screen.Apply(Command([from], [Copied(from, 0, Quarter, OpenLowE)])));

        Assert.Equal("0+960:40 960+960:r 1920+1920:r", Describe(screen.Score, 0));
    }

    [Fact]
    public void Resize_ShorterThanATiedChain_RemovesTheTieAndEmptiesTheSecondBar()
    {
        var screen = Screen("r r r 0.6 | r r r r |");
        AssertDone(screen.Apply(Command([Item(0, 3)], [NewNote(3 * Quarter, 2 * Quarter, OpenLowE)])));
        var from = Item(0, 1);

        AssertDone(screen.Apply(Command([from], [Copied(from, 3 * Quarter, Quarter, OpenLowE)])));

        Assert.EndsWith("2880+960:40", Describe(screen.Score, 0));
        Assert.Equal("0+3840:r", Describe(screen.Score, 1));
    }

    [Fact]
    public void Copy_KeepsTheOriginalAndAddsTheCopyWithItsEffects()
    {
        var screen = Screen("0.6 {pm} r r r |");
        var from = Item(0, 0);

        AssertDone(screen.Apply(Command([], [Copied(from, 2 * Quarter, Quarter, OpenLowE)])));

        Assert.Equal("0+960:40 960+960:r 1920+960:40 2880+960:r", Describe(screen.Score, 0));
        Assert.True(NoteAt(screen.Score, 0, 0, OpenLowE).IsPalmMute);
        Assert.True(NoteAt(screen.Score, 0, 2 * Quarter, OpenLowE).IsPalmMute);
    }

    [Fact]
    public void Change_InABarWithATuplet_IsRefusedWithItsSentenceAndNothingChanges()
    {
        var screen = Screen("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        var score = screen.Score;
        var tuplet = BeatStartingAt(score, 1, 0);
        tuplet.TupletNumerator = 3;
        tuplet.TupletDenominator = 2;
        var before = EditTestHelper.SavedContent(score);

        var result = screen.Apply(Command([Item(1, 1)], []));

        Assert.False(result.Success);
        Assert.Contains("Bar 2 has a tuplet", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Add_APitchOf128_IsRefusedByNameAndNothingChanges()
    {
        var screen = Screen(":1 r |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Command([], [NewNote(0, Quarter, TooHighPitch)]));

        Assert.False(result.Success);
        Assert.Contains("128", result.Message);
        Assert.Contains("bar 1", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Move_OnAGuitar_ToAPitchNoStringCanPlay_IsRefusedAndNothingChanges()
    {
        var screen = Screen("0.6 2.6 3.6 0.6 |");
        var before = EditTestHelper.SavedContent(screen.Score);
        var from = Item(0, 1);

        var result = screen.Apply(Command([from], [Copied(from, Quarter, Quarter, NoStringCanPlay)]));

        Assert.False(result.Success);
        Assert.Contains("is lower than the lowest string of this track", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Add_ANoteToAGuitar_GetsAStringByTheFretChoice()
    {
        var screen = Screen(":1 r |");

        AssertDone(screen.Apply(Command([], [NewNote(0, Quarter, OpenLowA)])));

        var note = NoteAt(screen.Score, 0, 0, OpenLowA);
        Assert.InRange((int)note.String, 1, 6);
        Assert.InRange((int)note.Fret, 0, 24);
    }

    [Fact]
    public void Add_ANoteWithNoNoteBefore_KeepsTheDefaultDynamicAndNoExactVelocity()
    {
        var screen = Screen(":1 r |");

        AssertDone(screen.Apply(Command([], [NewNote(Quarter, Quarter, OpenLowA)])));

        var note = NoteAt(screen.Score, 0, Quarter, OpenLowA);
        Assert.Null(NotePerformances.Get(note)?.Velocity);
        Assert.Equal(DynamicValue.F, note.Beat.Dynamics);
    }

    [Fact]
    public void Add_ANoteAfterANoteWithAnExactVelocity_TakesThatVelocityAndTheNearestDynamic()
    {
        var screen = Screen("0.6 r r r |");
        NotePerformances.Set(NoteAt(screen.Score, 0, 0, OpenLowE), new NotePerformance(Velocity: 50));

        AssertDone(screen.Apply(Command([], [NewNote(2 * Quarter, Quarter, OpenLowA)])));

        var note = NoteAt(screen.Score, 0, 2 * Quarter, OpenLowA);
        Assert.Equal(50, NotePerformances.Get(note)?.Velocity);
        Assert.Equal(DynamicValue.P, note.Beat.Dynamics);
        Assert.Equal(DynamicValue.P, note.Dynamics);
    }

    [Fact]
    public void Add_ANoteAfterANoteWithOnlyADynamic_TakesThatDynamic()
    {
        var screen = Screen("0.6 r r r |");
        BeatStartingAt(screen.Score, 0, 0).Dynamics = DynamicValue.PP;
        BeatStartingAt(screen.Score, 0, 0).Notes[0].Dynamics = DynamicValue.PP;

        AssertDone(screen.Apply(Command([], [NewNote(2 * Quarter, Quarter, OpenLowA)])));

        var note = NoteAt(screen.Score, 0, 2 * Quarter, OpenLowA);
        Assert.Null(NotePerformances.Get(note)?.Velocity);
        Assert.Equal(DynamicValue.PP, note.Beat.Dynamics);
    }

    [Fact]
    public void Move_AGhostNoteToAnEmptyBeat_LeavesItsMark()
    {
        var screen = Screen("3.6{g} r r r |");

        AssertDone(screen.Apply(Command([Item(0, 0)], [Copied(Item(0, 0), 2 * Quarter, Quarter, 43)])));

        var note = NoteAt(screen.Score, 0, 2 * Quarter, 43);
        Assert.Equal(DynamicValue.F, note.Beat.Dynamics);
        Assert.True(note.IsGhost);
        Assert.Null(NotePerformances.Get(note)?.Velocity);
        Assert.True(screen.Undo().Success);
        Assert.Equal(DynamicValue.F, NoteAt(screen.Score, 0, 0, 43).Beat.Dynamics);
    }

    [Theory]
    [InlineData(20, DynamicValue.PPP)]
    [InlineData(100, DynamicValue.F)]
    [InlineData(127, DynamicValue.FFF)]
    public void Add_ANoteWithAVelocity_GetsThatExactVelocityAndTheNearestDynamic(int velocity, DynamicValue dynamics)
    {
        var screen = Screen(":1 r |");

        AssertDone(screen.Apply(Command([], [NewNote(0, Quarter, OpenLowA, velocity)])));

        var note = NoteAt(screen.Score, 0, 0, OpenLowA);
        Assert.Equal(velocity, NotePerformances.Get(note)?.Velocity);
        Assert.Equal(dynamics, note.Beat.Dynamics);
    }

    [Fact]
    public void Add_ANoteWithAVelocityOf0_IsRefusedAndNothingChanges()
    {
        var screen = Screen(":1 r |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Command([], [NewNote(0, Quarter, OpenLowA, 0)]));

        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Move_ANoteOntoABeatWithNotes_LeavesThatBeatsDynamicAlone()
    {
        var screen = Screen("0.6 2.6 3.6 0.6 |");
        BeatStartingAt(screen.Score, 0, 2 * Quarter).Dynamics = DynamicValue.PP;
        var from = Item(0, 1);

        AssertDone(screen.Apply(Command([from], [Copied(from, 2 * Quarter, Quarter, OpenLowE + 7, 120)])));

        Assert.Equal(DynamicValue.PP, BeatStartingAt(screen.Score, 0, 2 * Quarter).Dynamics);
    }

    [Fact]
    public void Add_ANoteAcrossABarLineOnAPianoChord_TiesEachNoteToItsOwnPitch()
    {
        var screen = KeysScreen(":1 r | r |");
        var score = screen.Score;

        AssertDone(screen.Apply(Command([], [NewNote(BarTicks - Quarter, 2 * Quarter, MiddleC), NewNote(BarTicks - Quarter, 2 * Quarter, E4)])));

        Assert.Equal("0+2880:r 2880+960:60,64", Describe(score, 0));
        Assert.Equal("0+960:~60,~64 960+960:r 1920+1920:r", Describe(score, 1));
        foreach (int pitch in new[] { MiddleC, E4 })
        {
            var second = NoteAt(score, 1, 0, pitch);
            Assert.Same(NoteAt(score, 0, BarTicks - Quarter, pitch), second.TieOrigin);
            Assert.Equal(pitch, (int)second.TieOrigin!.RealValue);
        }
    }

    [Fact]
    public void Add_ANoteAcrossABarLineOnAPiano_SurvivesUndoAndRedo()
    {
        var command = Command([], [NewNote(BarTicks - Quarter, 2 * Quarter, MiddleC)]);
        EditTestHelper.AssertUndoRestoresBytes(KeysScreen(":1 r | r |").Score, command);
        EditTestHelper.AssertRedoRepeatsApply(KeysScreen(":1 r | r |").Score, Command([], [NewNote(BarTicks - Quarter, 2 * Quarter, MiddleC)]));
    }

    [Fact]
    public void Add_AndMove_SaveAsGuitarProAndMidiAndOpenAgainTheSame()
    {
        var screen = Screen("0.6 2.6 3.6 0.6 | r r r r |");
        var score = screen.Score;
        AssertDone(screen.Apply(Command([], [NewNote(BarTicks + Quarter, Quarter, OpenLowA)])));
        var from = Item(0, 1);
        AssertDone(screen.Apply(Command([from], [Copied(from, Quarter + Eighth, Eighth, PitchOfB2)])));

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(reopened));
        Assert.Equal("", OutputValidator.CheckMidi(MidiWriter.ToBytes(score)));
        Assert.Equal("", OutputValidator.CheckMidi(MidiWriter.ToBytes(reopened)));
        Assert.Equal(OpenLowA, (int)NoteAt(reopened, 1, Quarter, OpenLowA).RealValue);
        Assert.Equal(PitchOfB2, (int)NoteAt(reopened, 0, Quarter + Eighth, PitchOfB2).RealValue);
    }

    [Fact]
    public void Add_AndMove_AssertSavedAsAndAssertSavesAsMidiAgree()
    {
        EditTestHelper.AssertSavedAs(
            Screen(":1 r |").Score,
            Command([], [NewNote(Quarter, Quarter, OpenLowA)]),
            "\\title \"T\" . :4 r 0.5 r.2 |");
        EditTestHelper.AssertSavesAsMidi(Screen("0.6 2.6 3.6 0.6 |").Score, Command([Item(0, 1)], [Copied(Item(0, 1), Quarter + Eighth, Eighth, PitchOfB2)]));
    }

    [Theory]
    [InlineData(7, 4, 16)]
    [InlineData(9, 8, 32)]
    [InlineData(13, 8, 32)]
    public void Move_ASoftNoteOntoALoudChordAfterALongGroup_LeavesTheChordsDynamic(int count, int into, int duration)
    {
        string group = string.Join(" ", Enumerable.Repeat($"3.6{{tu ({count} {into})}}", count));
        var screen = Screen($":{duration} {group} :4 (0.6 0.5){{dy ff}} 9.4{{dy p}} r |");
        var soft = Item(0, count + 1, 3);

        var result = screen.Apply(Command([soft], [Copied(soft, Quarter, Quarter, 59)]));

        Assert.True(result.Success, result.Message);
        var chord = VoiceOf(screen.Score, 0).Beats[count];
        Assert.Equal(3, chord.Notes.Count);
        Assert.Equal(DynamicValue.FF, chord.Dynamics);
    }

    [Fact]
    public void Move_TheNoteAfterAHeldNoteBehindASeptuplet_KeepsTheMarkOfItsMiddlePiece()
    {
        string group = string.Join(" ", Enumerable.Repeat("3.6{tu 7}", 7));
        var screen = Screen($":16 {group} :4 5.6 :8 -.6{{v}} :16 -.6 r :4 7.6 |");
        var after = Item(0, 11);

        var result = screen.Apply(Command([after], [Copied(after, 3 * Quarter, Eighth, 47)]));

        Assert.True(result.Success, result.Message);
        Assert.NotEqual(VibratoType.None, VoiceOf(screen.Score, 0).Beats[8].Notes[0].Vibrato);
    }

    // ----- Loudness goes with the notes (R6-U07-001) -----

    private const string SoftAndLoudDrums = "\\track \"Drums\" \\instrument percussion :8 36{dy p} 38{dy f} 36{dy p} 38{dy f} :2 r |";
    private const string SoftAndLoudGuitar = ":8 0.6{dy p} 2.6{dy f} 3.6{dy p} 0.6{dy f} :2 r |";

    private static EditorScreen SoftAndLoud(bool isDrum) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + (isDrum ? SoftAndLoudDrums : SoftAndLoudGuitar)), "", SongPlace.New, [], []));

    private static SelectedItem FirstNoteOfBeat(Score score, int beat) =>
        new(new BeatPosition(0, 0, 0, 0, beat), Selection.NoteKey(VoiceOf(score, 0).Beats[beat].Notes[0]));

    /// <summary>The notes of bar 1 as "start+length:loudness", so a tied cut or a changed loudness shows.</summary>
    private static string Loudness(Score score)
    {
        var parts = new List<string>();
        int cursor = 0;
        foreach (var beat in VoiceOf(score, 0).Beats)
        {
            int length = (int)beat.DisplayDuration;
            parts.AddRange(beat.Notes.Select(note => $"{cursor}+{length}:{(note.IsTieDestination ? "~" : "")}{note.Dynamics}"));
            cursor += length;
        }

        return string.Join(" ", parts);
    }

    private static RollChangeCommand MoveAll(Score score, int ticks)
    {
        var notes = RollKeyEdits.EditedNotes(RollModel.Build(score, 0, 0));
        var removals = notes.Select(note => note.Item).ToList();
        var additions = notes.Select(note => Copied(note.Item, note.Start + ticks, note.WrittenTicks, note.Pitch)).ToList();
        return Command(removals, additions);
    }

    [Theory]
    [InlineData(false, Eighth)]
    [InlineData(false, Eighth / 2)]
    [InlineData(true, Eighth)]
    [InlineData(true, Eighth / 2)]
    public void Move_SoftAndLoudNotes_EachKeepsItsLoudnessAndStaysOneEighth(bool isDrum, int ticks)
    {
        var screen = SoftAndLoud(isDrum);

        AssertDone(screen.Apply(MoveAll(screen.Score, ticks)));

        string expected = $"{ticks}+480:P {ticks + 480}+480:F {ticks + 960}+480:P {ticks + 1440}+480:F";
        Assert.Equal(expected, Loudness(screen.Score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_SoftAndLoudNotesByASixteenth_UndoRestoresTheSavedBytes(bool isDrum) =>
        EditTestHelper.AssertUndoRestoresBytes(SoftAndLoud(isDrum).Score, MoveAll(SoftAndLoud(isDrum).Score, Eighth / 2));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReverseOrder_OfSoftAndLoudNotes_TakesTheLoudnessAlong(bool isDrum)
    {
        var screen = SoftAndLoud(isDrum);
        var model = RollModel.Build(screen.Score, 0, 0);

        var result = RollOperations.FlipBackToFront(screen.Score, model, RollKeyEdits.SelectAll(model));
        AssertDone(screen.Apply(result.Command!));

        Assert.Equal("0+480:F 480+480:P 960+480:F 1440+480:P", Loudness(screen.Score));
    }

    // Only on a guitar track: a drum track cannot stretch (FR-D10).
    [Fact]
    public void Stretch_OfSoftAndLoudNotes_TakesTheLoudnessAlong()
    {
        var screen = SoftAndLoud(isDrum: false);
        var model = RollModel.Build(screen.Score, 0, 0);
        var all = RollKeyEdits.SelectAll(model);
        var box = RollNoteBox.Of(RollKeyEdits.EditedNotes(model))!;

        var result = RollOperations.StretchBox(screen.Score, model, all, box with { EndTick = 2 * box.EndTick });
        AssertDone(screen.Apply(result.Command!));

        var loudness = VoiceOf(screen.Score, 0).Beats.SelectMany(beat => beat.Notes).Select(note => note.Dynamics);
        Assert.Equal([DynamicValue.P, DynamicValue.F, DynamicValue.P, DynamicValue.F], loudness);
    }

    [Fact]
    public void Move_ANoteFromOverAHeldNote_LeavesTheTiedPieceAsLoudAsItsNote()
    {
        var screen = Screen("3.5{dy p} (-.5 0.1){dy ff} r r |");
        var score = screen.Score;
        var high = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), Selection.NoteKey(VoiceOf(score, 0).Beats[1].Notes.Single(note => !note.IsTieDestination)));

        AssertDone(screen.Apply(Command([high], [Copied(high, 3 * Quarter, Quarter, E4)])));

        Assert.Equal("0+960:P 960+960:~P 2880+960:FF", Loudness(score));
    }

    [Fact]
    public void Up_OnALoudBeatWhoseNoteHasASoftExactVelocity_LeavesTheMark()
    {
        var screen = Screen("0.6{dy f} r r r |");
        var score = screen.Score;
        NotePerformances.Set(VoiceOf(score, 0).Beats[0].Notes[0], new NotePerformance(Velocity: 40));
        var note = FirstNoteOfBeat(score, 0);

        AssertDone(screen.Apply(Command([note], [Copied(note, 0, Quarter, OpenLowE + 1)])));

        Assert.Equal(DynamicValue.F, VoiceOf(score, 0).Beats[0].Dynamics);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void Move_TwoNotesOntoOneFreePlace_TheLoudestCountsInEitherOrder(int first, int second)
    {
        var screen = Screen("0.6{dy f} 2.5{dy p} r r |");
        var score = screen.Score;
        SelectedItem[] notes = [FirstNoteOfBeat(score, 0), FirstNoteOfBeat(score, 1)];
        int[] pitches = [OpenLowE, PitchOfB2];

        AssertDone(screen.Apply(Command(
            [notes[first], notes[second]],
            [Copied(notes[first], 2 * Quarter, Quarter, pitches[first]), Copied(notes[second], 2 * Quarter, Quarter, pitches[second])])));

        Assert.Equal(DynamicValue.F, BeatStartingAt(score, 0, 2 * Quarter).Dynamics);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void Move_AMarkedAndAnExactNoteOntoOneFreePlace_TheMarkCounts(int first, int second)
    {
        var screen = Screen("0.6{dy p} 2.5{dy p} r r |");
        var score = screen.Score;
        NotePerformances.Set(VoiceOf(score, 0).Beats[1].Notes[0], new NotePerformance(Velocity: 127));
        SelectedItem[] notes = [FirstNoteOfBeat(score, 0), FirstNoteOfBeat(score, 1)];
        int[] pitches = [OpenLowE, PitchOfB2];

        AssertDone(screen.Apply(Command(
            [notes[first], notes[second]],
            [Copied(notes[first], 2 * Quarter, Quarter, pitches[first]), Copied(notes[second], 2 * Quarter, Quarter, pitches[second])])));

        Assert.Equal(DynamicValue.P, BeatStartingAt(score, 0, 2 * Quarter).Dynamics);
    }

    // ----- Notes shorter than a 64th (R1-C10-016) -----

    [Theory]
    [InlineData("0.6 0.5 0.6 0.5")]
    [InlineData("0.6 1.6 2.6 3.6")]
    public void Change_InABarWithUntouched128ths_IsRefusedAndSaysWhy(string shortNotes)
    {
        var screen = Screen($":128 {shortNotes} :4 3.6 r r |");
        var score = screen.Score;
        var before = EditTestHelper.SavedContent(score);
        var moved = FirstNoteOfBeat(score, 4);

        var result = screen.Apply(Command([moved], [Copied(moved, 2 * Quarter, Quarter, OpenLowE + 3)]));

        Assert.False(result.Success);
        Assert.Equal("Bar 1 has notes shorter than a 64th, which the piano roll cannot write again, so nothing was changed.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Change_InABarWithKeptGroupsOf64ths_IsDoneAndTheGroupsStay()
    {
        string groups = string.Concat(Enumerable.Repeat("0.6{tu 3} ", 3)) + string.Concat(Enumerable.Repeat("2.6{tu 5} ", 5));
        var screen = Screen($":64 {groups} :4 3.6 r r |");
        var score = screen.Score;
        var moved = FirstNoteOfBeat(score, 8);

        AssertDone(screen.Apply(Command([moved], [Copied(moved, 2 * Quarter, Quarter, OpenLowE + 3)])));

        Assert.Equal([3, 3, 3, 5, 5, 5, 5, 5], VoiceOf(score, 0).Beats.Where(beat => beat.TupletNumerator > 1).Select(beat => (int)beat.TupletNumerator));
    }

    /// <summary>A quarter chord at mf whose lowest or highest note got its own exact velocity in the velocity lane.</summary>
    private static (EditorScreen Screen, List<SelectedItem> Chord, int ExactPitch) ChordWithOneExactNote(bool isHighest, int velocity)
    {
        // Not on the bar line: Duplicate after then puts the copy right behind the chord.
        var screen = Screen("r (0.6 2.5 2.4){dy mf} r r |");
        var notes = VoiceOf(screen.Score, 0).Beats[1].Notes.OrderBy(note => note.RealValue).ToList();
        var exact = isHighest ? notes[^1] : notes[0];
        NotePerformances.Set(exact, new NotePerformance(Velocity: velocity));
        var chord = notes.Select(note => new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), Selection.NoteKey(note))).ToList();
        return (screen, chord, (int)exact.RealValue);
    }

    private static void AssertTheOtherNotesKeepMezzoForte(Score score, int start, int exactPitch, int velocity)
    {
        var beat = BeatStartingAt(score, 0, start);
        Assert.Equal(DynamicValue.MF, beat.Dynamics);
        Assert.All(beat.Notes, note => Assert.Equal((int)note.RealValue == exactPitch ? velocity : (int?)null, NotePerformances.Get(note)?.Velocity));
    }

    [Theory]
    [InlineData("move", false, 120)]
    [InlineData("move", true, 120)]
    [InlineData("move", false, 30)]
    [InlineData("move", true, 30)]
    [InlineData("duplicate", true, 120)]
    [InlineData("duplicate", false, 30)]
    [InlineData("paste", true, 120)]
    [InlineData("paste", false, 30)]
    [InlineData("split", true, 120)]
    [InlineData("split", false, 30)]
    [InlineData("chop", true, 120)]
    [InlineData("chop", false, 30)]
    public void AChordWithOneExactNote_KeepsTheLoudnessOfTheOtherNotes(string operation, bool isHighest, int velocity)
    {
        var (screen, chord, exactPitch) = ChordWithOneExactNote(isHighest, velocity);
        var score = screen.Score;
        var model = RollModel.Build(score, 0, 0);
        (IEditCommand command, int start) = operation switch
        {
            "move" => (Command(chord, [.. chord.Select(item => Copied(item, 3 * Quarter, Quarter, PitchOf(score, item)))]), 3 * Quarter),
            "duplicate" => (RollOperations.DuplicateAfter(score, model, chord, Quarter).Command!, 2 * Quarter),
            "paste" => (RollOperations.PasteAt(model, RollOperations.Copy(score, model, chord), 3 * Quarter).Command!, 3 * Quarter),
            "split" => (RollOperations.SplitAtGrid(score, model, chord, Eighth).Command!, Quarter + Eighth),
            _ => (RollOperations.Chop(score, model, chord, 2).Command!, Quarter + Eighth),
        };

        AssertDone(screen.Apply(command));

        AssertTheOtherNotesKeepMezzoForte(score, start, exactPitch, velocity);
    }

    private static int PitchOf(Score score, SelectedItem item) =>
        (int)Selection.NoteByKey(Selection.Find(score, item.Position)!, item.NoteKey!.Value)!.RealValue;

    [Fact]
    public void Move_ADrumBeatWithASoftHiHatToAnEmptyBeat_KeepsTheKickForte()
    {
        var screen = new EditorScreen(new EditorSong(
            TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 (36 42){dy f} r r r |"), "", SongPlace.New, [], []));
        var score = screen.Score;
        var notes = VoiceOf(score, 0).Beats[0].Notes.ToList();
        NotePerformances.Set(notes[1], new NotePerformance(Velocity: 40));
        var hits = notes.Select(note => new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), Selection.NoteKey(note))).ToList();

        AssertDone(screen.Apply(Command(hits, [Copied(hits[0], 2 * Quarter, Quarter, 36), Copied(hits[1], 2 * Quarter, Quarter, 42)])));

        Assert.Equal(DynamicValue.F, BeatStartingAt(score, 0, 2 * Quarter).Dynamics);
    }

    [Fact]
    public void Move_AChordOfExactNotesOnly_TakesTheDynamicOfTheLoudest()
    {
        var screen = Screen("(0.6 2.5){dy mf} r r r |");
        var score = screen.Score;
        var notes = VoiceOf(score, 0).Beats[0].Notes.OrderBy(note => note.RealValue).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(Velocity: 30));
        NotePerformances.Set(notes[1], new NotePerformance(Velocity: 127));
        var chord = notes.Select(note => new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), Selection.NoteKey(note))).ToList();

        AssertDone(screen.Apply(Command(chord, [Copied(chord[0], 2 * Quarter, Quarter, OpenLowE), Copied(chord[1], 2 * Quarter, Quarter, PitchOfB2)])));

        Assert.Equal(DynamicValue.FFF, BeatStartingAt(score, 0, 2 * Quarter).Dynamics);
    }
}

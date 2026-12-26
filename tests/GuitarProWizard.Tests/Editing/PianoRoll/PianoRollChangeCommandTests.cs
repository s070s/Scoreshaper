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
        Assert.Contains("cannot be played", result.Message);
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
}

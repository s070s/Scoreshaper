using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollVoiceLayoutTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 3840;
    private const int LowestString = 1;
    private const int OpenLowE = 40;
    private const int OpenLowA = 45;
    private const int SomeHigherPitch = 52;

    private static Score Song(string bars, string timeSignature = "")
    {
        string withDuration = bars.StartsWith(':') ? bars : ":4 " + bars;
        return TestSongs.FromAlphaTex($"\\title \"T\" {timeSignature} . {withDuration}");
    }

    private static Voice VoiceOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0];

    private static VoiceLayout ReadAll(Score score) => VoiceLayout.Read(score, 0, 0, 0, 0, score.MasterBars.Count - 1);

    private static long BarStart(Score score, int bar) => (long)score.MasterBars[bar].Start;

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

    [Fact]
    public void ReadThenWrite_WithoutChange_KeepsEveryBeatOfEveryBar()
    {
        var score = Song("0.6 2.6 3.6 0.6 | :8 5.6 5.6 r r :4 3.6 r |");
        var before = Enumerable.Range(0, 2).Select(bar => VoiceOf(score, bar).Beats.ToList()).ToList();
        var layout = ReadAll(score);

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Empty(result.ChangedBars);
        for (int bar = 0; bar < 2; bar++)
        {
            Assert.True(before[bar].SequenceEqual(VoiceOf(score, bar).Beats), $"bar {bar + 1} kept its beat objects");
        }
    }

    [Fact]
    public void Read_GivesEachNoteItsStartLengthPitchAndString()
    {
        var layout = ReadAll(Song("0.6 2.6 3.6 0.6 |"));

        Assert.Equal(4, layout.Notes.Count);
        var second = layout.Notes[1];
        Assert.Equal(Quarter, second.Start);
        Assert.Equal(Quarter, second.WrittenTicks);
        Assert.Equal(Quarter, second.SoundTicks);
        Assert.Equal(OpenLowE + 2, second.Pitch);
        Assert.Equal(LowestString, second.StringNumber);
        Assert.Null(layout.Refusal);
    }

    [Theory]
    [InlineData("0.6 2.6 3.6 0.6 |")]
    [InlineData(":4 0.6 :8 2.6 3.6 :2 5.6 |")]
    [InlineData(":4 0.6 {d} :8 2.6 :4 3.6 3.6 | :8 r 3.6 r 3.6 :4 5.6 r |")]
    public void Write_WhenForcedToRewrite_ReproducesTheSameNotes(string bars)
    {
        var score = Song(bars);
        int barCount = score.MasterBars.Count;
        var expected = Enumerable.Range(0, barCount).Select(bar => Describe(score, bar)).ToList();
        var oldBeats = VoiceOf(score, 0).Beats.ToList();
        var layout = ReadAll(score);
        layout.RewriteEveryBar = true;

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal(barCount, result.ChangedBars.Count);
        Assert.Equal(expected, Enumerable.Range(0, barCount).Select(bar => Describe(score, bar)));
        Assert.False(oldBeats.Intersect(VoiceOf(score, 0).Beats).Any(), "the bar's beats were made again");
    }

    [Fact]
    public void Write_ANoteAddedToAnEmptyBar_IsSurroundedByRestsThatFillTheBar()
    {
        var score = Song(":1 r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(BarStart(score, 0) + Quarter, Quarter, OpenLowA));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal([0], result.ChangedBars);
        Assert.Equal("0+960:r 960+960:45 1920+1920:r", Describe(score, 0));
        var placed = Assert.Single(result.Placed);
        Assert.Equal(new BeatPosition(0, 0, 0, 0, 1), placed.Position);
        Assert.Equal(placed.Note.StringNumber, placed.NoteKey);
    }

    [Fact]
    public void Write_ANoteAcrossABarLine_BecomesTwoTiedNotes()
    {
        var score = Song(":1 r | r |");
        var layout = VoiceLayout.Read(score, 0, 0, 0, 0, 1);
        layout.Notes.Add(PlacedNote.New(BarTicks - Quarter, 2 * Quarter, OpenLowA, LowestString));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal([0, 1], result.ChangedBars);
        Assert.Equal("0+2880:r 2880+960:45", Describe(score, 0));
        Assert.Equal("0+960:~45 960+960:r 1920+1920:r", Describe(score, 1));
        var first = NoteAt(score, 0, 2880, OpenLowA);
        var second = NoteAt(score, 1, 0, OpenLowA);
        Assert.Same(first, second.TieOrigin);
        Assert.Same(second, first.TieDestination);

        // Reading the bars again gives one note of the whole chain, even from the first bar alone.
        var again = VoiceLayout.Read(score, 0, 0, 0, 0, 0);
        Assert.Equal(1, again.LastBar);
        var chain = Assert.Single(again.Notes);
        Assert.Equal(BarTicks - Quarter, chain.Start);
        Assert.Equal(2 * Quarter, chain.WrittenTicks);
    }

    [Theory]
    [InlineData(25, 960, 25)]
    [InlineData(-25, 960, -25)]
    [InlineData(40, 1020, -20)]
    public void Write_AnOffGridNote_GetsTheNearest64thAndATimingOffsetOfAtMostHalfOne(int shift, int writtenStart, int offset)
    {
        var score = Song(":1 r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(BarStart(score, 0) + Quarter + shift, Quarter, OpenLowA, LowestString));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        var note = NoteAt(score, 0, writtenStart, OpenLowA);
        Assert.Equal(offset, NotePerformances.Get(note)?.OffsetTicks ?? 0);
        Assert.InRange(Math.Abs(offset), 0, 30);
        Assert.Null(NotePerformances.Get(note)?.LengthTicks);
    }

    [Fact]
    public void Write_AChordWithTwoLengths_IsOneBeatAndTheShorterNoteKeepsItsSoundLength()
    {
        var score = Song(":1 r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(0, 2 * Quarter, OpenLowA));
        layout.Notes.Add(PlacedNote.New(0, Quarter, SomeHigherPitch));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal("0+1920:45,52 1920+1920:r", Describe(score, 0));
        Assert.Null(NotePerformances.Get(NoteAt(score, 0, 0, OpenLowA))?.LengthTicks);
        Assert.Equal(Quarter, NotePerformances.Get(NoteAt(score, 0, 0, SomeHigherPitch))?.LengthTicks);
        Assert.Equal(2, result.Placed.Count);
    }

    [Fact]
    public void Write_AStrummedChordThatDidNotChange_StaysOneBeatWithItsOffsetsWhenAnotherNoteIsAdded()
    {
        var score = Song("(0.6 0.5 0.4 0.3) r r r |");
        var strummed = BeatStartingAt(score, 0, 0).Notes.OrderBy(note => note.RealValue).ToList();
        for (int index = 0; index < strummed.Count; index++)
        {
            NotePerformances.Set(strummed[index], new NotePerformance(OffsetTicks: index * 20));
        }

        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(2 * Quarter, Quarter, SomeHigherPitch));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal("0+960:40,45,50,55 960+960:r 1920+960:52 2880+960:r", Describe(score, 0));
        var offsets = BeatStartingAt(score, 0, 0).Notes.OrderBy(note => note.RealValue).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0);
        Assert.Equal([0, 20, 40, 60], offsets);
    }

    [Fact]
    public void Write_ANoteStartedOverASamePitchNote_ShortensTheEarlierOne()
    {
        var score = Song("0.6 r r r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(Eighth, Quarter, OpenLowE));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal("0+480:40 480+960:40 1440+480:r 1920+1920:r", Describe(score, 0));
    }

    [Fact]
    public void Write_ANoteStartedOverADifferentPitchNote_ShortensTheEarlierOneAndMakesNoSecondVoice()
    {
        var score = Song("0.6 r r r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(Eighth, Quarter, OpenLowE + 7));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal("0+480:40 480+960:47 1440+480:r 1920+1920:r", Describe(score, 0));
        Assert.Single(score.Tracks[0].Staves[0].Bars[0].Voices);
    }

    [Fact]
    public void Write_RemovingEveryNoteOfABar_LeavesAWholeBarRestAndTheOtherBarAlone()
    {
        var score = Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        var secondBar = VoiceOf(score, 1).Beats.ToList();
        var layout = ReadAll(score);
        layout.Notes.RemoveAll(note => note.Start < BarTicks);

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal([0], result.ChangedBars);
        Assert.Equal("0+3840:r", Describe(score, 0));
        Assert.True(secondBar.SequenceEqual(VoiceOf(score, 1).Beats));
    }

    [Fact]
    public void Write_In34_GroupsRestsByTheQuarterBeat()
    {
        var score = Song(":4 0.6 2.6 3.6 |", "\\ts 3 4");
        var layout = ReadAll(score);
        layout.Notes.RemoveAll(note => note.Start >= Quarter);
        Assert.True(layout.Write(score).Success);
        Assert.Equal("0+960:40 960+960:r 1920+960:r", Describe(score, 0));

        layout.Notes.Clear();
        Assert.True(layout.Write(score).Success);
        Assert.Equal("0+2880:r", Describe(score, 0));
    }

    [Fact]
    public void Write_In68_GroupsRestsByTheDottedQuarterBeat()
    {
        var score = Song(":8 0.6 1.6 2.6 3.6 4.6 5.6 |", "\\ts 6 8");
        var layout = ReadAll(score);
        layout.Notes.RemoveAll(note => note.Start >= Eighth);
        Assert.True(layout.Write(score).Success);
        Assert.Equal("0+480:40 480+960:r 1440+1440:r", Describe(score, 0));

        layout.Notes.Clear();
        Assert.True(layout.Write(score).Success);
        Assert.Equal("0+2880:r", Describe(score, 0));
    }

    [Fact]
    public void Write_ABeatDynamicAndTextStayAtTheirTimeWhenTheNoteMoves()
    {
        var score = Song("0.6 2.6 3.6 0.6 |");
        var marked = BeatStartingAt(score, 0, Quarter);
        marked.Dynamics = DynamicValue.PP;
        marked.Text = "soft";
        var layout = ReadAll(score);
        layout.Notes[1] = layout.Notes[1] with { Start = Quarter + Eighth, WrittenTicks = Eighth, SoundTicks = Eighth };

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        Assert.Equal("0+960:40 960+480:r 1440+480:42 1920+960:43 2880+960:40", Describe(score, 0));
        var restAtTheMarkedTime = BeatStartingAt(score, 0, Quarter);
        Assert.Equal(DynamicValue.PP, restAtTheMarkedTime.Dynamics);
        Assert.Equal("soft", restAtTheMarkedTime.Text);
        Assert.NotEqual(DynamicValue.PP, BeatStartingAt(score, 0, Quarter + Eighth).Dynamics);
    }

    [Fact]
    public void Write_AMovedNoteTakesItsVelocityAlong()
    {
        var score = Song("0.6 2.6 3.6 0.6 |");
        NotePerformances.Set(NoteAt(score, 0, Quarter, OpenLowE + 2), new NotePerformance(Velocity: 99, Keyswitch: 24));
        var layout = ReadAll(score);
        layout.Notes[1] = layout.Notes[1] with { Start = Quarter + Eighth, WrittenTicks = Eighth, SoundTicks = Eighth };

        Assert.True(layout.Write(score).Success);

        var moved = NotePerformances.Get(NoteAt(score, 0, Quarter + Eighth, OpenLowE + 2));
        Assert.Equal(99, moved?.Velocity);
        Assert.Equal(24, moved?.Keyswitch);
    }

    [Fact]
    public void Write_ATupletInTheRange_IsRefusedAndNothingChanges()
    {
        var score = Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        var tuplet = BeatStartingAt(score, 1, 0);
        tuplet.TupletNumerator = 3;
        tuplet.TupletDenominator = 2;
        var before = VoiceOf(score, 0).Beats.ToList();
        var layout = ReadAll(score);

        Assert.Equal(SkipReason.Tuplet, layout.Refusal);
        layout.Notes.RemoveAt(layout.Notes.Count - 1);
        var result = layout.Write(score);

        Assert.False(result.Success);
        Assert.Contains("tuplet", result.Problem);
        Assert.True(before.SequenceEqual(VoiceOf(score, 0).Beats));
    }

    [Fact]
    public void Write_AGraceNoteInTheRange_IsRefused()
    {
        var score = Song("0.6 2.6 3.6 0.6 |");
        BeatStartingAt(score, 0, 0).GraceType = GraceType.OnBeat;

        var layout = ReadAll(score);

        Assert.Equal(SkipReason.Grace, layout.Refusal);
        layout.Notes.RemoveAt(layout.Notes.Count - 1);
        Assert.False(layout.Write(score).Success);
    }

    [Fact]
    public void Write_ANoteThatRunsPastTheLastBar_IsRefusedAndNothingChanges()
    {
        var score = Song(":1 r | r |");
        var before = VoiceOf(score, 0).Beats.ToList();
        var layout = VoiceLayout.Read(score, 0, 0, 0, 0, 0);
        layout.Notes.Add(PlacedNote.New(BarTicks - Quarter, 2 * Quarter, OpenLowA, LowestString));

        var result = layout.Write(score);

        Assert.False(result.Success);
        Assert.Contains("bar 1", result.Problem);
        Assert.True(before.SequenceEqual(VoiceOf(score, 0).Beats));
    }

    [Fact]
    public void Write_OnAGuitar_ANewNoteGetsAStringByTheFretChoice()
    {
        var score = Song(":1 r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(0, Quarter, OpenLowA));

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        var note = NoteAt(score, 0, 0, OpenLowA);
        var placed = Assert.Single(result.Placed);
        Assert.Equal((int)note.String, placed.NoteKey);
        Assert.Equal((int)note.String, placed.Note.StringNumber);
        Assert.InRange((int)note.Fret, 0, 24);
    }

    [Fact]
    public void Write_OnAGuitar_TwoNotesOfOneBeatOnOneStringAreRefused()
    {
        var score = Song(":1 r |");
        var before = VoiceOf(score, 0).Beats.ToList();
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(0, Quarter, OpenLowE, LowestString));
        layout.Notes.Add(PlacedNote.New(0, Quarter, OpenLowA, LowestString));

        var result = layout.Write(score);

        Assert.False(result.Success);
        Assert.Contains("string", result.Problem);
        Assert.True(before.SequenceEqual(VoiceOf(score, 0).Beats));
    }

    [Fact]
    public void Write_OnAGuitar_ANoteNoStringCanPlayIsRefusedByName()
    {
        var score = Song(":1 r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(0, Quarter, 20));

        var result = layout.Write(score);

        Assert.False(result.Success);
        Assert.Contains("is lower than the lowest string of this track", result.Problem);
        Assert.Contains("bar 1", result.Problem);
    }

    /// <summary>A one-bar song whose rest at <paramref name="start"/> is empty space, as Delete on a rest leaves it.</summary>
    private static Score SongWithEmptySpace(string bars, int start)
    {
        var score = Song(bars);
        var rest = BeatPosition.Of(BeatStartingAt(score, 0, start));
        var deleted = DeleteBeatsCommand.LeaveSpace([rest]).Apply(score);
        Assert.True(deleted.Success, deleted.Message);
        return score;
    }

    private static RollChangeCommand RollCommand(IReadOnlyList<SelectedItem> removals, params RollNoteChange[] additions) =>
        new(0, 0, 0, removals, additions, "Test change");

    private static void AddSoundAndText(Beat beat)
    {
        beat.Text = "soft";
        beat.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 30 });
    }

    private static void AssertSoundAndTextOnlyOnTheFirstBeat(Score score)
    {
        var beats = VoiceOf(score, 0).Beats;
        Assert.Equal("soft", beats[0].Text);
        Assert.Single(beats[0].Automations, automation => automation.Type == AutomationType.Instrument && automation.Value == 30);
        Assert.All(beats.Skip(1), beat => Assert.True(string.IsNullOrEmpty(beat.Text)));
        Assert.DoesNotContain(beats.Skip(1).SelectMany(beat => beat.Automations), automation => automation.Type == AutomationType.Instrument);
    }

    [Theory]
    // Empty space at the start of the bar; the first note (at 960) is raised, moved and resized.
    [InlineData(":4 r 2.6 3.6 5.6 |", 0, 960, 960, 43, "0+960:r 960+960:43 1920+960:43 2880+960:45")]
    [InlineData(":4 r 2.6 3.6 5.6 |", 0, 1440, 960, 42, "0+960:r 960+480:r 1440+480:42 1920+960:43 2880+960:45")]
    [InlineData(":4 r 2.6 3.6 5.6 |", 0, 960, 480, 42, "0+960:r 960+480:42 1440+480:r 1920+960:43 2880+960:45")]
    // Empty space in the middle of the bar; the first note (at 0) is raised, moved and resized.
    [InlineData(":4 2.6 3.6 r 5.6 |", 1920, 0, 960, 43, "0+960:43 960+960:43 1920+960:r 2880+960:45")]
    [InlineData(":4 2.6 3.6 r 5.6 |", 1920, 480, 960, 42, "0+480:r 480+480:42 960+960:43 1920+960:r 2880+960:45")]
    [InlineData(":4 2.6 3.6 r 5.6 |", 1920, 0, 480, 42, "0+480:42 480+480:r 960+960:43 1920+960:r 2880+960:45")]
    public void Edit_OfOneNoteInABarWithEmptySpace_LeavesTheOtherNotesWhereTheyAre(string bars, int emptyStart, int newStart, int ticks, int pitch, string expected)
    {
        var score = SongWithEmptySpace(bars, emptyStart);
        int firstNoteBeat = emptyStart == 0 ? 1 : 0;
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, firstNoteBeat), LowestString);
        RollChangeCommand Change() => RollCommand([item], new RollNoteChange(newStart, ticks, ticks, pitch, item));
        EditTestHelper.AssertUndoRestoresBytes(score, Change());

        var result = Change().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Describe(score, 0));
    }

    [Fact]
    public void Edit_InABarWithEmptySpace_KeepsTheSoundChangeAndTextOfTheEmptyBeat()
    {
        var score = SongWithEmptySpace(":4 r 2.6 3.6 5.6 |", 0);
        AddSoundAndText(BeatStartingAt(score, 0, 0));
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), LowestString);
        RollChangeCommand Change() => RollCommand([item], new RollNoteChange(Quarter, Quarter, Quarter, OpenLowE + 3, item));
        EditTestHelper.AssertUndoRestoresBytes(score, Change());

        var result = Change().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0+960:r 960+960:43 1920+960:43 2880+960:45", Describe(score, 0));
        AssertSoundAndTextOnlyOnTheFirstBeat(score);
    }

    [Fact]
    public void Draw_InAVoiceOfOnlyEmptySpaceWithMarks_KeepsTheMarksAtTheStartOfTheBar()
    {
        var score = SongWithEmptySpace(":4 r |", 0);
        AddSoundAndText(BeatStartingAt(score, 0, 0));
        RollChangeCommand Change() =>
            RollCommand([], new RollNoteChange(0, Quarter, Quarter, OpenLowA), new RollNoteChange(2 * Quarter, Quarter, Quarter, OpenLowA));
        EditTestHelper.AssertUndoRestoresBytes(score, Change());

        var result = Change().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0+960:45 960+960:r 1920+960:45 2880+960:r", Describe(score, 0));
        AssertSoundAndTextOnlyOnTheFirstBeat(score);
    }

    [Fact]
    public void Write_AnUnusedVoice_StaysUnused()
    {
        var score = Song("0.6 2.6 3.6 0.6 | 5.6.1 | \\voice 7.5.1 |");
        var layout = VoiceLayout.Read(score, 0, 0, 1, 0, 1);
        layout.RewriteEveryBar = true;

        var result = layout.Write(score);

        Assert.True(result.Success, result.Problem);
        var unused = score.Tracks[0].Staves[0].Bars[1].Voices[1];
        Assert.True(Assert.Single(unused.Beats).IsEmpty);
    }

    [Fact]
    public void Write_ANewNoteGetsTheNextFreeNoteId()
    {
        var score = Song("0.6 r r r |");
        var layout = ReadAll(score);
        layout.Notes.Add(PlacedNote.New(Quarter, Quarter, OpenLowA, LowestString));

        Assert.True(layout.Write(score).Success);

        var ids = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => note.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    // ----- Tuplet groups of mixed lengths -----

    private const string EighthEighthHalf = "3.6.8{tu 3} 3.6.8{tu 3} 5.6.2{tu 3} r.4 r.4 | 7.6.4 r r r |";
    private const string DottedSixteenths = "3.6.16{d tu 3} 5.6.16{d tu 3} r.8 r.4 r.2 | 7.6.4 r r r |";
    private const string QuartersAndEighths = "3.6.4{tu 3} 3.6.4{tu 3} 5.6.8{tu 3} 5.6.8{tu 3} r.2 | 7.6.4 r r r |";

    private static string Written(Score score, int beats) => string.Join(" ", VoiceOf(score, 0).Beats.Take(beats).Select(beat =>
        $"{beat.Duration}.{beat.Dots}.{beat.TupletNumerator}:{beat.TupletDenominator}:{string.Join(",", beat.Notes.Select(note => (int)note.RealValue))}"));

    [Theory]
    [InlineData(EighthEighthHalf, 3)]
    [InlineData(DottedSixteenths, 2)]
    [InlineData(QuartersAndEighths, 4)]
    public void Write_AGroupOfMixedLengthsStaysAsItWasWhenOtherNotesChange(string bars, int beats)
    {
        foreach (var (bar, tick) in new[] { (0, 2880L), (1, 960L) })
        {
            var score = Song(bars);
            string group = Written(score, beats);
            var command = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(BarStart(score, bar) + tick, Quarter, Quarter, SomeHigherPitch)], "Add note");
            EditTestHelper.AssertUndoRestoresBytes(score, command);

            var result = command.Apply(score);

            Assert.True(result.Success, result.Message);
            Assert.Equal(group, Written(score, beats));
        }
    }

    [Theory]
    [InlineData(EighthEighthHalf, 3)]
    [InlineData(DottedSixteenths, 2)]
    [InlineData(QuartersAndEighths, 4)]
    public void Write_APitchChangeInsideAGroupOfMixedLengthsKeepsItsRhythm(string bars, int beats)
    {
        var score = Song(bars);
        var lengths = VoiceOf(score, 0).Beats.Take(beats).Select(beat => (beat.Duration, beat.Dots, beat.TupletNumerator, beat.TupletDenominator)).ToList();
        var model = RollModel.Build(score, 0, 0);
        var context = new RollKeyContext(0, 0, 0, false, 240, false);
        var command = Assert.IsType<RollChangeCommand>(RollKeyEdits.MoveInPitch(model, [model.NotesInBar(0)[0].Item], context, 1).Command);
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(lengths, VoiceOf(score, 0).Beats.Take(beats).Select(beat => (beat.Duration, beat.Dots, beat.TupletNumerator, beat.TupletDenominator)));
    }

    [Fact]
    public void Read_ALoneTripletEighthIsStillBroken()
    {
        var score = Song("3.6.8{tu 3} r.8 r.4 r.2 |");

        TupletCells.Read(VoiceOf(score, 0).Beats.Select(beat => (beat, (long)beat.DisplayStart)), out var broken);

        Assert.Same(VoiceOf(score, 0).Beats[0], broken);
    }

    // ----- A fret the song has that no new note may get -----

    private const int FretAboveTheTop = 27;
    private const int FretBelowZero = -5;
    private const int HighEString = 6;
    private const int OpenHighE = 64;

    /// <summary>Two bars "1.1 3.5 r r" and "r 3.5 r r"; the first note then gets the fret, which alphaTex cannot write below zero.</summary>
    private static Score SongWithOldFret(int fret)
    {
        var score = Song(":4 1.1 3.5 r r | r 3.5 r r |");
        VoiceOf(score, 0).Beats[0].Notes[0].Fret = fret;
        return score;
    }

    private static List<RollNote> RollNotes(Score score)
    {
        var model = RollModel.Build(score, 0, 0);
        return [.. model.NotesIn(0, model.Time.SongEnd + 1, 0, 127).OrderBy(note => note.Start)];
    }

    private static SelectedItem ItemStartingAt(Score score, long start) => RollNotes(score).Single(note => note.Start == start).Item;

    private static void Run(Score score, RollChangeCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    private static void AssertOldFretStays(Score score, int fret) => Assert.Equal(fret, (int)VoiceOf(score, 0).Beats[0].Notes[0].Fret);

    [Theory]
    [InlineData(FretAboveTheTop, 0)]
    [InlineData(FretAboveTheTop, 1)]
    [InlineData(FretBelowZero, 0)]
    [InlineData(FretBelowZero, 1)]
    public void ANoteIsMovedLengthenedDrawnAndDeleted_BesideAnOldFret_WhichStays(int fret, int bar)
    {
        var score = SongWithOldFret(fret);
        long barStart = BarStart(score, bar);
        int pitch = OpenLowA + 3;

        Run(score, RollCommand([ItemStartingAt(score, barStart + Quarter)], new RollNoteChange(barStart + 2 * Quarter, Quarter, Quarter, pitch, ItemStartingAt(score, barStart + Quarter))));
        Run(score, RollCommand([ItemStartingAt(score, barStart + 2 * Quarter)], new RollNoteChange(barStart + 2 * Quarter, 2 * Quarter, 2 * Quarter, pitch, ItemStartingAt(score, barStart + 2 * Quarter))));
        Run(score, RollCommand([], new RollNoteChange(barStart + Quarter, Quarter, Quarter, SomeHigherPitch)));
        Run(score, RollCommand([ItemStartingAt(score, barStart + 2 * Quarter)]));

        Assert.Equal([SomeHigherPitch], RollNotes(score).Where(note => note.Start >= barStart && note.Start < barStart + BarTicks && note.Start != 0).Select(note => note.Pitch));
        AssertOldFretStays(score, fret);
    }

    [Theory]
    [InlineData(FretAboveTheTop, 1, false)]
    [InlineData(FretAboveTheTop, -3, true)]
    [InlineData(FretBelowZero, 1, true)]
    public void SelectAllAndMoveInPitch_IsRefusedOnlyWhenTheHighNoteFindsNoPlace(int fret, int semitones, bool isDone)
    {
        var score = SongWithOldFret(fret);
        var model = RollModel.Build(score, 0, 0);
        var all = RollNotes(score).Select(note => note.Item).ToList();
        var pitches = RollNotes(score).Select(note => note.Pitch + semitones).ToList();
        var context = new RollKeyContext(0, 0, 0, false, Eighth, false, null);

        var edit = RollKeyEdits.MoveInPitch(model, all, context, semitones, new RollMoveRun(new EditHistory(score)));
        var applied = edit.Command!.Apply(score);

        Assert.Equal(isDone, applied.Success);
        if (isDone)
        {
            Assert.Equal(pitches, RollNotes(score).Select(note => note.Pitch));
            return;
        }

        Assert.Contains("in bar 1", applied.Message);
        AssertOldFretStays(score, fret);
    }

    [Fact]
    public void ANewNoteOnFret25_IsStillRefused()
    {
        var score = SongWithOldFret(FretAboveTheTop);

        var result = RollCommand([], new RollNoteChange(2 * Quarter, Quarter, Quarter, OpenHighE + 25, StringNumber: HighEString)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("cannot be played", result.Message);
    }

    // ----- Untouched tied and dotted notes keep how they are written (R7-H12-005) -----

    private const int LowG = OpenLowE + 3;
    private const string EighthTiedOverBeatThree = ":4 0.5 :8 r 3.6 :4 -.6 0.5 |";
    private const string HalfTiedToAnEighth = ":2 3.6 :8 -.6 r :4 0.5 |";
    private const string DoubleDottedQuarter = ":4 3.6{dd} :16 r :2 0.5 |";

    private static string WrittenLowG(Score score) =>
        string.Join(" ", VoiceOf(score, 0).Beats.Where(beat => beat.Notes.Any(note => (int)note.RealValue == LowG))
            .Select(beat => $"{(beat.Notes[0].IsTieDestination ? "~" : "")}{beat.Duration}/{(int)beat.Dots}"));

    [Theory]
    [InlineData(EighthTiedOverBeatThree, 3 * Quarter)]
    [InlineData(HalfTiedToAnEighth, 3 * Quarter)]
    [InlineData(DoubleDottedQuarter, 2 * Quarter)]
    public void MovingAnotherNote_LeavesATiedOrDoubleDottedNoteAsItIsWrittenLowG(string bars, int start)
    {
        var score = Song(bars);
        string before = WrittenLowG(score);
        var note = RollModel.Build(score, 0, 0).NotesIn(start, start + 1, OpenLowA, OpenLowA).Single(found => found.Start == start);
        var moved = new RollNoteChange(start + Eighth, Eighth, Eighth, OpenLowA, note.Item);

        var result = new RollChangeCommand(0, 0, 0, [note.Item], [moved], "Move note").Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, WrittenLowG(score));
    }

    [Fact]
    public void ANoteDrawnIntoATiedNote_CutsItWhereItStarts()
    {
        var score = Song(EighthTiedOverBeatThree);
        var drawn = new RollNoteChange(5 * Eighth, Eighth, Eighth, LowG + 4, StringNumber: LowestString);

        var result = new RollChangeCommand(0, 0, 0, [], [drawn], "Add note").Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith($"0+960:45 960+480:r 1440+960:{LowG} 2400+480:{LowG + 4} ", Describe(score, 0), StringComparison.Ordinal);
    }

    // ----- A note held over other beats (R10-L08-001) -----

    // Bar 1: a note of an eighth, two eighths of other notes (or rests), the tied piece with a note beside it, and a half note.
    private const string HeldOnStrings = ":8 3.6 0.5 0.4 (-.6 2.3) :2 0.5 |";
    private const string HeldOnPiano = "\\instrument piano :8 G2 A2 D3 (G2 A3) :2 A2 |";
    private const string HeldOnDrums = "\\instrument percussion :8 36 38 42 (36 49) :2 38 |";

    private static Score HeldSong(string bars)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" {bars}");
        if (bars != HeldOnStrings)
        {
            // alphaTex writes a tie only for a fret, so the tie of the other staves is set by hand.
            var held = VoiceOf(score, 0).Beats[0].Notes[0];
            var piece = VoiceOf(score, 0).Beats[3].Notes.Single(note => EditorCursor.SoundOf(note) == EditorCursor.SoundOf(held));
            piece.IsTieDestination = true;
            piece.TieOrigin = held;
            held.TieDestination = piece;
            BarRules.Finish([VoiceOf(score, 0).Bar]);
        }

        Assert.NotNull(VoiceOf(score, 0).Beats[0].Notes[0].TieDestination);
        return score;
    }

    /// <summary>Every struck note of bar 1 and on as "start-end:sound", its end that of its last tied piece.</summary>
    private static string[] Sounding(Score score) =>
    [
        .. ScoreFacts.AllNotes(score).Where(note => !note.IsTieDestination)
            .Select(note => (Start: StartOf(note.Beat), End: EndOf(SkipRules.TieOf(note)[^1].Beat), Sound: EditorCursor.SoundOf(note)))
            .OrderBy(note => note.Start).ThenBy(note => note.Sound)
            .Select(note => $"{note.Start}-{note.End}:{note.Sound}"),
    ];

    private static long StartOf(Beat beat) => (long)(beat.Voice.Bar.MasterBar.Start + beat.DisplayStart);

    private static long EndOf(Beat beat) => StartOf(beat) + (long)beat.DisplayDuration;

    private static RollNote RollNoteAt(Score score, long start, int sound) => RollNotes(score).Single(note => note.Start == start && note.Pitch == sound);

    /// <summary>The roll moves the note that starts there to another start or pitch (its length stays), or deletes it.</summary>
    private static RollChangeCommand Change(Score score, long start, int sound, long newStart, int newSound, bool deletes)
    {
        var note = RollNoteAt(score, start, sound);
        return deletes
            ? RollCommand([note.Item])
            : RollCommand([note.Item], new RollNoteChange(newStart, note.WrittenTicks, note.WrittenTicks, newSound, note.Item));
    }

    [Theory]
    // The note in the gap: raised, moved onto the other beat of the gap, deleted.
    [InlineData(HeldOnStrings, Eighth, 45, Eighth, 46, false)]
    [InlineData(HeldOnStrings, Eighth, 45, Quarter, 45, false)]
    [InlineData(HeldOnStrings, Eighth, 45, Eighth, 45, true)]
    [InlineData(HeldOnPiano, Eighth, 45, Eighth, 46, false)]
    [InlineData(HeldOnPiano, Eighth, 45, Quarter, 45, false)]
    [InlineData(HeldOnPiano, Eighth, 45, Eighth, 45, true)]
    [InlineData(HeldOnDrums, Eighth, 38, Eighth, 42, false)]
    [InlineData(HeldOnDrums, Eighth, 38, Quarter, 38, false)]
    [InlineData(HeldOnDrums, Eighth, 38, Eighth, 38, true)]
    // The note beside the tied piece: raised, moved onto the beat before, deleted.
    [InlineData(HeldOnStrings, 3 * Eighth, 57, 3 * Eighth, 58, false)]
    [InlineData(HeldOnStrings, 3 * Eighth, 57, Quarter, 57, false)]
    [InlineData(HeldOnStrings, 3 * Eighth, 57, 3 * Eighth, 57, true)]
    [InlineData(HeldOnPiano, 3 * Eighth, 57, 3 * Eighth, 58, false)]
    [InlineData(HeldOnDrums, 3 * Eighth, 49, 3 * Eighth, 49, true)]
    public void AHeldNoteOverOtherBeats_SoundsToItsEnd_AfterAnEditBesideIt(string bars, int start, int sound, int newStart, int newSound, bool deletes)
    {
        var score = HeldSong(bars);
        var held = VoiceOf(score, 0).Beats[0].Notes[0];
        int heldSound = EditorCursor.SoundOf(held);
        string whole = $"0-{4 * Eighth}:{heldSound}";
        var command = Change(score, start, sound, newStart, newSound, deletes);
        var before = EditTestHelper.SavedContent(score);

        Run(score, command);

        Assert.Contains(whole, Sounding(score));
        Assert.Single(Sounding(score), note => note.StartsWith("0-", StringComparison.Ordinal));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Run(score, command);
        Assert.Contains(whole, Sounding(score));
    }

    [Fact]
    public void TheRoll_ShowsTheWholeLengthOfAHeldNote()
    {
        Assert.Equal(4 * Eighth, RollNoteAt(Song(HeldOnStrings), 0, LowG).WrittenTicks);
    }

    [Fact]
    public void AHeldNoteOverARest_SoundsToItsEnd_AfterAnEditLaterInTheBar()
    {
        var score = Song(":8 3.6 r r -.6 :2 0.5 |");

        Run(score, Change(score, 2 * Quarter, OpenLowA, 2 * Quarter, OpenLowA, deletes: true));

        Assert.Contains($"0-{4 * Eighth}:{LowG}", Sounding(score));
    }

    [Fact]
    public void AHeldNoteWithTwoGaps_SoundsToTheEndOfItsLastPiece()
    {
        var score = Song(":8 3.6 0.5 -.6 0.4 -.6 r :4 0.5 |");
        Assert.Equal(5 * Eighth, RollNoteAt(score, 0, LowG).WrittenTicks);

        Run(score, Change(score, Eighth, OpenLowA, Eighth, OpenLowA + 1, deletes: false));

        Assert.Contains($"0-{5 * Eighth}:{LowG}", Sounding(score));
    }

    [Fact]
    public void AHeldNoteOverABarLine_SoundsToItsEnd_AfterAnEditUnderIt()
    {
        // The note starts at the third quarter of bar 1; another note lies between it and its tied piece in bar 2.
        var score = Song(":2 r :8 3.6 0.5 :4 r | :8 -.6 r :4 r :2 0.5 |");
        long start = 2 * Quarter;
        long end = BarTicks + Eighth;
        Assert.Equal((int)(end - start), RollNoteAt(score, start, LowG).WrittenTicks);

        Run(score, Change(score, start + Eighth, OpenLowA, start + Eighth, OpenLowA + 1, deletes: false));

        Assert.Contains($"{start}-{end}:{LowG}", Sounding(score));
    }

    [Fact]
    public void ANoteOfTheSameStringInTheGap_StillCutsTheHeldNote()
    {
        var score = Song(HeldOnStrings);

        Run(score, Change(score, Eighth, OpenLowA, Eighth, LowG, deletes: false));

        Assert.Contains($"0-{Eighth}:{LowG}", Sounding(score));
    }

    [Fact]
    public void AnEditInAnotherBar_LeavesTheBarOfAHeldNoteAsItIs()
    {
        var score = Song(":8 3.6 0.5 0.4 -.6 :2 0.5 | :1 0.5 |");
        string before = Describe(score, 0);

        Run(score, Change(score, BarTicks, OpenLowA, BarTicks, OpenLowA + 1, deletes: false));

        Assert.Equal(before, Describe(score, 0));
    }

    // ----- A long note added where a tied note ends (R11-VM04-001) -----

    // The low E is struck on the last eighth of bar 1 and held for an eighth of bar 2.
    private const string HeldOverTheBar = ":4 r r r :8 r 0.6 | -.6 r :4 r r r |";

    private static EditorScreen ScreenOf(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + alphaTex), "", SongPlace.New, [], []));

    private static RollChangeCommand AddNotes(long start, int ticks, params int[] pitches) =>
        new(0, 0, 0, [], [.. pitches.Select(pitch => new RollNoteChange(start, ticks, ticks, pitch))], "Add notes", Eighth);

    private static List<(int Written, int Sound)> LengthsOf(EditorScreen screen, int pitch)
    {
        var model = RollModel.Build(screen.Score, 0, 0);
        return [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => note.Pitch == pitch).Select(note => (note.WrittenTicks, note.SoundTicks))];
    }

    private static void AssertAdded(EditorScreen screen, RollChangeCommand command, int bar, string expected)
    {
        var saved = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(expected, Describe(screen.Score, bar), StringComparison.Ordinal);
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
        screen.Redo();
    }

    [Fact]
    public void ALongNoteOnTheTiedEnd_OverABarLine_LeavesTheHeldNoteAsLong()
    {
        var screen = ScreenOf(HeldOverTheBar);

        AssertAdded(screen, AddNotes(BarTicks, 2 * Quarter, SomeHigherPitch), 1, "0+480:~40,52 480+1440:~52");

        Assert.Equal([(Quarter, Quarter)], LengthsOf(screen, OpenLowE));
    }

    [Fact]
    public void ALongNoteOnTheTiedEnd_InsideOneBar_LeavesTheHeldNoteAsLong()
    {
        var screen = ScreenOf(":4 r 0.6 :8 -.6 r :4 r |");

        AssertAdded(screen, AddNotes(2 * Quarter, 2 * Quarter, SomeHigherPitch), 0, "0+960:r 960+960:40 1920+480:~40,52 2400+1440:~52");

        Assert.Equal([(3 * Eighth, 3 * Eighth)], LengthsOf(screen, OpenLowE));
    }

    [Fact]
    public void ALongNoteOnTheTiedEnd_OfAPianoTrack_LeavesTheHeldNoteAsLong()
    {
        var screen = ScreenOf("\\track \"P\" \\instrument piano \\tuning piano :4 r r r :8 r c3 | c3{t} r :4 r r r |");
        int held = RollModel.Build(screen.Score, 0, 0).NotesInBar(0).Single().Pitch;

        var result = screen.Apply(AddNotes(BarTicks, 2 * Quarter, held + 12));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(Quarter, Quarter)], LengthsOf(screen, held));
        Assert.Equal([(2 * Quarter, 2 * Quarter)], LengthsOf(screen, held + 12));
    }

    [Fact]
    public void ALongNoteOverTwoHeldNotes_EndsItsPiecesWhereEachOfThemEnds()
    {
        var screen = ScreenOf(":4 r r r :8 r (0.6 0.5) | (-.6 -.5) -.5 :4 r r r |");

        AssertAdded(screen, AddNotes(BarTicks, 2 * Quarter, SomeHigherPitch), 1, "0+480:~40,~45,52 480+480:~45,~52 960+960:~52");

        Assert.Equal([(Quarter, Quarter)], LengthsOf(screen, OpenLowE));
        Assert.Equal([(3 * Eighth, 3 * Eighth)], LengthsOf(screen, OpenLowA));
    }

    [Fact]
    public void APastedChordOnTheTiedEnd_LeavesTheHeldNoteAsLong()
    {
        var screen = ScreenOf(HeldOverTheBar);

        var result = screen.Apply(AddNotes(BarTicks, 2 * Quarter, SomeHigherPitch, SomeHigherPitch + 7));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(Quarter, Quarter)], LengthsOf(screen, OpenLowE));
        Assert.Equal([(2 * Quarter, 2 * Quarter)], LengthsOf(screen, SomeHigherPitch + 7));
    }

    [Theory]
    [InlineData(Eighth / 2, "0+240:~40,52 240+240:~40")]
    [InlineData(Eighth, "0+480:~40,52")]
    public void ANoteNoLongerThanTheHeldEnd_IsWrittenAsBefore(int ticks, string start)
    {
        var screen = ScreenOf(HeldOverTheBar);

        var result = screen.Apply(AddNotes(BarTicks, ticks, SomeHigherPitch));

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(start, Describe(screen.Score, 1), StringComparison.Ordinal);
    }
}

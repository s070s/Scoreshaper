using AlphaTab.Model;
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
        layout.Notes.RemoveAt(0);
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
        Assert.Contains("cannot be played", result.Problem);
        Assert.Contains("bar 1", result.Problem);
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
}

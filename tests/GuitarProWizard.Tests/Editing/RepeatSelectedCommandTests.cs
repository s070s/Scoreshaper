using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

public class RepeatSelectedCommandTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TwoBars = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const string TwoTracks = TwoBars + " \\track \"B\" :4 1.5 1.5 1.5 1.5 | 2.5 2.5 2.5 2.5 |";

    private static RepeatSelectedCommand Repeat(int count, int firstBar, int firstBeat, int lastBar, int lastBeat, int track = 0)
    {
        var selected = new List<SelectedItem>();
        for (int bar = firstBar; bar <= lastBar; bar++)
        {
            int from = bar == firstBar ? firstBeat : 0;
            int to = bar == lastBar ? lastBeat : 3;
            selected.AddRange(Enumerable.Range(from, to - from + 1).Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, 0, beat), null)));
        }

        return new RepeatSelectedCommand(selected, count);
    }

    /// <summary>One list per bar of the track: the fret of each beat ("r" for a rest), then a check that the bar holds exactly its time signature.</summary>
    private static List<List<string>> Bars(Score score, int track = 0) =>
        [.. score.Tracks[track].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.Select(beat => beat.Notes.Count == 0 ? "r" : $"{(int)beat.Notes[0].Fret}").ToList())];

    private static void AssertEveryBarIsFull(Score score) => Assert.Empty(BarRules.FindLengthProblems(score));

    [Fact]
    public void OneCopyOfABarGoesStraightAfterIt_LaterMusicMovesOn_AndABarIsAdded()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        Assert.True(Repeat(1, 0, 0, 0, 3).Apply(score).Success);

        Assert.Equal([["1", "2", "3", "4"], ["1", "2", "3", "4"], ["5", "6", "7", "8"]], Bars(score));
        Assert.Equal(3, score.MasterBars.Count);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void SeveralCopiesOfSomeBeats_AreRepeatedInOrder_AndTheMusicAfterThemKeepsItsOrderAcrossTheBarLines()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        Assert.True(Repeat(2, 0, 1, 0, 2).Apply(score).Success);

        Assert.Equal([["1", "2", "3", "2"], ["3", "2", "3", "4"], ["5", "6", "7", "8"]], Bars(score));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void TheMostCopies_AreWrittenCorrectly_AndACountOutsideOneToSixtyFourIsRefusedWithNothingChanged()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(Repeat(64, 0, 0, 0, 0).Apply(score).Success);

        var frets = ScoreFacts.AllNotes(score).Select(note => (int)note.Fret).ToList();
        Assert.Equal(Enumerable.Repeat(1, 65).Concat([2, 3, 4, 5, 6, 7, 8]), frets);
        Assert.Equal(18, score.MasterBars.Count);
        AssertEveryBarIsFull(score);

        var untouched = TestSongs.FromAlphaTex(TwoBars);
        before = EditTestHelper.SavedContent(untouched);
        Assert.Equal("Repeat the selection 1 to 64 times.", Repeat(0, 0, 0, 0, 0).Apply(untouched).Message);
        Assert.Equal("Repeat the selection 1 to 64 times.", Repeat(65, 0, 0, 0, 0).Apply(untouched).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(untouched));
    }

    [Fact]
    public void TheCopiesKeepPitchStringFretLengthAndMidiValues_NoteByNote()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :8 3.5 5.4 :4 7.3 r.2 |");
        var first = ScoreFacts.AllNotes(score).First();
        NotePerformances.Set(first, new NotePerformance(Velocity: 91));
        var originals = ScoreFacts.AllNotes(score).Select(note => (note.String, note.Fret, note.RealValue)).ToList();

        Assert.True(Repeat(1, 0, 0, 0, 2).Apply(score).Success);

        var notes = ScoreFacts.AllNotes(score).ToList();
        Assert.Equal(6, notes.Count);
        Assert.Equal(originals.Concat(originals), notes.Select(note => (note.String, note.Fret, note.RealValue)));
        Assert.Equal(91, NotePerformances.Get(notes[0])!.Velocity);
        Assert.Equal(91, NotePerformances.Get(notes[3])!.Velocity);
        Assert.Equal([(int)Duration.Eighth, (int)Duration.Eighth, (int)Duration.Quarter, (int)Duration.Eighth, (int)Duration.Eighth, (int)Duration.Quarter],
            score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.Notes.Count > 0).Select(beat => (int)beat.Duration));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void OnlyTheSelectedTrackMoves_AndTheAddedBarIsInEveryTrack()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        Assert.True(Repeat(1, 0, 0, 0, 3).Apply(score).Success);

        Assert.Equal([["1", "2", "3", "4"], ["1", "2", "3", "4"], ["5", "6", "7", "8"]], Bars(score));
        Assert.Equal([["1", "1", "1", "1"], ["2", "2", "2", "2"], ["r"]], Bars(score, 1));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void UndoRestoresTheSongExactly_AndRedoWritesTheSame()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), Repeat(3, 0, 1, 1, 0));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(TwoBars), Repeat(3, 0, 1, 1, 0));

        var score = TestSongs.FromAlphaTex(TwoBars);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        Assert.True(history.Do(Repeat(2, 0, 0, 0, 3)).Success);
        Assert.Equal(1, history.UndoSteps);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(2, score.MasterBars.Count);
    }

    [Fact]
    public void AnIncompleteTupletAfterTheSelectionRefusesTheWholeChange_AndNothingChanges()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | :8 5.6 {tu 3} 6.6 {tu 3} r.4 r.2 |");
        var before = EditTestHelper.SavedContent(score);

        var result = Repeat(1, 0, 0, 0, 2).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A tuplet in bar 2 of A is incomplete, so nothing was changed: complete it or make its notes plain first.", result.Message);
        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.False(new RepeatSelectedCommand([], 1).Apply(score).Success);
    }

    private const string MarksStayed = "Tempo changes, sections, repeat signs and time signatures stayed on their bars.";

    private const string ThreeBars = "\\title \"T\" \\tempo 100 . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | 9.6 10.6 11.6 12.6 |"
        + " \\track \"B\" :4 1.5 1.5 1.5 1.5 | 2.5 2.5 2.5 2.5 | 3.5 3.5 3.5 3.5 |";

    private static List<SelectedItem> WholeBars(Score score, int firstBar, int lastBar, int tracks) =>
        [.. score.Tracks.Take(tracks).SelectMany(track => track.Staves).SelectMany(staff => staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1))
            .SelectMany(bar => bar.Voices).Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats)
            .Select(beat => new SelectedItem(BeatPosition.Of(beat), null))];

    private static Score Marked()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        var third = score.MasterBars[2];
        third.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 140, RatioPosition = 0, IsVisible = true });
        Assert.True(new SetSectionCommand(2, new SectionMarker("A", "Chorus")).Apply(score).Success);
        third.IsRepeatStart = true;
        third.RepeatCount = 2;
        score.RebuildRepeatGroups();
        return score;
    }

    /// <summary>Which bars carry a tempo mark, a section and repeat signs.</summary>
    private static string Marks(Score score) => string.Join(" ", score.MasterBars.Select(bar =>
        $"{(bar.TempoAutomations.Any(mark => mark.Value == 140) ? "T" : "")}{(SectionMarker.Of(bar).HasSection ? "S" : "")}{(bar.IsRepeatStart ? "<" : "")}{(bar.RepeatCount > 0 ? ">" : "")}."));

    [Fact]
    public void WholeBarsOfTheBand_GoInAsNewBars_AndTheMarksBehindStayWithTheirMusic()
    {
        var score = Marked();

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 1, 2), 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(7, score.MasterBars.Count);
        Assert.Equal(". . . . . . TS<>.", Marks(score));
        Assert.Equal(["9", "10", "11", "12"], Bars(score)[6]);
        Assert.Equal(["5", "6", "7", "8"], Bars(score)[5]);
        Assert.Equal(["3", "3", "3", "3"], Bars(score, 1)[6]);
        AssertEveryBarIsFull(score);
        EditTestHelper.AssertUndoRestoresBytes(Marked(), new RepeatSelectedCommand(WholeBars(Marked(), 0, 1, 2), 2));
    }

    [Fact]
    public void WithOneTrackOfTwoSelected_TheMarksStayOnTheirBar_AndNothingIsSaid()
    {
        var score = Marked();

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 1, 1), 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(". . TS<>. . .", Marks(score));
        Assert.DoesNotContain(MarksStayed, result.Message ?? "", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("repeat")]
    [InlineData("half")]
    [InlineData("double")]
    [InlineData("close")]
    public void AToolThatMovesAPartOfTheBand_SaysThatTheMarksStayed(string tool)
    {
        const string song = Header + "\\track \"A\" :4 1.6 r 3.6 4.6 | \\tempo 140 :4 5.6 r r r | r.1 |";
        var score = TestSongs.FromAlphaTex(song);
        var selected = Enumerable.Range(0, 3).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();
        IEditCommand command = tool switch
        {
            "repeat" => new RepeatSelectedCommand(selected, 1),
            "half" => new HalfDoubleCommand(selected, halfTime: true),
            "double" => new HalfDoubleCommand(selected, halfTime: false),
            _ => new CloseGapsCommand(selected),
        };

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains(MarksStayed, result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBarsBehind_KeepTheirTimeSignatureAndTriplet()
    {
        const string song = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | \\ts 3 4 :4 5.6 6.6 7.6 | :8 8.6 {tu 3} 9.6 {tu 3} 10.6 {tu 3} :4 3.6 3.6 |";
        var score = TestSongs.FromAlphaTex(song);

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 0, 1), 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([4, 4, 3, 3], score.MasterBars.Select(bar => (int)bar.TimeSignatureNumerator));
        Assert.Equal(["5", "6", "7"], Bars(score)[2]);
        Assert.Equal(["8", "9", "10", "3", "3"], Bars(score)[3]);
    }

    [Fact]
    public void ATempoChangeInsideTheSelection_IsPlayedByEveryCopy()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 140, RatioPosition = 0, IsVisible = true });

        Assert.True(new RepeatSelectedCommand(WholeBars(score, 0, 1, 2), 2).Apply(score).Success);

        double tempo = score.Tempo;
        var played = score.MasterBars.Select(bar => tempo = bar.TempoAutomations.Count > 0 ? bar.TempoAutomations[^1].Value : tempo).ToList();
        Assert.Equal([100.0, 140.0, 100.0, 140.0, 100.0, 140.0, 140.0], played);
    }

    [Fact]
    public void APickupBar_IsCopiedWithTheTimeSignatureOfItsLength()
    {
        const string song = Header + "\\track \"A\" \\ac :4 3.6 | 1.6 2.6 3.6 4.6 |";
        var score = TestSongs.FromAlphaTex(song);

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 0, 1), 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((1, 4, false), ((int)score.MasterBars[1].TimeSignatureNumerator, (int)score.MasterBars[1].TimeSignatureDenominator, score.MasterBars[1].IsAnacrusis));
        Assert.Equal(["3"], Bars(score)[1]);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RepeatSelectedCommand(WholeBars(TestSongs.FromAlphaTex(song), 0, 0, 1), 1));
    }

    [Fact]
    public void ANoteHeldIntoAndOutOfTheBars_IsStruckByEveryCopy_AndHeldFromTheLast()
    {
        const string song = Header + "\\track \"A\" :4 1.6 2.6 3.6 6.6 | -.6 2.6 3.6 7.6 | -.6 r r r |"
            + " \\track \"B\" :4 1.5 1.5 1.5 1.5 | 2.5 2.5 2.5 2.5 | 3.5 3.5 3.5 3.5 |";
        var score = TestSongs.FromAlphaTex(song);

        var result = new RepeatSelectedCommand(WholeBars(score, 1, 1, 2), 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("1 held note is struck again at the start of the copy (A).", result.Message, StringComparison.Ordinal);
        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.Equal([true, false, false, true], bars.Skip(1).Select(bar => bar.Voices[0].Beats[0].Notes[0].IsTieDestination));
        TestSongs.RoundTrip(score);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RepeatSelectedCommand(WholeBars(TestSongs.FromAlphaTex(song), 1, 1, 2), 2));
    }

    [Theory]
    [InlineData("h", 1)]
    [InlineData("sl", 1)]
    [InlineData("h", 4)]
    [InlineData("sl", 4)]
    public void AMarkOverTheEnd_StaysOnTheLastCopyOnly(string mark, int length)
    {
        string passage = string.Concat(Enumerable.Repeat(":4 1.6 2.6 3.6 4.6 | ", length - 1));
        string song = Header + $"\\track \"A\" {passage}:4 1.6 2.6 3.6 5.6 {{{mark}}} | 7.6 r r r |";
        var score = TestSongs.FromAlphaTex(song);

        var result = new RepeatSelectedCommand(WholeBars(score, 0, length - 1, 1), 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains(LooseJoins.Sentence(2), result.Message, StringComparison.Ordinal);
        var kept = Enumerable.Range(1, 3).Select(number => score.Tracks[0].Staves[0].Bars[(number * length) - 1].Voices[0].Beats[3].Notes[0])
            .Select(note => note.IsHammerPullOrigin || note.SlideOutType == SlideOutType.Legato);
        Assert.Equal([false, false, true], kept);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new RepeatSelectedCommand(WholeBars(TestSongs.FromAlphaTex(song), 0, length - 1, 1), 2));
    }

    [Fact]
    public void AMarkOverTheEnd_StaysEverywhere_WhenTheFirstBarBeginsWithItsFret()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 7.6 2.6 3.6 5.6 {h} | 7.6 r r r |");

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 0, 1), 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(score.Tracks[0].Staves[0].Bars.Take(3), bar => Assert.True(bar.Voices[0].Beats[3].Notes[0].IsHammerPullOrigin));
    }

    private static Score WithFermataAndPedal()
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        score.MasterBars[0].AddFermata(0, new Fermata { Type = FermataType.Medium, Length = 1 });
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = 0 });
        return score;
    }

    [Fact]
    public void EveryCopyHasTheFermata_AndAPedalThatComesUpAtItsEnd()
    {
        var score = WithFermataAndPedal();

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 0, 2), 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(score.MasterBars.Skip(1).Take(2), bar => Assert.NotNull(bar.Fermata?.Get(0)));
        Assert.Equal(["Down Up", "Down Up", "Down Up", "Down"], Pedals(score).Take(4));
        EditTestHelper.AssertUndoRestoresBytes(WithFermataAndPedal(), new RepeatSelectedCommand(WholeBars(WithFermataAndPedal(), 0, 0, 2), 2));
    }

    /// <summary>For each bar of track A the pedal marks that are pressed or lifted in it.</summary>
    private static List<string> Pedals(Score score) => [.. score.Tracks[0].Staves[0].Bars.Select(bar =>
        string.Join(" ", bar.SustainPedals.Where(pedal => pedal.PedalType != SustainPedalMarkerType.Hold).Select(pedal => pedal.PedalType)))];

    private static Score WithPedalFrom(int barIndex, double place)
    {
        var score = TestSongs.FromAlphaTex(ThreeBars);
        var bar = score.Tracks[0].Staves[0].Bars[barIndex];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = place });
        return score;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void APedalPressedInsideTheBars_ComesUpAtTheEndOfTheOriginalAndOfEveryCopy(int copies)
    {
        var score = WithPedalFrom(0, 0.5);

        var result = new RepeatSelectedCommand(WholeBars(score, 0, 0, 2), copies).Apply(score);

        Assert.True(result.Success, result.Message);
        var expected = Enumerable.Repeat("Down Up", copies + 1).Append("Down");
        Assert.Equal(expected, Pedals(score).Take(copies + 2));
        EditTestHelper.AssertUndoRestoresBytes(WithPedalFrom(0, 0.5), new RepeatSelectedCommand(WholeBars(WithPedalFrom(0, 0.5), 0, 0, 2), copies));
    }

    [Fact]
    public void APedalDownOverTheBars_IsLiftedBeforeTheFirstCopyPressesIt()
    {
        var score = WithPedalFrom(0, 0);

        var result = new RepeatSelectedCommand(WholeBars(score, 1, 1, 2), 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["Down", "Up", "Down Up", "Down"], Pedals(score));
        EditTestHelper.AssertUndoRestoresBytes(WithPedalFrom(0, 0), new RepeatSelectedCommand(WholeBars(WithPedalFrom(0, 0), 1, 1, 2), 1));
    }

    private static Score WithSections(Score score)
    {
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);
        Assert.True(new SetSectionCommand(1, new SectionMarker("B", "Chorus")).Apply(score).Success);
        return score;
    }

    [Fact]
    public void DuplicateSection_LiftsThePedalTheSameWay()
    {
        var score = WithSections(WithPedalFrom(0, 0.5));

        var result = new DuplicateSectionCommand(0).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["Down Up", "Down Up", "Down", ""], Pedals(score));
        EditTestHelper.AssertUndoRestoresBytes(WithSections(WithPedalFrom(0, 0.5)), new DuplicateSectionCommand(0));
    }

    [Theory]
    [InlineData("repeat")]
    [InlineData("duplicate")]
    public void ASongWithoutPedals_GetsNone_AndUndoGivesItsBytesBack(string tool)
    {
        var score = WithSections(TestSongs.FromAlphaTex(ThreeBars));
        IEditCommand command = tool == "repeat" ? new RepeatSelectedCommand(WholeBars(score, 0, 0, 2), 2) : new DuplicateSectionCommand(0);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        Assert.All(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars), bar => Assert.Empty(bar.SustainPedals));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void CloseGaps_SaysNothingOfAMarkBehindTheEmptyBarWhereTheMoveEnds()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 1.6 r 3.6 4.6 | r.1 | \\tempo 140 :4 5.6 6.6 7.6 8.6 |");
        // A really empty bar, without even a rest: the move ends before it.
        var empty = score.Tracks[0].Staves[0].Bars[1];
        empty.Voices[0].Beats[0].IsEmpty = true;
        BarRules.Finish([empty]);
        var selected = Enumerable.Range(0, 3).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();

        var result = new CloseGapsCommand(selected).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain(MarksStayed, result.Message ?? "", StringComparison.Ordinal);
    }


    [Theory]
    [InlineData("h")]
    [InlineData("sl")]
    public void OneBeatWithAHammerOnOrSlide_KeepsItOnTheLastCopyOnly_AndSaysSo(string mark)
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 5.6 {" + mark + "} 7.6 r r |");

        var result = Repeat(3, 0, 0, 0, 0).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["5", "5", "5", "5"], Bars(score)[0]);
        Assert.Equal([false, false, false, true], Marked(score, 0));
        Assert.Contains(LooseJoins.Sentence(3), result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SeveralRepeatedBeats_KeepTheHammerOnsInside()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 5.6 {h} 7.6 r r |");

        Assert.True(Repeat(1, 0, 0, 0, 1).Apply(score).Success);

        Assert.Equal(["5", "7", "5", "7"], Bars(score)[0]);
        Assert.Equal([true, false, true, false], Marked(score, 0));
    }

    [Fact]
    public void AHammeredNoteCutAtTheBarLine_KeepsItsMark()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 1.6 1.6 :2 5.6 {h} | :4 7.6 r r r |");

        Assert.True(Repeat(1, 0, 0, 0, 0).Apply(score).Success);

        // The mark leads on from the last piece of the cut note.
        var lastPiece = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.True(lastPiece.IsHammerPullOrigin);
    }

    private static List<bool> Marked(Score score, int bar) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Any(note => note.IsHammerPullOrigin || note.SlideOutType != SlideOutType.None))];
}

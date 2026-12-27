using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SelectionTests
{
    // Track 0, bar 0: a two-note chord (alphaTex strings 6 and 5, alphaTab strings 1 and 2), a single note, a rest, a single note. Bar 1: four notes. Track 1: two bars of four notes.
    private const string TwoTracks =
        "\\track \"A\" :4 (0.6 2.5) 3.4 r 5.3 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(TwoTracks);

    private static Beat BeatAt(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int[] Beats(Selection selection) => selection.Items.Select(item => item.Position.Beat).ToArray();

    [Fact]
    public void SelectNote_AndSelectBeat_ReplaceTheSelection()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectNote(BeatAt(score, 0, 0, 1).Notes[0]);
        selection.SelectBeat(BeatAt(score, 0, 0, 0));

        var item = Assert.Single(selection.Items);
        Assert.True(item.IsWholeBeat);
        Assert.Equal(new BeatPosition(0, 0, 0, 0, 0), item.Position);
    }

    [Fact]
    public void Items_TakenBeforeAClick_StillHoldTheOldItems()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectNote(BeatAt(score, 0, 0, 1).Notes[0]);
        var taken = selection.Items;

        selection.SelectNote(BeatAt(score, 0, 0, 3).Notes[0]);

        Assert.Equal(1, Assert.Single(taken).Position.Beat);
        Assert.Equal([3], Beats(selection));
    }

    [Fact]
    public void ClickNote_SelectsThatNoteThenTheWholeChordThenTheNoteAgain()
    {
        var chord = BeatAt(Song(), 0, 0, 0);
        var lower = chord.Notes.First(note => note.String == 1);
        var selection = new Selection();

        var steps = new List<int?>();
        for (int click = 0; click < 3; click++)
        {
            selection.ClickNote(lower);
            steps.Add(Assert.Single(selection.Items).NoteKey);
        }

        Assert.Equal<int?>([1, null, 1], steps);
    }

    [Fact]
    public void ClickNote_OnAnotherNoteOfTheChordSelectsThatNoteOnly()
    {
        var chord = BeatAt(Song(), 0, 0, 0);
        var selection = new Selection();

        selection.ClickNote(chord.Notes.First(note => note.String == 1));
        selection.ClickNote(chord.Notes.First(note => note.String == 2));

        Assert.Equal(2, Assert.Single(selection.Items).NoteKey);
    }

    [Fact]
    public void Toggle_AddsAndRemovesSeparateElements()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 0, 0, 1));

        selection.Toggle(BeatAt(score, 0, 1, 2));
        selection.Toggle(BeatAt(score, 0, 0, 0), BeatAt(score, 0, 0, 0).Notes[0]);
        Assert.Equal(3, selection.Items.Count);

        selection.Toggle(BeatAt(score, 0, 1, 2));
        Assert.Equal(2, selection.Items.Count);
        Assert.DoesNotContain(selection.Items, item => item.Position.Bar == 1);
    }

    [Fact]
    public void CombineByMode_NewReplacesAddJoinsSubtractTakesOut()
    {
        var score = Song();
        var bar1 = Enumerable.Range(0, 2).Select(beat => new SelectedItem(new BeatPosition(0, 0, 1, 0, beat), (int)BeatAt(score, 0, 1, beat).Notes[0].String)).ToList();
        var bar1Last = new SelectedItem(new BeatPosition(0, 0, 1, 0, 3), (int)BeatAt(score, 0, 1, 3).Notes[0].String);
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 0, 0, 1));

        selection.Mode = SelectionMode.Add;
        selection.CombineByMode(score, bar1);
        Assert.Equal([1, 0, 1], Beats(selection));

        selection.Mode = SelectionMode.Subtract;
        selection.CombineByMode(score, [bar1[0], bar1Last]);
        Assert.Equal([1, 1], Beats(selection));

        selection.Mode = SelectionMode.New;
        selection.CombineByMode(score, [bar1Last]);
        Assert.Equal(bar1Last, Assert.Single(selection.Items));
    }

    [Fact]
    public void Rectangle_SelectsTheNotesInsideItsTrackBarBeatAndStringRanges()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectRectangle(score, new SelectionRectangle(0, 0, 0, 0, 0, 1, 1, 2));

        // alphaTab numbers strings from the lowest: beat 0 holds strings 1 and 2; beat 1 is on string 3, outside the range.
        Assert.Equal<int>([0, 0], Beats(selection));
        Assert.Equal<int?>([1, 2], selection.Items.Select(item => item.NoteKey).ToArray());
    }

    [Fact]
    public void Rectangle_WithAddKeepsTheEarlierSelection_AndSkipsRests()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 1, 1, 3));

        selection.SelectRectangle(score, new SelectionRectangle(0, 0, 0, 0, 2, 3, 1, 6), add: true);

        // The rest (beat 2) has no string; the note on string 4 (beat 3) joins.
        Assert.Equal(2, selection.Items.Count);
        Assert.Contains(selection.Items, item => item.Position == new BeatPosition(0, 0, 0, 0, 3) && item.NoteKey == 4);
    }

    [Fact]
    public void SelectBars_TakesEveryBeatOfTheBarsInTheTrackRange()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectBars(score, 0, 1, 1, 1);

        Assert.Equal(8, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.Equal(1, item.Position.Bar));
        Assert.Equal<int>([0, 1], selection.Items.Select(item => item.Position.Track).Distinct().Order().ToArray());
    }

    [Fact]
    public void Range_GrowsAndShrinksWithShift()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 1), BeatAt(score, 0, 0, 3));
        Assert.Equal<int>([1, 2, 3], Beats(selection));

        selection.ExtendTo(BeatAt(score, 0, 1, 1));
        Assert.Equal(5, selection.Items.Count);

        selection.ExtendTo(BeatAt(score, 0, 0, 1));
        Assert.Equal<int>([1], Beats(selection));

        // A target before the anchor grows the range backwards.
        selection.ExtendTo(BeatAt(score, 0, 0, 0));
        Assert.Equal<int>([0, 1], Beats(selection));
    }

    [Fact]
    public void Range_CanSpanTracks()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 0), BeatAt(score, 1, 0, 1));

        Assert.Equal(4, selection.Items.Count);
        Assert.Equal<int>([0, 1], selection.Items.Select(item => item.Position.Track).Distinct().Order().ToArray());
    }

    [Fact]
    public void SelectTrack_AndSelectSong_TakeEveryBeat()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectTrack(score.Tracks[1]);
        Assert.Equal(8, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.Equal(1, item.Position.Track));

        selection.SelectSong(score);
        Assert.Equal(16, selection.Items.Count);
    }

    [Fact]
    public void Refresh_DropsNotesAndBeatsThatWereRemovedFromTheModel()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 0);
        // A note item next to its whole chord (an older selection could hold both).
        var chordBeat = BeatAt(score, 0, 0, 0);
        selection.Restore(selection.Items.Append(new SelectedItem(BeatPosition.Of(chordBeat), (int)chordBeat.Notes[1].String)).ToList(), selection.Anchor);
        Assert.Equal(5, selection.Items.Count);

        var chord = BeatAt(score, 0, 0, 0);
        chord.Notes.Remove(chord.Notes.Single(note => note.String == 2));
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.RemoveAt(3);
        selection.Refresh(score);

        // The removed note and the removed last beat are gone; the whole chord and the other beats stay.
        Assert.Equal(3, selection.Items.Count);
        Assert.DoesNotContain(selection.Items, item => item.NoteKey is not null);
        Assert.Equal<int>([0, 1, 2], Beats(selection));
    }

    private static SelectedItem NoteItem(Score score, int track, int bar, int beat, int noteIndex) =>
        new(BeatPosition.Of(BeatAt(score, track, bar, beat)), (int)BeatAt(score, track, bar, beat).Notes[noteIndex].String);

    private static SelectedItem RestItem(Score score, int bar, int beat) => new(BeatPosition.Of(BeatAt(score, 0, bar, beat)), null);

    private static Selection BarZeroSelected(Score score)
    {
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 0);
        return selection;
    }

    [Fact]
    public void Combine_ReplaceMakesTheResultTheSelection()
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var found = new[] { NoteItem(score, 0, 1, 2, 0), NoteItem(score, 1, 0, 0, 0) };

        string message = selection.Combine(score, found, SelectionCombine.Replace);

        Assert.Equal("", message);
        Assert.Equal(found, selection.Items);
    }

    [Fact]
    public void Combine_ReplaceDropsRepeatedItems_AndKeepsTheOrderOfTheFirstOnes()
    {
        var score = Song();
        var selection = new Selection();
        var single = NoteItem(score, 0, 0, 1, 0);
        var chordLow = NoteItem(score, 0, 0, 0, 0);
        var otherTrack = NoteItem(score, 1, 0, 0, 0);

        selection.Combine(score, [single, chordLow, single, otherTrack, chordLow, otherTrack], SelectionCombine.Replace);

        Assert.Equal([single, chordLow, otherTrack], selection.Items);
    }

    [Fact]
    public void Combine_AddJoinsNoteByNote_AndKeepsNothingTwice()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 0, 0, 0));
        var chordLow = NoteItem(score, 0, 0, 0, 0);
        var single = NoteItem(score, 0, 0, 1, 0);

        selection.Combine(score, [chordLow, single], SelectionCombine.Add);

        // The whole chord became its two notes; the note found inside it is not there twice.
        Assert.Equal(3, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.False(item.IsWholeBeat));
        Assert.Contains(single, selection.Items);
        Assert.Equal(2, selection.Items.Count(item => item.Position.Beat == 0));
    }

    [Fact]
    public void Combine_SubtractTakesNotesOutOfAChordAndARestOutOfTheSelection()
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var chordLow = NoteItem(score, 0, 0, 0, 0);

        selection.Combine(score, [chordLow, RestItem(score, 0, 2)], SelectionCombine.Subtract);

        Assert.Equal(3, selection.Items.Count);
        Assert.DoesNotContain(chordLow, selection.Items);
        Assert.DoesNotContain(selection.Items, item => item.Position.Beat == 2);
        Assert.Equal(2, selection.Items.Count(item => item.Position.Beat != 0));

        var result = new TransposeSelectionCommand(selection.Items.ToList(), 1).Apply(score);
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void Combine_IntersectKeepsOnlyWhatIsInBoth()
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var chordLow = NoteItem(score, 0, 0, 0, 0);

        selection.Combine(score, [chordLow, NoteItem(score, 0, 1, 2, 0)], SelectionCombine.Intersect);

        Assert.Equal([chordLow], selection.Items);
    }

    [Theory]
    [InlineData(SelectionCombine.Replace)]
    [InlineData(SelectionCombine.Add)]
    [InlineData(SelectionCombine.Subtract)]
    [InlineData(SelectionCombine.Intersect)]
    public void Combine_NothingFoundLeavesTheSelectionAndSaysSo(SelectionCombine mode)
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var before = selection.Items.ToList();

        string message = selection.Combine(score, [], mode);

        Assert.Contains("unchanged", message);
        Assert.Equal(before, selection.Items);
    }

    // ----- Voices with nothing in them (Guitar Pro keeps places for four in every bar) -----

    private const string NotesThenARest = "\\title \"T\" . :4 5.6 5.6 5.6 5.6 | 5.6 r 5.6 5.6 |";
    private const string NotesTwice = "\\title \"T\" . :4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 |";

    /// <summary>Voices 2 to 4 in every bar, each with the one stand-in beat a Guitar Pro file has for a voice that is not used.</summary>
    internal static void AddUnusedVoices(Score score)
    {
        var ids = new IdSource(score);
        var bars = score.Tracks[0].Staves[0].Bars.ToList();
        foreach (var bar in bars)
        {
            for (int voiceNumber = bar.Voices.Count; voiceNumber < 4; voiceNumber++)
            {
                var voice = new Voice();
                bar.AddVoice(voice);
                voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter, Id = ids.TakeBeatId() });
            }
        }

        BarRules.Finish(bars);
    }

    private static EditorScreen OpenWithFourVoices(string song)
    {
        var score = TestSongs.FromAlphaTex(song);
        AddUnusedVoices(score);
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
    }

    private static List<(int Bar, int Voice, int Beat)> Places(Selection selection) =>
        [.. selection.Items.Select(item => (item.Position.Bar, item.Position.Voice, item.Position.Beat))];

    [Theory]
    [InlineData("bar", 4)]
    [InlineData("all", 8)]
    [InlineData("shift", 4)]
    public void SelectingAWholeBar_LeavesTheUnusedVoicesOut(string way, int beats)
    {
        using var screen = OpenWithFourVoices(NotesTwice);
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        if (way == "bar")
        {
            screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        }
        else if (way == "all")
        {
            screen.Selection.SelectSong(screen.Score);
        }
        else
        {
            screen.Cursor.GoToBar(0);
            for (int step = 1; step < 4; step++)
            {
                Assert.True(keys.Do(EditorKeys.Find("Right", false, true)!, "Right").Success);
            }
        }

        Assert.Equal(beats, screen.Selection.Items.Count);
        Assert.All(screen.Selection.Items, item => Assert.Equal(0, item.Position.Voice));
    }

    [Fact]
    public void ABarWithNothingInAnyVoice_KeepsOnlyTheBeatOfVoiceOne()
    {
        var score = Song();
        AddUnusedVoices(score);
        NoteEntryTests.MakeUnused(score, 0, Duration.Quarter);
        var selection = new Selection();

        selection.SelectBars(score, 0, 0, 0, 0);

        Assert.Equal([(0, 0, 0)], Places(selection));
    }

    [Fact]
    public void AnUnusedVoiceOneBesideAVoiceWithMusic_IsLeftOut_AndTheAnchorIsInTheSelection()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\voice :4 r r r r | \\voice :2 0.5 0.5 |");
        NoteEntryTests.MakeUnused(score, 0, Duration.Quarter);
        var selection = new Selection();

        selection.SelectBars(score, 0, 0, 0, 0);

        Assert.Equal([(0, 1, 0), (0, 1, 1)], Places(selection));
        Assert.Equal(selection.Items[0].Position, selection.Anchor);
    }

    [Theory]
    [InlineData("length", NotesThenARest)]
    [InlineData("dot", NotesThenARest)]
    [InlineData("tie", NotesTwice)]
    [InlineData("rest", NotesThenARest)]
    [InlineData("clear bar", NotesThenARest)]
    [InlineData("new track", NotesThenARest)]
    [InlineData("arrange", NotesThenARest)]
    [InlineData("close gaps", NotesThenARest)]
    public void ASelectedBarWithUnusedVoices_TakesTheTools_AndTheUnusedVoicesStayEmpty(string tool, string song)
    {
        using var screen = OpenWithFourVoices(song);
        var toolbar = new EditorToolbar(screen);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = tool switch
        {
            "length" => toolbar.SetLength(Duration.Eighth),
            "dot" => toolbar.ToggleDot(),
            "tie" => toolbar.Tie(),
            "rest" => toolbar.Rest(),
            "clear bar" => toolbar.ClearBar(),
            "new track" => screen.Apply(new NewTrackCommand(screen.Selection.Items)),
            "arrange" => screen.Apply(new ArrangeIntoBarsCommand(screen.Selection.Items)),
            _ => screen.Apply(new CloseGapsCommand(screen.Selection.Items)),
        };

        Assert.True(result.Success, result.Message);
        var laterVoices = screen.Score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices.Skip(1));
        Assert.All(laterVoices.SelectMany(voice => voice.Beats), beat => Assert.True(beat.IsEmpty));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    // ----- A group of 7, 9 or 13 notes on beat 1 of one track (R14-Q04-002) -----

    private static string Group(string length, string tuplet, int notes) =>
        $"{length} " + string.Concat(Enumerable.Repeat($"5.6{{tu {tuplet}}} ", notes)) + ":4 6.6 7.6 8.6 |";

    private static string[] PlacesByTrack(Selection selection) =>
        [.. selection.Items.Select(item => $"{item.Position.Track}.{item.Position.Voice}.{item.Position.Beat}").Order(StringComparer.Ordinal)];

    private static string[] Expected(int track, int voice, int firstBeat) =>
        [.. Enumerable.Range(firstBeat, 3).Select(beat => $"{track}.{voice}.{beat}")];

    [Theory]
    [InlineData(":16", "7", 7)]
    [InlineData(":32", "9", 9)]
    [InlineData(":32", "13 8", 13)]
    public void SelectRange_BehindAGroup_TakesThreeBeatsOfEveryTrack_InBothDirections(string length, string tuplet, int notes)
    {
        var score = TestSongs.FromAlphaTex(
            "\\track \"A\" :4 1.6 2.6 3.6 4.6 | \\track \"B\" " + Group(length, tuplet, notes) + " \\track \"C\" :4 1.6 2.6 3.6 4.6 |");
        string[] expected = [.. Expected(0, 0, 1), .. Expected(1, 0, notes), .. Expected(2, 0, 1)];
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 1), BeatAt(score, 2, 0, 3));
        Assert.Equal(expected.Order(StringComparer.Ordinal), PlacesByTrack(selection));

        selection.SelectRange(BeatAt(score, 2, 0, 3), BeatAt(score, 0, 0, 1));
        Assert.Equal(expected.Order(StringComparer.Ordinal), PlacesByTrack(selection));

        selection.SelectRange(BeatAt(score, 1, 0, notes), BeatAt(score, 1, 0, notes + 2));
        selection.ExtendTo(BeatAt(score, 0, 0, 3));
        string[] twoTracks = [.. Expected(0, 0, 1), .. Expected(1, 0, notes)];
        Assert.Equal(twoTracks.Order(StringComparer.Ordinal), PlacesByTrack(selection));
    }

    [Fact]
    public void SelectRange_BehindAGroupInOneVoice_TakesThreeBeatsOfBothVoices()
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" \\voice :4 1.6 2.6 3.6 4.6 | \\voice " + Group(":16", "7", 7));
        var voices = score.Tracks[0].Staves[0].Bars[0].Voices;
        string[] expected = [.. Expected(0, 0, 1), .. Expected(0, 1, 7)];
        var selection = new Selection();

        selection.SelectRange(voices[0].Beats[1], voices[1].Beats[9]);
        Assert.Equal(expected.Order(StringComparer.Ordinal), PlacesByTrack(selection));

        selection.SelectRange(voices[1].Beats[7], voices[0].Beats[3]);
        Assert.Equal(expected.Order(StringComparer.Ordinal), PlacesByTrack(selection));
    }

    [Fact]
    public void SelectRange_StartingOnANoteWithAGraceNote_TakesTheGraceNoteToo()
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" :4 1.6 9.6{gr} 2.6 3.6 4.6 |");
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 2), BeatAt(score, 0, 0, 3));

        Assert.Equal([1, 2, 3], Beats(selection));
    }

    // ----- A range ends where its last note ends (R16-U09-002) -----

    // Bar 1: two half notes in voice 1; two quarters and four eighths in voice 2. Bar 2 is empty room to paste into.
    private const string HalvesOverEighths = "\\title \"T\" . :2 1.6 1.6 | r r | \\voice :4 1.5 1.5 :8 2.5 2.5 2.5 2.5 |";
    private const string SixteenSixteenths = ":16 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6";

    private static Beat VoiceBeat(Score score, int voice, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats[beat];

    private static string[] VoiceBeats(Selection selection) =>
        selection.Items.Select(item => $"{item.Position.Voice}:{item.Position.Beat}").Order().ToArray();

    [Theory]
    [InlineData(0, 1, 0, 1)]
    [InlineData(1, 5, 0, 1)]
    public void Range_TakesWhatStartsWhileItsLastNoteSounds(int anchorVoice, int anchorBeat, int targetVoice, int targetBeat)
    {
        var score = TestSongs.FromAlphaTex(HalvesOverEighths);
        var selection = new Selection();

        selection.SelectRange(VoiceBeat(score, anchorVoice, anchorBeat), VoiceBeat(score, targetVoice, targetBeat));

        Assert.Equal(["0:1", "1:2", "1:3", "1:4", "1:5"], VoiceBeats(selection));
    }

    [Fact]
    public void Range_OverAWholeBarOfTwoVoices_GivesWhatSelectBarGives()
    {
        var score = TestSongs.FromAlphaTex(HalvesOverEighths);
        var bar = new Selection();
        bar.SelectBars(score, 0, 0, 0, 0);
        var range = new Selection();

        range.SelectRange(VoiceBeat(score, 0, 0), VoiceBeat(score, 0, 1));

        Assert.Equal(VoiceBeats(bar), VoiceBeats(range));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" :8 1.6")]
    public void Range_AgainstAWholeNoteOfAnotherTrack_TakesBothBarsAndNothingAfterThem(string tooMuch)
    {
        var score = TestSongs.FromAlphaTex(
            $"\\track \"A\" {SixteenSixteenths} | {SixteenSixteenths} | {SixteenSixteenths} | \\track \"B\" :1 1.6 | :1 1.6{tooMuch} | :1 1.6 |");
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 0), BeatAt(score, 1, 1, 0));

        Assert.Equal(32, selection.Items.Count(item => item.Position.Track == 0 && item.Position.Bar < 2));
        Assert.Equal(34, selection.Items.Count);
    }

    [Fact]
    public void Range_LeavesAGraceNoteBeforeTheNextBeatOut_AndKeepsOneThatIsTheTarget()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :2 1.6 1.6 | r r | \\voice :4 1.5 1.5 3.5{gr} 5.5 1.5 |");
        var selection = new Selection();

        selection.SelectRange(VoiceBeat(score, 0, 0), VoiceBeat(score, 0, 0));
        Assert.Equal(["0:0", "1:0", "1:1"], VoiceBeats(selection));

        var grace = VoiceBeat(score, 1, 2);
        Assert.NotEqual(GraceType.None, grace.GraceType);
        selection.SelectRange(grace, grace);
        Assert.Contains("1:2", VoiceBeats(selection));
    }

    [Fact]
    public void Invert_UsesTheSameEndAsARange()
    {
        var score = TestSongs.FromAlphaTex(HalvesOverEighths);
        var selection = new Selection();
        selection.SelectNotes([VoiceBeat(score, 0, 0).Notes[0], VoiceBeat(score, 0, 1).Notes[0]]);

        selection.Invert(score, 0);

        Assert.Equal(["1:0", "1:1", "1:2", "1:3", "1:4", "1:5"], VoiceBeats(selection));
    }

    private static string VoiceMusic(Score score, int bar, int voice) => string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats
        .Select(beat => $"{beat.Duration}:{string.Join(",", beat.Notes.Select(note => (int)note.RealValue))}"));

    [Fact]
    public void PasteOfATwoVoicePassage_GivesTheSameMusicInBothVoices()
    {
        var score = TestSongs.FromAlphaTex(HalvesOverEighths);
        var selection = new Selection();
        selection.SelectRange(VoiceBeat(score, 0, 0), VoiceBeat(score, 0, 1));
        var copied = ClipboardContent.Copy(score, selection.Items, out string problem);
        Assert.Equal("", problem);

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(VoiceMusic(score, 0, 0), VoiceMusic(score, 1, 0));
        Assert.Equal(VoiceMusic(score, 0, 1), VoiceMusic(score, 1, 1));
    }
    [Fact]
    public void Toggle_AfterAWholeChordJoinedTwoOfItsNotes_LeavesNoNoteTwice()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 (0.1 0.2 0.3) 0.1 0.1 0.1 |"), "", SongPlace.New, [], []));
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        var first = chord.Notes[0];
        var second = chord.Notes[1];
        var third = chord.Notes[2];
        var selection = screen.Selection;
        selection.SelectNote(first);
        selection.Toggle(chord, second);
        selection.Toggle(chord);
        Assert.True(Assert.Single(selection.Items).IsWholeBeat);

        selection.Toggle(chord, first);

        Assert.Equal(new[] { (int)second.String, (int)third.String }.Order(), selection.Items.Select(item => item.NoteKey!.Value).Order());
        Assert.True(screen.Apply(new DeleteSelectionCommand(selection.Items)).Success);
        Assert.Equal(first.RealValue, Assert.Single(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes).RealValue);
    }
}

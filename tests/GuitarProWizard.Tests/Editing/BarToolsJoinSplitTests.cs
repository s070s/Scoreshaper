using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Join bars and Split bar (SS-ED4-JOIN-SPLIT): exact note lists before and after, undo and redo, a refusal each, and no key.</summary>
public class BarToolsJoinSplitTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TwoTracks = Header +
        "\\track \"A\" \\ks D :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 3.6 3.6 3.6 3.6 | " +
        "\\track \"B\" \\ks A :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | r r r r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId) => EditorTools.Registry.ForId(toolId)!.Run(screen, new ToolValues());

    private static Dictionary<string, string> Content(EditorScreen screen) => EditTestHelper.SavedContent(screen.Score);

    private static List<Beat> Beats(EditorScreen screen, int track, int bar, int voice = 0) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[voice].Beats.ToList();

    /// <summary>Each bar of the track as its beats: "fret" for a note, "r" for a rest, "_" for empty space, with the length of the beat in ticks.</summary>
    private static List<string> Bars(EditorScreen screen, int track) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars.Select(bar => string.Join(" ", bar.Voices[0].Beats.Select(beat =>
            $"{(beat.IsEmpty ? "_" : beat.Notes.Count == 0 ? "r" : ((int)beat.Notes[0].Fret).ToString(CultureInfo.InvariantCulture))}/{(int)beat.DisplayDuration}")))];

    private static void GoToBeat(EditorScreen screen, int bar, int beat)
    {
        screen.Cursor.GoToBar(bar, 0);
        for (int step = 0; step < beat; step++)
        {
            screen.Cursor.NextBeat();
        }
    }

    private static void SelectBars(EditorScreen screen, int first, int last) => screen.Selection.SelectBars(screen.Score, 0, screen.Score.Tracks.Count - 1, first, last);

    // ----- Join bars -----

    [Fact]
    public void Join_MakesTheSelectedBarsOneBar_InEveryTrack_WithExactNotes_AndTheTimeSignaturesAddedUp()
    {
        var screen = Open(TwoTracks);
        var before = Content(screen);
        SelectBars(screen, 0, 1);

        var result = Run(screen, "join-bars");

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal((8, 4), ((int)screen.Score.MasterBars[0].TimeSignatureNumerator, (int)screen.Score.MasterBars[0].TimeSignatureDenominator));
        Assert.Equal(["0/960 2/960 3/960 0/960 5/960 5/960 5/960 5/960", "1/960 1/960 1/960 1/960", "3/960 3/960 3/960 3/960"], Bars(screen, 0));
        Assert.Equal(["2/960 2/960 2/960 2/960 3/960 3/960 3/960 3/960", "4/960 4/960 4/960 4/960", "r/960 r/960 r/960 r/960"], Bars(screen, 1));
        Assert.Equal(7680, screen.Score.MasterBars[0].CalculateDuration());
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.True(screen.Redo().Success);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal("0/960 2/960 3/960 0/960 5/960 5/960 5/960 5/960", Bars(screen, 0)[0]);
    }

    [Fact]
    public void Join_KeepsEmptySpaceAsEmptySpace()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 r r 3.6 |");
        Assert.True(screen.Apply(DeleteBeatsCommand.LeaveSpace([new BeatPosition(1, 0, 1, 0, 1), new BeatPosition(1, 0, 1, 0, 2)])).Success);
        Assert.Equal(["2/960 2/960 2/960 2/960", "3/960 _/960 _/960 3/960"], Bars(screen, 1));
        SelectBars(screen, 0, 1);

        var result = Run(screen, "join-bars");

        Assert.True(result.Success, result.Message);
        Assert.Equal(["2/960 2/960 2/960 2/960 3/960 _/960 _/960 3/960"], Bars(screen, 1));
        Assert.True(screen.Undo().Success);
        Assert.Equal(["2/960 2/960 2/960 2/960", "3/960 _/960 _/960 3/960"], Bars(screen, 1));
    }

    [Fact]
    public void Join_IsRefusedForAnotherTimeSignatureARepeatBetweenTheBarsAnotherKeyMoreThanSixteenBeatsOrOneBar_AndChangesNothing()
    {
        string differentTime = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\ts 3 4 :4 0.6 0.6 0.6 |";
        string repeatBetween = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\ro :4 0.6 0.6 0.6 0.6 | \\rc 2 :4 0.6 0.6 0.6 0.6 |";
        string repeatEndBetween = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\rc 2 :4 0.6 0.6 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |";
        string manyBars = Header + "\\track \"A\" " + string.Concat(Enumerable.Repeat(":4 0.6 0.6 0.6 0.6 | ", 5));

        string sectionLater = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\section \"Verse\" :4 0.6 0.6 0.6 0.6 |";
        string otherKey = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\ks D :4 0.6 0.6 0.6 0.6 |";
        string otherClef = Header + "\\track \"A\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | \\clef bass :4 0.6 0.6 0.6 0.6 |";
        string pickupFirst = Header + "\\track \"A\" \\ac :4 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |";

        foreach (var (song, last, words) in new[]
        {
            (differentTime, 1, "time signature"), (repeatBetween, 2, "repeat"), (repeatEndBetween, 2, "repeat"), (manyBars, 4, "20 beats"),
            (sectionLater, 1, "section marker"), (otherKey, 1, "another key"), (otherClef, 1, "clef or number of voices than bar 1 in B"), (pickupFirst, 1, "pickup"),
        })
        {
            var screen = Open(song);
            var before = Content(screen);
            SelectBars(screen, 0, last);

            var result = Run(screen, "join-bars");

            Assert.False(result.Success);
            Assert.Contains(words, result.Message, StringComparison.Ordinal);
            Assert.Equal(0, screen.History.UndoSteps);
            Assert.Equal(before, Content(screen));
        }

        var oneBar = Open(TwoTracks);
        SelectBars(oneBar, 1, 1);
        Assert.Contains("two or more bars", Run(oneBar, "join-bars").Message, StringComparison.Ordinal);
        Assert.Contains("two or more bars", Run(Open(TwoTracks), "join-bars").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Join_MovesTheRepeatEndAndTheTempoChangeOfALaterBar_ToTheirTimeInTheJoinedBar()
    {
        var screen = Open(Header + "\\track \"A\" \\tempo 100 :4 0.6 0.6 0.6 0.6 | \\tempo 140 \\rc 2 :4 0.6 0.6 0.6 0.6 |");
        SelectBars(screen, 0, 1);

        Assert.True(Run(screen, "join-bars").Success);

        var joined = screen.Score.MasterBars[0];
        Assert.Equal(2, joined.RepeatCount);
        Assert.Equal([0.0, 0.5], joined.TempoAutomations.Select(tempo => tempo.RatioPosition).Order());
        Assert.Equal([100.0, 140.0], joined.TempoAutomations.Select(tempo => tempo.Value).Order());
        Assert.True(screen.Undo().Success);
        Assert.Equal(0, screen.Score.MasterBars[0].RepeatCount);
        Assert.Equal([0.0], screen.Score.MasterBars[0].TempoAutomations.Select(tempo => tempo.RatioPosition));
        Assert.Equal(2, screen.Score.MasterBars[1].RepeatCount);
    }

    // ----- Split bar -----

    [Fact]
    public void Split_CutsTheBarInFrontOfTheCursor_InEveryTrack_WithExactNotes_AndTheSecondBarKeepsTheKeyOnEveryTrack()
    {
        var screen = Open(TwoTracks);
        var before = Content(screen);
        GoToBeat(screen, 0, 2);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, screen.Score.MasterBars.Count);
        Assert.Equal([(2, 4), (2, 4), (4, 4)], screen.Score.MasterBars.Take(3).Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)));
        Assert.Equal(["0/960 2/960", "3/960 0/960", "5/960 5/960 5/960 5/960", "1/960 1/960 1/960 1/960", "3/960 3/960 3/960 3/960"], Bars(screen, 0));
        Assert.Equal(["2/960 2/960", "2/960 2/960", "3/960 3/960 3/960 3/960", "4/960 4/960 4/960 4/960", "r/960 r/960 r/960 r/960"], Bars(screen, 1));
        Assert.All(screen.Score.Tracks, track => Assert.Equal(track.Staves[0].Bars[0].KeySignature, track.Staves[0].Bars[1].KeySignature));
        Assert.Equal([KeySignature.D, KeySignature.A], screen.Score.Tracks.Select(track => track.Staves[0].Bars[1].KeySignature));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.True(screen.Redo().Success);
        Assert.Equal(5, screen.Score.MasterBars.Count);
    }

    [Fact]
    public void Split_CutsARestThatCrossesTheCut_IntoTwo_AndEmptySpaceStaysEmptySpace()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | \\track \"B\" :2 r :4 2.6 2.6 | \\track \"C\" :1 r |");
        Assert.True(screen.Apply(DeleteBeatsCommand.LeaveSpace([new BeatPosition(2, 0, 0, 0, 0)])).Success);
        GoToBeat(screen, 0, 1);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, 4), (3, 4)], screen.Score.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)));
        Assert.Equal(["r/960", "r/960 2/960 2/960"], Bars(screen, 1));
        Assert.Equal(["_/960", "_/2880"], Bars(screen, 2));
        Assert.True(screen.Undo().Success);
        Assert.Equal(["r/1920 2/960 2/960"], Bars(screen, 1));
        Assert.Equal(["_/3840"], Bars(screen, 2));
    }

    [Theory]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 0.6 | -.6 2.6 3.6 0.6 |")]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | \\voice :2 3.5 5.5 | -.5 r |")]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | -.6 r r r |")]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 7.3{b (0 4)} | -.3 2.6 3.6 0.6 |")]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 5.3{h} | 7.3 2.6 3.6 0.6 |")]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 5.3{sl} | 7.3 2.6 3.6 0.6 |")]
    [InlineData("\\track \"A\" :4 0.6 2.6 3.6 0.6 | \\rc 2 -.6 2.6 3.6 0.6 |")]
    public void Split_WorksWhereANoteOrAMarkGoesIntoTheNextBar_AndKeepsIt(string tracks)
    {
        var screen = Open(Header + tracks);
        GoToBeat(screen, 0, 2);
        var before = Content(screen);
        string ties = EditTestHelper.TieLinks(screen.Score);
        int marks = MarkedNoteCount(screen.Score);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(ties, EditTestHelper.TieLinks(screen.Score));
        Assert.Equal(marks, MarkedNoteCount(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
        Assert.Equal(ties, EditTestHelper.TieLinks(screen.Score));
    }

    /// <summary>The notes that are held, bent, slid or hammered.</summary>
    private static int MarkedNoteCount(Score score) => score.Tracks.SelectMany(track => track.Staves[0].Bars).SelectMany(bar => bar.Voices)
        .SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
        .Count(note => note.IsTieDestination || note.HasBend || note.IsHammerPullOrigin || note.SlideOutType != SlideOutType.None);

    [Fact]
    public void Split_IsRefusedForANoteOrTupletAcrossTheCutAPickupTheFirstBeatOrATieIntoTheNextBar_AndChangesNothing()
    {
        string noteAcross = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :2 2.6 3.6 | 1.6 1.6 |";
        string tupletAcross = Header + "\\track \"A\" :4 0.6 :8 2.6 {tu 3} 3.6 {tu 3} 0.6 {tu 3} :4 0.6 0.6 | \\track \"B\" :4 2.6 :8 3.6 {tu 3} 3.6 {tu 3} 3.6 {tu 3} :4 2.6 2.6 |";
        string endsBeforeTheCut = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 2.6 | -.6 2.6 3.6 0.6 |";
        string pickup = Header + "\\track \"A\" \\ac :4 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |";
        foreach (var (song, beat, words) in new[] { (noteAcross, 1, "passes the place"), (tupletAcross, 2, "tuplet"), (TwoTracks, 0, "second or a later beat"), (endsBeforeTheCut, 2, "B, bar 1, is held into the next bar"), (pickup, 1, "A pickup bar cannot be split.") })
        {
            var screen = Open(song);
            GoToBeat(screen, 0, beat);
            var before = Content(screen);

            var result = Run(screen, "split-bar");

            Assert.False(result.Success, song);
            Assert.Contains(words, result.Message, StringComparison.Ordinal);
            Assert.Equal(0, screen.History.UndoSteps);
            Assert.Equal(before, Content(screen));
        }
    }

    [Theory]
    [InlineData("7 4", 7, 1)]
    [InlineData("7 4", 7, 4)]
    [InlineData("4 4", 4, 1)]
    [InlineData("4 4", 4, 2)]
    public void Split_AnUnusedFirstVoice_GetsNoRestInEitherHalf(string signature, int quarters, int cut)
    {
        string notes = string.Join(" ", Enumerable.Repeat("0.6", quarters));
        var screen = Open($"{Header}\\track \"A\" \\ts {signature} :4 {notes} | \\track \"B\" r.4 |");
        var silent = screen.Score.Tracks[1].Staves[0].Bars[0];
        silent.Voices[0].Beats[0].IsEmpty = true;
        BarRules.Finish([silent]);
        var before = Content(screen);
        GoToBeat(screen, 0, cut);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.All(Beats(screen, 1, 0).Concat(Beats(screen, 1, 1)), beat => Assert.True(beat.IsEmpty));
        if (cut * 2 == quarters)
        {
            // Only halves of one time signature can be joined again.
            SelectBars(screen, 0, 1);
            var joined = Run(screen, "join-bars");
            Assert.True(joined.Success, joined.Message);
            Assert.All(Beats(screen, 1, 0), beat => Assert.True(beat.IsEmpty));
            Assert.True(screen.Undo().Success);
        }

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    /// <summary>A bar of one tuplet group (its note value, notes and beats of 4/4) and quarters, over a track of quarters.</summary>
    private static string GroupOnBeatOne(int value, int notes, int groupBeats)
    {
        string group = string.Join(" ", Enumerable.Repeat($"1.6 {{tu {notes} {(notes == 7 ? 4 : 8)}}}", notes));
        string quarters = string.Join(" ", Enumerable.Repeat("3.6", 4 - groupBeats));
        return string.Create(CultureInfo.InvariantCulture, $"{Header}\\track \"A\" :{value} {group} :4 {quarters} | \\track \"B\" :4 3.5 3.5 3.5 3.5 |");
    }

    [Theory]
    [InlineData(16, 7, 1, 2)]
    [InlineData(16, 7, 1, 3)]
    [InlineData(32, 9, 1, 2)]
    [InlineData(32, 9, 1, 3)]
    [InlineData(32, 11, 1, 2)]
    [InlineData(32, 11, 1, 3)]
    [InlineData(32, 13, 1, 2)]
    [InlineData(32, 13, 1, 3)]
    [InlineData(16, 9, 2, 3)]
    [InlineData(16, 11, 2, 3)]
    [InlineData(16, 13, 2, 3)]
    public void Split_BehindAGroupWithCutLengths_PutsEveryNoteInItsPlace(int value, int notes, int groupBeats, int atBeat)
    {
        foreach (int track in new[] { 0, 1 })
        {
            var screen = Open(GroupOnBeatOne(value, notes, groupBeats));
            var whole = new[] { Bars(screen, 0)[0], Bars(screen, 1)[0] };
            var before = Content(screen);
            screen.Cursor.GoToBar(0, track);
            int steps = track == 0 ? notes + atBeat - 1 - groupBeats : atBeat - 1;
            for (int step = 0; step < steps; step++)
            {
                screen.Cursor.NextBeat();
            }

            var result = Run(screen, "split-bar");

            Assert.True(result.Success, result.Message);
            Assert.Equal([(atBeat - 1, 4), (5 - atBeat, 4)], screen.Score.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)));
            Assert.Equal(whole, Enumerable.Range(0, 2).Select(part => string.Join(" ", Bars(screen, part))));
            Assert.True(screen.Undo().Success);
            Assert.Equal(before, Content(screen));
        }
    }

    [Theory]
    [InlineData(16, 7, 1)]
    [InlineData(16, 13, 2)]
    public void Split_InsideAGroupWithCutLengths_IsRefusedAsInsideATuplet(int value, int notes, int groupBeats)
    {
        var screen = Open(GroupOnBeatOne(value, notes, groupBeats));
        var before = Content(screen);
        GoToBeat(screen, 0, 4);

        var result = Run(screen, "split-bar");

        Assert.False(result.Success);
        Assert.Contains("tuplet", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, Content(screen));
    }

    /// <summary>A pedal pressed on beats 1 and 3 of the bar and let go a beat later each time.</summary>
    private static void GivePedals(Bar bar)
    {
        foreach (var (type, ratio) in new[] { (SustainPedalMarkerType.Down, 0.0), (SustainPedalMarkerType.Up, 0.25), (SustainPedalMarkerType.Down, 0.5), (SustainPedalMarkerType.Up, 1.0) })
        {
            bar.SustainPedals.Add(new SustainPedalMarker { PedalType = type, RatioPosition = ratio, Bar = bar });
        }
    }

    private static List<(SustainPedalMarkerType Type, double Ratio)> Pedals(Bar bar) => [.. bar.SustainPedals.Select(mark => (mark.PedalType, mark.RatioPosition))];

    [Theory]
    [InlineData("join-bars")]
    [InlineData("split-bar")]
    public void UndoOfMovedPedalMarks_PutsThemBackInTheirOrder(string tool)
    {
        var screen = Open(ThreeBars);
        var bar = screen.Score.Tracks[0].Staves[0].Bars[1];
        GivePedals(bar);
        var marks = Pedals(bar);
        var before = Content(screen);
        if (tool == "join-bars")
        {
            SelectBars(screen, 0, 1);
        }
        else
        {
            GoToBeat(screen, 1, 1);
        }

        var result = Run(screen, tool);
        Assert.True(result.Success, result.Message);
        Assert.True(screen.Undo().Success);

        Assert.Equal(marks, Pedals(screen.Score.Tracks[0].Staves[0].Bars[1]));
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void BothTools_AreInTheBarsAndRepeatsGroup_WithNoKeys()
    {
        foreach (string id in new[] { "join-bars", "split-bar" })
        {
            var tool = EditorTools.Registry.ForId(id)!;
            Assert.Equal(BarTools.Group, tool.Group);
            Assert.Equal("", EditorKeys.ShortcutOf(tool.Action));
        }
    }

    // ----- Marks of the bars -----

    private const string ThreeBars = Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 |";

    /// <summary>Joins bars 1 and 2, then undoes, which must give the old song back.</summary>
    private static void JoinTwoAndUndo(EditorScreen screen, Action joined)
    {
        var before = Content(screen);
        SelectBars(screen, 0, 1);
        var result = Run(screen, "join-bars");
        Assert.True(result.Success, result.Message);
        joined();
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    private static void AssertJoinRefused(EditorScreen screen, string words)
    {
        var before = Content(screen);
        SelectBars(screen, 0, 1);
        var result = Run(screen, "join-bars");
        Assert.False(result.Success);
        Assert.Contains(words, result.Message, StringComparison.Ordinal);
        Assert.Equal(before, Content(screen));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void Join_TheJoinedBarHasTheDoubleLineOfTheLastBar(int barWithLine, bool isDouble)
    {
        var screen = Open(ThreeBars);
        Assert.True(screen.Apply(new SetBarlineCommand(barWithLine, true)).Success);

        JoinTwoAndUndo(screen, () => Assert.Equal(isDouble, SetBarlineCommand.IsShownDouble(screen.Score, 0)));
    }

    [Fact]
    public void Join_IsRefusedForAJumpAtTheEndOfTheFirstBar_AndForAnotherSwingFeelOrFreeTime()
    {
        var jump = Open(ThreeBars);
        jump.Score.MasterBars[0].AddDirection(Direction.JumpDaCapo);
        AssertJoinRefused(jump, "Bar 1 has a section marker or a jump");

        var swing = Open(ThreeBars);
        swing.Score.MasterBars[1].TripletFeel = TripletFeel.Triplet8th;
        AssertJoinRefused(swing, "swing feel");

        var free = Open(ThreeBars);
        free.Score.MasterBars[1].IsFreeTime = true;
        AssertJoinRefused(free, "free time");
    }

    [Fact]
    public void Split_MovesTheDoubleLineToTheSecondBar_AndUndoPutsItBack()
    {
        var screen = Open(ThreeBars);
        Assert.True(screen.Apply(new SetBarlineCommand(0, true)).Success);
        var before = Content(screen);
        GoToBeat(screen, 0, 2);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.False(SetBarlineCommand.IsShownDouble(screen.Score, 0));
        Assert.True(SetBarlineCommand.IsShownDouble(screen.Score, 1));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Theory]
    [InlineData(":8 2.6", ":4 3.6 3.6 3.6 3.6")]
    [InlineData(":16 2.6", ":4 3.6 3.6 3.6 3.6")]
    public void Join_AShortFirstBarGetsEmptySpace_SoEveryNoteKeepsItsPlace(string lastBeat, string secondBar)
    {
        var screen = Open(Header + $"\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | \\track \"B\" :4 2.6 2.6 2.6 {lastBeat} | {secondBar} |");
        var starts = NoteStarts(screen.Score, 1);

        JoinTwoAndUndo(screen, () => Assert.Equal(starts, NoteStarts(screen.Score, 1)));
    }

    private static List<double> NoteStarts(Score score, int track) =>
        [.. score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats.Where(beat => beat.Notes.Count > 0).Select(beat => bar.MasterBar.Start + beat.DisplayStart))];

    [Theory]
    [InlineData(":4 2.6 2.6 2.6 2.6 2.6", "longer than its time signature")]
    [InlineData(":4 2.6 2.6 2.6 :8 2.6{tu 3}", "no rest can fill")]
    public void Join_IsRefusedForABarWhoseLengthCannotBeKept(string firstBar, string words)
    {
        var screen = Open(Header + $"\\track \"B\" {firstBar} | :4 3.6 3.6 3.6 3.6 |");

        AssertJoinRefused(screen, words);
    }

    private static EditorScreen OpenWithSigns(string alphaTex, params int[] markedBars)
    {
        var screen = Open(alphaTex);
        foreach (int bar in markedBars)
        {
            screen.Score.Tracks[0].Staves[0].Bars[bar].SimileMark = SimileMark.Simple;
        }

        return screen;
    }

    [Fact]
    public void Join_BarsWithRepeatSigns_KeepTheMusic_AlsoInTheBarBehind()
    {
        var screen = OpenWithSigns(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | r r r r |", 1, 2);
        const string Notes = "0/960 2/960 3/960 0/960";

        JoinTwoAndUndo(screen, () => Assert.Equal([$"{Notes} {Notes}", Notes], Bars(screen, 0)));
    }

    [Fact]
    public void Split_ABarWithARepeatSign_CutsTheMusicItPlays_AndTheSignAfterItStillPlaysAllOfIt()
    {
        var screen = OpenWithSigns(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | r r r r |", 1, 2);
        var before = Content(screen);
        GoToBeat(screen, 1, 2);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal(["0/960 2/960 3/960 0/960", "0/960 2/960", "3/960 0/960", "0/960 2/960 3/960 0/960"], Bars(screen, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Fact]
    public void Split_ARestOfAnotherTrackKeepsItsTextChordNameLyricAndSound_OnItsFirstPiece()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | \\track \"B\" :1 r |");
        var track = screen.Score.Tracks[1];
        var rest = track.Staves[0].Bars[0].Voices[0].Beats[0];
        track.Staves[0].AddChord("am", new Chord { Name = "Am" });
        (rest.Text, rest.ChordId, rest.Lyrics) = ("soft", "am", ["la"]);
        rest.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, 30));
        var before = Content(screen);
        GoToBeat(screen, 0, 2);

        var result = Run(screen, "split-bar");

        Assert.True(result.Success, result.Message);
        var first = Assert.Single(Beats(screen, 1, 0));
        Assert.Equal(("soft", "Am", "la"), (first.Text, first.Chord!.Name, Assert.Single(first.Lyrics!)));
        Assert.Single(first.Automations, mark => mark.Type == AutomationType.Instrument && mark.Value == 30);
        var second = Assert.Single(Beats(screen, 1, 1));
        Assert.Null(second.Text);
        Assert.Equal(30, SoundCarrier.ReadSoundsAtBarStarts(track)[1][AutomationType.Instrument]);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Content(screen));
    }

    [Theory]
    [InlineData("\\ts 12 8 :4 r r r r r r | r r r r r r |", 1, "The joined bar would have 24 beats. Join bars makes bars of at most 16 beats.")]
    [InlineData(":1 r | r | r | r | r |", 4, "The joined bar would have 20 beats. Join bars makes bars of at most 16 beats. Select fewer bars.")]
    public void Join_OfTooManyBeats_AdvisesFewerBarsOnlyWhenMoreThanTwoAreSelected(string bars, int last, string sentence)
    {
        var screen = Open(Header + "\\track \"A\" " + bars);
        var before = Content(screen);
        SelectBars(screen, 0, last);

        var result = Run(screen, "join-bars");

        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, Content(screen));
    }

    // ----- Join bars: marks on bars a track does not use -----

    /// <summary>Makes the bar what an old Guitar Pro file has where a track does nothing: one empty quarter beat.</summary>
    private static Beat StandIn(EditorScreen screen, int track, int bar)
    {
        var target = screen.Score.Tracks[track].Staves[0].Bars[bar];
        var beat = target.Voices[0].Beats[0];
        beat.IsEmpty = true;
        BarRules.Finish([target]);
        Assert.True(target.Voices[0].IsEmpty);
        return beat;
    }

    private static void GiveMarks(Beat beat, int sound, string text)
    {
        beat.Automations.Add(Automation.BuildInstrumentAutomation(false, 0, sound));
        beat.Automations.Add(new Automation { Type = AutomationType.Volume, Value = 5 });
        beat.Text = text;
    }

    private static List<Beat> AllBeats(EditorScreen screen, int track) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)];

    [Theory]
    [InlineData(":4 2.6 2.6 2.6 2.6", ":4 r", false, true)]
    [InlineData(":4 r r r r", ":4 r", false, true)]
    [InlineData(":4 r", ":4 2.6 2.6 2.6 2.6", true, false)]
    [InlineData(":4 r", ":4 r", true, true)]
    public void Join_KeepsTheMarksOfABarTheTrackDoesNotUse(string first, string second, bool firstIsEmpty, bool secondIsEmpty)
    {
        var screen = Open(Header + $"\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" {first} | {second} | :4 3.6 3.6 3.6 3.6 |");
        if (firstIsEmpty)
        {
            GiveMarks(StandIn(screen, 1, 0), 30, "strings");
        }

        if (secondIsEmpty)
        {
            var beat = StandIn(screen, 1, 1);
            GiveMarks(beat, firstIsEmpty ? 40 : 30, firstIsEmpty ? "" : "strings");
        }

        int newSound = firstIsEmpty && secondIsEmpty ? 40 : 30;
        var track = screen.Score.Tracks[1];
        double oldStart = SoundCarrier.ReadSoundsAtBarStarts(track)[0].GetValueOrDefault(AutomationType.Instrument, -1);

        JoinTwoAndUndo(screen, () =>
        {
            Assert.Equal(newSound, SoundCarrier.ReadSoundsAtBarStarts(track)[1][AutomationType.Instrument]);
            var marks = AllBeats(screen, 1).SelectMany(beat => beat.Automations).ToList();
            Assert.Single(marks, mark => mark.Type == AutomationType.Instrument && mark.Value == newSound);
            Assert.Single(marks, mark => mark.Type == AutomationType.Volume);
            Assert.Single(AllBeats(screen, 1), beat => beat.Text == "strings");
            if (!firstIsEmpty)
            {
                Assert.Equal(oldStart, SoundCarrier.ReadSoundsAtBarStarts(track)[0].GetValueOrDefault(AutomationType.Instrument, -1));
            }
        });
        Assert.True(screen.Redo().Success);
        Assert.Equal(newSound, SoundCarrier.ReadSoundsAtBarStarts(track)[1][AutomationType.Instrument]);
    }

    // ----- Join bars: whole-bar rests -----

    [Theory]
    [InlineData("3 4", "r.1", "r.1", 2)]
    [InlineData("3 4", "r.1", ":4 2.6 2.6 2.6", 2)]
    [InlineData("3 4", ":4 2.6 2.6 2.6", "r.1", 2)]
    [InlineData("4 2", "r.1", ":2 2.6 2.6 2.6 2.6", 2)]
    [InlineData("6 4", "r.1", ":4 2.6 2.6 2.6 2.6 2.6 2.6", 2)]
    public void Join_AWholeBarRestIsAsLongAsItsBar(string signature, string first, string second, int bars)
    {
        var screen = Open(Header + $"\\track \"A\" \\ts {signature} {first} | {second} |");
        screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text = "tacet";
        double total = screen.Score.MasterBars.Take(bars).Sum(bar => bar.CalculateDuration());
        var starts = NoteStarts(screen.Score, 0);

        JoinTwoAndUndo(screen, () =>
        {
            Assert.Equal(total, Beats(screen, 0, 0).Sum(beat => beat.PlaybackDuration));
            Assert.Equal(starts, NoteStarts(screen.Score, 0));
            Assert.Equal("tacet", Beats(screen, 0, 0)[0].Text);
        });
    }

    [Fact]
    public void Join_ADottedWholeRestInFourFourBecomesTheRestsOfItsBar()
    {
        var screen = Open(Header + "\\track \"A\" r.1 | :4 2.6 2.6 2.6 2.6 |");
        var rest = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        rest.Dots = 1;
        BarRules.Finish([rest.Voice.Bar]);

        JoinTwoAndUndo(screen, () => Assert.Equal(7680, Beats(screen, 0, 0).Sum(beat => beat.PlaybackDuration)));
    }

    // ----- Join bars: markers and jumps -----

    private static string Bars44(int count) => Header + "\\track \"A\" " + string.Concat(Enumerable.Repeat(":4 0.6 0.6 0.6 0.6 | ", count));

    private static void Mark(EditorScreen screen, params int[] bars) =>
        bars.ToList().ForEach(bar => Assert.True(screen.Apply(new SetSectionCommand(bar, new SectionMarker("A", "Verse"))).Success));

    private static string Refusal(EditorScreen screen, int lastBar)
    {
        SelectBars(screen, 0, lastBar);
        var result = Run(screen, "join-bars");
        Assert.False(result.Success);
        return result.Message;
    }

    [Fact]
    public void Join_NamesWhatCannotBeTakenOffBeforeTheMarkers_AndAllMarkedBarsInOneSentence()
    {
        var tooLong = Open(Bars44(5));
        Mark(tooLong, 2);
        Assert.Contains("20 beats", Refusal(tooLong, 4), StringComparison.Ordinal);

        var one = Open(Bars44(2));
        Mark(one, 1);
        Assert.Equal("Bar 2 has a section marker or a jump, which a join would lose: take it off first.", Refusal(one, 1));

        var otherTime = Open(Bars44(2) + " \\ts 3 4 :4 0.6 0.6 0.6 |");
        Mark(otherTime, 1);
        Assert.Contains("time signature", Refusal(otherTime, 2), StringComparison.Ordinal);

        var two = Open(Bars44(4));
        Mark(two, 1, 2);
        Assert.Equal("Bars 2 and 3 have a section marker or a jump, which a join would lose: take them off first.", Refusal(two, 3));
    }

    [Fact]
    public void Join_KeepsTheMarkerOfTheFirstBarAndTheJumpThatEndsTheLastOne()
    {
        var marked = Open(ThreeBars);
        Mark(marked, 0);
        JoinTwoAndUndo(marked, () => Assert.Equal("Verse", SectionMarker.Of(marked.Score.MasterBars[0]).Name));

        var jump = Open(ThreeBars);
        jump.Score.MasterBars[1].AddDirection(Direction.JumpDaCapo);
        JoinTwoAndUndo(jump, () => Assert.Contains(Direction.JumpDaCapo, jump.Score.MasterBars[0].Directions!));
        Assert.Contains(Direction.JumpDaCapo, jump.Score.MasterBars[1].Directions!);
    }

    // ----- Split bar: slides and hammer-ons -----

    [Theory]
    [InlineData("ss")]
    [InlineData("h")]
    public void Split_TakesOffASlideOrHammerOnWhoseSecondNoteIsNowTooFar_AndKeepsOneThatReachesTheNextBar(string mark)
    {
        var parted = Open(Header + $"\\track \"A\" :4 3.6{{{mark}}} 2.5 5.6 7.6 |");
        var before = Content(parted);
        GoToBeat(parted, 0, 1);

        var result = Run(parted, "split-bar");

        Assert.True(result.Success, result.Message);
        Assert.Equal("Dropped 1 slide or hammer-on that lost its next note.", result.Message);
        var first = Beats(parted, 0, 0)[0].Notes[0];
        Assert.False(first.IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, first.SlideOutType);
        TestSongs.RoundTrip(parted.Score);
        Assert.True(parted.Undo().Success);
        Assert.Equal(before, Content(parted));

        var kept = Open(Header + $"\\track \"A\" :4 3.6{{{mark}}} 2.5 5.6 7.6 |");
        GoToBeat(kept, 0, 2);

        var keptResult = Run(kept, "split-bar");

        Assert.True(keptResult.Success, keptResult.Message);
        Assert.DoesNotContain("Dropped", keptResult.Message, StringComparison.Ordinal);
        var held = Beats(kept, 0, 0)[0].Notes[0];
        Assert.True(held.IsHammerPullOrigin || held.SlideOutType == SlideOutType.Shift);
    }
}

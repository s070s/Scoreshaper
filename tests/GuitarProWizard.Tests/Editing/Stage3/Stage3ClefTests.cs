using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-BAR-CLEF: Track clef (treble, treble 8vb or 8va, bass, alto, tenor) and Change clef at this bar: kept by a Guitar Pro save, undone by undo, the sound never
/// changes, the page draws every clef it offers and repeats it at each line start, and a click on the staff still gives the sounding pitch.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3ClefTests
{
    private const int LastBar = 49;
    private const double PageWidth = 1200;

    private static readonly string FiftyBars = "\\title \"T\" . \\track \"G\" " + string.Concat(Enumerable.Repeat(":4 5.6 6.6 7.6 8.6 | ", LastBar + 1));

    private const double HeadTolerance = 2;
    private const int ViewportWidth = 1100;
    private const int ViewportHeight = 700;
    private const string NotesThenRests = "\\title \"T\" . \\track \"G\" :4 3.6 0.5 2.4 5.3 | :4 r r r r |";

    /// <summary>The clefs the windows offer other than the treble clef every song starts with, with the symbol the page draws for each.</summary>
    public static TheoryData<Clef, Ottavia, MusicFontSymbol> OtherClefSymbols => new()
    {
        { Clef.G2, Ottavia._8vb, MusicFontSymbol.GClef8vb },
        { Clef.G2, Ottavia._8va, MusicFontSymbol.GClef8va },
        { Clef.F4, Ottavia.Regular, MusicFontSymbol.FClef },
        { Clef.C3, Ottavia.Regular, MusicFontSymbol.CClef },
        { Clef.C4, Ottavia.Regular, MusicFontSymbol.CClef },
    };

    public static TheoryData<Clef, Ottavia> OtherClefs
    {
        get
        {
            var data = new TheoryData<Clef, Ottavia>();
            OtherClefSymbols.Select(row => ((Clef)row[0], (Ottavia)row[1])).ToList().ForEach(row => data.Add(row.Item1, row.Item2));
            return data;
        }
    }

    private static List<Bar> BarsOf(Score score) => [.. score.Tracks[0].Staves[0].Bars];

    /// <summary>The clef runs of the first track: each clef with the bar (from 1) where it starts, for example "G2 Regular@1 F4 Regular@4".</summary>
    private static string Clefs(Score score)
    {
        var runs = new List<string>();
        string? last = null;
        foreach (var bar in BarsOf(score))
        {
            string text = $"{bar.Clef} {bar.ClefOttava}";
            if (text != last)
            {
                runs.Add($"{text}@{bar.Index + 1}");
                last = text;
            }
        }

        return string.Join(" ", runs);
    }

    /// <summary>The sounding pitch of every note of the first track, in order.</summary>
    private static string Sound(Score score) => string.Join(",", BarsOf(score).SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => note.RealValue));

    private static EditorScreen Open(string alphaTex = NotesThenRests) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static ToolValues Typed(EditorScreen screen, EditorAction action, params (string Key, string Text)[] changes)
    {
        var tool = EditorTools.Registry.ForAction(action)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        return changes.Aggregate(values, (now, change) => now.With(change.Key, change.Text));
    }

    [Theory]
    [MemberData(nameof(OtherClefs))]
    public void AClefChange_InBar1AndInBar50_KeepsEveryPitch_IsKeptByASave_AndUndone(Clef clef, Ottavia ottava)
    {
        foreach (int bar in new[] { 0, LastBar })
        {
            var score = TestSongs.FromAlphaTex(FiftyBars);
            string soundBefore = Sound(score);

            string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetClefCommand(0, bar, clef, ottava), Clefs);

            Assert.Equal(bar == 0 ? $"{clef} {ottava}@1" : $"G2 Regular@1 {clef} {ottava}@{bar + 1}", applied);
            Assert.Equal(soundBefore, Sound(score));
        }
    }

    [Theory]
    [MemberData(nameof(OtherClefs))]
    public void TheSound_IsTheSameWithTheClefOn_AfterASaveAndReopenToo(Clef clef, Ottavia ottava)
    {
        var score = TestSongs.FromAlphaTex(FiftyBars);
        string plain = Sound(score);

        Assert.True(new SetClefCommand(0, 0, clef, ottava).Apply(score).Success);
        Assert.True(new SetClefCommand(0, LastBar, Clef.G2, Ottavia.Regular).Apply(score).Success);

        Assert.Equal(plain, Sound(score));
        Assert.Equal(plain, Sound(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TrackClef_ChangesTheFirstRunOnly_AndALaterChangeStays()
    {
        var score = TestSongs.FromAlphaTex(FiftyBars);
        Assert.True(new SetClefCommand(0, 2, Clef.F4, Ottavia.Regular).Apply(score).Success);
        Assert.Equal("G2 Regular@1 F4 Regular@3", Clefs(score));

        Assert.True(new SetClefCommand(0, 0, Clef.C3, Ottavia.Regular).Apply(score).Success);

        Assert.Equal("C3 Regular@1 F4 Regular@3", Clefs(score));
    }

    [Fact]
    public void AChangeLastsUntilTheNextChange_AndSameAsBeforeTakesItAway_UndoAndRedoWork()
    {
        using var screen = Open(FiftyBars);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(screen.Apply(new SetClefCommand(0, 10, Clef.F4, Ottavia.Regular)).Success);
        Assert.True(screen.Apply(new SetClefCommand(0, 20, Clef.C4, Ottavia.Regular)).Success);
        Assert.Equal("G2 Regular@1 F4 Regular@11 C4 Regular@21", Clefs(screen.Score));

        var removed = screen.Apply(SetClefCommand.Remove(0, 10));

        Assert.True(removed.Success, removed.Message);
        Assert.Equal("G2 Regular@1 C4 Regular@21", Clefs(screen.Score));
        Assert.Equal("Undo Remove clef change", screen.History.UndoText);
        Assert.Equal(Clefs(screen.Score), Clefs(TestSongs.RoundTrip(screen.Score)));
        Assert.True(screen.Undo().Success);
        Assert.Equal("G2 Regular@1 F4 Regular@11 C4 Regular@21", Clefs(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("G2 Regular@1 C4 Regular@21", Clefs(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal("G2 Regular@1", Clefs(screen.Score));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ARefusedChange_SaysWhy_AndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(FiftyBars + "\\track \"D\" \\instrument percussion :4 42 38 42 38 |");

        Assert.Equal("Bar 1 has this clef already.", new SetClefCommand(0, 0, Clef.G2, Ottavia.Regular).Apply(score).Message);
        Assert.Equal("The first bar needs a clef.", SetClefCommand.Remove(0, 0).Apply(score).Message);
        Assert.Equal("Bar 4 has no clef change of its own.", SetClefCommand.Remove(0, 3).Apply(score).Message);
        Assert.Equal("The song has bars 1 to 50.", new SetClefCommand(0, 50, Clef.F4, Ottavia.Regular).Apply(score).Message);
        Assert.Equal("The song has no such track.", new SetClefCommand(5, 0, Clef.F4, Ottavia.Regular).Apply(score).Message);
        Assert.Equal("A drum track has no clef to change.", new SetClefCommand(1, 0, Clef.F4, Ottavia.Regular).Apply(score).Message);
        Assert.Equal("G2 Regular@1", Clefs(score));
    }

    [Fact]
    public void TheWindows_OpenWithTheBarsClef_AndTheLineSameAsBeforeTakesTheChangeAway()
    {
        using var screen = Open(FiftyBars);
        var change = EditorTools.Registry.ForAction(EditorAction.ChangeClef)!;
        var track = EditorTools.Registry.ForAction(EditorAction.TrackClef)!;
        Assert.Equal("Treble", Typed(screen, EditorAction.TrackClef).Text("clef"));

        Assert.True(change.Run(screen, Typed(screen, EditorAction.ChangeClef, ("bar", "4"), ("clef", "Bass"))).Success);
        Assert.True(track.Run(screen, Typed(screen, EditorAction.TrackClef, ("clef", "Treble 8vb"))).Success);

        Assert.Equal("G2 _8vb@1 F4 Regular@4", Clefs(screen.Score));
        Assert.Equal("Undo Set clef Treble 8vb", screen.History.UndoText);
        Assert.True(change.Run(screen, Typed(screen, EditorAction.ChangeClef, ("bar", "4"), ("clef", "Same as before"))).Success);
        Assert.Equal("G2 _8vb@1", Clefs(screen.Score));
    }

    [Fact]
    public void TheWindowsOffer_TheFiveClefsAndTheTwoOctaveShiftsOfTheTrebleOnly_AndNothingForDrums()
    {
        Assert.Equal(["Keep as it is", "Treble", "Treble 8vb", "Treble 8va", "Bass", "Alto", "Tenor"], ClefTool.TrackFields[0].Choices);
        Assert.Equal(["Keep as it is", "Same as before", "Treble", "Treble 8vb", "Treble 8va", "Bass", "Alto", "Tenor"], ClefTool.BarFields[1].Choices);
    }

    [Theory]
    [MemberData(nameof(OtherClefSymbols))]
    public void ThePageDrawsTheClefOfTheChange_AndRepeatsItAtEachLineStart(Clef clef, Ottavia ottava, MusicFontSymbol symbol)
    {
        // Measured with alphaTab 1.8.4: every clef offered is drawn at the bar where it changes and again at the start of each later line; the tab keeps its tab clef.
        var score = TestSongs.FromAlphaTex(FiftyBars);
        Assert.True(new SetClefCommand(0, 0, clef, ottava).Apply(score).Success);

        var symbols = Stage3Drawing.Symbols(score);

        Assert.True(symbols.Count(drawn => drawn == symbol) >= 2, $"{symbol} is drawn {symbols.Count(drawn => drawn == symbol)} times");
        Assert.Contains(MusicFontSymbol.SixStringTabClef, symbols);
    }

    [Theory]
    [InlineData(Ottavia._8vb)]
    [InlineData(Ottavia._8va)]
    public void AClickOnTheStaff_GivesTheSoundingPitch_WithAnOctaveShiftedClef(Ottavia ottava)
    {
        var score = TestSongs.FromAlphaTex(NotesThenRests);
        Assert.True(new SetClefCommand(0, 0, Clef.G2, ottava).Apply(score).Success);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Voice.Bar.Index == 1);
        var heads = line.Notes.Where(spot => spot.Kind == StaffKind.Standard).ToList();

        var pitches = heads.Select(head => HitTest.Find(line, restBeat.Box.X + (restBeat.Box.Width / 2), head.Box.Y + (head.Box.Height / 2), 1)?.Pitch).ToList();

        Assert.Equal(4, heads.Count);
        Assert.Equal(heads.Select(head => (int?)head.Note.RealValue), pitches);
    }

    private static Score TwoStaffPiano()
    {
        var score = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | c5 c3 e4 g2 |");
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        return score;
    }

    private static string StaffClefs(Score score) =>
        string.Join(" / ", score.Tracks[0].Staves.Select(staff => string.Join(",", staff.Bars.Select(bar => bar.Clef))));

    [Fact]
    public void OnATwoStaffTrack_OnlyTheNamedStaffChanges_KeptByASave_AndUndone()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(TwoStaffPiano(), new SetClefCommand(0, 0, Clef.G2, Ottavia.Regular, staff: 1), StaffClefs);

        Assert.Equal("G2,G2 / G2,G2", applied);
        var unchanged = new SetClefCommand(0, 0, Clef.G2, Ottavia.Regular).Apply(TwoStaffPiano());
        Assert.Equal("Bar 1 has this clef already.", unchanged.Message);
    }

    [Fact]
    public void TheClefWindows_UseTheStaffOfTheCursor()
    {
        using var screen = new EditorScreen(new EditorSong(TwoStaffPiano(), "", SongPlace.New, [], []));
        screen.Cursor.GoToBar(0, staff: 1);
        var opened = Typed(screen, EditorAction.TrackClef);

        Assert.Equal("Bass", opened.Text(ClefTool.ClefKey));
        Assert.Equal("Bar 1 has this clef already.", ClefTool.RunTrack(screen, opened).Message);
        Assert.True(ClefTool.RunBar(screen, Typed(screen, EditorAction.ChangeClef, (ClefTool.BarKey, "2"), (ClefTool.ClefKey, "Treble"))).Success);
        Assert.Equal("G2,G2 / F4,G2", StaffClefs(screen.Score));
    }

    [Fact]
    public void TheClefWindows_UseTheStaffOfTheSelectedBeat_BeforeThatOfTheCursor()
    {
        using var screen = new EditorScreen(new EditorSong(TwoStaffPiano(), "", SongPlace.New, [], []));
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[1].Bars[0].Voices[0].Beats[1]);

        Assert.Equal("Bass", Typed(screen, EditorAction.TrackClef).Text(ClefTool.ClefKey));
    }

    // ----- Octave lines (R11-M12-001): the staff is read with the line of the beat too -----

    private const int OpenStringCount = 6;

    /// <summary>The notes-then-rests song with an octave line over every beat, and the clef of both bars shifted when asked.</summary>
    private static Score UnderALine(Ottavia line, Ottavia clef)
    {
        // Two octaves down on the page: only high notes stay near the staff, where a click finds them.
        string song = line == Ottavia._15ma ? NotesThenRests.Replace("3.6 0.5 2.4 5.3", "12.1 15.1 17.1 19.1", StringComparison.Ordinal) : NotesThenRests;
        var score = TestSongs.FromAlphaTex(song);
        if (clef != Ottavia.Regular)
        {
            Assert.True(new SetClefCommand(0, 0, Clef.G2, clef).Apply(score).Success);
        }

        foreach (var beat in score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats))
        {
            beat.Ottava = line;
        }

        return score;
    }

    private static double CenterY(SpotBox box) => box.Y + (box.Height / 2);

    [Theory]
    [InlineData(Ottavia._8va, Ottavia.Regular)]
    [InlineData(Ottavia._15ma, Ottavia.Regular)]
    [InlineData(Ottavia._8vb, Ottavia.Regular)]
    [InlineData(Ottavia._15mb, Ottavia.Regular)]
    [InlineData(Ottavia._8va, Ottavia._8vb)]
    public void UnderAnOctaveLine_AClickOnAHeadGivesItsPitch_AndEnterAndADigitWriteThatNote(Ottavia line, Ottavia clef)
    {
        var score = UnderALine(line, clef);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var drawn = page.DrawWindow(0)[0];
        var restSpot = drawn.Beats.First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Voice.Bar.Index == 1);
        double restX = restSpot.Box.X + (restSpot.Box.Width / 2);
        var heads = drawn.Notes.Where(spot => spot.Kind == StaffKind.Standard).ToList();

        var pitches = heads.Select(head => HitTest.Find(drawn, restX, CenterY(head.Box), 1)?.Pitch).ToList();

        Assert.Equal(4, heads.Count);
        Assert.Equal(heads.Select(head => (int?)head.Note.RealValue), pitches);

        double clickedY = CenterY(heads[0].Box);
        int sounding = (int)heads[0].Note.RealValue;
        AssertTheEnteredHeadStandsOn(score, entry => entry.EnterCursorPitch(), sounding, clickedY);

        var again = UnderALine(line, clef);
        using var screen = new EditorScreen(new EditorSong(again, "", SongPlace.New, [], []));
        screen.Cursor.MoveTo(again.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0], StaffKind.Standard, null, sounding);
        var typed = screen.Entry.TypeFret(0, choosesString: true);
        Assert.True(typed.Success, typed.Message);
        var open = again.Tracks[0].Staves[0].Tuning.Take(OpenStringCount).Select(pitch => (int)pitch).MinBy(pitch => Math.Abs(pitch - sounding));
        Assert.Equal(open, (int)again.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].RealValue);
    }

    private static void AssertTheEnteredHeadStandsOn(Score score, Func<NoteEntry, EditResult> enter, int pitch, double clickedY)
    {
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Cursor.MoveTo(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0], StaffKind.Standard, null, pitch);
        var entered = enter(screen.Entry);
        Assert.True(entered.Success, entered.Message);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var head = page.DrawWindow(0)[0].Notes.Single(spot => spot.Kind == StaffKind.Standard && spot.Note.Beat.Voice.Bar.Index == 1);

        Assert.Equal(pitch, (int)head.Note.RealValue);
        Assert.InRange(CenterY(head.Box) - clickedY, -HeadTolerance, HeadTolerance);
    }

    [Theory]
    [InlineData(Ottavia._8va, Ottavia.Regular)]
    [InlineData(Ottavia._15ma, Ottavia.Regular)]
    [InlineData(Ottavia._8vb, Ottavia.Regular)]
    [InlineData(Ottavia._15mb, Ottavia.Regular)]
    [InlineData(Ottavia._8va, Ottavia._8vb)]
    public void UnderAnOctaveLine_TheCursorBoxOnARest_StandsWhereTheNoteStands(Ottavia line, Ottavia clef)
    {
        var score = UnderALine(line, clef);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(ViewportWidth, ViewportHeight, 1);
        screen.Draw().Dispose();
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        int sounding = (int)notes.Notes[0].RealValue;

        double CursorY(Beat beat)
        {
            screen.Cursor.MoveTo(beat, StaffKind.Standard, null, sounding);
            var box = EditorOverlay.Build(screen).Single(shape => shape.Kind == OverlayKind.CursorNote);
            return box.Y + (box.Height / 2);
        }

        double onTheNote = CursorY(notes);
        double onTheRest = CursorY(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0]);

        Assert.InRange(onTheRest - onTheNote, -HeadTolerance, HeadTolerance);
    }

    // ----- A clef that is tried and then changed starts from the song before the first try -----

    /// <summary>Bass, and the treble clef again from bar 20.</summary>
    private static EditorScreen BassUntilBarTwenty()
    {
        var score = TestSongs.FromAlphaTex(FiftyBars);
        Assert.True(new SetClefCommand(0, 0, Clef.F4, Ottavia.Regular).Apply(score).Success);
        Assert.True(new SetClefCommand(0, 19, Clef.G2, Ottavia.Regular).Apply(score).Success);
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(15, false)]
    [InlineData(0, false)]
    public void Clef_TriedAndSetBack_GivesTheOldBytes(int barIndex, bool isRemoved)
    {
        using var screen = BassUntilBarTwenty();
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(screen.Apply(new SetClefCommand(0, barIndex, Clef.G2, Ottavia.Regular)).Success);
        var tried = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(isRemoved ? SetClefCommand.Remove(0, barIndex) : new SetClefCommand(0, barIndex, Clef.F4, Ottavia.Regular));

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(tried, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Clef_ThatRunsIntoALaterStretch_SaysSo_AndAfterAnotherEditTheSecondChoiceTakesItAll()
    {
        using var screen = BassUntilBarTwenty();

        var first = screen.Apply(new SetClefCommand(0, 15, Clef.G2, Ottavia.Regular));
        Assert.True(screen.Apply(new SetClefCommand(0, 40, Clef.C3, Ottavia.Regular)).Success);
        Assert.True(screen.Apply(new SetClefCommand(0, 15, Clef.F4, Ottavia.Regular)).Success);

        Assert.Equal("Bars 16 to 50 are all in the treble clef now, because it stood at bar 20 already.", first.Message);
        Assert.Equal("F4 Regular@1 C3 Regular@41", Clefs(screen.Score));
        Assert.Equal(3, screen.History.UndoSteps);
    }

    [Fact]
    public void AClefTheWindowsDoNotOffer_IsKeptByOk_AndBassSetsThePlainBassClef()
    {
        using var screen = Open(FiftyBars);
        BarsOf(screen.Score).ForEach(bar => (bar.Clef, bar.ClefOttava) = (Clef.F4, Ottavia._8vb));
        var change = EditorTools.Registry.ForAction(EditorAction.ChangeClef)!;
        var track = EditorTools.Registry.ForAction(EditorAction.TrackClef)!;
        Assert.Equal("Keep as it is", Typed(screen, EditorAction.TrackClef).Text("clef"));
        Assert.Equal("Keep as it is", Typed(screen, EditorAction.ChangeClef).Text("clef"));

        var kept = track.Run(screen, Typed(screen, EditorAction.TrackClef));

        Assert.Equal("Bar 1 has this clef already.", kept.Message);
        Assert.Equal("Bar 1 has this clef already.", change.Run(screen, Typed(screen, EditorAction.ChangeClef)).Message);
        Assert.Equal("F4 _8vb@1", Clefs(screen.Score));
        Assert.True(track.Run(screen, Typed(screen, EditorAction.TrackClef, ("clef", "Bass"))).Success);
        Assert.Equal("F4 Regular@1", Clefs(screen.Score));
    }
}

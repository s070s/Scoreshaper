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
        Assert.Equal(["Treble", "Treble 8vb", "Treble 8va", "Bass", "Alto", "Tenor"], ClefTool.TrackFields[0].Choices);
        Assert.Equal(["Same as before", "Treble", "Treble 8vb", "Treble 8va", "Bass", "Alto", "Tenor"], ClefTool.BarFields[1].Choices);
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
}

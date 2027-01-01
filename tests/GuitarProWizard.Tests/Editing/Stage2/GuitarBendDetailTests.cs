using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Bend dialog's details (SS-ED2-BEND-DETAIL): short notes, bass and keyboard tracks, a slide on the same note, vibrato, the tie, any string, "No bend", and a bend that stays when its note moves.</summary>
[Collection(AlphaTabCollection.Name)]
public class GuitarBendDetailTests
{
    private const string Sixteenths = "\\title \"T\" . \\track \"G\" :16 5.6 6.6 7.6 8.6 :32 5.6 6.6 7.6 8.6 :8 5.6 6.6 |";
    private const string Slides = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const string Bass = "\\title \"T\" . \\track \"B\" \\staff {tabs} \\tuning E1 A1 D2 G2 :4 3.4 5.4 7.4 r |";
    private const string Chord = "\\title \"T\" . \\track \"G\" :4 (5.6 5.5 5.4) 6.6 7.6 8.6 |";

    private static GuitarBendSettings Wide(GuitarBendKind kind, int quarters) => new(kind, quarters);

    private static Beat BeatAt(Score score, int beat) => score.Tracks[GuitarTrack].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static string BendOf(Note note) => note.BendPoints is { Count: > 0 } points ? $"{points[0].Value}>{points[^1].Value}" : "none";

    [Fact]
    public void APreBendOfTwoTones_IsRefused_WithTheTypeThatTakesIt()
    {
        var score = TestSongs.FromAlphaTex(Slides);

        var result = new GuitarBendCommand([Beat(GuitarTrack, 0, 1)], new GuitarBendSettings(GuitarBendKind.PreBend, 8)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A pre-bend is 1/2, 1 or 1 1/2 tones. For another height choose the type Custom curve and shape it on the graph.", result.Message);
    }

    [Fact]
    public void TheCustomCurveOfATwoTonePreBend_IsAccepted_WhereTheTracksBendLimitReachesIt()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        var command = new GuitarBendCommand([Beat(GuitarTrack, 0, 1)], GuitarBendSettings.ForCurve(GuitarBendKind.PreBend.Points(8)));
        var oldLimits = RollBendLimits.OfTrack;
        // Two tones are four semitones: more than the guitar's usual Bend up limit of two.
        RollBendLimits.OfTrack = _ => new RollCurveLimit(4, 1);
        try
        {
            var result = command.Apply(score);

            Assert.True(result.Success, result.Message);
        }
        finally
        {
            RollBendLimits.OfTrack = oldLimits;
        }
    }

    [Fact]
    public void ANoteShorterThanASixteenth_IsRefusedByPlace_AndASixteenthTakesTheBend()
    {
        var score = TestSongs.FromAlphaTex(Sixteenths);

        var sixteenth = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score);
        var thirtySecond = new GuitarBendCommand(Beats(GuitarTrack, 4), GuitarBendSettings.Default).Apply(score);

        Assert.True(sixteenth.Success, sixteenth.Message);
        Assert.False(thirtySecond.Success);
        Assert.Contains("shorter than 1/16", thirtySecond.Message);
        Assert.Contains("bar 1, beat 2", thirtySecond.Message);
        Assert.Equal("none", BendOf(BeatAt(score, 4).Notes[0]));
    }

    [Fact]
    public void ABassNote_TakesABend_WithTheSameLimitRule()
    {
        var score = TestSongs.FromAlphaTex(Bass);

        var result = new GuitarBendCommand([Beat(GuitarTrack, 0, 1)], GuitarBendSettings.Default).Apply(score);
        var tooHigh = new GuitarBendCommand([Beat(GuitarTrack, 0, 2)], new GuitarBendSettings(GuitarBendKind.Bend, 8)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(tooHigh.Success);
        Assert.Contains("semitones up", tooHigh.Message);
    }

    [Fact]
    public void AKeyboardTrackAndADrumTrack_AreRefusedWithAPlainSentence()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums + " \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 |");

        var piano = new GuitarBendCommand(Beats(2, 0), GuitarBendSettings.Default).Apply(score);
        var drums = new GuitarBendCommand(Beats(DrumTrack, 0), GuitarBendSettings.Default).Apply(score);

        Assert.False(piano.Success);
        Assert.Equal("This bend needs a track with strings. Bend and vibrato (Tools, Pitch bend) works on this track.", piano.Message);
        Assert.False(drums.Success);
        Assert.Equal("A drum track has no bends.", drums.Message);
    }

    [Fact]
    public void ABendOnANoteWithASlide_ReplacesTheSlide_AndSaysSo_AndUndoPutsBothBack()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new SlideCommand(Beats(GuitarTrack, 0), SlideKind.OutDown).Apply(score).Success);
        var history = new EditHistory(score);

        var result = history.Do(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default));

        Assert.True(result.Success, result.Message);
        Assert.Contains("replaced the slide", result.Message);
        Assert.Equal(SlideOutType.None, BeatAt(score, 0).Notes[0].SlideOutType);
        history.Undo();
        Assert.Equal(SlideOutType.OutDown, BeatAt(score, 0).Notes[0].SlideOutType);
        Assert.Equal("none", BendOf(BeatAt(score, 0).Notes[0]));
    }

    [Fact]
    public void ASlideOnABentNote_ReplacesTheBend_AndSaysSo()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 1), GuitarBendSettings.Default).Apply(score).Success);

        var result = new SlideCommand(Beats(GuitarTrack, 1), SlideKind.InFromBelow).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("replaced the bend", result.Message);
        Assert.Equal("none", BendOf(BeatAt(score, 1).Notes[0]));
        Assert.Equal(SlideInType.IntoFromBelow, BeatAt(score, 1).Notes[0].SlideInType);
    }

    [Fact]
    public void AVibratoOnTheSameNote_Stays_AndTheBendIsKeptByASave()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        BeatAt(score, 2).Notes[0].Vibrato = VibratoType.Slight;

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 2), GuitarBendSettings.Default),
            result => $"{BendOf(BeatAt(result, 2).Notes[0])} {BeatAt(result, 2).Notes[0].Vibrato}");

        Assert.Equal("0>4 Slight", applied);
    }

    [Fact]
    public void ABendOnAChord_GoesOnEachSelectedNote_OnAnyStringOfTheTrack()
    {
        var score = TestSongs.FromAlphaTex(Chord);
        var strings = BeatAt(score, 0).Notes.Select(note => (int)note.String).ToList();

        var result = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, strings.Count);
        Assert.All(BeatAt(score, 0).Notes, note => Assert.Equal("0>4", BendOf(note)));
    }

    [Fact]
    public void NoBend_TakesTheBendOff_ThroughTheDialog_AndAVibratoStays()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        BeatAt(score, 0).Notes[0].Vibrato = VibratoType.Wide;
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 0));

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "No bend"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("none", BendOf(BeatAt(score, 0).Notes[0]));
        Assert.Equal(VibratoType.Wide, BeatAt(score, 0).Notes[0].Vibrato);
        Assert.Contains("No bend", GuitarBendTool.Fields[0].Choices!);
    }

    [Fact]
    public void ABentNote_MovedToAnotherString_KeepsItsBend()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);

        var result = PitchCommandTests.StringMove(score, new BeatPosition(GuitarTrack, 0, 0, 0, 0), 1, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.NotEqual(1, (int)BeatAt(score, 0).Notes[0].String);
        Assert.Equal("0>4", BendOf(BeatAt(score, 0).Notes[0]));
    }

    [Fact]
    public void ABendOnTheFirstNoteOfATie_ShowsOnlyOnThatNote_AfterASave()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 -.6 7.6 8.6 |");

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default),
            result => $"{BendOf(BeatAt(result, 0).Notes[0])} {BendOf(BeatAt(result, 1).Notes[0])}");

        Assert.Equal("0>4 none", applied);
    }

    private const string Tied = "\\title \"T\" . \\track \"G\" :4 5.6 -.6 7.6 8.6 |";

    private static EditorScreen BendScreen(Score score, BeatPosition position)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(Selection.Find(score, position)!.Notes[0]);
        return screen;
    }

    private static EditResult NoBend(EditorScreen screen)
    {
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "No bend"));
    }

    private static Note FirstNoteAt(Score score, BeatPosition position) => Selection.Find(score, position)!.Notes[0];

    /// <summary>A bend as a Guitar Pro file can hold it on a note that the Bend window would refuse.</summary>
    private static void BendByHand(Note note)
    {
        note.BendType = BendType.Custom;
        note.AddBendPoint(new BendPoint(0, 0));
        note.AddBendPoint(new BendPoint(15, 4));
        note.AddBendPoint(new BendPoint(60, 4));
    }

    /// <summary>Runs No bend on the first note of the beat, checks the song, and undoes it: the file is as before.</summary>
    private static EditResult NoBendAndUndo(Score score, BeatPosition position, Action check)
    {
        var before = EditTestHelper.SavedContent(score);
        var screen = BendScreen(score, position);

        var result = NoBend(screen);

        Assert.True(result.Success, result.Message);
        check();
        Assert.True(screen.History.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        return result;
    }

    private static BeatPosition Place(int beat, int bar = 0, int voice = 0) => new(GuitarTrack, 0, bar, voice, beat);

    private static void AssertBends(Score score, BeatPosition position, string expected) => Assert.Equal(expected, BendOf(FirstNoteAt(score, position)));

    private static Score BendAndReleaseSong()
    {
        var score = TestSongs.FromAlphaTex(Tied);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 1), Wide(GuitarBendKind.Release, 4)).Apply(score).Success);
        return score;
    }

    [Fact]
    public void NoBend_TakesABendThatStandsOnTheTiedNoteOnly()
    {
        var score = TestSongs.FromAlphaTex(Tied);
        BendByHand(FirstNoteAt(score, Place(1)));

        NoBendAndUndo(score, Place(1), () => AssertBends(score, Place(1), "none"));
    }

    [Fact]
    public void ANewFretThenNoBend_OnAHeldBend_UndoneAndDoneAgain_GivesTheSameSongEachTime()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("5.6 {b (0 4)} -.6 r.2 |"));
        var history = new EditHistory(score);
        string start = FileAndMidi(score);

        Assert.True(history.Do(new SetFretCommand(Place(0), (int)FirstNoteAt(score, Place(0)).String, 9)).Success);
        // The new fret ends the tie, so the note after it goes on from no bend.
        Assert.False(FirstNoteAt(score, Place(1)).IsTieDestination);
        Assert.Null(FirstNoteAt(score, Place(1)).BendOrigin);
        string afterFret = FileAndMidi(score);
        Assert.True(history.Do(new NoBendCommand(Beats(GuitarTrack, 0))).Success);
        string afterBoth = FileAndMidi(score);

        history.Undo();
        Assert.Equal(afterFret, FileAndMidi(score));
        history.Undo();
        Assert.Equal(start, FileAndMidi(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(afterFret, FileAndMidi(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(afterBoth, FileAndMidi(score));
    }

    private static string FileAndMidi(Score score) =>
        string.Join("|", EditTestHelper.SavedContent(score).Select(entry => $"{entry.Key}={entry.Value}")) + Convert.ToHexString(MidiWriter.ToBytes(score));

    [Fact]
    public void NoBend_OnARelease_LeavesTheBendBeforeIt()
    {
        var score = BendAndReleaseSong();

        var result = NoBendAndUndo(score, Place(1), () =>
        {
            AssertBends(score, Place(0), "0>4");
            AssertBends(score, Place(1), "none");
        });

        Assert.Equal("", result.Message);
    }

    [Fact]
    public void NoBend_OnTheFirstNote_AlsoTakesTheReleaseThatHasNothingLeftToContinue_AndSaysSo()
    {
        var score = BendAndReleaseSong();

        var result = NoBendAndUndo(score, Place(0), () =>
        {
            AssertBends(score, Place(0), "none");
            AssertBends(score, Place(1), "none");
        });

        Assert.Equal("The release or hold after it had nothing left to continue and was taken off too (1 note).", result.Message);
    }

    [Fact]
    public void NoBend_OverABarLine_AndInTheSecondVoice_TakesTheHoldOfTheHeldNoteToo()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" r.4 r.4 r.4 5.6.4 | -.6.4 r.4 r.4 r.4 | \\voice 3.5.1 | 3.5.1 |");
        var first = Place(3);
        var next = Place(0, bar: 1);
        var second = Place(0, voice: 1);
        Assert.True(new GuitarBendCommand([new SelectedItem(first, null), new SelectedItem(second, null)], GuitarBendSettings.Default).Apply(score).Success);
        Assert.True(new GuitarBendCommand([new SelectedItem(next, null)], Wide(GuitarBendKind.Hold, 4)).Apply(score).Success);

        NoBendAndUndo(score, first, () =>
        {
            AssertBends(score, first, "none");
            AssertBends(score, next, "none");
        });
        NoBendAndUndo(score, second, () => AssertBends(score, second, "none"));
    }

    [Fact]
    public void NoBend_TakesTheBendOffAGraceNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" 5.6.8{gr} 7.6.4 r.4 r.2 |");
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);

        NoBendAndUndo(score, Place(0), () => AssertBends(score, Place(0), "none"));
    }

    [Fact]
    public void NoBend_OnAChordNote_LeavesTheWhammyBarOfTheBeat()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" (5.6 7.5).4{tb (0 -4 0)} r.4 r.2 |");
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);

        NoBendAndUndo(score, Place(0), () =>
        {
            AssertBends(score, Place(0), "none");
            Assert.NotEqual(WhammyType.None, BeatAt(score, 0).WhammyBarType);
        });
    }

    [Fact]
    public void NoBend_TakesAnExactCurveThatBends()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new BendCommand(Beats(GuitarTrack, 0), new BendSettings()).Apply(score).Success);

        NoBendAndUndo(score, Place(0), () => Assert.False(NotePerformances.Has(FirstNoteAt(score, Place(0)))));
    }

    [Theory]
    [InlineData("No bend")]
    [InlineData("Clear techniques")]
    public void TakingTheBendOffAFirstNoteOfASavedTie_WorksAlsoWhenTheHeldPartHasNoBendPoints(string how)
    {
        // Opening links the held part back to the bent note it sounds on from; that link must go with the bend.
        var bent = TestSongs.FromAlphaTex(Tied);
        BendByHand(FirstNoteAt(bent, Place(0)));
        var score = TestSongs.RoundTrip(bent);
        Assert.NotNull(FirstNoteAt(score, Place(1)).BendOrigin);
        var before = EditTestHelper.SavedContent(score);
        IEditCommand command = how == "No bend" ? new NoBendCommand(Beats(GuitarTrack, 0)) : new ClearTechniquesCommand(Beats(GuitarTrack, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        AssertBends(score, Place(0), "none");
        Assert.True(FirstNoteAt(score, Place(1)).IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NoBend_OnANoteWithoutABend_SaysSo()
    {
        var score = TestSongs.FromAlphaTex(Tied);

        var result = NoBend(BendScreen(score, Place(0)));

        Assert.False(result.Success);
        Assert.Equal("The selected notes have no bend.", result.Message);
    }

    [Fact]
    public void RemoveBends_FindsABendOnALaterPartOfATie_AndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex(Tied);
        BendByHand(FirstNoteAt(score, Place(1)));
        var before = EditTestHelper.SavedContent(score);
        var command = new RollCurveClearCommand(Beats(GuitarTrack, 0), RollCurveClear.Bends);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        AssertBends(score, Place(1), "none");
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AFluteTrack_IsSentToBendAndVibrato_NotCalledAKeyboard()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums + " \\track \"F\" \\instrument flute :4 C4 D4 E4 F4 |");

        var result = new GuitarBendCommand(Beats(2, 0), GuitarBendSettings.Default).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("This bend needs a track with strings. Bend and vibrato (Tools, Pitch bend) works on this track.", result.Message);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-TRK-INSTR: Change instrument (guitar, bass, ukulele, banjo, mandolin): the sound, strings and tuning follow, every note keeps its pitch and plays in tune on the
/// new strings, a note that cannot be played refuses the change, the capo stays or is reset, and a Guitar Pro save keeps the new strings (the banjo's short drone string
/// is its first string; the writer stores its tuning but no drone look, which is a limit of the file, not a missing feature).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3InstrumentTests
{
    // D4, E4, G4 and a chord of D4 and E4: every pitch (62 to 67) is on a string of all five instruments.
    private const string PlayableEverywhere = "\\title \"T\" . \\track \"G\" :4 3.2 0.1 3.1 (3.2 0.1) |";
    private const string LowNotes = "\\title \"T\" . \\track \"G\" :4 0.6 2.6 3.5 0.4 |";
    private const string HighNote = "\\title \"T\" . \\track \"G\" :4 20.1 0.1 3.1 0.2 |";

    /// <summary>Every instrument but the guitar, which is what the test song starts as (its own cases are below).</summary>
    public static TheoryData<string> Instruments => new(InstrumentSetups.All.Skip(1).Select(setup => setup.Name));

    private static InstrumentSetup Setup(string name) => InstrumentSetups.Find(name)!;

    private static Staff StaffOf(Score score) => score.Tracks[0].Staves[0];

    private static List<Note> NotesOf(Score score) => [.. StaffOf(score).Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static string Sound(Score score) => string.Join(",", NotesOf(score).Select(note => (int)note.RealValue));

    /// <summary>The sound, the strings and the tuning of the first track, as a Guitar Pro file keeps them.</summary>
    private static string Strings(Score score) =>
        $"program {score.Tracks[0].PlaybackInfo.Program}; tuning {string.Join(" ", Tunings.LowToHigh(StaffOf(score)))}; capo {StaffOf(score).Capo}; notes {string.Join(" ", NotesOf(score).Select(note => $"{note.String}.{note.Fret}"))}";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    [Theory]
    [MemberData(nameof(Instruments))]
    public void EveryInstrument_TakesItsSoundStringsAndTuning_KeepsEveryPitch_PlaysInTune_IsKeptByASave_AndUndone(string name)
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);
        var setup = Setup(name);
        string soundBefore = Sound(score);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new ChangeInstrumentCommand(0, setup, false), Strings);

        Assert.StartsWith($"program {setup.Program}; tuning {string.Join(" ", setup.LowToHigh)}", applied);
        Assert.Equal(soundBefore, Sound(score));
        Assert.Equal(soundBefore, Sound(TestSongs.RoundTrip(score)));
    }

    [Theory]
    [MemberData(nameof(Instruments))]
    public void EveryNote_IsOnAStringThatSoundsItsPitch_AfterTheChange(string name)
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);
        var setup = Setup(name);
        var pitchesBefore = NotesOf(score).Select(note => (int)note.RealValue).ToList();
        var result = new ChangeInstrumentCommand(0, setup, false).Apply(score);

        Assert.True(result.Success, result.Message);
        var openStrings = Tunings.LowToHigh(StaffOf(score));
        Assert.Equal(setup.LowToHigh.Length, openStrings.Length);
        Assert.Equal(pitchesBefore, NotesOf(score).Select(note => (int)note.RealValue).ToList());
        Assert.All(NotesOf(score), note =>
        {
            int openString = (int)Tunings.LowToHigh(StaffOf(score))[(int)note.String - 1];
            Assert.InRange(note.Fret, 0, 24);
            Assert.Equal((int)note.RealValue, openString + (int)note.Fret + (int)StaffOf(score).Capo);
        });
    }

    [Fact]
    public void NotesThatCannotBePlayedOnTheNewStrings_RefuseTheChange_WithAPlainSentence_AndNothingChanges()
    {
        using var screen = Open(LowNotes);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = ChangeInstrumentTool.Run(screen, ToolValues.Defaults(ChangeInstrumentTool.Fields).With("instrument", "Ukulele"));

        Assert.False(result.Success);
        Assert.Equal("4 notes cannot keep their sound (bar 1, beat 1; bar 1, beat 2; bar 1, beat 3; bar 1, beat 4). Nothing was changed.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ANoteOutsideTheRangeOfTheInstrument_RefusesTheChange_AndNothingChanges()
    {
        using var screen = Open(HighNote);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new ChangeInstrumentCommand(0, Setup("Bass"), false));

        Assert.False(result.Success);
        Assert.StartsWith("This part lies too high for a bass (bar 1 has C6, a bass goes from E1 to G4). Nothing was changed.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    private const string LowBass = "\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 \\clef F4 :4 3.3 3.2 0.1 3.4 |";
    private const string FiveStringBass = "\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 B0 \\clef F4 :4 1.5 3.2 0.1 3.4 |";
    private const string HighGuitar = "\\title \"T\" . \\track \"G\" \\instrument 25 \\tuning E4 B3 G3 D3 A2 E2 :4 24.1 0.6 3.1 0.2 |";

    [Theory]
    [InlineData(LowBass, "Guitar", "This part lies too low for a guitar (bar 1 has C2, a guitar goes from E2 to E6). Nothing was changed. "
        + "To play it an octave higher on the same frets: open Tuning…, type the strings E2 A2 D3 G3, choose Keep the frets and Apply, "
        + "then choose a guitar with Sound…. Last, set Track clef… in the Bar menu to Treble.")]
    [InlineData(HighGuitar, "Bass", "This part lies too high for a bass (bar 1 has E6, a bass goes from E1 to G4). Nothing was changed. "
        + "To play it an octave lower on the same frets: open Tuning…, type the strings E1 A1 D2 G2 B2 E3, choose Keep the frets and Apply, "
        + "then choose a bass with Sound…. Last, set Track clef… in the Bar menu to Bass.")]
    public void APartAnOctaveOff_IsRefusedWithTheWayThatWorks(string song, string instrument, string sentence)
    {
        using var screen = Open(song);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new ChangeInstrumentCommand(0, Setup(instrument), false));

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(LowBass, "E2 A2 D3 G3", 25, Clef.G2)]
    [InlineData(FiveStringBass, "B1 E2 A2 D3 G3", 25, Clef.G2)]
    [InlineData(HighGuitar, "E1 A1 D2 G2 B2 E3", 33, Clef.F4)]
    public void TheWayOfTheSentence_GoesThrough_AndKeepsEveryStringAndFret(string song, string typed, int program, Clef clef)
    {
        var score = TestSongs.FromAlphaTex(song);
        var placesBefore = NotesOf(score).Select(note => ((int)note.String, (int)note.Fret)).ToList();
        Assert.True(Tunings.TryParseCustom(typed, out int[] strings, out string error), error);

        var tuning = new SetTuningCommand(0, strings, 0, TuningKeep.Frets).Apply(score);
        var sound = new ChangeSoundCommand(0, program).Apply(score);
        var clefSet = new SetClefCommand(0, 0, clef, Ottavia.Regular).Apply(score);

        Assert.True(tuning.Success, tuning.Message);
        Assert.True(sound.Success, sound.Message);
        Assert.True(clefSet.Success, clefSet.Message);
        Assert.Equal(placesBefore, NotesOf(score).Select(note => ((int)note.String, (int)note.Fret)).ToList());
        Assert.All(StaffOf(score).Bars, bar => Assert.Equal((clef, Ottavia.Regular), (bar.Clef, bar.ClefOttava)));
    }

    [Theory]
    [InlineData(LowBass, "Ukulele")]
    [InlineData(LowBass, "Mandolin")]
    public void ASmallInstrument_GetsNoWay(string song, string instrument)
    {
        var score = TestSongs.FromAlphaTex(song);

        var problem = new ChangeInstrumentCommand(0, Setup(instrument), false).ProblemOf(score);

        Assert.EndsWith("Nothing was changed.", problem);
    }

    [Fact]
    public void ATenorClef_GetsNoClefStep()
    {
        var score = TestSongs.FromAlphaTex(LowBass);
        Assert.True(new SetClefCommand(0, 0, Clef.C4, Ottavia.Regular).Apply(score).Success);

        var problem = new ChangeInstrumentCommand(0, Setup("Guitar"), false).ProblemOf(score);

        Assert.EndsWith("then choose a guitar with Sound….", problem);
    }

    [Fact]
    public void TheSameInstrumentAgain_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);

        var result = new ChangeInstrumentCommand(0, Setup("Guitar"), false).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("This track is already a guitar.", result.Message);
    }

    // Drop C with one muted hit on the open low string (C2, below a standard guitar) and sounding notes from E2 up.
    private const string DropC = "\\title \"T\" . \\track \"G\" \\tuning D4 A3 F3 C3 G2 C2 :4 x.6 4.6 3.5 0.4 |";

    private static List<int> SoundingPitches(Score score) => [.. NotesOf(score).Where(note => !note.IsDead).Select(note => (int)note.RealValue)];

    [Fact]
    public void AMutedHitBelowTheRange_DoesNotRefuseTheChange_AndStaysMutedOnItsString()
    {
        var score = TestSongs.FromAlphaTex(DropC);
        var soundingBefore = SoundingPitches(score);
        int mutedString = (int)NotesOf(score)[0].String;

        var result = new ChangeInstrumentCommand(0, Setup("Guitar"), false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(NotesOf(score)[0].IsDead);
        Assert.Equal(mutedString, (int)NotesOf(score)[0].String);
        Assert.Equal(soundingBefore, SoundingPitches(score));
    }

    [Fact]
    public void AMutedHitBelowTheRange_DoesNotRefuseAnotherGuitarSound()
    {
        var score = TestSongs.FromAlphaTex(DropC);

        var result = new SetInstrumentCommand(0, 29).Apply(score);

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void ASoundingNoteBelowTheRange_IsStillRefusedWithItsBar()
    {
        var score = TestSongs.FromAlphaTex(DropC.Replace("x.6", "0.6"));
        const string Sentence = "Bar 1: C2 is outside the range of the new sound";

        // A guitar stays in its octave, so there is no way to name.
        Assert.Equal("This part lies too low for a guitar (bar 1 has C2, a guitar goes from E2 to E6). Nothing was changed.",
            new ChangeInstrumentCommand(0, Setup("Guitar"), false).Apply(score).Message);
        Assert.StartsWith(Sentence, new SetInstrumentCommand(0, 29).Apply(score).Message);
    }

    [Fact]
    public void ADrumTrack_AndATrackWithoutStrings_AreRefused()
    {
        var drums = TestSongs.FromAlphaTex(GuitarAndDrums);
        var keys = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"K\" \\instrument 0 :4 c4 d4 e4 f4 |");

        Assert.Equal("A drum track has no strings, tuning or sound to change.", new ChangeInstrumentCommand(DrumTrack, Setup("Banjo"), false).Apply(drums).Message);
        Assert.Contains("has no strings", new ChangeInstrumentCommand(0, Setup("Banjo"), false).Apply(keys).Message);
    }

    [Fact]
    public void TheCapo_StaysWhenKept_AndIsTakenOffByTheReset()
    {
        foreach (bool reset in new[] { false, true })
        {
            var score = TestSongs.FromAlphaTex(PlayableEverywhere);
            StaffOf(score).Capo = 2;
            string soundBefore = Sound(score);

            var result = new ChangeInstrumentCommand(0, Setup("Mandolin"), reset).Apply(score);

            Assert.True(result.Success, result.Message);
            Assert.Equal(reset ? 0 : 2, (int)StaffOf(score).Capo);
            Assert.Equal(soundBefore, Sound(score));
        }
    }

    [Fact]
    public void TheResetOnATrackThatIsAlreadyThatInstrument_TakesTheCapoOff()
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);
        StaffOf(score).Capo = 3;
        string soundBefore = Sound(score);

        var result = new ChangeInstrumentCommand(0, Setup("Guitar"), true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, (int)StaffOf(score).Capo);
        Assert.Equal(soundBefore, Sound(score));
    }

    [Fact]
    public void TheTool_IsInTheToolsMenu_ChangesTheTrackAsOneUndoStep_AndRedoWorks()
    {
        using var screen = Open(PlayableEverywhere);
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForId("change-instrument")!;

        Assert.Contains(EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines, item => item.Label == "Change instrument…");
        Assert.Equal("Strings and tuning", tool.Group);
        Assert.Contains("5 strings (G4 D3 G3 B3 D4); the notes keep their pitch.", ChangeInstrumentTool.Preview(screen, ToolValues.Defaults(ChangeInstrumentTool.Fields).With("instrument", "Banjo")));

        var result = tool.Run(screen, ToolValues.Defaults(ChangeInstrumentTool.Fields).With("instrument", "Banjo"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("Undo Change instrument to banjo", screen.History.UndoText);
        Assert.Equal(105, (int)screen.Score.Tracks[0].PlaybackInfo.Program);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(5, Tunings.LowToHigh(StaffOf(screen.Score)).Length);
    }

    [Fact]
    public void ANoteTheNewStringsReachAboveTheFamilyRange_IsNoReasonToRefuse()
    {
        var score = TestSongs.FromAlphaTex("\\title \"H\" . \\track \"G\" \\instrument 25 \\tuning E4 B3 G3 D3 A2 E2 :4 26.1 r r r |");

        var result = new ChangeInstrumentCommand(0, Setup("Ukulele"), false).Apply(score);

        Assert.True(result.Success, result.Message);
    }

    private const string NoStrings = "These notes are on a track without strings.";
    private const string Piano = "\\title \"T\" . \\track \"P\" \\instrument piano :4 c4 e4 g4 c5 |";
    private const string Flute = "\\title \"T\" . \\track \"F\" \\instrument 73 :4 c5 d5 e5 f5 |";
    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 38 42 38 |";

    private static EditorScreen OpenFirstBar(string alphaTex, int lastTrack = 0)
    {
        var screen = Open(alphaTex);
        screen.Selection.SelectBars(screen.Score, 0, lastTrack, 0, 0);
        return screen;
    }

    [Theory]
    [InlineData(Piano)]
    [InlineData(Flute)]
    [InlineData(Drums)]
    public void ThePreviewOfChangeInstrument_IsTheRefusalOfTheRun(string song)
    {
        using var screen = Open(song);
        var values = ToolValues.Defaults(ChangeInstrumentTool.Fields);

        string preview = ChangeInstrumentTool.Preview(screen, values);
        var result = ChangeInstrumentTool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Equal(result.Message, preview);
    }

    [Theory]
    [InlineData(Piano)]
    [InlineData(Flute)]
    [InlineData(Drums)]
    public void ThePreviewAndTheRunOfRefret_SayThatTheTrackHasNoStrings(string song)
    {
        using var screen = OpenFirstBar(song);
        var values = ToolValues.Defaults(RefretTool.Fields);

        Assert.Equal(NoStrings, RefretTool.Preview(screen, values));
        var result = RefretTool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Equal(NoStrings, result.Message);
    }

    [Fact]
    public void Refret_OfAGuitarAndAPianoTogether_PromisesAndMovesTheGuitarNotes()
    {
        using var screen = OpenFirstBar("\\title \"T\" . \\track \"G\" :4 0.1 r r r | \\track \"P\" \\instrument piano :4 c4 r r r |", lastTrack: 1);
        var values = ToolValues.Defaults(RefretTool.Fields).With("lowestFret", "5");

        Assert.Equal("The notes keep their pitch and use strings 1 to 12, frets 5 to 24.", RefretTool.Preview(screen, values));
        var result = RefretTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, (int)StaffOf(screen.Score).Bars[0].Voices[0].Beats[0].Notes[0].Fret);
    }

    [Fact]
    public void EveryInstrument_TakesItsOwnWrittenOctave_AndUndoGivesTheOldOnesBack()
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        (string Name, int Shift)[] changes = [("Bass", -12), ("Ukulele", 0), ("Banjo", -12), ("Mandolin", 0), ("Guitar", -12)];

        foreach (var (name, shift) in changes)
        {
            Assert.True(history.Do(new ChangeInstrumentCommand(0, Setup(name), false)).Success);
            Assert.Equal(shift, StaffOf(score).DisplayTranspositionPitch);
        }

        while (history.UndoText.Length > 0)
        {
            Assert.True(history.Undo().Success);
        }

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ABanjoThatGetsAGuitarSound_StaysOneOctaveUp()
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);
        Assert.True(new ChangeInstrumentCommand(0, Setup("Banjo"), false).Apply(score).Success);

        Assert.True(new ChangeSoundCommand(0, 27).Apply(score).Success);

        Assert.Equal(-12, StaffOf(score).DisplayTranspositionPitch);
    }

    [Theory]
    [InlineData("Banjo", 0, 0)]
    [InlineData("Ukulele", 33, -12)]
    [InlineData("Ukulele", 25, 0)]
    public void AnEmptyTrackUnderANewSound_KeepsItsOctaveOnlyWithItsStrings(string instrument, int sound, int shift)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" r.1 |");
        Assert.True(new ChangeInstrumentCommand(0, Setup(instrument), false).Apply(score).Success);
        double before = StaffOf(score).DisplayTranspositionPitch;
        var command = new SetInstrumentCommand(0, sound);

        Assert.True(command.Apply(score).Success);

        Assert.Equal(shift, StaffOf(score).DisplayTranspositionPitch);
        command.Undo(score);
        Assert.Equal(before, StaffOf(score).DisplayTranspositionPitch);
    }

    [Fact]
    public void AStaffThatShowsTheShapesAtTheCapo_GoesOnShowingThem()
    {
        var score = TestSongs.FromAlphaTex(PlayableEverywhere);
        StaffOf(score).Capo = 3;
        StaffOf(score).DisplayTranspositionPitch = -9;
        var command = new ChangeInstrumentCommand(0, Setup("Mandolin"), false);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, StaffOf(score).DisplayTranspositionPitch);
        command.Undo(score);
        Assert.Equal(-9, StaffOf(score).DisplayTranspositionPitch);
    }

    private const string ThreeLowBars = "\\title \"T\" . \\track \"G\" :4 0.6 2.6 3.5 0.4 | 0.6 2.6 3.5 0.4 | 0.6 2.6 3.5 0.4 |";

    private static List<(Clef, Ottavia)> Clefs(Score score) => [.. StaffOf(score).Bars.Select(bar => (bar.Clef, bar.ClefOttava))];

    [Fact]
    public void GuitarToBass_TakesTheBassClef_KeepsASpecialOne_AndUndoBringsTheOldOnesBack()
    {
        var score = TestSongs.FromAlphaTex(ThreeLowBars);
        StaffOf(score).Bars[1].ClefOttava = Ottavia._8vb;
        StaffOf(score).Bars[2].Clef = Clef.C4;
        var before = Clefs(score);
        var command = new ChangeInstrumentCommand(0, Setup("Bass"), false);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([(Clef.F4, Ottavia.Regular), (Clef.F4, Ottavia.Regular), (Clef.C4, Ottavia.Regular)], Clefs(score));
        Assert.Contains(1, result.ChangedBars);
        var guitarAgain = new ChangeInstrumentCommand(0, Setup("Guitar"), false);
        Assert.True(guitarAgain.Apply(score).Success);
        Assert.Equal([(Clef.G2, Ottavia.Regular), (Clef.G2, Ottavia.Regular), (Clef.C4, Ottavia.Regular)], Clefs(score));
        guitarAgain.Undo(score);
        command.Undo(score);
        Assert.Equal(before, Clefs(score));
    }
}

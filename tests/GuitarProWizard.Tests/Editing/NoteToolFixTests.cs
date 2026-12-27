using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Faults of the note, rhythm and velocity tools: ties, short notes, grace notes, skipped beats, previews and swing in compound bars.</summary>
[Collection(PatternStoreCollection.Name)]
public class NoteToolFixTests
{
    private const string GuitarSong = "\\title \"T\" . :4 ";

    private static List<BeatPosition> At(params int[] beats) => beats.Select(beat => Beat(0, beat)).ToList();

    private static List<SelectedItem> Items(int count) => [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static Score Open(string bars) => TestSongs.FromAlphaTex(GuitarSong + bars);

    private static List<Beat> BeatsOf(Score score, int bar = 0, int voice = 0) => [.. score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats];

    private static EditorScreen ScreenOf(Score score, int lastBar = 0)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, lastBar, 0);
        return screen;
    }

    // Split on a held note

    [Theory]
    [InlineData("3.6 -.6 0.6 0.6 |", 0, 0, "3.6.8 3.6.8 -.6.4 0.6.4 0.6.4 |")]
    [InlineData("3.6 -.6 0.6 0.6 |", 0, 1, "3.6.4 -.6.8 3.6.8 0.6.4 0.6.4 |")]
    [InlineData("0.6 0.6 0.6 3.6 | -.6 0.6 0.6 0.6 |", 0, 3, "0.6.4 0.6.4 0.6.4 3.6.8 3.6.8 | -.6.4 0.6.4 0.6.4 0.6.4 |")]
    [InlineData("0.6 0.6 0.6 3.6 | -.6 0.6 0.6 0.6 |", 1, 0, "0.6.4 0.6.4 0.6.4 3.6.4 | -.6.8 3.6.8 0.6.4 0.6.4 0.6.4 |")]
    [InlineData("(3.6 2.5) (-.6 2.5) 0.6 0.6 |", 0, 0, "(3.6 2.5).8 (3.6 2.5).8 (-.6 2.5).4 0.6.4 0.6.4 |")]
    [InlineData("(3.6 2.5) (-.6 2.5) 0.6 0.6 |", 0, 1, "(3.6 2.5).4 (-.6 2.5).8 (3.6 2.5).8 0.6.4 0.6.4 |")]
    public void Split_AHeldNoteKeepsTheTieAtItsStartOrItsEnd(string bars, int bar, int beat, string expected)
    {
        AssertProven(GuitarSong + bars, () => new SplitCommand([Beat(bar, beat)]), expected);
    }

    [Fact]
    public void Split_BothEndsOfATie_AddOneStrokeEach()
    {
        AssertProven(GuitarSong + "3.6 -.6 0.6 0.6 |", () => new SplitCommand(At(0, 1)), "3.6.8 3.6.8 -.6.8 3.6.8 0.6.4 0.6.4 |");
    }

    [Fact]
    public void Split_AHeldPianoNoteStaysHeld()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano :4 C4 C4 D4 D4 |");
        Assert.True(new TieCommand(At(1)).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = new SplitCommand(At(0));

        Assert.True(command.Apply(score).Success);

        Assert.Equal([false, false, true, false, false], BeatsOf(score).Select(beat => beat.Notes[0].IsTieDestination));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // Randomize and the shortest sound

    [Theory]
    [InlineData(480, null, null)]
    [InlineData(null, 480, null)]
    [InlineData(480, 480, null)]
    [InlineData(null, null, 100)]
    public void Randomize_SixteenthNotesNeverSoundShorterThanThirtyTicks(int? starts, int? ends, int? length)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :16 " + string.Join(" ", Enumerable.Repeat("3.6", 16)) + " |");
        var settings = new RandomizeSettings(LengthPercent: length, StartTicks: starts, EndTicks: ends);
        var command = new RandomizeCommand(Items(16), settings, 5);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        Assert.All(ScoreFacts.AllNotes(score), note => Assert.True((NotePerformances.Get(note)?.LengthTicks ?? 240) >= 30));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // Typing before a grace note

    private static (NoteEntry Entry, EditorCursor Cursor, EditHistory History) EntryOn(Score score, int beat)
    {
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, beat, LowestString, 45);
        return (new NoteEntry(score, history, cursor, TimeProvider.System), cursor, history);
    }

    [Theory]
    [InlineData("0.6 0.6 3.6.8{gr} 0.6.4 0.6.4 |", 1)]
    [InlineData("0.6 0.6 3.6.16{gr} 5.6.16{gr} 0.6.4 0.6.4 |", 2)]
    public void TypedLetters_PassGraceNotesAndKeepThem(string bars, int graces)
    {
        var score = Open(bars);
        var (entry, _, history) = EntryOn(score, 0);

        foreach (char letter in "GABC")
        {
            Assert.True(entry.TypeLetter(letter).Success);
        }

        var beats = BeatsOf(score);
        Assert.Equal(graces, beats.Count(beat => beat.GraceType != GraceType.None));
        var mains = beats.Where(beat => beat.GraceType == GraceType.None).Select(beat => (int)beat.Notes[0].RealValue % 12);
        Assert.Equal([7, 9, 11, 0], mains);
        Assert.Equal(4, history.UndoSteps);
    }

    [Fact]
    public void RestKey_BeforeAGraceNote_PutsTheCursorOnTheMainNote()
    {
        var (entry, cursor, _) = EntryOn(Open("0.6 0.6 3.6.8{gr} 0.6.4 0.6.4 |"), 1);

        Assert.True(entry.EnterRest().Success);

        Assert.Equal(3, cursor.Beat);
    }

    // Quantize and the beats it leaves

    private const string Triplets = "\\title \"T\" . :8 0.6{tu 3} 0.6{tu 3} 0.6{tu 3} 0.6.4 0.6.4 0.6.4 |";

    [Fact]
    public void Quantize_SkippedTripletsKeepTheirSound_AndTheOtherNotesAreStillQuantized()
    {
        var score = TestSongs.FromAlphaTex(Triplets);
        var quarter = BeatsOf(score)[3].Notes[0];
        NotePerformances.Set(quarter, new NotePerformance(OffsetTicks: 50));
        var command = new QuantizeCommand(Items(6), new QuantizeSettings(240, 100, MoveWritten: true));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("Skipped 2 beats of a tuplet", result.Message);
        Assert.Equal([0, 0, 0, 0, 0, 0], BeatsOf(score).Select(beat => NotePerformances.Get(beat.Notes[0])?.OffsetTicks ?? 0));
        command.Undo(score);
        Assert.Equal(50, NotePerformances.Get(quarter)!.OffsetTicks);
    }

    [Fact]
    public void Quantize_OnlySkippedBeats_IsRefused_AndWithoutTheTickTheirSoundMoves()
    {
        var score = TestSongs.FromAlphaTex(Triplets);

        var refused = new QuantizeCommand(Items(3), new QuantizeSettings(240, 100, MoveWritten: true)).Apply(score);

        Assert.False(refused.Success);
        Assert.StartsWith("Skipped 2 beats of a tuplet", refused.Message);
        Assert.True(new QuantizeCommand(Items(3), new QuantizeSettings(240, 100)).Apply(score).Success);
        Assert.Equal(-80, NotePerformances.Get(BeatsOf(score)[1].Notes[0])!.OffsetTicks);
    }

    [Fact]
    public void Quantize_ABeatWhosePlaceIsTaken_KeepsItsSoundAndSaysSo()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :16 0.6 0.6 0.6.8 0.6.4 0.6.4 0.6.4 |");

        var result = new QuantizeCommand(Items(6), new QuantizeSettings(480, 100, MoveWritten: true)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Skipped 1 beat whose place on the grid is already taken by another note: bar 1, beat 1. Choose a finer grid, or delete one of the two notes first.", result.Message);
        Assert.Equal(0, NotePerformances.Get(BeatsOf(score)[1].Notes[0])?.OffsetTicks ?? 0);
    }

    // Tie and the marks of the note before

    [Theory]
    [InlineData("5.3{h} 7.3 r r |")]
    [InlineData("5.3{ss} 7.3 r r |")]
    [InlineData("5.3{sl} 7.3 r r |")]
    [InlineData("(5.3{h} 2.4) (7.3 2.4) r r |")]
    public void Tie_DropsAHammerOnOrSlideIntoItsOwnHeldPart(string bars)
    {
        var score = Open(bars);
        var before = EditTestHelper.SavedContent(score);
        var command = new TieCommand(At(1));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Dropped 1 slide or hammer-on that lost its next note.", result.Message);
        Assert.All(BeatsOf(score)[0].Notes, note => Assert.False(note.IsHammerPullOrigin));
        Assert.All(BeatsOf(score)[0].Notes, note => Assert.Equal(SlideOutType.None, note.SlideOutType));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("5.3{h} r 7.3 r |")]
    [InlineData("5.3{sl} r 7.3 r |")]
    public void Tie_OfARest_MovesTheMarkToTheHeldNote(string bars)
    {
        var score = Open(bars);
        var before = EditTestHelper.SavedContent(score);
        var command = new TieCommand(At(1));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Note first = BeatsOf(score)[0].Notes[0];
        Note held = BeatsOf(score)[1].Notes[0];
        Note next = BeatsOf(score)[2].Notes[0];
        Assert.False(first.IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, first.SlideOutType);
        Assert.Same(next, LooseJoins.TargetOf(held));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // Bend and short notes

    private static GuitarBendCommand Bend(int count) => new(Items(count), GuitarBendSettings.Default);

    [Fact]
    public void Bend_SkipsAndNamesAShortNote_AndBendsTheOthers()
    {
        var score = Open("3.3 3.3 3.3.32 r.32 r.16 r.8 r.4 |");

        var result = Bend(3).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat shorter than 1/16: bar 1, beat 3. Make the note 1/16 or longer.", result.Message);
        Assert.Equal([true, true, false], BeatsOf(score).Take(3).Select(beat => beat.Notes[0].HasBend));
    }

    [Fact]
    public void Bend_OfShortNotesOnly_IsRefused()
    {
        var score = Open("3.3.32 r.32 r.16 r.8 r.4 r.2 |");

        var result = Bend(1).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("Skipped 1 beat shorter than 1/16", result.Message);
    }

    [Fact]
    public void Bend_NamesShortGraceNotesAsGraceNotes()
    {
        var score = Open("3.3.32{gr} 3.3.32{gr} 3.3.32{gr} 3.3.4 r r r |");

        var result = Bend(4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("Skipped 3 beats with a grace note", result.Message);
        Assert.True(BeatsOf(score)[3].Notes[0].HasBend);
    }

    // Name from notes

    private const string Em = "(0.6 2.5 2.4 0.3 0.2 0.1)";
    private const string CMajor = "(3.5 2.4 0.3 1.2 0.1)";

    [Theory]
    [InlineData(new[] { Em, Em, Em, Em, Em, Em, Em, Em }, 1)]
    [InlineData(new[] { Em, Em, CMajor, CMajor, Em, Em, Em, Em }, 3)]
    [InlineData(new[] { Em, "0.6", Em, Em, Em, Em, Em, Em }, 1)]
    [InlineData(new[] { Em, "(0.6 8.5 4.4)", Em, Em, Em, Em, Em, Em }, 2)]
    public void NameFromNotes_NamesOnlyWhereTheChordChanges(string[] eighths, int names)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :8 " + string.Join(" ", eighths) + " |");
        var before = EditTestHelper.SavedContent(score);
        var command = new NameFromNotesCommand(Items(8));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(names, BeatsOf(score).Count(beat => beat.HasChord));
        Assert.Contains("got no name.", result.Message);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NameFromNotes_AHeldChordGetsNoSecondName()
    {
        var score = Open("(0.6 2.5 0.3).1 | (-.6 -.5 -.3).1 |");

        var result = new NameFromNotesCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(1, 0), null)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 beat repeats the chord before it and got no name.", result.Message);
        Assert.False(BeatsOf(score, 1)[0].HasChord);
    }

    // Marks on rests

    private static Automation Volume() => new() { Type = AutomationType.Volume, Value = 8 };

    [Fact]
    public void FixAll_HandsTheMarksOfTheRestsItRemovesOn()
    {
        var score = Open("3.6.1 r.4{txt \"let ring\"} | 0.6.1 |");
        BeatsOf(score)[1].Automations.Add(Volume());
        var before = EditTestHelper.SavedContent(score);
        var command = new FixBarLengthsCommand(SongCheck.BarLengths(score));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("let ring", BeatsOf(score)[0].Text);
        Assert.Contains(BeatsOf(score, 1)[0].Automations, mark => mark.Type == AutomationType.Volume);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.DoesNotContain(BeatsOf(score, 1)[0].Automations, mark => mark.Type == AutomationType.Volume);
    }

    [Fact]
    public void FixAll_NamesTheTextThatHasNoPlace()
    {
        var score = Open("3.6.1{txt \"intro\"} r.4{txt \"let ring\"} | 0.6.1 |");

        var result = new FixBarLengthsCommand(SongCheck.BarLengths(score)).Apply(score);

        Assert.Equal("The text \"let ring\" was removed with the extra rest in bar 1.", result.Message);
    }

    [Fact]
    public void RemoveTriplet_KeepsTheTextOfTheRestBehindIt()
    {
        var score = Open("3.6.8{tu 3} 3.6.8{tu 3} 3.6.8{tu 3} r.4{txt \"X\"} r.2 |");
        var before = EditTestHelper.SavedContent(score);
        var command = new RemoveTupletCommand(At(0));

        Assert.True(command.Apply(score).Success);

        Assert.Single(BeatsOf(score), beat => beat.Text == "X");
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // Previews that promised a change

    [Theory]
    [InlineData("points", "0", "Nothing changes: give the points an amount.")]
    [InlineData("percent", "100", "Nothing changes: 100% keeps the velocities.")]
    public void ChangeVelocityPreview_SaysWhenNothingChanges(string key, string amount, string expected)
    {
        var values = ToolValues.Defaults(ChangeVelocityTool.Fields).With(key, amount);
        values = key == "percent" ? values.With("mode", "Scale by percent") : values;

        Assert.Equal(expected, ChangeVelocityTool.Preview(ScreenOf(VelocityTestSong.Make()), values));
    }

    [Theory]
    [InlineData("80", "80", "100", "4 notes all get velocity 80.")]
    [InlineData("80", "80", "50", "4 notes move 50% of the way to velocity 80.")]
    [InlineData("40", "100", "0", "Nothing changes: 0% ramp keeps the notes as they are.")]
    public void VelocityRampPreview_SaysWhatEqualEndsAndNoInfluenceDo(string start, string end, string influence, string expected)
    {
        var values = ToolValues.Defaults(RampVelocityTool.Fields).With("start", start).With("end", end).With("influence", influence);

        Assert.Equal(expected, RampVelocityTool.Preview(ScreenOf(VelocityTestSong.Make()), values));
    }

    [Theory]
    [InlineData("100", "4 notes all get 50 cents of bend.")]
    [InlineData("50", "4 notes move 50% of the way to 50 cents of bend.")]
    public void BendRampPreview_SaysWhatEqualEndsDo(string influence, string expected)
    {
        var values = ToolValues.Defaults(BendRampTool.Fields).With("start", "50").With("end", "50").With("influence", influence);

        Assert.Equal(expected, BendRampTool.Preview(ScreenOf(VelocityTestSong.Make()), values));
    }

    [Fact]
    public void TransposeAndRotatePreview_OfZeroSayNothingChanges()
    {
        var screen = ScreenOf(VelocityTestSong.Make());
        var transpose = ToolValues.Defaults(TransposeTool.Fields).With("octaves", "1").With("semitones", "-12");

        Assert.Equal("Nothing changes: give an amount.", TransposeTool.Preview(screen, transpose));
        Assert.Equal("Nothing changes: give an amount.", RotateTool.Preview(screen, ToolValues.Defaults(RotateTool.Fields).With("places", "0")));
    }

    [Fact]
    public void ChordNamePreview_CountsOnlyTheBeatsWithAName()
    {
        var screen = ScreenOf(VelocityTestSong.Make());
        var values = ToolValues.Defaults(ChordNameTool.Fields);

        Assert.Equal("These beats have no chord name to delete.", ChordNameTool.Preview(screen, values));
    }

    [Fact]
    public void RandomizePreview_NamesOneStartAndOneEndOfOneNote()
    {
        var screen = ScreenOf(Open("3.6.1 |"));
        var values = ToolValues.Defaults(RandomizeTool.Fields).With("startsOn", "true").With("endsOn", "true");

        Assert.Equal("1 note gets a random velocity, note start and note end.", RandomizeTool.Preview(screen, values));
    }

    [Theory]
    [InlineData(-1.5, "Starts 1.5 s before the start of bar 1")]
    [InlineData(0, "Starts at the start of bar 1")]
    [InlineData(2, "Starts 2 s after the start of bar 1")]
    public void BackingAudio_SaysOnWhichSideOfBarOneTheFileStarts(double seconds, string expected)
    {
        Assert.Equal(expected, BackingAudioStore.StartText(seconds));
    }

    // Change durations and the other voice

    private static int[] VoiceTwoLengths(Score score) =>
        [.. BeatsOf(score, voice: 1).Select(beat => NotePerformances.Get(beat.Notes[0])?.LengthTicks ?? 960)];

    private static ChangeDurationCommand SetVoiceTwo(int ticks, params int[] beats) =>
        new([.. beats.Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 1, beat), null))], false, ticks, false);

    [Theory]
    // A grace note on the beat moves its main note; one before the beat still ends the note before it early.
    [InlineData("gr ob", 960)]
    [InlineData("gr bb", 840)]
    public void SetDuration_IsNotCutByTheMainNoteOfAGraceNoteOfTheOtherVoice(string grace, int first)
    {
        var score = Open("1.6 2.6.8{" + grace + "} 3.6.4 4.6 5.6 | r.1 | \\voice 1.5 2.5 3.5 4.5 | r.1 |");
        Assert.True(SetVoiceTwo(480, 0, 1, 2, 3).Apply(score).Success);

        Assert.True(SetVoiceTwo(960, 0, 1, 2, 3).Apply(score).Success);

        Assert.Equal([first, 960, 960, 960], VoiceTwoLengths(score));
    }

    [Fact]
    public void SetDuration_IsNotCutByTheRoundingOfAGroupOfSeven()
    {
        var group = string.Join(" ", Enumerable.Repeat("1.6.16{tu 7}", 7));
        var score = Open(group + " 2.6.4 2.6.4 2.6.4 | r.1 | \\voice 1.5 1.5 1.5 1.5 | r.1 |");
        // Behind the group a quarter of voice 1 plays one tick before the quarter of voice 2 written at the same place.
        var quartersOfBothVoices = new ChangeDurationCommand(
            [.. Enumerable.Range(7, 3).Select(beat => new SelectedItem(Beat(0, beat), null)),
                .. Enumerable.Range(1, 3).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 1, beat), null))],
            false, 480, false);

        Assert.True(quartersOfBothVoices.Apply(score).Success);

        Assert.Equal([480, 480, 480], BeatsOf(score).Skip(7).Select(beat => NotePerformances.Get(beat.Notes[0])?.LengthTicks ?? 960));
        Assert.Equal([960, 480, 480, 480], VoiceTwoLengths(score));
    }

    // Arpeggio patterns and long note values

    [Fact]
    public void ArpeggioPattern_KeepsVelocityAndSwing()
    {
        using var folder = new TempFolder("arpeggiopattern");
        var old = PatternLibraryTool.Store;
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            var defaults = ToolValues.Defaults(ArpeggioTool.Fields);
            var chosen = defaults.With("velocity", "Accented").With("velocityValue", "110").With("swingAmount", "66");
            Assert.Equal("", ArpeggioTool.Saved.Save("Test", chosen));

            var (loaded, problem) = ArpeggioTool.Saved.Load("Test", defaults);

            Assert.Equal("", problem);
            Assert.Equal(("Accented", "110", "66"), (loaded.Text("velocity"), loaded.Text("velocityValue"), loaded.Text("swingAmount")));
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void SplashCymbal_IsReadFromItsOldName()
    {
        var drum = EuclidTool.Fields.Single(field => field.Key == "drum");

        Assert.Equal("Splash cymbal", drum.ShownTextOf("Hi-hat splash"));
    }

    /// <summary>A song whose first bar holds one note of the length, which fills the bar.</summary>
    private static Score LongNoteSong(string signature, int bars, Duration length)
    {
        var rests = string.Join(" ", Enumerable.Repeat("r.1", bars - 1));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\ts {signature} 3.6.1 {rests} |");
        var bar = score.Tracks[0].Staves[0].Bars[0];
        var voice = bar.Voices[0];
        while (voice.Beats.Count > 1)
        {
            voice.Beats.RemoveAt(voice.Beats.Count - 1);
        }

        voice.Beats[0].Duration = length;
        bar.Finish(ScoreReader.CreateAlphaTabSettings());
        return score;
    }

    private static List<(Duration Length, bool IsRest)> Lengths(Score score) =>
        [.. BeatsOf(score).Select(beat => (beat.Duration, beat.Notes.Count == 0))];

    [Fact]
    public void DoubleWholeNote_MadeAWholeNote_LeavesAWholeRest()
    {
        var score = LongNoteSong("4 2", 2, Duration.DoubleWhole);

        Assert.True(new SetLengthCommand(At(0), Duration.Whole).Apply(score).Success);

        Assert.Equal([(Duration.Whole, false), (Duration.Whole, true)], Lengths(score));
    }

    [Fact]
    public void DoubleWholeNote_ShortensAndSplitsIntoWholeNotes()
    {
        var shortened = LongNoteSong("4 2", 2, Duration.DoubleWhole);
        var split = LongNoteSong("4 2", 2, Duration.DoubleWhole);

        Assert.True(new ScaleLengthsCommand(At(0), longer: false).Apply(shortened).Success);
        Assert.True(new SplitCommand(At(0)).Apply(split).Success);

        Assert.Equal([(Duration.Whole, false), (Duration.Whole, true)], Lengths(shortened));
        Assert.Equal([(Duration.Whole, false), (Duration.Whole, false)], Lengths(split));
        Assert.Equal((7680, 15360), (RhythmCommand.Ticks(Duration.DoubleWhole, 0), RhythmCommand.Ticks(Duration.QuadrupleWhole, 0)));
    }

    [Fact]
    public void FourWholeNotes_ShortenToTwo()
    {
        var score = LongNoteSong("16 4", 4, Duration.QuadrupleWhole);
        var before = EditTestHelper.SavedContent(score);
        var command = new ScaleLengthsCommand(At(0), longer: false);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((Duration.DoubleWhole, false), Lengths(score)[0]);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DoubleWholeNote_LengthByAQuarter_NeverGivesAShortNoteForALongerOne()
    {
        var longer = LongNoteSong("4 2", 2, Duration.DoubleWhole);
        var shorter = LongNoteSong("4 2", 2, Duration.DoubleWhole);

        new LengthByCommand(At(0), longer: true, LengthByUnit.Ticks, 960).Apply(longer);
        Assert.True(new LengthByCommand(At(0), longer: false, LengthByUnit.Ticks, 960).Apply(shorter).Success);

        Assert.Equal((Duration.DoubleWhole, false), Lengths(longer)[0]);
        Assert.Equal((Duration.Whole, 2), (BeatsOf(shorter)[0].Duration, (int)BeatsOf(shorter)[0].Dots));
    }

    // Swing in compound bars

    private const string SixEight = "\\title \"T\" . \\ts 6 8 :8 0.6 2.6 3.6 5.6 0.6 2.6 |";

    private static int[] Delays(Score score) => [.. ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)?.SwingTicks ?? 0)];

    [Fact]
    public void Swing_EighthsInSixEight_IsRefusedWithTheReason()
    {
        var score = TestSongs.FromAlphaTex(SixEight);

        var result = new SwingCommand(Items(6), SwingUnit.Eighth, 66).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("In 6/8, 9/8 and 12/8 a beat has three eighths, so 1/8 swing does not fit. Choose 1/16.", result.Message);
        Assert.Equal([0, 0, 0, 0, 0, 0], Delays(score));
    }

    [Theory]
    [InlineData("12 16", SwingUnit.Sixteenth, "Bar 1 is in 12/16: this swing does not fit its beats.")]
    [InlineData("6 16", SwingUnit.Eighth, "Bar 1 is in 6/16: this swing does not fit its beats.")]
    public void Swing_InSixteenthBars_IsRefused(string signature, SwingUnit unit, string expected)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\ts {signature} :16 0.6 2.6 3.6 5.6 0.6 2.6 |");

        Assert.Equal(expected, new SwingCommand(Items(6), unit, 66).Apply(score).Message);
    }

    [Theory]
    [InlineData("6 8", SwingUnit.Sixteenth)]
    [InlineData("15 16", SwingUnit.Sixteenth)]
    [InlineData("5 8", SwingUnit.Sixteenth)]
    public void Swing_WhereTheBeatHoldsPairs_WorksAsBefore(string signature, SwingUnit unit)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\ts {signature} :16 0.6 2.6 3.6 5.6 |");

        Assert.True(new SwingCommand(Items(4), unit, 66).Apply(score).Success);

        Assert.Equal([0, 76, 0, 76], Delays(score));
    }

    private const string FourFourThenSixEight = "\\title \"T\" . :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 | \\ts 6 8 0.6 2.6 3.6 5.6 0.6 2.6 |";

    private static List<SelectedItem> BothBars() =>
        [.. Items(8), .. Enumerable.Range(0, 6).Select(beat => new SelectedItem(Beat(1, beat), null))];

    [Fact]
    public void Swing_SwingsTheOtherBars_AndSaysHowManyWereLeft()
    {
        var score = TestSongs.FromAlphaTex(FourFourThenSixEight);

        var result = new SwingCommand(BothBars(), SwingUnit.Eighth, 66).Apply(score);

        Assert.Equal("1 bar was left as it is: this swing does not fit its beats.", result.Message);
        Assert.Equal([0, 153, 0, 153, 0, 153, 0, 153, 0, 0, 0, 0, 0, 0], Delays(score));
        Assert.Null(SwingMarks.Get(score.MasterBars[1]));
        Assert.NotNull(SwingMarks.Get(score.MasterBars[0]));
    }

    [Fact]
    public void Groove_InSixEight_PassesTheReasonOnAndStillAccents()
    {
        var score = TestSongs.FromAlphaTex(SixEight);

        var result = new GrooveCommand(Items(6), SwingUnit.Eighth, 66, 10, GrooveFeel.Even).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("In 6/8, 9/8 and 12/8", result.Message);
        Assert.NotNull(NotePerformances.Get(BeatsOf(score)[3].Notes[0])?.Velocity);
    }

    [Fact]
    public void Swing_FiftyPercent_TakesTheSignOffASixEightBar()
    {
        var score = TestSongs.FromAlphaTex(SixEight);
        score.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;
        var command = new SwingCommand(Items(6), SwingUnit.Eighth, 50);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(TripletFeel.NoTripletFeel, score.MasterBars[0].TripletFeel);
        Assert.Equal([0, 0, 0, 0, 0, 0], Delays(score));
        command.Undo(score);
        Assert.Equal(TripletFeel.Triplet8th, score.MasterBars[0].TripletFeel);
    }

    [Fact]
    public void Arpeggio_WithSwingInSixEight_DelaysNoNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ts 6 8 (0.6 2.5 2.4).4{d} r.4{d} |");

        Assert.True(new ArpeggioCommand(Items(1), ArpeggioPattern.Up, ArpeggioSubdivision.Eighth, [], 1, swingAmount: 66).Apply(score).Success);

        Assert.All(Delays(score), delay => Assert.Equal(0, delay));
    }

    [Theory]
    [InlineData("7.5.1 |", true)]
    [InlineData("15.5.1 |", false)]
    public void AnArtificialHarmonic_TakesTheTrillOffOnlyWhenTheNoteSoundsAnotherPitch(string bar, bool losesTheTrill)
    {
        var score = Open(bar);
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.TrillValue = note.RealValue + 1;
        note.TrillSpeed = Duration.Sixteenth;
        var before = EditTestHelper.SavedContent(score);
        var command = new HarmonicCommand([new SelectedItem(Beat(0, 0), null)], HarmonicType.Artificial);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(HarmonicType.Artificial, note.HarmonicType);
        Assert.Equal(!losesTheTrill, note.IsTrill);
        Assert.Equal(losesTheTrill ? "1 trill was taken off: the harmonic sounds another note than the trill was made for." : "", result.Message);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    /// <summary>Loads a pattern that was saved with these settings only, as an older version or an older name wrote it.</summary>
    private static ToolValues LoadSaved(string kind, string folderName, ISavedToolItems saved, IReadOnlyList<ToolField> fields, Dictionary<string, string> settings)
    {
        using var folder = new TempFolder("oldpattern");
        var old = PatternLibraryTool.Store;
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            Assert.Equal("", PatternLibraryTool.Store.Save(new LibraryPattern("Old", folderName, kind, settings)));
            var (loaded, problem) = saved.Load("Old", ToolValues.Defaults(fields));
            Assert.Equal("", problem);
            return loaded;
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void AnArpeggioPatternSavedWithoutVelocityAndSwing_StillLoads_WithTheDefaults()
    {
        var defaults = ToolValues.Defaults(ArpeggioTool.Fields);

        var loaded = LoadSaved(PatternKinds.Arpeggio, "Arpeggios", ArpeggioTool.Saved, ArpeggioTool.Fields, new() { ["pattern"] = defaults.Text("pattern") });

        Assert.Equal((defaults.Text("velocity"), defaults.Text("velocityValue"), defaults.Text("swingAmount")),
            (loaded.Text("velocity"), loaded.Text("velocityValue"), loaded.Text("swingAmount")));
    }

    [Fact]
    public void APatternWithTheDrumNameHiHatSplash_LoadsAsTheSplashCymbal()
    {
        var loaded = LoadSaved(PatternKinds.Euclid, "Euclidean patterns", EuclidTool.Saved, EuclidTool.Fields, new() { ["drum"] = "Hi-hat splash" });

        Assert.Equal("Splash cymbal", loaded.Text("drum"));
        Assert.Equal(55, EuclidTool.DrumSounds.Single(drum => drum.Words == loaded.Text("drum")).Sound);
    }
}

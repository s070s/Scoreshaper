using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>SS-ED2-PROBED-EXTRAS: golpe, rasgueado, wah-wah, barre line and the circled string number are kept by a Guitar Pro save and undone by undo; a drum beat and a keyboard beat are skipped.</summary>
[Collection(AlphaTabCollection.Name)]
public class BeatMarkTests
{
    private const string WithPiano = "\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 6.6 7.6 8.6 | \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 |";

    public static TheoryData<string> Patterns => [.. Enum.GetValues<Rasgueado>().Where(pattern => pattern != Rasgueado.None).Select(pattern => pattern.ToString())];

    private static Beat BeatAt(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static string Marks(Score score) => string.Join(",", Enumerable.Range(0, 4).Select(index =>
    {
        var beat = BeatAt(score, GuitarTrack, index);
        return $"{beat.Golpe}/{beat.Rasgueado}/{beat.WahPedal}/{beat.BarreShape}{beat.BarreFret}/{beat.Notes[0].ShowStringNumber}";
    }));

    [Theory]
    [InlineData(GolpeType.Thumb)]
    [InlineData(GolpeType.Finger)]
    public void Golpe_IsKeptByASave_AndUndoPutsTheFileBack(GolpeType type)
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new GolpeCommand(Beats(GuitarTrack, 0, 2), type), Marks);

        Assert.Contains($"{type}/None/None/None-1/False", applied);
    }

    [Theory]
    [MemberData(nameof(Patterns))]
    public void EveryRasgueadoPattern_IsKeptByASave_AndUndoPutsTheFileBack(string pattern)
    {
        var kind = Enum.Parse<Rasgueado>(pattern);

        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new RasgueadoCommand(Beats(GuitarTrack, 1), kind), Marks);

        Assert.Contains($"None/{pattern}/None/None-1/False", applied);
    }

    [Theory]
    [InlineData(WahPedal.Open)]
    [InlineData(WahPedal.Closed)]
    public void Wah_IsKeptByASave_AndUndoPutsTheFileBack(WahPedal pedal)
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new WahPedalCommand(Beats(GuitarTrack, 3), pedal), Marks);

        Assert.Contains($"None/None/{pedal}/None-1/False", applied);
    }

    [Theory]
    [InlineData(BarreShape.Full, 5)]
    [InlineData(BarreShape.Half, 12)]
    public void BarreLine_IsKeptByASave_AndUndoPutsTheFileBack(BarreShape shape, int fret)
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new BarreCommand(Beats(GuitarTrack, 0), shape, fret), Marks);

        Assert.Contains($"None/None/None/{shape}{fret}/False", applied);
    }

    [Fact]
    public void CircledStringNumber_IsKeptByASave_AndUndoPutsTheFileBack()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new StringNumberCommand(Beats(GuitarTrack, 0, 1)), Marks);

        Assert.StartsWith("None/None/None/None-1/True,None/None/None/None-1/True,None/None/None/None-1/False", applied);
    }

    [Fact]
    public void None_TakesEachMarkOff_AndAnotherTrySaysThereIsNone()
    {
        var score = Song();
        var items = Beats(GuitarTrack, 0);
        Assert.True(new GolpeCommand(items, GolpeType.Thumb).Apply(score).Success);
        Assert.True(new RasgueadoCommand(items, Rasgueado.Ii).Apply(score).Success);
        Assert.True(new WahPedalCommand(items, WahPedal.Open).Apply(score).Success);
        Assert.True(new BarreCommand(items, BarreShape.Full, 3).Apply(score).Success);

        Assert.True(new GolpeCommand(items, GolpeType.None).Apply(score).Success);
        Assert.True(new RasgueadoCommand(items, Rasgueado.None).Apply(score).Success);
        Assert.True(new WahPedalCommand(items, WahPedal.None).Apply(score).Success);
        Assert.True(new BarreCommand(items, BarreShape.None, 0).Apply(score).Success);
        var again = new BarreCommand(items, BarreShape.None, 0).Apply(score);

        Assert.StartsWith("None/None/None/None-1/False", Marks(score));
        Assert.False(again.Success);
        Assert.Contains("no barre line", again.Message);
    }

    [Fact]
    public void AChord_TakesTheMarkOnItsBeat_OnceForAllItsNotes()
    {
        var score = TestSongs.FromAlphaTex(WithPiano);

        Assert.True(new GolpeCommand([Beat(GuitarTrack, 0, 0)], GolpeType.Finger).Apply(score).Success);

        Assert.Equal(2, BeatAt(score, GuitarTrack, 0).Notes.Count);
        Assert.Equal(GolpeType.Finger, BeatAt(score, GuitarTrack, 0).Golpe);
    }

    [Fact]
    public void ABarreFretBeyondTheNeck_IsRefused()
    {
        var result = new BarreCommand(Beats(GuitarTrack, 0), BarreShape.Full, 25).Apply(Song());

        Assert.False(result.Success);
        Assert.Contains("1 to 24", result.Message);
    }

    [Fact]
    public void ADrumBeat_AndAKeyboardBeat_AreSkippedAndNamed()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums + " \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 |");

        foreach (var (track, words) in new[] { (DrumTrack, "drum track"), (2, "without strings") })
        {
            var results = new[]
            {
                new GolpeCommand(Beats(track, 0), GolpeType.Thumb).Apply(score),
                new RasgueadoCommand(Beats(track, 0), Rasgueado.Mi).Apply(score),
                new WahPedalCommand(Beats(track, 0), WahPedal.Open).Apply(score),
                new BarreCommand(Beats(track, 0), BarreShape.Half, 2).Apply(score),
                new StringNumberCommand(Beats(track, 0)).Apply(score),
            };

            Assert.All(results, result => Assert.False(result.Success));
            Assert.All(results, result => Assert.Contains(words, result.Message));
        }
    }

    [Fact]
    public void TheRasgueadoPatterns_HaveReadableNames()
    {
        Assert.Equal("Ii", BeatMarkTools.PatternWords(Rasgueado.Ii));
        Assert.Equal("Mii triplet", BeatMarkTools.PatternWords(Rasgueado.MiiTriplet));
        Assert.Equal("Pei anapaest", BeatMarkTools.PatternWords(Rasgueado.PeiAnapaest));
    }

    [Fact]
    public void TheLines_AreInTheTechniqueMenu_AndRunTheirCommandsOnTheSelection()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 1));
        foreach (string id in new[] { "golpe", "rasgueado", "wah-pedal", "barre-line", "string-number" })
        {
            var tool = EditorTools.Registry.ForId(id)!;
            var result = tool.Run(screen, ToolValues.Defaults(tool.Fields));

            Assert.True(result.Success, $"{id}: {result.Message}");
            Assert.Contains(id, TechniqueMenu.Groups.SelectMany(group => group.ToolIds));
        }

        var beat = BeatAt(screen.Score, GuitarTrack, 1);
        Assert.Equal((GolpeType.Thumb, WahPedal.Open, BarreShape.Full, true), (beat.Golpe, beat.WahPedal, beat.BarreShape, beat.Notes[0].ShowStringNumber));
        Assert.Equal(PatternFirst(), beat.Rasgueado);
    }

    private static Rasgueado PatternFirst() => Enum.GetValues<Rasgueado>().First(pattern => pattern != Rasgueado.None);

    [Fact]
    public void TheStringNumberLine_TurnsTheMarkOffWhenEverySelectedNoteHasIt()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 1));
        var tool = EditorTools.Registry.ForId("string-number")!;

        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.True(NoteAt(screen.Score, GuitarTrack, 1).ShowStringNumber);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);

        Assert.False(NoteAt(screen.Score, GuitarTrack, 1).ShowStringNumber);
    }

    // A C shape on fret 5 with a barre line, then a chord on one string.
    private const string BarreSong = "\\title \"T\" . :4 (5.6 7.5 7.4 6.3 5.2 5.1) r r r |";

    private const string BarreGone = "The barre line in bar 1 was taken off, because its notes moved to other places.";

    private static Score BarreChord()
    {
        var score = TestSongs.FromAlphaTex(BarreSong);
        Assert.True(new BarreCommand(Beats(GuitarTrack, 0), BarreShape.Full, 5).Apply(score).Success);
        return score;
    }

    private static (BarreShape Shape, double Fret) BarreOf(Score score) => (BeatAt(score, GuitarTrack, 0).BarreShape, BeatAt(score, GuitarTrack, 0).BarreFret);

    [Fact]
    public void TheBarreLine_FollowsATransposeInTheEditor_AndUndoPutsItBack()
    {
        var score = BarreChord();
        var before = EditTestHelper.SavedContent(score);
        var command = new TransposeNotesCommand(Beats(GuitarTrack, 0), 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((BarreShape.Full, 7d), BarreOf(score));
        Assert.Equal("", result.Message);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(TuningKeep.Sound, 7)]
    [InlineData(TuningKeep.Frets, 5)]
    public void TheBarreLine_FollowsARetune(TuningKeep keep, int fret)
    {
        var score = BarreChord();
        var before = EditTestHelper.SavedContent(score);
        var command = new SetTuningCommand(GuitarTrack, [38, 43, 48, 53, 57, 62], 0, keep);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((BarreShape.Full, (double)fret), BarreOf(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheBarreLine_IsTakenOffWithASentence_WhenANoteChangesItsString()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (7.5 5.4) r r r |");
        Assert.True(new BarreCommand(Beats(GuitarTrack, 0), BarreShape.Full, 5).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        // The note on string 2 goes to the string below it; the other note stays.
        var command = PitchCommandTests.StringMove(score, new BeatPosition(0, 0, 0, 0, 0), 2, 1);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(BarreShape.None, BeatAt(score, GuitarTrack, 0).BarreShape);
        Assert.Equal(BarreGone, result.Message);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheBarreLine_FollowsATransposeOfTheWholeSong_AndAWarningNamesALineTakenOff()
    {
        var score = BarreChord();

        var warnings = Repitcher.Apply(score, new PitchPlan { Semitones = 2 });

        Assert.Equal((BarreShape.Full, 7d), BarreOf(score));
        Assert.Empty(warnings);

        var lower = BarreChord();
        var lowerWarnings = Repitcher.Apply(lower, new PitchPlan { Semitones = -5 });

        Assert.Equal(BarreShape.None, BeatAt(lower, GuitarTrack, 0).BarreShape);
        Assert.Contains("barre line in bar 1", Assert.Single(lowerWarnings));
    }

    [Fact]
    public void TheRasgueadoSentence_ExplainsEveryFingerLetterOfThePatternNames()
    {
        var field = BeatMarkTools.RasgueadoFields[0];
        string letters = field.Explanation![(field.Explanation!.IndexOf(':') + 1)..];
        var used = field.Choices!.Where(words => words != "None")
            .SelectMany(words => words.ToLowerInvariant().Replace("triplet", "", StringComparison.Ordinal).Replace("anapaest", "", StringComparison.Ordinal))
            .Where(char.IsLetter).Distinct();

        Assert.All(used, letter => Assert.Matches($@"\b{letter} ", letters));
    }
}

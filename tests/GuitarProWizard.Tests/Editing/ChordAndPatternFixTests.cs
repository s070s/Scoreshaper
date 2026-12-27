using GuitarProWizard.Core.Music;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Chord names with an added ninth or no fifth, filling short bars, slides kept, motifs, remaps, harmonies and patterns with grace notes or missing drums, and tool sentences.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordAndPatternFixTests
{
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion ";

    private static List<Beat> BarBeats(Score score, int bar = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.ToList();

    private static SelectedItem Item(int bar, int beat) => new(Beat(bar, beat), null);

    private static List<int> Pitches(Beat beat) => [.. beat.Notes.Select(note => (int)note.RealValue).Order()];

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Theory]
    [InlineData("48 52 55 62", "Cadd9")]
    [InlineData("45 48 52 59", "Amadd9")]
    [InlineData("48 52 58", "C7(no5)")]
    [InlineData("45 48 55", "Am7(no5)")]
    [InlineData("48 49 50", null)]
    [InlineData("45 50 55", "Gsus2/A")]
    [InlineData("55 45 50", "Gsus2/A")]
    [InlineData("50 55 45", "Gsus2/A")]
    [InlineData("43 52 57 60", "Am7/G")]
    [InlineData("60 57 52 43", "Am7/G")]
    public void ChordNames_AreTheSameInTheScoreAndTheRoll(string pitches, string? expected)
    {
        int[] notes = [.. pitches.Split(' ').Select(text => int.Parse(text, System.Globalization.CultureInfo.InvariantCulture))];

        Assert.Equal(expected, ChordFit.NameOf(notes, false));
        Assert.Equal(expected ?? "", RollChordNames.NameOf(notes, 0));
    }

    private static FillRestsCommand Fill(params int[] bars) => new([.. bars.Select(bar => Item(bar, 0))]);

    [Fact]
    public void Fill_CompletesAnOpenTripletWithATripletRest()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 3.6 3.6 3.6.8{tu 3} 3.6.8{tu 3} |"));

        Assert.True(Fill(0).Apply(score).Success);

        Assert.Empty(BarRules.FindLengthProblems(score));
        Assert.Equal(3, (int)BarBeats(score)[^1].TupletNumerator);
        Assert.Empty(BarBeats(score)[^1].Notes);
    }

    [Theory]
    [InlineData("3.6.8{tu 3} 3.6.8{tu 3} 3.6.4 3.6.2 |")]
    [InlineData("3.6.4 3.6.4 3.6.4 3.6.8 3.6.16 3.6.32 3.6.64 3.6.64{tu 3} |")]
    public void Fill_RefusesABarItCannotFillWhole_AndNamesTheTuplet(string bar)
    {
        AssertRefused(Song(bar), Fill(0), "Bar 1 cannot be filled: its 3:2 tuplet is incomplete. Complete it or make its notes plain first.");
    }

    [Fact]
    public void Fill_FillsTheOtherBarsAndNamesTheOneLeft_AsOneUndoStep()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.8{tu 3} 3.6.8{tu 3} 3.6.4 3.6.2 | 3.6.4 3.6 3.6 |"));
        var before = EditTestHelper.SavedContent(score);
        var command = Fill(0, 1);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("Bar 1 cannot be filled", result.Message, StringComparison.Ordinal);
        Assert.Equal(4, BarBeats(score, 1).Count);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("3.6.16{tu 7} |", 2880)]
    [InlineData("3.6.8{tu 7} 3.6.8{tu 7} |", 1920)]
    public void Fill_CompletesAnOpenGroupOfSeven_AndRestsOnTheBeats(string bar, int plainTicks)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));
        var before = EditTestHelper.SavedContent(score);
        var command = Fill(0);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Empty(BarRules.FindLengthProblems(score));
        var beats = BarBeats(score);
        Assert.Equal(7, beats.Count(beat => (int)beat.TupletNumerator == 7));
        var plain = beats.Where(beat => (int)beat.TupletNumerator != 7).ToList();
        Assert.All(plain, rest => Assert.True(rest.Duration is Duration.Quarter or Duration.Half && (int)rest.Dots == 0));
        Assert.Equal(plainTicks, plain.Sum(rest => RhythmCommand.Ticks(rest.Duration, 0)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void LengthenIntoGaps_KeepsTheSlideOfTheLastSelectedNote()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.4 r.4 5.6{ss}.2 | 7.6.1 |"));

        var result = new LengthenIntoGapsCommand([Item(0, 0), Item(0, 2)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(SlideOutType.Shift, BarBeats(score)[^1].Notes[0].SlideOutType);
    }

    [Fact]
    public void Ostinato_KeepsANoteOutsideTheScale_WhereNothingMoves()
    {
        var key = new ScaleChoice(ScaleTable.Find("Major")!, 0);
        var motif = new PatternNotes(3840, false, 0, "Major", [new PatternStep(0, 3840, [63])]);

        var built = OstinatoPattern.Build(motif, [3840, 3840], [null, null], key);

        Assert.All(built.Steps, step => Assert.Equal([63], step.Pitches));
        Assert.Throws<ArgumentException>(() => OstinatoPattern.Build(motif with { LengthTicks = 0 }, [3840], [null], key));
    }

    [Theory]
    [InlineData("3.5.8{gr} (0.6 2.5).4 r r r |", 1, false)]
    [InlineData("(0.6 2.5).4 r r r |", 0, true)]
    public void RemapSecondVoice_IsNotUsedInABarWithAGraceNote(string bar, int beat, bool isTaken)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));
        var chord = BarBeats(score)[beat];

        Assert.Equal(isTaken, new SecondVoiceWrite().TryAdd(chord, [(chord.Notes[0], 40)]));
    }

    [Theory]
    [InlineData("3.5.4 2.4.4 -.4.4 r |")]
    [InlineData("3.5.4 3.5 3.5 2.4 | -.4.4 r r r |")]
    public void PitchRemap_MovesAHeldNoteWithTheNoteThatStartsItsTie(string bars)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        var beats = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();
        var items = beats.Where(beat => beat.Notes.Count > 0).Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();
        var held = beats.SelectMany(beat => beat.Notes).Single(note => note.IsTieDestination);
        Assert.True(PitchRemap.TryParse("M3>P4", out var table, out string error), error);
        var before = EditTestHelper.SavedContent(score);
        var command = new RemapPitchesCommand(items, table);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(53, (int)held.RealValue);
        Assert.Equal(53, (int)held.TieOrigin!.RealValue);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static HarmonizeCommand Harmony(HarmonyKind kind, params SelectedItem[] items) =>
        new(items, new ScaleChoice(ScaleTable.Find("Major")!, 0), kind, true, OutsideDirection.Up, false);

    [Fact]
    public void Harmonize_HoldsTheHarmonyOfAHeldNote_InWhateverOrderItsBeatsWereClicked()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 -.6 r r |"));

        Assert.True(Harmony(HarmonyKind.Third, Item(0, 1), Item(0, 0)).Apply(score).Success);

        Assert.Single(BarBeats(score)[1].Notes, note => note.RealValue == 47 && note.IsTieDestination);
    }

    [Fact]
    public void Harmonize_OfOneBarAfterTheOther_TiesTheNewNoteToTheOneThere()
    {
        var score = TestSongs.FromAlphaTex(Song("r r r 0.5 | -.5 r r r |"));
        Assert.True(Harmony(HarmonyKind.Octave, Item(0, 3)).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var second = Harmony(HarmonyKind.Octave, Item(1, 0));

        Assert.True(second.Apply(score).Success);

        Assert.Single(BarBeats(score, 1)[0].Notes, note => note.RealValue == 57 && note.IsTieDestination);
        second.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void PatternOfASelectionWithAGraceNote_TakesTheMainNotes_AndSaysWhatWasLeftOut()
    {
        var score = TestSongs.FromAlphaTex(Song("3.5.8{gr} 5.4.4 r r r |"));
        List<SelectedItem> items = [Item(0, 0), Item(0, 1)];

        var notes = PatternCapture.FromSelection(score, items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal([55], Assert.Single(notes!.Steps).Pitches);
        Assert.Equal("1 grace note was left out.", PatternCapture.LeftOutSentence(score, items));
        Assert.Null(PatternCapture.FromSelection(score, [Item(0, 0)], out problem));
        Assert.Equal("The selection has only grace notes, which take no time, so there is nothing to save.", problem);
    }

    private static InsertPatternCommand RockBeat() => new(BuiltInPatterns.All.First(pattern => pattern.Name == "Rock beat"), [Item(0, 0)], null);

    private static Score KitWithout(params int[] sounds)
    {
        var score = TestSongs.FromAlphaTex(Drums + ":4 36 38 36 49 |");
        var kit = score.Tracks[0].PercussionArticulations;
        foreach (var drum in kit.Where(drum => sounds.Contains((int)drum.OutputMidiNumber)).ToList())
        {
            kit.Remove(drum);
        }

        return score;
    }

    [Fact]
    public void PatternInsert_LeavesOutOnlyTheDrumTheKitLacks_AndNamesIt()
    {
        var score = KitWithout(42);
        var before = EditTestHelper.SavedContent(score);
        var command = RockBeat();

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("The kit has no closed hi-hat: 8 hits were left out.", result.Message, StringComparison.Ordinal);
        Assert.Equal(4, BarBeats(score).Sum(beat => beat.Notes.Count));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void PatternInsert_WithNoDrumOfThePattern_IsRefused_AndChangesNothing()
    {
        var score = KitWithout(36, 38, 42);
        var before = EditTestHelper.SavedContent(score);

        var result = RockBeat().Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("The kit has no ", result.Message, StringComparison.Ordinal);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Ostinato_OnGraceNotesOnly_TakesTheMainNotesOfTheBar_AndComesBack(int graces)
    {
        var screen = Open(Song("3.5.8{gr} 3.5.8{gr} 5.4.4 r r r |"));
        screen.Selection.Restore([.. Enumerable.Range(0, graces).Select(beat => Item(0, beat))], Beat(0, 0));

        var result = OstinatoTool.Run(screen, ToolValues.Defaults(OstinatoTool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Equal([55], BarBeats(screen.Score).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
    }

    [Theory]
    [InlineData("0", false, "Nothing changes: give the strength more than 0.")]
    [InlineData("0", true, "1 note: starts move 0% toward the 1/16 grid. Written notes off the grid move onto it.")]
    [InlineData("100", true, "1 note: starts move 100% toward the 1/16 grid. Written notes off the grid move onto it.")]
    [InlineData("100", false, "1 note: starts move 100% toward the 1/16 grid.")]
    public void QuantizePreview_SaysThatWrittenNotesMove(string strength, bool movesWritten, string expected)
    {
        var screen = Open(Song("3.6 r r r |"));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForAction(EditorAction.Quantize)!;
        var values = ToolValues.Defaults(tool.Fields).With("strength", strength).With("written", ToolField.ToggleText(movesWritten)).With("grid", "1/16")
            .With("ends", ToolField.ToggleText(false));

        Assert.Equal(expected, tool.Preview!(screen, values));
    }

    [Theory]
    [InlineData("1", "1 swing in a beat.")]
    [InlineData("4", "4 swings in a beat.")]
    public void VibratoPreview_AgreesWithTheSpeed(string speed, string expected)
    {
        var screen = Open(Song("3.6 r r r |"));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var sentence = RollCurveTools.PreviewVibrato(screen, ToolValues.Defaults(RollCurveTools.VibratoFields).With("speed", speed));

        Assert.Contains(expected, sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void SongCheck_OfOneLoneTripletNote_SaysOneBeatDoesNotFillIt()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.8{tu 3} 3.6.4 3.6.2 |"));

        Assert.Contains(SongCheck.Run(score), problem => problem.Detail.Contains("1 beat of a 3:2 tuplet does not fill it", StringComparison.Ordinal));
    }

    [Fact]
    public void VibratoPreview_OfAnEighthTone_SaysAn()
    {
        var screen = Open(Song("3.6 r r r |"));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var sentence = RollCurveTools.PreviewVibrato(screen, ToolValues.Defaults(RollCurveTools.VibratoFields).With("depth", "Eighth tone"));

        Assert.Equal("1 note gets an eighth-tone sine vibrato, 4 swings in a beat.", sentence);
    }

    [Theory]
    [InlineData("eighth tone", "an eighth tone")]
    [InlineData("quarter tone", "a quarter tone")]
    [InlineData("3", "a 3")]
    [InlineData("8", "an 8")]
    [InlineData("11:8", "an 11:8")]
    [InlineData("12", "a 12")]
    [InlineData("18", "an 18")]
    [InlineData("80", "an 80")]
    [InlineData("110", "a 110")]
    public void WithArticle_GoesByHowANumberIsRead(string word, string expected) => Assert.Equal(expected, Counts.WithArticle(word));
}

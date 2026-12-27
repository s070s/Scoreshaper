using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Chord name window: a typed name on each selected beat with notes (a capital first letter, "-" as N.C., slash chords, up to 24 characters), kept by a Guitar Pro save, one undo step, a name the chord tools cannot read kept as typed with a warning, and Next goes on to the next beat with notes.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordNameTests
{
    // Bar 1: four beats with a note, bar 2: a note, a rest, a note, a rest.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 1.6 2.6 3.6 4.6 | 5.6 r 6.6 r |";

    private static Score Song() => TestSongs.FromAlphaTex(Notes);

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static List<SelectedItem> Items(Score score, params (int Bar, int Beat)[] beats) =>
        [.. beats.Select(place => new SelectedItem(BeatPosition.Of(BeatOf(score, place.Bar, place.Beat)), null))];

    /// <summary>The chord name above each beat that has one, by bar and beat.</summary>
    private static string Names(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)).Select(beat => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}={beat.Chord!.Name}"));

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    [Fact]
    public void ANameOnABeat_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetChordNameCommand(Items(score, (0, 1)), "Am7"), Names);

        Assert.Equal("1.2=Am7", applied);
    }

    [Fact]
    public void ASlashChord_AFlatRoot_AndTheNoChordMark_AreKept_AndTheToolsReadTheChords()
    {
        foreach (string typed in new[] { "C/G", "Bb", "F#m7b5" })
        {
            var score = Song();
            var result = new SetChordNameCommand(Items(score, (0, 0)), typed).Apply(score);

            Assert.True(result.Success);
            Assert.Equal("", result.Message);
            Assert.Equal($"1.1={typed}", Names(TestSongs.RoundTrip(score)));
            Assert.NotNull(BarChords.Parse(typed));
        }

        var noChord = Song();
        Assert.True(new SetChordNameCommand(Items(noChord, (0, 2)), "-").Apply(noChord).Success);
        Assert.Equal("1.3=N.C.", Names(TestSongs.RoundTrip(noChord)));
    }

    [Theory]
    [InlineData("am7", "Am7")]
    [InlineData("  c/g ", "C/G")]
    [InlineData("-", "N.C.")]
    [InlineData("n.c.", "N.C.")]
    [InlineData("N.C.", "N.C.")]
    public void TheTypedName_GetsACapitalFirstLetter_AndTheDashIsNoChord(string typed, string stored)
    {
        Assert.Equal(stored, ChordName.Normalised(typed));
    }

    [Fact]
    public void ANameTheChordToolsCannotRead_IsKeptAsTyped_WithAWarning()
    {
        var score = Song();

        var result = new SetChordNameCommand(Items(score, (0, 0)), "Xyz9").Apply(score);

        Assert.True(result.Success);
        Assert.Equal("The chord tools do not read \"Xyz9\" as a chord, so they will ignore it, and Transpose leaves it as it is; it is kept as typed.", result.Message);
        Assert.Equal("1.1=Xyz9", Names(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ANameOf24Characters_IsKept_AndOneOf25_OrWithALineBreak_IsRefused()
    {
        var score = Song();
        string longest = new('A', ChordName.MostCharacters);

        Assert.True(new SetChordNameCommand(Items(score, (0, 0)), longest).Apply(score).Success);
        Assert.Equal($"1.1={longest}", Names(TestSongs.RoundTrip(score)));
        Assert.Equal("The chord name can have at most 24 characters; this one has 25.", new SetChordNameCommand(Items(score, (0, 1)), longest + "A").Apply(score).Message);
        Assert.False(new SetChordNameCommand(Items(score, (0, 1)), "A\nB").Apply(score).Success);
    }

    [Fact]
    public void TheSameName_GoesOnEachSelectedBeatWithNotes_AndBeatsWithoutNotesAreSkippedAndNamed()
    {
        var score = Song();
        BeatOf(score, 1, 1).IsEmpty = true;

        var result = new SetChordNameCommand(Items(score, (0, 0), (0, 1), (1, 1), (1, 2)), "G").Apply(score);

        Assert.True(result.Success);
        Assert.Equal("1.1=G;1.2=G;2.3=G", Names(score));
        Assert.Equal("1 beat is empty space and got no name.", result.Message);
        Assert.Equal("1.1=G;1.2=G;2.3=G", Names(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AWrittenRest_TakesChangesAndLosesAName_AndEmptySpaceIsRefused()
    {
        var score = Song();

        Assert.True(new SetChordNameCommand(Items(score, (1, 1)), "G").Apply(score).Success);
        Assert.Equal("2.2=G", Names(TestSongs.RoundTrip(score)));
        Assert.True(new SetChordNameCommand(Items(score, (1, 1)), "Am").Apply(score).Success);
        Assert.Equal("2.2=Am", Names(score));
        Assert.True(new SetChordNameCommand(Items(score, (1, 1)), "").Apply(score).Success);
        Assert.Equal("", Names(score));

        BeatOf(score, 1, 3).IsEmpty = true;
        var refused = new SetChordNameCommand(Items(score, (1, 3)), "G").Apply(score);

        Assert.Equal("A chord name goes on a note or a rest.", refused.Message);
    }

    [Fact]
    public void AnEmptyName_TakesTheNameOff_AndTheSameNameAgainIsRefused()
    {
        var score = Song();
        Assert.True(new SetChordNameCommand(Items(score, (0, 0)), "Am").Apply(score).Success);

        Assert.Equal("These beats have this chord name already.", new SetChordNameCommand(Items(score, (0, 0)), "Am").Apply(score).Message);
        var removing = new SetChordNameCommand(Items(score, (0, 0)), "");
        Assert.True(removing.Apply(score).Success);
        Assert.Equal("", Names(score));
        Assert.Equal("Delete chord name", removing.Description);
        removing.Undo(score);
        Assert.Equal("1.1=Am", Names(score));
    }

    [Fact]
    public void ABeatThatHasAChordDiagram_KeepsTheDiagram_WithTheNewName()
    {
        var score = Song();
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord("box", new Chord { Name = "Am", FirstFret = 0, Strings = [-1, 0, 2, 2, 1, 0], ShowDiagram = true });
        BeatOf(score, 0, 0).ChordId = "box";

        Assert.True(new SetChordNameCommand(Items(score, (0, 0)), "Am7").Apply(score).Success);

        var chord = BeatOf(score, 0, 0).Chord!;
        Assert.Equal(("Am7", true), (chord.Name, chord.ShowDiagram));
        Assert.Equal([-1d, 0, 2, 2, 1, 0], chord.Strings.ToArray());
        Assert.Equal("Am", staff.Chords!.Get("box")!.Name);
        var reopened = BeatOf(TestSongs.RoundTrip(score), 0, 0).Chord!;
        Assert.Equal("Am7", reopened.Name);
        Assert.Equal([-1d, 0, 2, 2, 1, 0], reopened.Strings.ToArray());
    }

    [Fact]
    public void TheWindow_OpensWithTheBeatsName_ListsTheNamesOfTheSong_AndShowsAPreview()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.True(tool.Run(screen, new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("name", "am7")).Success);
        Assert.Equal("Undo Add chord name Am7", screen.History.UndoText);

        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));

        Assert.Equal("Am7", values.Text("name"));
        Assert.Equal(["", "Am7"], tool.SongChoices!(screen)["used"]);
        Assert.Equal("Writes G (a chord the tools read) above 1 beat.", tool.Preview!(screen, values.With("name", "g")));
        Assert.Equal("Writes N.C. (no chord) above 1 beat.", tool.Preview!(screen, values.With("name", "-")));
        Assert.Equal("Writes Xyz (not a chord the tools read: they will ignore it, and Transpose leaves it as it is) above 1 beat.", tool.Preview!(screen, values.With("name", "Xyz")));
        Assert.Equal("Takes the chord name off 1 beat.", tool.Preview!(screen, values.With("name", "")));
    }

    [Fact]
    public void ANameChosenFromTheList_IsUsed_WhenNothingIsTyped()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        Assert.True(new SetChordNameCommand(Items(screen.Score, (0, 3)), "Dm").Apply(screen.Score).Success);
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("name", "").With("used", "Dm");

        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal("1.1=Dm;1.4=Dm", Names(screen.Score));
    }

    [Theory]
    [InlineData("Am7", "Dm", "1.1=Dm;1.4=Dm")]
    [InlineData("G", "G", "1.1=G;1.4=Dm")]
    public void ANameChosenFromTheList_ReplacesTheBeatsOwnName_ButNotATypedOne(string typed, string written, string names)
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        Assert.True(new SetChordNameCommand(Items(screen.Score, (0, 0)), "Am7").Apply(screen.Score).Success);
        Assert.True(new SetChordNameCommand(Items(screen.Score, (0, 3)), "Dm").Apply(screen.Score).Success);
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("name", typed).With("used", "Dm");

        Assert.StartsWith($"Writes {written} ", tool.Preview!(screen, values), StringComparison.Ordinal);
        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal(names, Names(screen.Score));
    }

    [Fact]
    public void Next_SavesTheName_AndOpensTheWindowAgainOnTheNextBeatWithNotes_UntilCancel()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        string folder = Path.Combine(Path.GetTempPath(), "chordname-" + Guid.NewGuid().ToString("N"));
        var typed = new Queue<string?>(["C", "F", "G", null]);
        var seen = new List<string>();
        var runner = new ToolRunner(new ToolSettingsStore(folder), request =>
        {
            seen.Add(request.Values.Text("name") + "|" + request.Values.Flag("next"));
            string? name = typed.Dequeue();
            return name is null ? null : request.Values.With("name", name).With("next", "true");
        });

        try
        {
            Assert.True(runner.Run(tool, screen).Success);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        Assert.Equal("1.1=C;1.2=F;1.3=G", Names(screen.Score));
        Assert.Equal(["|False", "|True", "|True", "|True"], seen);
        Assert.Equal(3, screen.History.UndoSteps);
    }

    [Fact]
    public void Next_SkipsBeatsWithoutNotes_AndStopsAtTheEndOfTheSong()
    {
        using var screen = Open();
        screen.Cursor.GoToBar(1);
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("next", "true");

        var again = ChordNameTool.GoOn(screen, values);

        Assert.Equal((1, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.NotNull(again);
        Assert.Null(ChordNameTool.GoOn(screen, values));
    }

    /// <summary>Runs the window with Then go to the next beat ticked: one name for each time it opens, then Cancel.</summary>
    private static EditResult RunGoingOn(EditorScreen screen, params string[] names)
    {
        using var folder = new TempFolder("chordname-next");
        var typed = new Queue<string>(names);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
            typed.Count == 0 ? null : request.Values.With("name", typed.Dequeue()).With("next", "true"));
        return runner.Run(EditorTools.Registry.ForAction(EditorAction.ChordName)!, screen);
    }

    [Fact]
    public void Next_PassesOverABeatLeftWithoutAName_WithNoUndoStepForIt()
    {
        using var screen = Open();

        var result = RunGoingOn(screen, "C", "", "", "F");

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=C;1.4=F", Names(screen.Score));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void Next_PassesOverABeatThatHasItsNameAlready()
    {
        using var screen = Open();
        Assert.True(new SetChordNameCommand(Items(screen.Score, (0, 1)), "Am").Apply(screen.Score).Success);

        var result = RunGoingOn(screen, "C", "am", "F");

        Assert.True(result.Success, result.Message);
        Assert.Equal("1.1=C;1.2=Am;1.3=F", Names(screen.Score));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void Next_ARefusalAfterAChange_IsASuccessThatNamesTheChangedBar()
    {
        using var screen = Open();

        var result = RunGoingOn(screen, "C", new string('x', ChordName.MostCharacters + 1));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0], result.ChangedBars);
        Assert.Equal("The chord name can have at most 24 characters; this one has 25.", result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void WithoutNext_NothingToChange_IsStillRefused()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        var empty = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));

        Assert.Equal("These beats have no chord name to delete.", tool.Run(screen, empty).Message);
        Assert.True(tool.Run(screen, empty.With("name", "C")).Success);
        Assert.Equal("These beats have this chord name already.", tool.Run(screen, empty.With("name", "C")).Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    /// <summary>The song as a run that transposed it leaves it: the chord under the id of "Am" has the name "Bm", on the first beat.</summary>
    private static Score Transposed()
    {
        var score = Song();
        score.Tracks[0].Staves[0].AddChord("ss:Am", new Chord { Name = "Bm", ShowDiagram = false });
        BeatOf(score, 0, 0).ChordId = "ss:Am";
        return score;
    }

    private static void AssertShowsTheAskedName(Score score, IEditCommand command, Beat beat, string expected)
    {
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, beat.Chord?.Name);
        Assert.Equal("Bm", BeatOf(score, 0, 0).Chord?.Name);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ATypedName_IsTheNameShown_WhenItsIdBelongsToAnotherName()
    {
        var score = Transposed();

        AssertShowsTheAskedName(score, new SetChordNameCommand(Items(score, (0, 2)), "Am"), BeatOf(score, 0, 2), "Am");
    }

    [Fact]
    public void TheChordBuilder_WritesTheAskedName_WhenItsIdBelongsToAnotherName()
    {
        var score = Transposed();
        var builder = new ChordBuilderCommand(Items(score, (0, 2)), new ChordSpec(9, ChordQualities.Find("Minor")!), "Am");

        Assert.True(builder.Apply(score).Success);

        Assert.Equal("Am", BeatOf(score, 0, 2).Chord?.Name);
        Assert.Equal("Bm", BeatOf(score, 0, 0).Chord?.Name);
        builder.Undo(score);
        Assert.False(score.Tracks[0].Staves[0].Chords!.Has("ss:Am:2"));
    }

    [Fact]
    public void NameFromNotes_WritesTheNameOfTheNotes_WhenItsIdBelongsToAnotherName()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 1.6 (0.5 2.4 2.3 1.2) r r |");
        score.Tracks[0].Staves[0].AddChord("ss:Am", new Chord { Name = "Bm", ShowDiagram = false });
        BeatOf(score, 0, 0).ChordId = "ss:Am";

        AssertShowsTheAskedName(score, new NameFromNotesCommand(Items(score, (0, 1))), BeatOf(score, 0, 1), "Am");
    }

    [Fact]
    public void Transpose_WritesTheMovedName_WhenItsIdBelongsToAnotherName()
    {
        var score = Transposed();
        score.Tracks[0].Staves[0].AddChord("ss:Gm", new Chord { Name = "Gm", ShowDiagram = false });
        BeatOf(score, 0, 2).ChordId = "ss:Gm";

        AssertShowsTheAskedName(score, new TransposeNotesCommand(Items(score, (0, 2)), 2), BeatOf(score, 0, 2), "Am");
    }

    [Fact]
    public async Task AfterARunThatTransposed_ATypedNameIsTheNameShown()
    {
        using var folder = new TempFolder("chordrun");
        var settings = BuiltInPresets.Create("Whole songs, one file per track");
        settings.Input.InputFolder = Path.Combine(folder.Path, "in");
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = 2;
        Directory.CreateDirectory(settings.Input.InputFolder);
        var source = Song();
        Assert.True(new SetChordNameCommand(Items(source, (0, 0)), "Am").Apply(source).Success);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "song.gp"), GuitarProWizard.Core.Export.GuitarProWriter.ToBytes(source));

        var run = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        string written = run.Files.Single().Parts.SelectMany(part => part.Outputs).First(path => path.EndsWith(".gp", StringComparison.Ordinal));
        var score = ScoreReader.LoadFile(written);
        Assert.Equal("Bm", BeatOf(score, 0, 0).Chord?.Name);
        Assert.True(new SetChordNameCommand(Items(score, (0, 2)), "Am").Apply(score).Success);
        Assert.Equal("Am", BeatOf(score, 0, 2).Chord?.Name);
    }

    [Fact]
    public void Transpose_AlsoMovesTheNamesAboveSelectedRests_AndUndoBringsThemBack()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 3.6 r r r | \\track \"D\" \\instrument percussion :4 r r r r |");
        SelectedItem ItemAt(int track, int beat) => new(new BeatPosition(track, 0, 0, 0, beat), null);
        foreach (var (item, name) in new[] { (ItemAt(0, 0), "C"), (ItemAt(0, 1), "F"), (ItemAt(0, 2), "A"), (ItemAt(1, 0), "E") })
        {
            Assert.True(new SetChordNameCommand([item], name).Apply(score).Success);
        }

        string NamesNow() => string.Join(" ", new[] { (0, 0), (0, 1), (0, 2), (1, 0) }.Select(place => score.Tracks[place.Item1].Staves[0].Bars[0].Voices[0].Beats[place.Item2].Chord!.Name));
        SelectedItem[] items = [ItemAt(0, 0), ItemAt(0, 1), ItemAt(1, 0)];
        var command = new TransposeNotesCommand(items, 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("D G A E", NamesNow());
        command.Undo(score);
        Assert.Equal("C F A E", NamesNow());
        Assert.True(new TransposeNotesCommand(items, 12).Apply(score).Success);
        Assert.Equal("C F A E", NamesNow());
        Assert.Equal("The selection has no notes.", new TransposeNotesCommand([ItemAt(0, 1)], 2).Apply(score).Message);
    }

    private static ChordBox Box() => new("Am", [-1, 0, 2, 2, 1, 0], 1, null);

    [Fact]
    public void AnEmptyName_OnBeatsWithBoxes_SaysInTheLineAndAfterOkThatTheBoxesGo_AndUndoBringsThemBack()
    {
        using var screen = Open();
        var score = screen.Score;
        Assert.True(screen.Apply(new SetChordBoxCommand(Items(score, (0, 0), (0, 1)), Box())).Success);
        Assert.True(screen.Apply(new SetChordNameCommand(Items(score, (0, 2)), "C")).Success);
        screen.Selection.SelectBars(score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordName)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("name", "");

        Assert.Equal("Takes the chord name off 3 beats, with 2 chord boxes.", tool.Preview!(screen, values));
        var result = tool.Run(screen, values);

        Assert.Equal("Took the chord name off 3 beats, with 2 chord boxes.", result.Message);
        Assert.Equal("", Names(score));
        screen.Undo();
        Assert.Equal("1.1=Am;1.2=Am;1.3=C", Names(score));
        Assert.True(BeatOf(score, 0, 0).Chord!.ShowDiagram);
    }

    [Fact]
    public void AnEmptyName_SaysOneBoxForOne_AndNothingAboutBoxesForANameAlone()
    {
        var score = Song();
        Assert.True(new SetChordBoxCommand(Items(score, (0, 0)), Box()).Apply(score).Success);
        Assert.True(new SetChordNameCommand(Items(score, (0, 1)), "C").Apply(score).Success);

        Assert.Equal("", new SetChordNameCommand(Items(score, (0, 1)), "").Apply(score).Message);
        Assert.Equal("Took the chord name off 1 beat, with 1 chord box.", new SetChordNameCommand(Items(score, (0, 0)), "").Apply(score).Message);
    }
}

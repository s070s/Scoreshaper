using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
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
        Assert.Equal("The chord tools do not read \"Xyz9\" as a chord, so they will ignore it; it is kept as typed.", result.Message);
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

        var result = new SetChordNameCommand(Items(score, (0, 0), (0, 1), (1, 1), (1, 2)), "G").Apply(score);

        Assert.True(result.Success);
        Assert.Equal("1.1=G;1.2=G;2.3=G", Names(score));
        Assert.Equal("1 beat has no notes and got no name.", result.Message);
        Assert.Equal("1.1=G;1.2=G;2.3=G", Names(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ABeatWithOnlyARest_IsRefused()
    {
        var score = Song();

        var result = new SetChordNameCommand(Items(score, (1, 1)), "G").Apply(score);

        Assert.Equal("A chord name goes on a beat with notes. Select a beat with notes.", result.Message);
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
        Assert.Equal("Writes G (a chord the tools read) above 1 beat with notes.", tool.Preview!(screen, values.With("name", "g")));
        Assert.Equal("Writes N.C. (no chord) above 1 beat with notes.", tool.Preview!(screen, values.With("name", "-")));
        Assert.Equal("Writes Xyz (not a chord the tools read: they will ignore it) above 1 beat with notes.", tool.Preview!(screen, values.With("name", "Xyz")));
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
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A saved pattern keeps the loudness and the marks of its beats and notes.</summary>
[Collection(PatternStoreCollection.Name)]
public class PatternMarksTests
{
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 38 42 38 42 | 36 42 38 42 | 36 42 38 42 |";
    private const string Guitar = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";

    private static EditorScreen Open(string song, int lastBar = 0)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, lastBar);
        return screen;
    }

    private static List<Beat> Beats(Score score, int bar) => [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats];

    private static PatternNotes Capture(Score score)
    {
        var items = Enumerable.Range(0, Beats(score, 0).Count).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();
        var notes = PatternCapture.FromSelection(score, items, out string problem);
        Assert.Equal("", problem);
        return notes!;
    }

    private static void Insert(Score score, LibraryPattern pattern, int bar)
    {
        var result = new EditHistory(score).Do(new InsertPatternCommand(pattern, [new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)], null));
        Assert.True(result.Success, result.Message);
    }

    /// <summary>Saves the pattern, reads the library file again and inserts what was read into bar 2.</summary>
    private static void SaveReloadAndInsert(Score score, PatternNotes notes)
    {
        using var folder = new TempFolder("patternmarks");
        var store = new PatternLibraryStore(folder.Path, false);
        Assert.Equal("", store.Save(new LibraryPattern("Marked", "", PatternKinds.Notes, new Dictionary<string, string>(), notes)));
        Insert(score, new PatternLibraryStore(folder.Path, false).Find(PatternKinds.Notes, "Marked")!, 1);
    }

    private static void SetLoudness(Beat beat, DynamicValue loudness)
    {
        beat.Dynamics = loudness;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = loudness;
        }
    }

    [Fact]
    public void ADrumBar_KeepsItsGhostNote_Accent_SoftAndLoudBeats_ThroughTheLibraryFile()
    {
        var score = Open(Drums).Score;
        var source = Beats(score, 0);
        source[0].Notes[0].IsGhost = true;
        source[1].Notes[0].Accentuated = AccentuationType.Normal;
        SetLoudness(source[2], DynamicValue.P);

        SaveReloadAndInsert(score, Capture(score));

        var written = Beats(score, 1);
        Assert.Equal([true, false, false, false], written.Select(beat => beat.Notes[0].IsGhost));
        Assert.Equal([AccentuationType.None, AccentuationType.Normal, AccentuationType.None, AccentuationType.None], written.Select(beat => beat.Notes[0].Accentuated));
        Assert.Equal([DynamicValue.F, DynamicValue.F, DynamicValue.P, DynamicValue.F], written.Select(beat => beat.Dynamics));
    }

    [Fact]
    public void AKickAndAHiHatOnOneBeat_KeepTheirOwnExactVelocity()
    {
        var score = Open("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 (36 42) 42 38 42 | 36 42 38 42 |").Score;
        var hits = Beats(score, 0)[0].Notes;
        NotePerformances.Set(hits.First(note => MusicReader.SoundingPitch(note) == 36), new NotePerformance(Velocity: 110));
        NotePerformances.Set(hits.First(note => MusicReader.SoundingPitch(note) == 42), new NotePerformance(Velocity: 60));

        SaveReloadAndInsert(score, Capture(score));

        var velocities = Beats(score, 1)[0].Notes.Select(note => (Sound: MusicReader.SoundingPitch(note), NotePerformances.Get(note)?.Velocity)).OrderBy(hit => hit.Sound).ToList();
        Assert.Equal([36, 42], velocities.Select(hit => hit.Sound));
        Assert.Equal([110, 60], velocities.Select(hit => hit.Velocity ?? 0));
    }

    [Fact]
    public void AGuitarBar_KeepsAMutedNote_PalmMute_LetRingAndStaccato()
    {
        var score = Open(Guitar).Score;
        var source = Beats(score, 0);
        source[0].Notes[0].IsDead = true;
        source[1].Notes[0].IsPalmMute = true;
        source[2].Notes[0].IsLetRing = true;
        source[3].Notes[0].IsStaccato = true;

        SaveReloadAndInsert(score, Capture(score));

        var written = Beats(score, 1).Select(beat => beat.Notes[0]).ToList();
        Assert.Equal([true, false, false, false], written.Select(note => note.IsDead));
        Assert.Equal([false, true, false, false], written.Select(note => note.IsPalmMute));
        Assert.Equal([false, false, true, false], written.Select(note => note.IsLetRing));
        Assert.Equal([false, false, false, true], written.Select(note => note.IsStaccato));
    }

    [Fact]
    public void ARimShot_IsInsertedAsTheRimShot_NotThePlainSnare()
    {
        var score = Open(Drums).Score;
        Assert.True(new EditHistory(score).Do(new RimShotCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], true)).Success);
        int rimShot = (int)Beats(score, 0)[0].Notes[0].PercussionArticulation;

        SaveReloadAndInsert(score, Capture(score));

        Assert.Equal(rimShot, (int)Beats(score, 1)[0].Notes[0].PercussionArticulation);
        Assert.NotEqual(rimShot, (int)Beats(score, 1)[2].Notes[0].PercussionArticulation);
    }

    [Fact]
    public void AHalfOpenHiHat_IsInsertedHalfOpen_NotOpen()
    {
        var score = Open(Drums).Score;
        Assert.True(new EditHistory(score).Do(new HiHatStateCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)])).Success);
        Assert.Equal(HiHatState.HalfOpen, HiHatStates.Of(Beats(score, 0)[1].Notes[0]));

        SaveReloadAndInsert(score, Capture(score));

        Assert.Equal(HiHatState.HalfOpen, HiHatStates.Of(Beats(score, 1)[1].Notes[0]));
        Assert.Equal(HiHatState.Closed, HiHatStates.Of(Beats(score, 1)[3].Notes[0]));
    }

    [Fact]
    public void SavingABarWithBendsAndASlide_NamesWhatWasLeftOut()
    {
        using var folder = new TempFolder("patternleftout");
        var old = PatternLibraryTool.Store;
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            var screen = Open("\\title \"T\" . \\track \"A\" :4 3.3{b (0 4)} 5.3{sl} 7.3 5.3{b (0 4)} |");
            var tool = EditorTools.Registry.ForId("pattern-library")!;
            var values = ToolValues.Defaults(tool.Fields).With("action", "Save the selection as the pattern").With("name", "Riff");

            var result = tool.Run(screen, values);

            Assert.Equal("Saved the pattern Riff. Left out: 2 bends, 1 slide.", result.Message);
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void APatternWithoutMarks_IsWrittenAsBefore()
    {
        using var folder = new TempFolder("patternplain");
        var score = Open(Guitar).Score;
        NotePerformances.Set(Beats(score, 0)[0].Notes[0], new NotePerformance(Velocity: 77));
        var store = new PatternLibraryStore(folder.Path, false);

        Assert.Equal("", store.Save(new LibraryPattern("Plain", "", PatternKinds.Notes, new Dictionary<string, string>(), Capture(score))));

        string file = File.ReadAllText(Path.Combine(folder.Path, "pattern-library.json"));
        // A note on a string adds only its string and open pitch (and its own velocity) behind the step of before.
        Assert.Contains("{\"start\":0,\"length\":960,\"pitches\":[40],\"velocity\":77,\"tuplet\":null,\"entries\":[{\"pitch\":40,\"velocity\":77,\"stringFromHighest\":6,\"openPitch\":40}]}", file);
        Assert.DoesNotContain("loudness", file);
        Assert.DoesNotContain("ghost", file);
    }

    [Fact]
    public void APatternFileOfAnEarlierVersion_LoadsAndInsertsAsBefore()
    {
        using var folder = new TempFolder("patternold");
        File.WriteAllText(Path.Combine(folder.Path, "pattern-library.json"),
            "{\"version\":1,\"patterns\":[{\"name\":\"Old\",\"folder\":\"\",\"kind\":\"notes\",\"settings\":{},\"notes\":{\"lengthTicks\":3840,\"isDrum\":false,\"root\":0,\"scale\":\"Major\"," +
            "\"steps\":[{\"start\":0,\"length\":960,\"pitches\":[45],\"velocity\":null,\"tuplet\":null}]}}]}");
        var score = Open(Guitar).Score;
        SetLoudness(Beats(score, 1)[0], DynamicValue.P);

        Insert(score, new PatternLibraryStore(folder.Path, false).Find(PatternKinds.Notes, "Old")!, 1);

        var beat = Beats(score, 1)[0];
        Assert.Equal(45, (int)beat.Notes[0].RealValue);
        Assert.Equal(DynamicValue.P, beat.Dynamics);
        Assert.False(beat.Notes[0].IsGhost);
    }

    [Fact]
    public void Ostinato_HandsAGhostNoteOnWhenItMovesAStepInTheScale()
    {
        var screen = Open(Guitar, 1);
        Beats(screen.Score, 0)[1].Notes[0].IsGhost = true;

        var result = OstinatoTool.Run(screen, ToolValues.Defaults(OstinatoTool.Fields).With("root", "C").With("chords", "C F"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true, false, false], Beats(screen.Score, 1).Select(beat => beat.Notes[0].IsGhost));
        Assert.NotEqual((int)Beats(screen.Score, 0)[1].Notes[0].RealValue, (int)Beats(screen.Score, 1)[1].Notes[0].RealValue);
    }

    [Fact]
    public void Polymeter_FromTheFirstBar_KeepsAGhostNoteAndTheExactVelocity()
    {
        var screen = Open(Drums, 1);
        var source = Beats(screen.Score, 0)[0].Notes[0];
        source.IsGhost = true;
        NotePerformances.Set(source, new NotePerformance(Velocity: 50));
        var values = ToolValues.Defaults(PolymeterTool.Fields).With("source", "First selected bar").With("grid", "1/4").With("cycle", "4");

        var result = PolymeterTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        var note = Beats(screen.Score, 1)[0].Notes[0];
        Assert.True(note.IsGhost);
        Assert.Equal(50, NotePerformances.Get(note)?.Velocity);
    }
}

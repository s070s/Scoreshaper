using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class PatternInsertTests
{
    private const string FourBars = "\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
    // Every drum sound the built-in grooves use, so the track's kit has them (a loaded song gets the whole standard kit).
    private const string DrumBars = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 | 49 45 47 50 | 36 42 38 42 |";

    /// <summary>A bar of C, E, G, then a rest (written in C major).</summary>
    public static LibraryPattern Arpeggio { get; } = Notes(false, 3840, [new PatternStep(0, 960, [60]), new PatternStep(960, 960, [64], 90), new PatternStep(1920, 960, [67, 72])]);

    private static LibraryPattern Notes(bool isDrum, int length, IReadOnlyList<PatternStep> steps) =>
        new("P", "", PatternKinds.Notes, new Dictionary<string, string>(), new PatternNotes(length, isDrum, 0, "Major", steps));

    private static ScaleChoice DMajor => new(ScaleTable.Find("Major")!, 2);

    private static List<Beat> Beats(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.ToList();

    private static (Score Score, List<SelectedItem> Items) Open(string song, int bar = 0, int beat = 0)
    {
        var score = TestSongs.FromAlphaTex(song);
        return (score, [new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null)]);
    }

    [Fact]
    public void Melodic_MovesDegreeByDegreeIntoTheKey_NoteByNote_AndRhythmStays()
    {
        var (score, items) = Open(FourBars);

        var result = new EditHistory(score).Do(new InsertPatternCommand(Arpeggio, items, DMajor));

        Assert.True(result.Success, result.Message);
        var beats = Beats(score, 0);
        Assert.Equal([960, 960, 960, 960], beats.Select(beat => (int)beat.DisplayDuration));
        Assert.Equal([[62], [66], [69, 74], []], beats.Select(beat => beat.Notes.Select(note => (int)note.RealValue).Order().ToList()));
        Assert.Equal(90, NotePerformances.Get(beats[1].Notes[0])!.Velocity);
        Assert.All(Beats(score, 1), beat => Assert.Equal(40, (int)beat.Notes[0].RealValue));
    }

    [Fact]
    public void Melodic_LeaveAsSaved_KeepsThePitches_AndTheTrackStringsPlayThem()
    {
        var (score, items) = Open(FourBars);

        Assert.True(new EditHistory(score).Do(new InsertPatternCommand(Arpeggio, items, null)).Success);

        Assert.Equal([60, 64, 67], Beats(score, 0).Take(3).Select(beat => (int)beat.Notes[0].RealValue));
    }

    [Fact]
    public void ALongPattern_RunsOnIntoTheNextBars_FromTheSelectedBeat_AndCutsAtBarLines()
    {
        var (score, items) = Open(FourBars, bar: 1, beat: 2);
        var pattern = Notes(false, 3840, [new PatternStep(0, 960, [60]), new PatternStep(960, 1920, [62]), new PatternStep(2880, 960, [64])]);

        var result = new EditHistory(score).Do(new InsertPatternCommand(pattern, items, null));

        Assert.True(result.Success, result.Message);
        Assert.Equal([60, 62], Beats(score, 1).Skip(2).Select(beat => (int)beat.Notes[0].RealValue));
        Assert.Equal([960, 960], Beats(score, 1).Skip(2).Select(beat => (int)beat.DisplayDuration));
        Assert.Equal("Shortened 1 note that did not fit a bar or a written length.", result.Message);
        var next = Beats(score, 2);
        Assert.Equal([0, 1, 1, 1], next.Select(beat => beat.Notes.Count));
        Assert.Equal([960, 960, 960, 960], next.Select(beat => (int)beat.DisplayDuration));
        Assert.Equal(64, (int)next[1].Notes[0].RealValue);
    }

    [Fact]
    public void ANoteThatHasNoPlaceOnTheStrings_IsNeverWritten_ItsTimeStaysARestAndTheMessageNamesTheBar()
    {
        var (score, items) = Open(FourBars);
        var pattern = Notes(false, 3840, [new PatternStep(0, 960, [60]), new PatternStep(960, 960, [20]), new PatternStep(1920, 960, [64])]);

        var result = new EditHistory(score).Do(new InsertPatternCommand(pattern, items, null));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Left 1 pattern note out that this track cannot play (bar 1).", result.Message);
        var beats = Beats(score, 0);
        Assert.Equal([1, 0, 1, 0], beats.Select(beat => beat.Notes.Count));
        Assert.Equal([60, 64], beats.Where(beat => beat.Notes.Count > 0).Select(beat => (int)beat.Notes[0].RealValue));
    }

    [Fact]
    public void Drums_InsertWithoutMoving_ThePatternSoundsTheSameDrumSounds()
    {
        var (score, items) = Open(DrumBars);
        var pattern = Notes(true, 3840, [new PatternStep(0, 480, [36]), new PatternStep(480, 480, [42]), new PatternStep(1920, 960, [38, 42])]);

        var result = new EditHistory(score).Do(new InsertPatternCommand(pattern, items, DMajor));

        Assert.True(result.Success, result.Message);
        var beats = Beats(score, 0);
        Assert.Equal([480, 480, 960, 960, 960], beats.Select(beat => (int)beat.DisplayDuration));
        Assert.Equal([[36], [42], [], [38, 42], []], beats.Select(beat => beat.Notes.Select(note => MusicReader.SoundingPitch(note)).Order().ToList()));
    }

    [Fact]
    public void Refused_WhenTheTrackIsTheWrongKind_OrThePatternHoldsSettings_AndNothingChanges()
    {
        var (score, items) = Open(FourBars);
        var before = EditTestHelper.SavedContent(score);
        var drums = Notes(true, 960, [new PatternStep(0, 960, [36])]);
        var settings = new LibraryPattern("S", "", PatternKinds.Strum, new Dictionary<string, string>());

        Assert.False(new InsertPatternCommand(drums, items, null).Apply(score).Success);
        Assert.False(new InsertPatternCommand(settings, items, null).Apply(score).Success);
        Assert.False(new InsertPatternCommand(Arpeggio, [], null).Apply(score).Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(score)));
    }

    [Fact]
    public void Undo_RestoresTheSongExactly_AndRedoWritesItAgain()
    {
        var (score, items) = Open(FourBars);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new InsertPatternCommand(Arpeggio, items, DMajor)).Success);
        var after = EditTestHelper.SavedContent(score);
        Assert.False(before.SequenceEqual(after));

        history.Undo();
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(score)));
        Assert.True(history.Redo().Success);
        Assert.True(after.SequenceEqual(EditTestHelper.SavedContent(score)));
    }

    [Fact]
    public void Capture_TakesStartsLengthsPitchesAndVelocities_RestsAreGaps_AndSavesInTheLibrary()
    {
        using var folder = new TempFolder("patterncapture");
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6.8 r.8 (2.5 2.4).4 3.6.2 |");
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(Velocity: 77));
        var items = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();

        var notes = PatternCapture.FromSelection(score, items, out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal(3840, notes.LengthTicks);
        Assert.Equal([(0, 480, 77), (960, 960, 0), (1920, 1920, 0)], notes.Steps.Select(step => (step.Start, step.Length, step.Velocity ?? 0)));
        Assert.Equal([[40], [47, 52], [43]], notes.Steps.Select(step => step.Pitches.ToList()));
        var store = new PatternLibraryStore(folder.Path);
        Assert.Equal("", store.Save(new LibraryPattern("Captured", "Mine", PatternKinds.Notes, new Dictionary<string, string>(), notes)));
        var back = new PatternLibraryStore(folder.Path).Find(PatternKinds.Notes, "captured")!.Notes!;
        Assert.Equal(notes.Steps.Select(step => (step.Start, step.Length)), back.Steps.Select(step => (step.Start, step.Length)));
    }

    [Fact]
    public void EveryBuiltInNotePattern_IsGood_InsertsWholeIntoItsBar_AndSoundsItsOwnNotesNoteByNote()
    {
        var notePatterns = BuiltInPatterns.All.Where(pattern => pattern.Kind == PatternKinds.Notes).ToList();
        Assert.True(notePatterns.Count(pattern => pattern.Notes!.IsDrum) >= 3);
        Assert.True(notePatterns.Count(pattern => !pattern.Notes!.IsDrum) >= 3);

        foreach (var pattern in notePatterns)
        {
            var notes = pattern.Notes!;
            var (score, items) = Open(notes.IsDrum ? DrumBars : FourBars);

            Assert.Equal("", pattern.Problem());
            Assert.Equal(3840, notes.LengthTicks);
            var result = new EditHistory(score).Do(new InsertPatternCommand(pattern, items, null));

            Assert.True(result.Success, $"{pattern.Name}: {result.Message}");
            Assert.Equal("", result.Message);
            var beats = Beats(score, 0);
            Assert.Equal(3840, beats.Sum(beat => (int)beat.DisplayDuration));
            var written = beats.Select((beat, index) => (Start: beats.Take(index).Sum(before => (int)before.DisplayDuration), Pitches: beat.Notes.Select(note => MusicReader.SoundingPitch(note)).Order().ToList()))
                .Where(entry => entry.Pitches.Count > 0).ToList();
            Assert.Equal(notes.Steps.Select(step => (step.Start, step.Pitches.Order().ToList())), written);
        }
    }

    [Fact]
    public void EveryBuiltInSettingsPattern_FitsTheFieldsOfItsTool()
    {
        var arpeggios = BuiltInPatterns.All.Where(pattern => pattern.Kind == PatternKinds.Arpeggio).ToList();
        var strums = BuiltInPatterns.All.Where(pattern => pattern.Kind == PatternKinds.Strum).ToList();
        Assert.True(arpeggios.Count >= 2 && strums.Count >= 2);

        foreach (var (pattern, fields) in arpeggios.Select(pattern => (pattern, ArpeggioTool.Fields)).Concat(strums.Select(pattern => (pattern, StrumTool.Fields))))
        {
            Assert.Equal("", pattern.Problem());
            Assert.All(pattern.Settings, setting => Assert.Equal("", fields.Single(field => field.Key == setting.Key).Problem(setting.Value)));
            Assert.All(pattern.Settings, setting => Assert.True(fields.Single(field => field.Key == setting.Key) is not { Kind: ToolFieldKind.Choice } choice || choice.Choices!.Contains(setting.Value), $"{pattern.Name}: {setting.Value}"));
        }
    }
}

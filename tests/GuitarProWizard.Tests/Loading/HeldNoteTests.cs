using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The held part of a harmonic or of a muted note of a Guitar Pro 3 to 5 song has the sign and the x of the first part.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HeldNoteTests : IDisposable
{
    private const byte Tied = 2;
    private const byte Muted = 3;
    private const sbyte Half = -1;
    private const sbyte Whole = -2;
    private const int AString = 2;
    private const int HarmonicPitch = 69;
    private const int LowPitch = 40;

    private static readonly byte[] Natural = [1];
    private static readonly byte[] TappedAtSeventeen = [3, 17];

    private readonly TempFolder temp = new("heldnote");

    public void Dispose() => temp.Dispose();

    private static TestBeat Rest() => new() { Duration = Half };

    private static TestBeat Held(params TestNote[] notes) => new() { Duration = Half, Notes = notes };

    private static TestNote HarmonicStart(byte[] harmonic) => new(AString, 5) { Harmonic = harmonic };

    private static TestNote HeldPart(byte fret = 5) => new(AString, fret) { Kind = Tied };

    /// <summary>Bar 1: a low note, then a natural harmonic on fret 5 of the A string; bar 2: its held part, then a rest.</summary>
    private static byte[] HarmonicSong(TestNote? held = null) => new OldSongBuilder().Build(
        [[Held(new TestNote(1, 0)), Held(HarmonicStart(Natural))]],
        [[Held(held ?? HeldPart()), Rest()]]);

    private static Score Loaded(TestNote? held = null) => ScoreReader.Load(HarmonicSong(held));

    private static Beat BeatAt(Score score, int bar, int beat, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static Note NoteAt(Score score, int bar, int beat) => BeatAt(score, bar, beat).Notes[0];

    private static BeatPosition At(int bar, int beat) => new(0, 0, bar, 0, beat);

    private static SelectedItem Item(int bar, int beat) => new(At(bar, beat), null);

    private static List<(long Time, long Length, int Pitch)> PlayedNotes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (note.Time, note.Length, (int)note.NoteNumber))];

    private static List<int> StruckPitches(Score score) => [.. PlayedNotes(score).Select(note => note.Pitch).Distinct().Order()];

    private static EditorScreen Screen(Score score)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    [Fact]
    public void AHeldHarmonic_HasTheSignAfterLoading_AndSoundsAsBefore_AlsoAfterASave()
    {
        var score = Loaded();

        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            var held = NoteAt(song, 1, 0);
            Assert.True(held.IsTieDestination);
            Assert.Equal((HarmonicType.Natural, HarmonicPitch), (held.HarmonicType, (int)held.RealValue));
        }

        // One low note and one long harmonic, as the file has them: nothing is struck again.
        var played = PlayedNotes(score);
        Assert.Equal([LowPitch, HarmonicPitch], played.Select(note => note.Pitch));
        Assert.Equal(2 * played[1].Time, played[1].Length);
    }

    [Fact]
    public void AHeldPartWithAnotherFretInTheFile_FollowsTheFirstNote()
    {
        var held = NoteAt(Loaded(HeldPart(7)), 1, 0);

        Assert.Equal((5, HarmonicPitch), ((int)held.Fret, (int)held.RealValue));
    }

    [Fact]
    public void AHeldPartWithAHarmonicOfItsOwn_KeepsIt()
    {
        var held = NoteAt(Loaded(HeldPart() with { Harmonic = TappedAtSeventeen }), 1, 0);

        Assert.Equal(HarmonicType.Tap, held.HarmonicType);
    }

    [Fact]
    public void AHeldMutedHit_StaysMuted()
    {
        byte[] bytes = new OldSongBuilder().Build(
            [[Rest(), Held(new TestNote(AString, 5) { Kind = Muted })]],
            [[Held(HeldPart()), Rest()]]);

        var score = ScoreReader.Load(bytes);

        Assert.True(NoteAt(score, 1, 0).IsDead);
    }

    [Fact]
    public void ATiedNoteWithoutHarmonicOrMute_IsLeftAsItIs()
    {
        byte[] bytes = new OldSongBuilder().Build([[Rest(), Held(new TestNote(AString, 5))]], [[Held(HeldPart()), Rest()]]);

        var held = NoteAt(ScoreReader.Load(bytes), 1, 0);

        Assert.Equal((HarmonicType.None, 0.0, false), (held.HarmonicType, held.HarmonicValue, held.IsDead));
    }

    [Fact]
    public void ADrumHit_NeverGetsTheSignOrTheX()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 36 r r |");
        var first = NoteAt(score, 0, 0);
        var second = NoteAt(score, 0, 1);
        first.HarmonicType = HarmonicType.Natural;
        first.IsDead = true;

        Assert.False(HeldNoteFixer.HandOn(first, second));
        Assert.Equal((HarmonicType.None, false), (second.HarmonicType, second.IsDead));
    }

    [Theory]
    [InlineData("untie")]
    [InlineData("shorter first part")]
    [InlineData("delete first part")]
    [InlineData("retrograde")]
    public void WhenTheTieGoes_TheHeldNoteIsStillTheHarmonic_AndUndoGivesTheSameBytes(string change)
    {
        var score = Loaded();
        IEditCommand command = change switch
        {
            "untie" => new UntieCommand([At(1, 0)]),
            "shorter first part" => new SetLengthCommand([At(0, 1)], Duration.Quarter),
            "delete first part" => DeleteBeatsCommand.LeaveRests([At(0, 1)]),
            _ => new RetrogradeCommand([Item(0, 1), Item(1, 0)]),
        };
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([LowPitch, HarmonicPitch], StruckPitches(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Retrograde_OfAHarmonicHeldOverThreeParts_StrikesTheHarmonic()
    {
        byte[] bytes = new OldSongBuilder().Build(
            [[Rest(), Held(HarmonicStart(Natural))]],
            [[Held(HeldPart()), Held(HeldPart())]]);
        var score = ScoreReader.Load(bytes);

        var result = new RetrogradeCommand([Item(0, 1), Item(1, 0), Item(1, 1)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([HarmonicPitch], StruckPitches(score));
    }

    [Fact]
    public void AHarmonicOverThreeBars_IsStillTheHarmonic_WhenTheMiddleBarGoes_AndUndoLinksThePartsAgain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 5.5{nh} | -.5 | -.5 |");
        Assert.All([NoteAt(score, 1, 0), NoteAt(score, 2, 0)], note => Assert.Equal(HarmonicType.Natural, note.HarmonicType));
        var command = new DeleteBarsCommand(1, 1);
        var before = EditTestHelper.SavedContent(score);
        string linksBefore = EditTestHelper.TieLinks(score);

        var result = command.Apply(score);

        // Deleting bars takes off the ties at their edges, so the last part is struck now.
        Assert.True(result.Success, result.Message);
        Assert.Equal((false, HarmonicPitch), (NoteAt(score, 1, 0).IsTieDestination, (int)NoteAt(score, 1, 0).RealValue));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(linksBefore, EditTestHelper.TieLinks(score));
    }

    [Fact]
    public void AHarmonicHeldOverARepeatedBar_HasTheSign()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ro :1 5.5{nh} | \\rc 2 :1 -.5 |");

        Assert.Equal((HarmonicType.Natural, HarmonicPitch), (NoteAt(score, 1, 0).HarmonicType, (int)NoteAt(score, 1, 0).RealValue));
    }

    [Theory]
    [InlineData("5.5{nh} 7.5{ph}", HarmonicType.Natural, false)]
    [InlineData("5.5 7.5{x}", HarmonicType.None, false)]
    [InlineData("5.5{x} 7.5", HarmonicType.None, true)]
    [InlineData("5.5{nh} r", HarmonicType.Natural, false)]
    public void Tie_WritesTheHarmonicAndTheXOfTheNoteBefore_AndUndoGivesTheSameBytes(string beats, HarmonicType type, bool isDead)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :2 {beats} |");
        var command = new TieCommand([At(0, 1)]);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((type, isDead), (NoteAt(score, 0, 1).HarmonicType, NoteAt(score, 0, 1).IsDead));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Tie_HandsTheHarmonicToTheFurtherParts_AndUndoTakesItOffAgain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 5.5{nh} | 7.5 | -.5 |");
        var command = new TieCommand([At(1, 0)]);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(HarmonicType.Natural, NoteAt(score, 2, 0).HarmonicType);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("5.5{nh}", 0)]
    [InlineData("5.5{nh}", 1)]
    public void ClearTechniques_OnEitherPart_LeavesNoSignOnAnyPart_AndUndoGivesTheSameBytes(string first, int selectedBar)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :1 {first} | -.5 |");
        var command = new ClearTechniquesCommand([Item(selectedBar, 0)]);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All([NoteAt(score, 0, 0), NoteAt(score, 1, 0)], note => Assert.Equal((HarmonicType.None, false), (note.HarmonicType, note.IsDead)));
        Assert.True(NoteAt(score, 1, 0).IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ClearTechniques_OnEitherPartOfAHeldDeadNote_KeepsTheX(int selectedBar)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 5.5{x} | -.5 |");
        var command = new ClearTechniquesCommand([Item(selectedBar, 0)]);

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.True(NoteAt(score, 0, 0).IsDead);
    }

    [Theory]
    [InlineData("5.5", 0, true)]
    [InlineData("5.5", 1, true)]
    [InlineData("5.5{x}", 0, false)]
    [InlineData("5.5{x}", 1, false)]
    public void DeadNote_OnEitherPart_ChangesTheWholeHeldNote_AndUndoGivesTheSameBytes(string first, int selectedBar, bool isOn)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :1 {first} | -.5 |");
        var command = new DeadNoteCommand([Item(selectedBar, 0)], isOn);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All([NoteAt(score, 0, 0), NoteAt(score, 1, 0)], note => Assert.Equal(isOn, note.IsDead));
        Assert.True(NoteAt(score, 1, 0).IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DetailsAndSelectByCriteria_NameBothPartsAsTheToneThatSounds()
    {
        var screen = Screen(Loaded());
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));

        foreach (var beat in new[] { BeatAt(screen.Score, 0, 1), BeatAt(screen.Score, 1, 0) })
        {
            screen.Cursor.MoveTo(beat, StaffKind.Tab, (int)beat.Notes[0].String, null);
            Assert.Equal(("A", "4"), (panel.Value(PanelField.Pitch), panel.Value(PanelField.Octave)));
        }

        var criteria = new SelectByCriteria { PitchClass = 9, Octave = 4 };
        var found = SelectBy.Find(screen.Score, screen.Selection, screen.ActiveTrack, criteria, PitchSelectScope.ActiveTrack);
        Assert.Equal([At(0, 1), At(1, 0)], found.Select(item => item.Position));
    }

    [Fact]
    public void Harmonize_OnBothParts_TiesTheHarmony()
    {
        var screen = Screen(Loaded());
        var major = new ScaleChoice(ScaleTable.Find("Major")!, 0);

        var result = screen.Apply(new HarmonizeCommand([Item(0, 1), Item(1, 0)], major, HarmonyKind.Triad, true, OutsideDirection.Up, false));

        Assert.True(result.Success, result.Message);
        var held = BeatAt(screen.Score, 1, 0).Notes;
        Assert.True(held.Count > 1);
        Assert.All(held, note => Assert.True(note.IsTieDestination));
    }

    [Fact]
    public void SplitChordByPitch_KeepsBothPartsOfAHarmonicTogether()
    {
        var score = Loaded(HeldPart() with { Harmonic = TappedAtSeventeen });
        var command = new SplitChordByPitchCommand(0, 65);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Empty(BeatAt(score, 1, 0).Notes);
        Assert.True(BeatAt(score, 1, 0, track: 1).Notes.Single().IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("F4", "")]
    [InlineData("", "C2-E4, F4-C7")]
    public void SplitByPitch_InARun_KeepsBothPartsOfAHarmonicTogether(string splitNote, string ranges)
    {
        // The held part turns into another harmonic, which sounds below the split.
        var score = Loaded(HeldPart() with { Harmonic = TappedAtSeventeen });
        var operation = new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "All", SplitNote = splitNote, PitchRanges = ranges };

        TrackOperationRunner.Apply(score, [operation], OperationTiming.BeforeSplit);

        Assert.Empty(BeatAt(score, 1, 0).Notes);
        Assert.True(BeatAt(score, 1, 0, track: 1).Notes.Single().IsTieDestination);
    }

    [Fact]
    public async Task APartOfARunThatBeginsWithTheHeldBar_StrikesTheHarmonic()
    {
        var bars = Enumerable.Range(1, 7).Select(fret => new[] { new[] { new TestBeat { Duration = Whole, Notes = [new TestNote(1, (byte)fret)] } } }).ToList();
        bars.Add([[Rest(), Held(HarmonicStart(Natural))]]);
        bars.Add([[Held(HeldPart()), Rest()]]);
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.Format = OutputFormat.GuitarProAndMidi;
        settings.Split.BarsPerPart = 8;
        settings.Split.MinimumBarsPerPart = 1;
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "band.gp5"), new OldSongBuilder().Build([.. bars]));

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var midiFiles = result.Files.Single().Parts.SelectMany(part => part.Outputs).Where(path => path.EndsWith(".mid", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, midiFiles.Count);
        var second = MidiFile.Read(midiFiles[1]).GetNotes();
        Assert.Equal([HarmonicPitch], second.Select(note => (int)note.NoteNumber));
    }
}

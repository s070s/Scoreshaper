using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-FERMATA: a short, medium or long fermata on a note or a rest is kept by a Guitar Pro save and undone by undo, shows on every voice at that moment, and playing
/// holds the time by the chosen length (the MIDI the player uses).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3FermataTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\tempo 120 \\track \"G\" :4 5.6 6.6 7.6 r | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private const double SecondsPerQuarter = 0.5;

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static string Fermatas(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Fermata?.Type.ToString() ?? "-"));

    /// <summary>The second at which the given beat of the song sounds (the beats in time order, bar 1 then bar 2), read from the MIDI the player gets.</summary>
    private static double SecondOf(Score score, int beat)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var tempoMap = midi.GetTempoMap();
        var starts = midi.GetNotes().Select(note => Math.Round(note.TimeAs<MetricTimeSpan>(tempoMap).TotalSeconds, 4)).Distinct().Order().ToList();
        return starts[beat];
    }

    // The fermata stands on the whole note of bar 3; the bass plays quarters there and the third track rests.
    private const string Band = "\\title \"B\" . \\tempo 120 \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6.1 | :4 5.6 6.6 7.6 8.6 "
        + "\\track \"B\" :4 3.4 3.4 3.4 3.4 | 3.4 3.4 3.4 3.4 | 3.4 3.4 3.4 3.4 | 3.4 3.4 3.4 3.4 "
        + "\\track \"R\" :4 3.5 3.5 3.5 3.5 | 3.5 3.5 3.5 3.5 | r.1 | :4 3.5 3.5 3.5 3.5 |";

    private static Score BandWithFermata()
    {
        var score = TestSongs.FromAlphaTex(Band);
        Assert.True(new FermataCommand([Item(2, 0, 0)], FermataType.Medium).Apply(score).Success);
        return score;
    }

    private static string Tempos(byte[] midiBytes)
    {
        var changes = MidiFile.Read(new MemoryStream(midiBytes)).GetTempoMap().GetTempoChanges();
        return string.Join(",", changes.Select(change => $"{change.Time}:{change.Value.MicrosecondsPerQuarterNote}"));
    }

    private static SongPart PartOfTrack(Score score, int track)
    {
        Assert.Equal("", SongParts.Add(score, $"Part {track}", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[track], true));
        foreach (var other in score.Tracks.Where(other => other.Index != track))
        {
            Assert.Equal("", SongParts.SetTrack(part!, other, false));
        }

        return part!;
    }

    [Fact]
    public void ExportedParts_HoldAFermataAsLongAsTheWholeSong()
    {
        var score = BandWithFermata();
        using var folder = new TempFolder("fermata-parts");
        SongPart?[] parts = [PartOfTrack(score, 0), PartOfTrack(score, 1), PartOfTrack(score, 2)];
        var request = new ExportRequest(ExportFormat.Midi, folder.Path, "Band", parts);

        var result = EditorExport.Run(score, [], request, new SheetSettings(), new SongSaver(isDemo: false));

        Assert.Equal("", result.Problem);
        string whole = Tempos(MidiWriter.ToBytes(score));
        Assert.Contains(",", whole);
        Assert.Equal([whole, whole, whole], result.Files.Select(file => Tempos(File.ReadAllBytes(file))).ToArray());
    }

    [Fact]
    public void ANewPartThatBeginsBeforeTheFermata_HoldsItAsLongAsTheWholeSong()
    {
        var score = BandWithFermata();
        SelectedItem[] items = [.. Enumerable.Range(0, 4).Select(beat => Item(0, 0, beat)), .. Enumerable.Range(0, 4).Select(beat => Item(1, 0, beat)), Item(2, 0, 0)];

        var part = NewPart.Build(score, items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal(Tempos(MidiWriter.ToBytes(score)), Tempos(MidiWriter.ToBytes(part!)));
    }

    [Fact]
    public void PartsOfOneRun_HoldAFermataAsLongAsTheWholeSong()
    {
        var score = BandWithFermata();
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(score)));
        int[] bars = [0, 1, 2, 3];

        var parts = Enumerable.Range(0, 3).Select(track => ScoreBuilder.Build(pool, bars, [track], new KeepSettings()).Score).ToList();

        string whole = Tempos(MidiWriter.ToBytes(score));
        Assert.All(parts, part => Assert.Equal(whole, Tempos(MidiWriter.ToBytes(part))));
    }

    [Theory]
    [InlineData(FermataType.Short, 0.5)]
    [InlineData(FermataType.Medium, 1.0)]
    [InlineData(FermataType.Long, 2.0)]
    public void AFermataOnANote_IsKeptByASave_AndUndone(FermataType type, double length)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new FermataCommand([Item(0, 0, 1)], type);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"-,{type},-,-,-,-,-,-", Fermatas(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal($"-,{type},-,-,-,-,-,-", Fermatas(reopened));
        Assert.Equal(length, BeatOf(reopened, 0, 0, 1).Fermata!.Length);
        command.Undo(score);
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AFermataOnARest_IsKeptByASave()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Long).Apply(score).Success);

        Assert.Empty(BeatOf(score, 0, 0, 3).Notes);
        Assert.Equal("-,-,-,Long,-,-,-,-", Fermatas(score));
        Assert.Equal("-,-,-,Long,-,-,-,-", Fermatas(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AFermata_ShowsOnTheOtherVoiceAtTheSameTime_AndNotOnItsOtherBeats()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new FermataCommand([Item(0, 0, 2)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(FermataType.Medium, BeatOf(score, 0, 1, 2).Fermata!.Type);
        Assert.Null(BeatOf(score, 0, 1, 1).Fermata);
        Assert.Null(BeatOf(score, 0, 1, 3).Fermata);
    }

    [Fact]
    public void NoneTakesTheFermataOff_ASecondOfTheSameKindIsRefused_AndAnotherKindReplacesIt()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new FermataCommand([Item(0, 0, 1)], FermataType.Short).Apply(score).Success);

        var again = new FermataCommand([Item(0, 0, 1)], FermataType.Short).Apply(score);
        Assert.False(again.Success);
        Assert.Equal("The selected beats have this fermata already.", again.Message);

        Assert.True(new FermataCommand([Item(0, 0, 1)], FermataType.Long).Apply(score).Success);
        Assert.Equal("-,Long,-,-,-,-,-,-", Fermatas(TestSongs.RoundTrip(score)));

        Assert.True(new FermataCommand([Item(0, 0, 1)], null).Apply(score).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(score));
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(TestSongs.RoundTrip(score)));
        var none = new FermataCommand([Item(0, 0, 1)], null).Apply(score);
        Assert.Equal("The selected beats have no fermata.", none.Message);
    }

    [Fact]
    public void Playing_HoldsTheTimeByTheChosenLength_AndTheNotesAfterItMoveLater()
    {
        foreach (var (type, length) in new[] { (FermataType.Short, 0.5), (FermataType.Medium, 1.0), (FermataType.Long, 2.0) })
        {
            var score = TestSongs.FromAlphaTex(TwoVoices);
            double plain = SecondOf(score, 3);
            Assert.True(new FermataCommand([Item(0, 0, 1)], type).Apply(score).Success);

            double held = SecondOf(score, 3);

            Assert.Equal(length * SecondsPerQuarter, held - plain, 3);
            Assert.Equal(SecondOf(TestSongs.FromAlphaTex(TwoVoices), 1), SecondOf(score, 1), 3);
        }
    }

    [Fact]
    public void Playing_AFermataStaysHeld_WhenTheTempoChangesInsideItsNote()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 60 . :1 5.6 | :4 6.6 7.6 8.6 9.6 |");
        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 58, RatioPosition = 0.25f });
        // A quarter at 60 and three quarters at 58.
        const double Plain = 1 + (3 * 60.0 / 58);
        Assert.Equal(Plain, SecondOf(score, 1), 3);

        Assert.True(new FermataCommand([Item(0, 0, 0)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(2 * Plain, SecondOf(score, 1), 3);
        Assert.Equal(60.0 / 58, SecondOf(score, 2) - SecondOf(score, 1), 2);
    }

    [Fact]
    public void Playing_HoldsTheTimeOfAFermataOnARestToo()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        double plain = SecondOf(score, 4);

        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(SecondsPerQuarter, SecondOf(score, 4) - plain, 3);
    }

    /// <summary>The second at which the last note of the song has ended.</summary>
    private static double EndOfMusic(Score score)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var tempoMap = midi.GetTempoMap();
        return midi.GetNotes().Max(note => note.EndTimeAs<MetricTimeSpan>(tempoMap).TotalSeconds);
    }

    private const string FourQuarters = "\\title \"T\" . \\tempo 120 \\track \"G\" :4 5.6 6.6 7.6 8.6 | ";

    [Theory]
    [InlineData("\\track \"B\" r.1 |")]
    [InlineData("\\track \"B\" :1 5.6 |")]
    public void Playing_AFermataHoldsItsOwnNote_NotTheWholeBarOfAnotherTrack(string secondTrack)
    {
        var score = TestSongs.FromAlphaTex(FourQuarters + secondTrack);
        double plain = SecondOf(score, 1);
        Assert.True(new FermataCommand([Item(0, 0, 0)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(SecondsPerQuarter, SecondOf(score, 1) - plain, 3);
        Assert.Equal(SecondsPerQuarter, SecondOf(score, 2) - SecondOf(score, 1), 3);
    }

    [Fact]
    public void Playing_AFermataOnAnEighthOfAReopenedSong_HoldsOneEighth()
    {
        // The second voice is used in bar 2 only: in bar 1 it is one empty quarter.
        var score = TestSongs.RoundTrip(TestSongs.FromAlphaTex(
            "\\title \"T\" . \\tempo 120 \\track \"G\" :8 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 | :1 5.6 | \\voice | :1 7.5 |"));
        Assert.True(BeatOf(score, 0, 1, 0).IsEmpty);
        // The third note, a quarter into the bar: it moves by all that is held.
        double plain = SecondOf(score, 2);
        Assert.True(new FermataCommand([Item(0, 0, 0)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(SecondsPerQuarter / 2, SecondOf(score, 2) - plain, 3);
    }

    [Fact]
    public void Playing_AFermataOnAQuarterWithAGraceNoteOnTheBeat_HoldsTheWholeQuarter()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tempo 120 :4 3.6{gr ob} 5.6 6.6 7.6 8.6 |");
        // The grace note, the main note, then the second quarter.
        double plain = SecondOf(score, 2);
        Assert.True(new FermataCommand([Item(0, 0, 1)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(SecondsPerQuarter, SecondOf(score, 2) - plain, 3);
    }

    // The drum is done after an eighth, the guitar holds the chord: the chord is what the fermata holds.
    [Fact]
    public void Playing_AFermataOnALastChordBesideAShortDrumHit_HoldsTheWholeChord()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tempo 120 \\track \"G\" :1 (5.6 7.5) | "
            + "\\track \"D\" \\instrument percussion :8 36 r :4 r :2 r |");
        double plain = EndOfMusic(score);
        Assert.True(new FermataCommand([Item(0, 0, 0)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(plain * 2, EndOfMusic(score), 1);
    }

    [Fact]
    public void Playing_AFermataOnARestOfAllTracks_HoldsTheRest()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\tempo 120 \\track \"G\" :4 5.6 r 7.6 8.6 | \\track \"B\" :4 5.6 r 7.6 8.6 |");
        double plain = SecondOf(score, 1);
        Assert.True(new FermataCommand([Item(0, 0, 1)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(SecondsPerQuarter, SecondOf(score, 1) - plain, 3);
    }

    // A bar with no music and no rests: its one beat is empty, as in a song another program made.
    [Fact]
    public void Playing_AFermataOnAnEmptyBar_HoldsTheBar()
    {
        var score = TestSongs.FromAlphaTex(FourQuarters + "r.1 | :4 5.6 6.6 7.6 8.6 |");
        BeatOf(score, 1, 0, 0).IsEmpty = true;
        BarRules.Finish([score.Tracks[0].Staves[0].Bars[1]]);
        // The first note of the bar behind the empty one.
        double plain = SecondOf(score, 4);
        var result = new FermataCommand([Item(1, 0, 0)], FermataType.Medium).Apply(score);
        Assert.True(result.Success, result.Message);

        Assert.Equal(4 * SecondsPerQuarter, SecondOf(score, 4) - plain, 3);
    }

    [Fact]
    public void TheLine_OffersShortMediumLongAndNone_RunsOnTheSelection_AndIsOnTheMarksMenu()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        var tool = EditorTools.Registry.ForId("fermata")!;

        Assert.Equal(["Short", "Medium", "Long", "None"], tool.Fields.Single().Choices);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "Long")).Success);
        Assert.Equal("Long,Long,-,-,-,-,-,-", Fermatas(screen.Score));
        Assert.Equal("Undo Add fermata", screen.History.UndoText);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "None")).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(screen.Score));
        Assert.Contains("fermata", TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds);
    }

    [Fact]
    public void AFermata_IsKeptByTheSaveCheck_AndShowsInTheHoverTip()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new FermataCommand([Item(0, 0, 1), Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);
        var written = Stage2Marks.Read(score);

        Assert.Equal("", written.LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score))));
        Assert.Equal("Fermata: Medium", Stage3Marks.TipFor(BeatOf(score, 0, 0, 3)));
    }

    private const string AfterSeptuplet =
        "\\title \"T\" . :4 3.6.16{tu 7} 3.6.16{tu 7} 3.6.16{tu 7} 3.6.16{tu 7} 3.6.16{tu 7} 3.6.16{tu 7} 3.6.16{tu 7} 5.6.2 r.4 |";

    [Fact]
    public void AFermataWhereTheFileCannotKeepIt_IsRefusedWithASentence()
    {
        var score = TestSongs.FromAlphaTex(AfterSeptuplet);
        var before = EditTestHelper.SavedContent(score);

        var result = new FermataCommand([Item(0, 0, 7)], FermataType.Medium).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 1: a Guitar Pro file cannot keep a fermata at this place.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AFermataOnSeveralBeats_SkipsAndNamesThePlaceTheFileCannotKeep()
    {
        var score = TestSongs.FromAlphaTex(AfterSeptuplet);

        var result = new FermataCommand([Item(0, 0, 0), Item(0, 0, 7)], FermataType.Medium).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Bar 1: a Guitar Pro file cannot keep a fermata at this place.", result.Message);
        Assert.NotNull(BeatOf(score, 0, 0, 0).Fermata);
        Assert.Null(BeatOf(score, 0, 0, 7).Fermata);
    }

    [Fact]
    public void AFermataOnATripletPlace_IsKeptByASave()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6.8{tu 3} 4.6.8{tu 3} 5.6.8{tu 3} r.4 r r |");

        var result = new FermataCommand([Item(0, 0, 1)], FermataType.Medium).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.NotNull(BeatOf(TestSongs.RoundTrip(score), 0, 0, 1).Fermata);
    }

    [Fact]
    public void None_TakesAFermataOffAPlaceTheFileCannotKeep()
    {
        var score = TestSongs.FromAlphaTex(AfterSeptuplet);
        var beat = BeatOf(score, 0, 0, 7);
        var fermata = new Fermata { Type = FermataType.Medium, Length = 1 };
        score.MasterBars[0].AddFermata(beat.PlaybackStart, fermata);
        beat.Fermata = fermata;

        var result = new FermataCommand([Item(0, 0, 7)], null).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Null(beat.Fermata);
        Assert.False(score.MasterBars[0].Fermata!.Has(959));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AFermataOnANoteWithGraceNotes_GoesToTheWrittenPlaceOfTheBeat(int graces)
    {
        string opening = string.Concat(Enumerable.Repeat("3.6{gr ob} ", graces));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :4 {opening}5.6 6.6 7.6 8.6 | \\track \"B\" :4 5.6 6.6 7.6 8.6 |");
        var before = EditTestHelper.SavedContent(score);
        var command = new FermataCommand([Item(0, 0, graces)], FermataType.Medium);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var main = BeatOf(score, 0, 0, graces);
        Assert.True(score.MasterBars[0].Fermata!.Has(0));
        Assert.False(score.MasterBars[0].Fermata!.Has(main.PlaybackStart));
        Assert.NotNull(score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Fermata);
        var written = Stage2Marks.Read(score);
        Assert.Equal("", written.LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score))));
        EditTestHelper.AssertUndoAndRedo(score, new FermataCommand([Item(0, 0, graces)], null));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // A grace note before the beat is written at the beat's place but heard earlier.
    [Fact]
    public void AFermataOnBeatsWithAGraceNoteBeforeThem_IsUndoneByUndo()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 3.6{gr} 7.6 8.6 | \\track \"B\" :4 5.6 6.6 7.6 8.6 |");
        var items = Enumerable.Range(0, 5).Select(beat => Item(0, 0, beat)).ToList();

        EditTestHelper.AssertUndoRestoresBytes(score, new FermataCommand(items, FermataType.Medium));

        var beats = score.Tracks.SelectMany(track => track.Staves[0].Bars[0].Voices[0].Beats);
        Assert.All(beats, beat => Assert.Null(beat.Fermata));
    }

    private const string TwoBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 r |";

    private static List<string> FermataPlaces(Score score) =>
        [.. score.MasterBars.SelectMany(bar => (bar.Fermata?.Keys().ToList() ?? []).Select(offset => $"{bar.Index}@{offset}"))];

    [Theory]
    [InlineData("length")]
    [InlineData("insert")]
    public void AFermata_MovesWithItsNoteOverTheBarLine_AndUndoPutsItBack(string edit)
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var first = new BeatPosition(0, 0, 0, 0, 0);
        IEditCommand command = edit == "length" ? new SetLengthCommand([first], Duration.Half) : new InsertBeatCommand(first, Duration.Quarter);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["1@0"], FermataPlaces(score));
        Assert.Equal(FermataType.Medium, BeatOf(score, 1, 0, 0).Fermata!.Type);
        Assert.Null(BeatOf(score, 0, 0, 2).Fermata);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ATripletBeforeAFermata_LeavesOneFermata_AndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :8 5.6 6.6 7.6 :4 8.6 r r.8 |");
        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var command = new TupletCommand([.. Enumerable.Range(0, 3).Select(beat => new BeatPosition(0, 0, 0, 0, beat))], 3, 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(FermataPlaces(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static SelectedItem[] BarItems(int bar, int beats) => [.. Enumerable.Range(0, beats).Select(beat => Item(bar, 0, beat))];

    /// <summary>Puts a fermata on one note, runs the command, and checks the one place the fermata has then; undo gives the same saved bytes.</summary>
    private static void AssertFermataMoves(Score score, SelectedItem note, IEditCommand command, string place)
    {
        Assert.True(new FermataCommand([note], FermataType.Medium).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([place], FermataPlaces(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ANewTimeSignature_MovesTheFermataWithItsNote() =>
        AssertFermataMoves(TestSongs.FromAlphaTex(TwoBars), Item(1, 0, 0), new TimeSignatureCommand(0, 3, 4), "1@960");

    [Fact]
    public void ANewTimeSignature_MovesTheFermata_AlsoWithASecondTrackThatMovesAlong() =>
        AssertFermataMoves(TestSongs.FromAlphaTex(TwoBars + " \\track \"B\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 r |"), Item(1, 0, 0),
            new TimeSignatureCommand(0, 3, 4), "1@960");

    [Fact]
    public void ArrangeIntoBars_MovesTheFermataWithItsNote() =>
        AssertFermataMoves(TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 6.6 7.6 | 8.6 9.6 10.6 11.6 |"), Item(1, 0, 0),
            new ArrangeIntoBarsCommand([Item(0, 0, 0), Item(1, 0, 3)]), "0@2880");

    [Fact]
    public void Displace_MovesTheFermataWithItsNote() =>
        AssertFermataMoves(TestSongs.FromAlphaTex(TwoBars), Item(1, 0, 0), new DisplaceCommand(BarItems(1, 4), 480, DisplaceEdge.Wrap), "1@480");

    [Fact]
    public void Retrograde_MovesTheFermataWithItsNote() =>
        AssertFermataMoves(TestSongs.FromAlphaTex(TwoBars), Item(0, 0, 3), new RetrogradeCommand(BarItems(0, 4)), "0@0");

    [Fact]
    public void HalfTime_MovesTheFermataWithItsNote() =>
        AssertFermataMoves(TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 6.6 r r |"), Item(0, 0, 1),
            new HalfDoubleCommand(BarItems(0, 2), halfTime: true), "0@1920");

    [Fact]
    public void AFermata_Stays_WhereANoteOfAnotherTrackStillStarts()
    {
        var score = TestSongs.FromAlphaTex(TwoBars + " \\track \"B\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 r |");
        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);

        Assert.True(new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 0)], Duration.Half).Apply(score).Success);

        Assert.Equal(["0@2880"], FermataPlaces(score));
    }
}

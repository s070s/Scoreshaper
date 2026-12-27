using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-CHORD-LIB: the fingerings of a chord computed from the track's tuning (4-fret span, easiest first), checked note by note, and what the Chord library writes and plays.</summary>
public class ChordFitLibraryTests
{
    private const string Standard = "\\title \"T\" . \\track \"G\" :4 r r r r |";
    private const string DropD = "\\title \"T\" . \\track \"G\" \\tuning E4 B3 G3 D3 A2 D2 :4 r r r r |";
    private const string Bass = "\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 r r r r |";
    private const string SevenString = "\\title \"T\" . \\track \"G\" \\tuning E4 B3 G3 D3 A2 E2 B1 :4 r r r r |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Fretboard BoardOf(string song) => Fretboard.Of(TestSongs.FromAlphaTex(song).Tracks[0].Staves[0])!;

    private static ChordSpec SpecOf(int root, ChordQuality quality, int inversion = 0) => new(root, quality) { Inversion = inversion, Voicing = ChordVoicing.GuitarShape };

    private static Beat FirstBeat(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

    [Theory]
    [InlineData(Standard)]
    [InlineData(DropD)]
    [InlineData(Bass)]
    [InlineData(SevenString)]
    public void EveryFingering_OfEveryKind_SoundsEveryToneOnceOrMore_WithTheBassLowest_AndTheExactPitchOfItsStringAndFret(string song)
    {
        var board = BoardOf(song);
        foreach (int root in new[] { 0, 6, 9 })
        {
            foreach (var quality in ChordQualities.All)
            {
                var spec = SpecOf(root, quality);
                var tones = ChordTones.PitchClasses(spec).ToHashSet();
                int bass = ChordVoicings.BassClass(spec);

                var fingerings = ChordLibrary.Fingerings(board, spec, out int total);

                Assert.InRange(fingerings.Count, 0, ChordLibrary.MostFingerings);
                Assert.True(total >= fingerings.Count);
                foreach (var fingering in fingerings)
                {
                    string where = $"{quality.Name} on {root}: {fingering.Text}";
                    var played = Enumerable.Range(0, fingering.Frets.Count).Where(index => fingering.Frets[index] >= 0).ToList();
                    var pitches = played.Select(index => board.PitchAt(new FretSpot(index + 1, fingering.Frets[index]))).ToList();
                    Assert.True(pitches.SequenceEqual(fingering.Pitches), where);
                    Assert.True(pitches.All(pitch => tones.Contains(pitch % 12)), where);
                    Assert.True(tones.All(tone => pitches.Any(pitch => pitch % 12 == tone)), where);
                    Assert.True(pitches[0] % 12 == bass, where);
                    Assert.True(pitches.Min() % 12 == bass, where);
                    Assert.True(fingering.Span <= ChordShapes.MostHandSpan, where);
                    Assert.True(played.Zip(played.Skip(1)).All(pair => pair.Second == pair.First + 1), where);
                    Assert.True(fingering.Frets.All(fret => fret <= board.HighestFret), where);
                }

                Assert.True(fingerings.Zip(fingerings.Skip(1)).All(pair => (pair.First.Span, pair.First.LowestFret).CompareTo((pair.Second.Span, pair.Second.LowestFret)) <= 0), $"{quality.Name} on {root} is not sorted");
            }
        }
    }

    [Fact]
    public void Fingerings_AreFoundFromTheTuning_TheOpenShapesOfTheOldBooksAmongThem()
    {
        var standard = BoardOf(Standard);
        var dropD = BoardOf(DropD);
        var bass = BoardOf(Bass);

        Assert.Contains([-1, 3, 2, 0, 1, 0], ChordShapes.FindAll(ChordLibrary.OpenPitches(standard), standard.HighestFret, [0, 4, 7], 0), new ShapeComparer());
        Assert.Contains([0, 0, 0, 2, 3, 2], ChordShapes.FindAll(ChordLibrary.OpenPitches(dropD), dropD.HighestFret, [2, 6, 9], 2), new ShapeComparer());
        Assert.Contains([-1, 0, 2, 5], ChordShapes.FindAll(ChordLibrary.OpenPitches(bass), bass.HighestFret, [9, 0, 4], 9), new ShapeComparer());
    }

    private sealed class ShapeComparer : IEqualityComparer<int[]>
    {
        public bool Equals(int[]? first, int[]? second) => first is not null && second is not null && first.SequenceEqual(second);

        public int GetHashCode(int[] shape) => shape.Aggregate(17, (hash, fret) => (hash * 31) + fret);
    }

    [Theory]
    [InlineData(Bass)]
    [InlineData(Standard)]
    public void EveryShapeOfD7_B7_AndDm7_HasItsRootLowest(string song)
    {
        var board = BoardOf(song);
        var open = ChordLibrary.OpenPitches(board);
        foreach (var (root, quality) in new[] { (2, "Dominant 7"), (11, "Dominant 7"), (2, "Minor 7") })
        {
            var spec = SpecOf(root, QualityOf(quality));

            var shapes = ChordShapes.FindAll(open, board.HighestFret, ChordTones.PitchClasses(spec), root, standsOnItsRoot: true);

            Assert.NotEmpty(shapes);
            Assert.All(shapes, shape => Assert.Equal(root, Enumerable.Range(0, shape.Length).Where(index => shape[index] >= 0).Min(index => open[index] + shape[index]) % 12));
        }
    }

    [Fact]
    public void D7OnABass_ComesFirstAs10_12_10_11()
    {
        var fingerings = ChordLibrary.Fingerings(BoardOf(Bass), SpecOf(2, QualityOf("Dominant 7")), out _);

        Assert.Equal([10, 12, 10, 11], fingerings[0].Frets);
    }

    [Theory]
    [InlineData(Standard)]
    [InlineData(DropD)]
    [InlineData(Bass)]
    [InlineData(SevenString)]
    public void EveryTriadOfEveryRoot_HasAShape(string song)
    {
        var board = BoardOf(song);
        foreach (var quality in ChordQualities.All.Where(quality => ChordTones.PitchClasses(SpecOf(0, quality)).Count == 3))
        {
            for (int root = 0; root < 12; root++)
            {
                Assert.True(ChordLibrary.Fingerings(board, SpecOf(root, quality), out _).Count > 0, $"{quality.Name} on {root}");
            }
        }
    }

    private const int SimpleSearchFrets = 12;

    [Theory]
    [InlineData("28,33,38,43")]
    [InlineData("40,45,50,55,59,64")]
    [InlineData("35,40,45,50,55,59,64")]
    [InlineData("30,35,40,45,50,55,59,64")]
    public void TheFirst30ShapesAndTheTotal_AreThoseOfASimpleSearch(string tuning)
    {
        int[] open = [.. tuning.Split(',').Select(pitch => int.Parse(pitch, System.Globalization.CultureInfo.InvariantCulture))];
        foreach (var quality in ChordQualities.All)
        {
            int[] classes = [.. ChordTones.PitchClasses(SpecOf(0, quality))];
            var expected = new List<int[]>();
            for (int start = 0; start < open.Length; start++)
            {
                Extend(open, classes, start, [], expected);
            }

            var found = ChordShapes.FindEasiest(open, SimpleSearchFrets, classes, 0, standsOnItsRoot: true, ChordLibrary.MostFingerings);
            // Shapes of five fingers count only when no shape needs four or fewer.
            var playable = expected.Where(shape => ChordFingerTests.Fingers(shape) <= 4).ToList();
            expected = playable.Count > 0 ? playable : expected;

            var sorted = expected.OrderBy(ChordShapes.Span).ThenBy(ChordShapes.LowestFret).ThenByDescending(shape => shape.Count(fret => fret >= 0))
                .ThenBy(shape => string.Join(',', shape.Select(fret => fret.ToString("D2", System.Globalization.CultureInfo.InvariantCulture))), StringComparer.Ordinal);
            Assert.True(expected.Count == found.Total, $"{quality.Name}: {found.Total} of {expected.Count}");
            Assert.Equal(sorted.Take(ChordLibrary.MostFingerings).Select(shape => string.Join(' ', shape)), found.Shapes.Select(shape => string.Join(' ', shape)));
        }
    }

    /// <summary>Every run from the string <paramref name="start"/> on C, written the plain way: each fret that gives a tone of the chord.</summary>
    private static void Extend(int[] open, int[] classes, int start, List<int> run, List<int[]> shapes)
    {
        int index = start + run.Count;
        if (index == open.Length)
        {
            return;
        }

        for (int fret = 0; fret <= SimpleSearchFrets; fret++)
        {
            run.Add(fret);
            var fretted = run.Where(held => held > 0).ToList();
            bool isHeld = classes.Contains((open[index] + fret) % 12) && (fretted.Count == 0 || fretted.Max() - fretted.Min() <= ChordShapes.MostHandSpan);
            if (isHeld)
            {
                var pitches = run.Select((held, offset) => open[start + offset] + held).ToList();
                if (pitches[0] % 12 == 0 && pitches.Min() % 12 == 0 && classes.All(tone => pitches.Any(pitch => pitch % 12 == tone)))
                {
                    shapes.Add([.. Enumerable.Range(0, open.Length).Select(at => at >= start && at <= index ? run[at - start] : -1)]);
                }

                Extend(open, classes, start, run, shapes);
            }

            run.RemoveAt(run.Count - 1);
        }
    }

    [Fact]
    public void OnTenStrings_TheSearchNeverKeepsMoreThanThe30ItShows()
    {
        int[] open = [25, 30, 35, 40, 45, 50, 55, 59, 64, 69];
        int[] classes = [.. ChordTones.PitchClasses(SpecOf(0, QualityOf("Minor 13")))];

        var found = ChordShapes.FindEasiest(open, 24, classes, 0, standsOnItsRoot: true, ChordLibrary.MostFingerings);

        Assert.True(found.Total > ChordLibrary.MostFingerings);
        Assert.Equal(ChordLibrary.MostFingerings, found.Shapes.Count);
        Assert.Equal(ChordLibrary.MostFingerings, found.MostHeld);
    }

    [Fact]
    public void TheLastChoiceInTheWindow_IsTheOneThatIsListed()
    {
        var state = ChordLibraryTool.Open(Open(Standard), out _)!;

        state.QualityName = "Major 7";
        state.Refresh();
        state.RootName = "D";
        state.Refresh();

        Assert.Equal("Dmaj7", state.ChordName);
        Assert.Contains("of Dmaj7.", state.Sentence, StringComparison.Ordinal);
        Assert.All(state.Rows, row => Assert.Equal(2, row.Pitches[0] % 12));
    }

    [Fact]
    public void AnInversion_PutsThatToneLowest()
    {
        var board = BoardOf(Standard);
        var spec = SpecOf(0, ChordQualities.All[0], inversion: 1);

        var fingerings = ChordLibrary.Fingerings(board, spec, out _);

        Assert.NotEmpty(fingerings);
        Assert.All(fingerings, fingering => Assert.Equal(4, fingering.Pitches[0] % 12));
    }

    private const string Ukulele = "\\title \"T\" . \\track \"U\" \\tuning A4 E4 C4 G4 :4 r r r r |";
    private const string Banjo = "\\title \"T\" . \\track \"B\" \\tuning D4 B3 G3 D3 G4 :4 r r r r |";

    private static Staff StaffOf(string song) => TestSongs.FromAlphaTex(song).Tracks[0].Staves[0];

    private static ChordQuality QualityOf(string name) => ChordQualities.All.First(quality => quality.Name == name);

    [Theory]
    [InlineData(0, "Major", "C", "0003")]
    [InlineData(5, "Major", "F", "2010")]
    [InlineData(7, "Major", "G", "0232")]
    [InlineData(9, "Minor", "Am", "2000")]
    [InlineData(0, "Dominant 7", "C7", "0001")]
    public void OnAUkulele_TheUsualOpenShapeIsDrawnAndListedUnderThePlainChord(int root, string quality, string name, string frets)
    {
        var spec = SpecOf(root, QualityOf(quality));

        var box = ChordBox.FromName(StaffOf(Ukulele), name);
        var fingerings = ChordLibrary.Fingerings(BoardOf(Ukulele), spec, out _);

        Assert.Equal(frets, string.Concat(box.Frets));
        Assert.Contains(frets, fingerings.Select(fingering => fingering.Text));
    }

    [Fact]
    public void OnABanjo_CPlaysEveryString()
    {
        Assert.Equal([0, 2, 0, 1, 2], ChordBox.FromName(StaffOf(Banjo), "C").Frets);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 7)]
    public void AnInversionOnAUkulele_SoundsThatToneLowest(int inversion, int lowestClass)
    {
        var spec = SpecOf(0, ChordQualities.All[0], inversion);

        var fingerings = ChordLibrary.Fingerings(BoardOf(Ukulele), spec, out _);
        var shape = ChordPlacement.Shape(StaffOf(Ukulele), spec)!;

        Assert.NotEmpty(fingerings);
        Assert.All(fingerings, fingering => Assert.Equal(lowestClass, fingering.Pitches.Min() % 12));
        Assert.Equal(lowestClass, shape.Min(place => place.Pitch) % 12);
    }

    [Fact]
    public void DSevenOnABass_HasItsRootAsTheLowestSound()
    {
        // 10 0 10 11 sounds the open A string below the D.
        Assert.Equal([10, 12, 10, 11], ChordBox.FromName(StaffOf(Bass), "D7").Frets);
    }

    [Fact]
    public void AChordTheStringsCannotPlayWithinFourFrets_HasNoFingering_AndSaysSo()
    {
        var screen = Open(Bass);
        var state = ChordLibraryTool.Open(screen, out string problem)!;
        state.RootName = "C";
        state.QualityName = "Dominant 13";

        state.Refresh();

        Assert.Equal("", problem);
        Assert.Empty(state.Rows);
        Assert.Equal("C13 has no fingering on these strings within 4 frets.", state.Sentence);
    }

    [Fact]
    public void AnInversionTheChordDoesNotHave_IsRefusedWithTheChordBuildersSentence()
    {
        var state = ChordLibraryTool.Open(Open(Standard), out _)!;
        state.QualityName = "Major";
        state.Inversion = 3;

        state.Refresh();

        Assert.Empty(state.Rows);
        Assert.Equal("This chord has 3 notes, so the inversion can be 0 to 2.", state.Sentence);
    }

    [Fact]
    public void TheSentence_CountsTheFingerings_AndNamesTheChordByTheSongsKey()
    {
        var state = ChordLibraryTool.Open(Open(Standard), out _)!;
        state.RootName = "A#";
        state.QualityName = "Minor 7";

        state.Refresh();

        Assert.StartsWith("The easiest 30 of ", state.Sentence);
        Assert.Contains("fingerings of A#m7. Click one to write it at the cursor.", state.Sentence);
        Assert.Equal(30, state.Rows.Count);
    }

    [Fact]
    public void WritingAFingering_PutsExactlyItsStringsAndFretsAtTheCursor_WithTheChordName_AsOneUndoStep()
    {
        var screen = Open(Standard);
        var state = ChordLibraryTool.Open(screen, out _)!;
        var fingering = new ChordFingering([-1, 3, 2, 0, 1, 0], [48, 52, 55, 60, 64], 2, 1);

        var result = state.Write(fingering);

        Assert.True(result.Success, result.Message);
        var beat = FirstBeat(screen);
        Assert.Equal([(2, 3), (3, 2), (4, 0), (5, 1), (6, 0)], beat.Notes.Select(note => ((int)note.String, (int)note.Fret)).OrderBy(pair => pair.Item1));
        Assert.Equal([48, 52, 55, 60, 64], beat.Notes.Select(note => (int)note.RealValue).Order());
        Assert.Equal("C", beat.Chord?.Name);
        Assert.Equal("Wrote C at bar 1, beat 1.", result.Message);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Empty(FirstBeat(screen).Notes);
        Assert.Null(FirstBeat(screen).Chord);
    }

    [Fact]
    public void WritingAFingering_ReplacesTheNotesOfTheBeat()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 0.1 r r r |");
        var state = ChordLibraryTool.Open(screen, out _)!;

        var result = state.Write(new ChordFingering([-1, -1, 2, 2, 1, 0], [], 1, 1));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(3, 2), (4, 2), (5, 1), (6, 0)], FirstBeat(screen).Notes.Select(note => ((int)note.String, (int)note.Fret)).OrderBy(pair => pair.Item1));
    }

    [Fact]
    public void WithTheRoll_TheSentenceSaysThePlayLine_AndARefusalOfTheRollComesBack()
    {
        var state = ChordLibraryTool.Open(Open(Standard), out _)!;
        state.WriteInRoll = _ => EditResult.Refused("These notes are there already.");

        var result = state.Write(state.Rows[0]);

        Assert.EndsWith("Click one to write it at the play line.", state.Sentence);
        Assert.False(result.Success);
        Assert.Equal("These notes are there already.", result.Message);
    }

    [Fact]
    public void AtThePianoRoll_TheSameClickWritesThePitchesAtThePlayLine_AndNothingAtTheCursor()
    {
        var screen = Open(Standard);
        var state = ChordLibraryTool.Open(screen, out _)!;
        var written = new List<int>();
        state.WriteInRoll = pitches =>
        {
            written.AddRange(pitches);
            return EditResult.Done([]);
        };
        var fingering = new ChordFingering([-1, 3, 2, 0, 1, 0], [48, 52, 55, 60, 64], 2, 1);

        var result = state.Write(fingering);

        Assert.True(result.Success);
        Assert.Equal([48, 52, 55, 60, 64], written);
        Assert.Empty(FirstBeat(screen).Notes);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Hear_StrumsThePitchesLowestFirst_WithTheSoundOfTheTrack()
    {
        var screen = Open(Standard);
        var state = ChordLibraryTool.Open(screen, out _)!;
        var fingering = new ChordFingering([-1, 3, 2, 0, 1, 0], [48, 52, 55, 60, 64], 2, 1);

        byte[] bytes = state.HearMidi(fingering)!;
        var events = MidiFile.Read(new MemoryStream(bytes)).GetTrackChunks().Single().Events;
        long time = 0;
        var starts = new List<(long Time, int Pitch)>();
        foreach (var midiEvent in events)
        {
            time += midiEvent.DeltaTime;
            if (midiEvent is NoteOnEvent noteOn)
            {
                starts.Add((time, noteOn.NoteNumber));
            }
        }

        Assert.Equal([48, 52, 55, 60, 64], starts.Select(start => start.Pitch));
        Assert.Equal([0L, 30, 60, 90, 120], starts.Select(start => start.Time));
        Assert.Equal((int)screen.Score.Tracks[0].PlaybackInfo.Program, events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
    }

    [Fact]
    public void ChordLibraryTool_IsInTheHarmonyGroup_AsAWindowWithoutAKey_AndTheRunnerShowsItsState()
    {
        using var folder = new TempFolder("chordlibrary");
        var screen = Open(Standard);
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordLibrary)!;
        ChordLibraryState? shown = null;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values) { ShowChordLibrary = state => shown = state };

        var result = runner.Run(tool, screen);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(shown);
        Assert.Equal("Chord library…", tool.MenuLabel);
        Assert.Equal("Harmony", tool.Group);
        Assert.True(tool.NoTrial);
        Assert.Equal(ToolNeeds.Song, tool.Needs);
    }

    [Fact]
    public void ATrackWithoutStrings_HasNoChordLibrary_AndTheRunnerRefusesInAPlainSentence()
    {
        using var folder = new TempFolder("chordlibrarydrums");
        var screen = Open(Drums);
        bool isShown = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values) { ShowChordLibrary = _ => isShown = true };

        var result = runner.Run(EditorTools.Registry.ForAction(EditorAction.ChordLibrary)!, screen);

        Assert.False(result.Success);
        Assert.Equal(ChordLibrary.NoStrings, result.Message);
        Assert.False(isShown);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-SCALE-TEXT: the intervals and note names of a scale, the Find box, the fret range, Hear, and the Selected notes scale of the Fretboard pane.</summary>
public class FretboardScaleTextTests
{
    private const string Standard = "\\title \"T\" . \\track \"G\" :4 0.6 5.5 r 0.1 | 3.3 r r r |";
    private const string DropD = "\\title \"T\" . \\track \"G\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 r r r |";
    private const string Bass = "\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 r r r |";
    private const string SevenString = "\\title \"T\" . \\track \"G\" \\tuning E4 B3 G3 D3 A2 E2 B1 :4 0.7 r r r |";

    /// <summary>The degrees of every catalog scale, written out by hand.</summary>
    private static readonly Dictionary<string, string> ExpectedDegrees = new()
    {
        ["Major"] = "1 2 3 4 5 6 7",
        ["Natural Minor"] = "1 2 b3 4 5 b6 b7",
        ["Dorian"] = "1 2 b3 4 5 6 b7",
        ["Phrygian"] = "1 b2 b3 4 5 b6 b7",
        ["Lydian"] = "1 2 3 #4 5 6 7",
        ["Mixolydian"] = "1 2 3 4 5 6 b7",
        ["Locrian"] = "1 b2 b3 4 b5 b6 b7",
        ["Harmonic Minor"] = "1 2 b3 4 5 b6 7",
        ["Melodic Minor"] = "1 2 b3 4 5 6 7",
        ["Harmonic Major"] = "1 2 3 4 5 b6 7",
        ["Phrygian Dominant"] = "1 b2 3 4 5 b6 b7",
        ["Locrian Natural 6"] = "1 b2 b3 4 b5 6 b7",
        ["Ionian Augmented"] = "1 2 3 4 #5 6 7",
        ["Dorian Sharp 4"] = "1 2 b3 #4 5 6 b7",
        ["Lydian Sharp 2"] = "1 #2 3 #4 5 6 7",
        ["Altered Diminished"] = "1 b2 b3 b4 b5 b6 bb7",
        ["Lydian Dominant"] = "1 2 3 #4 5 6 b7",
        ["Locrian Natural 2"] = "1 2 b3 4 b5 b6 b7",
        ["Altered"] = "1 b2 b3 b4 b5 b6 b7",
        ["Dorian Flat 2"] = "1 b2 b3 4 5 6 b7",
        ["Lydian Augmented"] = "1 2 3 #4 #5 6 7",
        ["Mixolydian Flat 6"] = "1 2 3 4 5 b6 b7",
        ["Double Harmonic"] = "1 b2 3 4 5 b6 7",
        ["Hungarian Minor"] = "1 2 b3 #4 5 b6 7",
        ["Hungarian Major"] = "1 #2 3 #4 5 6 b7",
        ["Neapolitan Minor"] = "1 b2 b3 4 5 b6 7",
        ["Neapolitan Major"] = "1 b2 b3 4 5 6 7",
        ["Major Pentatonic"] = "1 2 3 5 6",
        ["Minor Pentatonic"] = "1 b3 4 5 b7",
        ["Blues"] = "1 b3 4 b5 5 b7",
        ["Major Blues"] = "1 2 b3 3 5 6",
        ["Hirajoshi"] = "1 2 b3 5 b6",
        ["In Sen"] = "1 b2 4 5 b7",
        ["Egyptian"] = "1 2 4 5 b7",
        ["Whole Tone"] = "1 2 3 #4 #5 b7",
        ["Augmented"] = "1 b3 3 5 b6 7",
        ["Diminished Whole-Half"] = "1 2 b3 4 b5 #5 6 7",
        ["Diminished Half-Whole"] = "1 b2 b3 3 b5 5 6 b7",
        ["Bebop Dominant"] = "1 2 3 4 5 6 b7 7",
        ["Bebop Major"] = "1 2 3 4 5 b6 6 7",
        ["Bebop Dorian"] = "1 2 b3 3 4 5 6 b7",
        ["Chromatic"] = "1 b2 2 b3 3 4 b5 5 b6 6 b7 7",
    };

    private static Staff StaffOf(string song) => TestSongs.FromAlphaTex(song).Tracks[0].Staves[0];

    private static ScaleChoice Choice(string name, int root) => new(ScaleTable.Find(name)!, root);

    [Fact]
    public void Degrees_AreExactForEveryScaleOfTheCatalog()
    {
        Assert.Equal(ScaleTable.All.Select(scale => scale.Name).Order(), ExpectedDegrees.Keys.Order());
        foreach (var scale in ScaleTable.All)
        {
            Assert.True(ExpectedDegrees[scale.Name] == ScaleText.DegreesText(scale), $"{scale.Name}: {ScaleText.DegreesText(scale)}");
        }
    }

    [Fact]
    public void NoteNames_FollowTheRoot_WithFlatsForAFlatKeyAndSharpsForABlackKeyRoot()
    {
        Assert.Equal("C D E F G A B", ScaleText.NotesText(Choice("Major", 0)));
        Assert.Equal("F G A Bb C D E", ScaleText.NotesText(Choice("Major", 5)));
        Assert.Equal("A B C D E F G", ScaleText.NotesText(Choice("Natural Minor", 9)));
        Assert.Equal("D E F G A Bb C", ScaleText.NotesText(Choice("Natural Minor", 2)));
        Assert.Equal("C# D# F F# G# A# C", ScaleText.NotesText(Choice("Major", 1)));
        Assert.Equal("E G A B D", ScaleText.NotesText(Choice("Minor Pentatonic", 4)));
    }

    [Fact]
    public void NoteNames_AreTheScaleNotesOnTheRoot_ForEveryScaleOnEveryRoot()
    {
        foreach (var scale in ScaleTable.All)
        {
            for (int root = 0; root < 12; root++)
            {
                var names = ScaleText.NoteNames(new ScaleChoice(scale, root));
                Assert.Equal(scale.Intervals.Select(step => (root + step) % 12), names.Select(name => PitchClassOf(name)));
            }
        }
    }

    private static int PitchClassOf(string name)
    {
        string[] sharps = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
        string[] flats = ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];
        // A scale that has one letter for each note can need these four.
        string[] rare = ["B#", "", "", "", "Fb", "E#", "", "", "", "", "", "Cb"];
        return Math.Max(Array.IndexOf(sharps, name), Math.Max(Array.IndexOf(flats, name), Array.IndexOf(rare, name)));
    }

    [Theory]
    [InlineData("Mixolydian", 0, "C D E F G A Bb")]
    [InlineData("Phrygian", 9, "A Bb C D E F G")]
    [InlineData("Harmonic Minor", 2, "D E F G A Bb C#")]
    [InlineData("Melodic Minor", 2, "D E F G A B C#")]
    [InlineData("Harmonic Minor", 7, "G A Bb C D Eb F#")]
    [InlineData("Phrygian Dominant", 0, "C Db E F G Ab Bb")]
    [InlineData("Major", 11, "B C# D# E F# G# A#")]
    [InlineData("Natural Minor", 7, "G A Bb C D Eb F")]
    [InlineData("Minor Pentatonic", 0, "C Eb F G Bb")]
    [InlineData("Minor Pentatonic", 7, "G Bb C D F")]
    [InlineData("Blues", 0, "C Eb F Gb G Bb")]
    public void NoteNames_OfAWhiteKeyRoot_UseOneLetterForEachNote(string scale, int root, string expected)
    {
        Assert.Equal(expected, ScaleText.NotesText(Choice(scale, root)));
    }

    [Fact]
    public void ChordsThatFit_HaveTheScalesNames_AndTheChordListReadsEveryOne()
    {
        Assert.Contains(ChordFit.For(Choice("Harmonic Minor", 2)), chord => chord.Root == "C#" && chord.Quality == "Diminished 7");
        foreach (var scale in ScaleTable.All)
        {
            for (int root = 0; root < 12; root++)
            {
                Assert.All(ChordFit.For(new ScaleChoice(scale, root)), chord =>
                {
                    Assert.Contains(chord.Root, ChordToken.NoteNames);
                    Assert.NotNull(ChordToken.Parse(chord.Text));
                });
            }
        }
    }

    [Fact]
    public void SelectedPitches_LeaveOutDeadNotes()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 0.6 x.5 5.5 r |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal([40, 50], ScaleFinder.SelectedPitches(screen));
    }

    [Fact]
    public void Find_KeepsTheNamesWithTheTextInThem_AnyCase_AndAnEmptyTextKeepsAll()
    {
        Assert.Equal(["Major Pentatonic", "Minor Pentatonic"], ScaleText.Matching(ScaleCatalog.BuiltInNames, "PENT"));
        Assert.Equal(ScaleCatalog.BuiltInNames, ScaleText.Matching(ScaleCatalog.BuiltInNames, "  "));
        Assert.Empty(ScaleText.Matching(ScaleCatalog.BuiltInNames, "no such scale"));
    }

    [Theory]
    [InlineData("pentatonic minor", "Minor Pentatonic")]
    [InlineData("minor harmonic", "Harmonic Minor")]
    public void Find_TakesTheWordsInAnyOrder(string typed, string found) =>
        Assert.Contains(found, ScaleText.Matching(ScaleCatalog.BuiltInNames, typed));

    [Theory]
    [InlineData("0", "24", 0, 24)]
    [InlineData("", "", 0, 24)]
    [InlineData("5", "12", 5, 12)]
    [InlineData("12", "5", 5, 12)]
    [InlineData("30", "-3", 0, 24)]
    [InlineData("abc", "7", 0, 7)]
    [InlineData(" 3 ", "3", 3, 3)]
    public void FretRange_ReadsTheTwoBoxes_KeepsThemBetween0And24_AndSwapsThemWhenBackwards(string first, string last, int expectedFirst, int expectedLast)
    {
        Assert.Equal(new FretRange(expectedFirst, expectedLast), FretRange.Read(first, last));
    }

    [Fact]
    public void Marks_AreDrawnOnlyOnTheFretsOfTheRange()
    {
        var board = Fretboard.Of(StaffOf(Standard))!;
        var cMajor = PaneHighlight.Build("Major", 0, new ScaleChoice(ScaleTable.All[0], 0), PaneHighlight.Off, 0);

        var open = board.MarksIn(cMajor, new FretRange(0, 0));
        var thirdFret = board.MarksIn(cMajor, new FretRange(3, 3));
        var everywhere = board.MarksIn(cMajor, FretRange.All);

        Assert.Equal(6, open.Count);
        Assert.All(open, mark => Assert.Equal(0, mark.Spot.Fret));
        Assert.All(thirdFret, mark => Assert.Equal(3, mark.Spot.Fret));
        Assert.Contains((new FretSpot(2, 3), PaneMark.ScaleRoot), thirdFret);
        Assert.All(everywhere, mark => Assert.Equal(cMajor.MarkOf(board.PitchAt(mark.Spot)), mark.Mark));
        Assert.Equal(open.Count + thirdFret.Count, board.MarksIn(cMajor, new FretRange(0, 3)).Count(mark => mark.Spot.Fret is 0 or 3));
    }

    [Theory]
    [InlineData(Standard, 48)]
    [InlineData(DropD, 48)]
    [InlineData(Bass, 36)]
    [InlineData(SevenString, 36)]
    public void HearPitches_AreTheScaleUpOneOctave_PlayableAtTheirExactPitchOnTheTrack(string song, int expectedRoot)
    {
        var board = Fretboard.Of(StaffOf(song))!;

        var pitches = PaneSound.ScalePitches(board, Choice("Major", 0), out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal([0, 2, 4, 5, 7, 9, 11, 12], pitches.Select(pitch => pitch - expectedRoot));
        Assert.All(pitches, pitch =>
        {
            var spots = board.SpotsFor(pitch);
            Assert.NotEmpty(spots);
            Assert.All(spots, spot => Assert.Equal(pitch, board.PitchAt(spot)));
        });
    }

    [Fact]
    public void HearPitches_OnATrackWithoutStrings_StartOnTheOctaveOfMiddleC()
    {
        var pitches = PaneSound.ScalePitches(null, Choice("Natural Minor", 9), out string problem)!;

        Assert.Equal("", problem);
        Assert.Equal([69, 71, 72, 74, 76, 77, 79, 81], pitches);
    }

    [Fact]
    public void HearPitches_AScaleTheStringsCannotPlay_IsRefusedWithAPlainSentence()
    {
        var staff = StaffOf(Standard);
        staff.Capo = 24;
        var board = Fretboard.Of(staff)!;

        var pitches = PaneSound.ScalePitches(board, Choice("Major", 0), out string problem);

        Assert.Null(pitches);
        Assert.StartsWith("This track cannot play the note ", problem);
        Assert.EndsWith("so the scale is not played.", problem);
    }

    [Fact]
    public void RunMidi_PlaysThePitchesOneAfterTheOther_OnTheTracksSound_AndRefusesAPitchThatIsNoMidiKey()
    {
        var track = TestSongs.FromAlphaTex(Standard).Tracks[0];
        var pitches = PaneSound.ScalePitches(Fretboard.Of(track.Staves[0]), Choice("Major", 0), out _)!;

        byte[] bytes = PaneSound.ScaleMidi(track, pitches)!;
        var events = MidiFile.Read(new MemoryStream(bytes)).GetTrackChunks().Single().Events;
        var starts = events.OfType<NoteOnEvent>().ToList();

        Assert.Equal(pitches, starts.Select(note => (int)note.NoteNumber));
        Assert.Equal((int)track.PlaybackInfo.Program, events.OfType<ProgramChangeEvent>().Single().ProgramNumber);
        Assert.Equal(starts.Count, events.OfType<NoteOffEvent>().Count());
        Assert.Null(EditorPlayback.PreviewRunMidi(track, [60, 128], 240, 240, TrackLevels.Of(track)));
        Assert.Null(EditorPlayback.PreviewRunMidi(track, [], 240, 240, TrackLevels.Of(track)));
    }

    [Fact]
    public void SelectedNotes_AreAScaleOnTheirLowestNote_WithEveryNoteOfTheSelectionInIt()
    {
        var scale = ScaleFinder.ScaleOfNotes([64, 60, 67, 72])!.Value;

        Assert.Equal(0, scale.Root);
        Assert.Equal([0, 4, 7], scale.Scale.Intervals);
        Assert.Null(ScaleFinder.ScaleOfNotes([]));
    }

    [Fact]
    public void SelectedNotesChoice_MarksTheSelectedNotes_AndNothingWhileNoneIsSelected()
    {
        var songScale = new ScaleChoice(ScaleTable.All[0], 0);
        var selected = ScaleFinder.ScaleOfNotes([62, 66, 69]);

        var marked = PaneHighlight.Build(PaneHighlight.SelectedNotes, 0, songScale, PaneHighlight.Off, 0, selected);
        var none = PaneHighlight.Build(PaneHighlight.SelectedNotes, 0, songScale, PaneHighlight.Off, 0, null);

        Assert.Equal(PaneMark.ScaleRoot, marked.MarkOf(50));
        Assert.Equal(PaneMark.Scale, marked.MarkOf(66));
        Assert.Equal(PaneMark.None, marked.MarkOf(65));
        Assert.Equal(PaneMark.None, none.MarkOf(62));
        Assert.Equal(PaneHighlight.SelectedNotes, PaneHighlight.ScaleChoices[2]);
    }

    [Fact]
    public void SelectedPitches_AreTheSoundingPitchesOfTheSelectedNotes_LowestFirst()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Standard), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.Equal([40, 50, 64], ScaleFinder.SelectedPitches(screen));
        screen.Selection.Clear();
        Assert.Empty(ScaleFinder.SelectedPitches(screen));
    }
}

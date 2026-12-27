using Melanchall.DryWetMidi.Interaction;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Tracks;

[Collection(AlphaTabCollection.Name)]
public class TrackOperationTests
{
    private static IReadOnlyList<string> Run(Score score, TrackOperationSettings operation) =>
        TrackOperationRunner.Apply(score, [operation], OperationTiming.BeforeSplit);

    [Fact]
    public void RemoveTakesOutMatchingTracks()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "Bass" });

        Assert.Equal(["Guitar", "Drums"], TrackSongs.Names(score));
        Assert.Equal(1, (int)score.Tracks[1].Index);
        Assert.Equal(2, TrackSongs.RoundTrip(score).Tracks.Count);
    }

    [Fact]
    public void MergeIntoAPiano_KeepsTheSoundingHeights_AndNamesWhatWasTakenOff()
    {
        var score = TrackSongs.Build(
            "\\track \"P\" \\instrument piano \\tuning piano :1 r | r |",
            "\\track \"G\" :8 5.6{sl} 7.6 5.5{ss} 7.5 5.4{h} 7.4 r 5.3{ah 12} | -.3 r r r r r r r |");
        var heights = TrackSongs.Notes(score.Tracks[1]).Select(note => (int)Core.Music.MusicReader.TieStart(note).RealValue).ToList();

        var warnings = Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        var notes = TrackSongs.Notes(Assert.Single(score.Tracks)).ToList();
        Assert.Equal(heights, notes.Select(note => (int)Core.Music.MusicReader.TieStart(note).RealValue));
        Assert.Contains(warnings, warning => warning.EndsWith("1 harmonic became a plain note at the height it sounded.", StringComparison.Ordinal));
        Assert.Contains(warnings, warning => warning.EndsWith("2 slides and 1 hammer-on were taken off, because a track without strings has none.", StringComparison.Ordinal));
        Assert.All(notes, note => Assert.False(note.IsHammerPullOrigin || note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato));
        Assert.Equal(notes.Count, TrackSongs.RoundTrip(score).Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Sum(beat => beat.Notes.Count));
    }

    [Fact]
    public void RemoveWithNoMatchWarns()
    {
        var score = TrackSongs.GuitarBassDrums();

        var warnings = Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "Keys" });

        Assert.Single(warnings);
        Assert.Equal(3, score.Tracks.Count);
    }

    [Fact]
    public void KeepOnlyRemovesOtherTracks()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.KeepOnly, Rule = "#1, Drums" });

        Assert.Equal(["Guitar", "Drums"], TrackSongs.Names(score));
    }

    [Fact]
    public void KeepOnlyThatLeavesNoTracksFails()
    {
        var score = TrackSongs.GuitarBassDrums();
        var operation = new TrackOperationSettings { Kind = TrackOperationKind.KeepOnly, Rule = "Keys" };

        Assert.Throws<TrackOperationException>(() => Run(score, operation));
    }

    [Fact]
    public void DuplicateAddsCopiesAfterTheTrack()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Duplicate, Rule = "Guitars", Copies = 2 });

        Assert.Equal(["Guitar", "Guitar (copy 1)", "Guitar (copy 2)", "Bass", "Drums"], TrackSongs.Names(score));
        Assert.Equal(3, TrackSongs.NoteCount(score.Tracks[2]));
        Assert.NotSame(score.Tracks[0].Staves[0].Bars[0], score.Tracks[1].Staves[0].Bars[0]);
        var reloaded = TrackSongs.RoundTrip(score);
        Assert.Equal(5, reloaded.Tracks.Count);
        Assert.Equal(TrackSongs.SortedPitches(reloaded.Tracks[0]), TrackSongs.SortedPitches(reloaded.Tracks[1]));
    }

    [Fact]
    public void RenameReplacesTextInAnyCase()
    {
        var score = TrackSongs.TwoGuitars();

        Run(score, new TrackOperationSettings
        {
            Kind = TrackOperationKind.Rename,
            Rule = "All",
            ReplaceText = "guitar",
            WithText = "Gtr",
        });

        Assert.Equal(["Gtr", "Rhythm Gtr"], TrackSongs.Names(score));
    }

    [Fact]
    public void ReorderPutsFamiliesFirstInOrder()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Reorder, FamilyOrder = "Drums, Bass" });

        Assert.Equal(["Drums", "Bass", "Guitar"], TrackSongs.Names(score));
        Assert.Equal(3, TrackSongs.NoteCount(score.Tracks[0]));
    }

    [Fact]
    public void ReorderIgnoresALeftoverTracksRule()
    {
        var score = TrackSongs.GuitarBassDrums();

        var warnings = Run(score, new TrackOperationSettings
        {
            Kind = TrackOperationKind.Reorder,
            Rule = "Drums",
            FamilyOrder = "Drums, Bass, Guitars",
        });

        Assert.Equal(["Drums", "Bass", "Guitar"], TrackSongs.Names(score));
        Assert.Empty(warnings);
    }

    [Fact]
    public void ReorderValidateIgnoresALeftoverBrokenTracksRule()
    {
        var operation = new TrackOperationSettings { Kind = TrackOperationKind.Reorder, Rule = "Guitarz", FamilyOrder = "Drums" };

        Assert.Equal("", TrackOperationRunner.Validate(operation));
    }

    [Fact]
    public void OnlyOperationsForTheTimingRun()
    {
        var score = TrackSongs.GuitarBassDrums();
        var operation = new TrackOperationSettings
        {
            Kind = TrackOperationKind.Remove,
            Rule = "Bass",
            When = OperationTiming.AfterSplit,
        };

        TrackOperationRunner.Apply(score, [operation], OperationTiming.BeforeSplit);

        Assert.Equal(3, score.Tracks.Count);
    }

    [Fact]
    public void OperationsRunInListOrder()
    {
        var score = TrackSongs.GuitarBassDrums();
        TrackOperationSettings[] operations =
        [
            new() { Kind = TrackOperationKind.Duplicate, Rule = "Bass" },
            new() { Kind = TrackOperationKind.Remove, Rule = "#2" },
        ];

        TrackOperationRunner.Apply(score, operations, OperationTiming.BeforeSplit);

        Assert.Equal(["Guitar", "Bass (copy)", "Drums"], TrackSongs.Names(score));
    }

    [Fact]
    public void MergeSameTuningMakesOneTrackWithTwoVoices()
    {
        var score = TrackSongs.TwoGuitars();
        var expectedPitches = TrackSongs.SortedPitches(score.Tracks[0])
            .Concat(TrackSongs.SortedPitches(score.Tracks[1])).Order().ToList();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "Guitars" });

        Assert.Equal(["Guitar"], TrackSongs.Names(score));
        Assert.Equal(6, TrackSongs.NoteCount(score.Tracks[0]));
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices.Count);
        var reloaded = TrackSongs.RoundTrip(score);
        Assert.Equal(expectedPitches, TrackSongs.SortedPitches(reloaded.Tracks[0]));
    }

    [Fact]
    public void MergeUsesNewName()
    {
        var score = TrackSongs.TwoGuitars();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All", NewName = "Guitars" });

        Assert.Equal(["Guitars"], TrackSongs.Names(score));
    }

    [Fact]
    public void MergeDifferentTuningRefretsAndKeepsPitches()
    {
        var score = TrackSongs.GuitarThenBass();
        var expectedPitches = TrackSongs.SortedPitches(score.Tracks[0])
            .Concat(TrackSongs.SortedPitches(score.Tracks[1])).Order().ToList();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        Assert.Single(score.Tracks);
        Assert.Equal(5, TrackSongs.NoteCount(score.Tracks[0]));
        Assert.Equal(expectedPitches, TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Equal(expectedPitches, TrackSongs.SortedPitches(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void MergeCountsCapoAndKeepsPitches()
    {
        // Same tuning, but the second guitar has a capo on fret 2, so its open string sounds 2 semitones higher.
        var score = TrackSongs.Build("\\track \"G1\" :1 0.6 |", "\\track \"G2\" \\capo 2 :1 0.6 |");
        var expectedPitches = TrackSongs.SortedPitches(score.Tracks[0])
            .Concat(TrackSongs.SortedPitches(score.Tracks[1])).Order().ToList();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        Assert.Equal([40, 42], expectedPitches);
        Assert.Equal(expectedPitches, TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Equal(expectedPitches, TrackSongs.SortedPitches(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void MergeKeepsTiesOnTheirOwnTrack()
    {
        // Track B ties A2 into bar 2 while track A rests there; the tie must not attach to track A's G2.
        var score = TrackSongs.Build("\\track \"A\" :1 3.6 | r |", "\\track \"B\" :1 5.6 | -.6 |");

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        var reloaded = TrackSongs.RoundTrip(score);
        Assert.Equal([43, 45, 45], TrackSongs.SortedPitches(reloaded.Tracks[0]));
    }

    [Fact]
    public void MergeDrumTracksKeepsDrumSounds()
    {
        var score = TrackSongs.TwoDrumTracks();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "Drums" });

        Assert.Single(score.Tracks);
        Assert.Equal([36, 38, 42, 42, 49], TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Equal([36, 38, 42, 42, 49], TrackSongs.SortedPitches(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void MergeDrumsWithPitchedTracksFails()
    {
        var score = TrackSongs.GuitarBassDrums();
        var operation = new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "Guitars, Drums" };

        var error = Assert.Throws<TrackOperationException>(() => Run(score, operation));

        Assert.Contains("drum", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, score.Tracks.Count);
    }

    [Fact]
    public void MergeMoreThanFourVoicesFails()
    {
        // Five different voices: equal ones would be written once.
        var score = TrackSongs.Build([.. Enumerable.Range(1, 5).Select(number => $"\\track \"G{number}\" :4 {number}.6 r r r |")]);
        var operation = new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" };

        var error = Assert.Throws<TrackOperationException>(() => Run(score, operation));

        Assert.Contains("voices", error.Message);
        Assert.Equal(5, score.Tracks.Count);
    }

    [Fact]
    public void MergeNoteThatCannotBePlacedFails()
    {
        var score = TrackSongs.BassThenGuitar();
        var operation = new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" };

        var error = Assert.Throws<TrackOperationException>(() => Run(score, operation));

        Assert.Contains("E5", error.Message);
        Assert.Equal(2, score.Tracks.Count);
    }

    [Fact]
    public void SplitByNoteMakesLowAndHighTracks()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "Guitars", SplitNote = "C4" });

        Assert.Equal(["Guitar (Low)", "Guitar (High)", "Bass", "Drums"], TrackSongs.Names(score));
        Assert.Equal([40], TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Equal([60, 76], TrackSongs.SortedPitches(score.Tracks[1]));
        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].IsRest);
        var reloaded = TrackSongs.RoundTrip(score);
        Assert.Equal(1, TrackSongs.NoteCount(reloaded.Tracks[0]));
        Assert.Equal(2, TrackSongs.NoteCount(reloaded.Tracks[1]));
    }

    [Fact]
    public void SplitByNoteWritesNoEmptyLowTrack()
    {
        var score = TrackSongs.GuitarBassDrums();

        var warnings = Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "Guitars", SplitNote = "E2" });

        Assert.Equal(["Guitar (High)", "Bass", "Drums"], TrackSongs.Names(score));
        Assert.Equal([40, 60, 76], TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Contains(warnings, warning => warning.Contains("Guitar") && warning.Contains("Low"));
        Assert.Equal(3, TrackSongs.RoundTrip(score).Tracks.Count);
    }

    [Fact]
    public void SplitByNoteWritesNoEmptyHighTrack()
    {
        var score = TrackSongs.GuitarBassDrums();

        var warnings = Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "Guitars", SplitNote = "C6" });

        Assert.Equal(["Guitar (Low)", "Bass", "Drums"], TrackSongs.Names(score));
        Assert.Equal([40, 60, 76], TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Contains(warnings, warning => warning.Contains("Guitar") && warning.Contains("High"));
    }

    [Fact]
    public void SplitKeepsATrackWithoutNotesAsItIs()
    {
        var score = TrackSongs.Build("\\track \"Silent\" :4 r r r r |", "\\track \"Guitar\" :4 0.6 r r r |");

        var warnings = Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "#1", SplitNote = "C4" });

        Assert.Equal(["Silent", "Guitar"], TrackSongs.Names(score));
        Assert.Single(warnings);
        Assert.Contains("Silent", warnings[0]);
        Assert.Contains("no notes", warnings[0]);
    }

    [Fact]
    public void SplitNumbersTracksWithTheSameName()
    {
        var score = TrackSongs.Build(TrackSongs.GuitarPart, TrackSongs.GuitarPart);

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "Guitars", SplitNote = "C4" });

        Assert.Equal(["Guitar 1 (Low)", "Guitar 1 (High)", "Guitar 2 (Low)", "Guitar 2 (High)"], TrackSongs.Names(score));
        foreach (int highIndex in new[] { 1, 3 })
        {
            Assert.Equal([40], TrackSongs.SortedPitches(score.Tracks[highIndex - 1]));
            Assert.Equal([60, 76], TrackSongs.SortedPitches(score.Tracks[highIndex]));
        }
    }

    [Fact]
    public void NumberingSkipsNamesThatAreAlreadyTaken()
    {
        var score = TrackSongs.Build(
            TrackSongs.GuitarPart, TrackSongs.GuitarPart, "\\track \"Guitar 1\" :4 0.6 r r r |");

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Duplicate, Rule = "#1-2" });

        string[] names = TrackSongs.Names(score);
        Assert.Equal(names.Length, names.Distinct().Count());
        Assert.Equal(["Guitar 2", "Guitar 2 (copy)", "Guitar 3", "Guitar 3 (copy)", "Guitar 1"], names);
    }

    [Fact]
    public void DuplicateGivesEveryTrackItsOwnName()
    {
        var score = TrackSongs.Build(TrackSongs.GuitarPart, TrackSongs.GuitarPart);

        var warnings = Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Duplicate, Rule = "Guitars", Copies = 2 });

        Assert.Equal(["Copy: 2 tracks are named \"Guitar\", so they are now \"Guitar 1\" and \"Guitar 2\"."], warnings);
        string[] names = TrackSongs.Names(score);
        Assert.Equal(6, names.Length);
        Assert.Equal(6, names.Distinct().Count());
        Assert.Equal(["Guitar 1", "Guitar 1 (copy 1)", "Guitar 1 (copy 2)", "Guitar 2", "Guitar 2 (copy 1)", "Guitar 2 (copy 2)"], names);
        Assert.All(score.Tracks, track => Assert.Equal([40, 60, 76], TrackSongs.SortedPitches(track)));
    }

    [Fact]
    public void SplitByRangesKeepsFrets()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings
        {
            Kind = TrackOperationKind.SplitByPitch,
            Rule = "#1",
            PitchRanges = "E1-B2, C3-B4, C5-",
        });

        Assert.Equal(["Guitar (E1-B2)", "Guitar (C3-B4)", "Guitar (C5-)", "Bass", "Drums"], TrackSongs.Names(score));
        Assert.Equal([1, 1, 1], score.Tracks.Take(3).Select(TrackSongs.NoteCount));
        var highNote = TrackSongs.Notes(score.Tracks[2]).Single();
        Assert.Equal(12, (int)highNote.Fret);
    }

    [Theory]
    // A snare flam and a hi-hat grace note before a kick.
    [InlineData("\\track \"Drums\" \\instrument percussion :8 36 42 38{gr} 38 42{gr} 36 38 r r r |", "D2")]
    // A high grace note before a low note.
    [InlineData("\\track \"Guitar\" :4 0.6 12.1{gr} 0.6 0.6 12.1 |", "C4")]
    public void SplitByPitch_LeavesNoEmptyGraceNote_AndKeepsEveryStart(string trackText, string splitNote)
    {
        var score = TrackSongs.Build(trackText);
        var before = NoteStarts(score.Tracks);

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "All", SplitNote = splitNote });

        Assert.Equal(2, score.Tracks.Count);
        Assert.DoesNotContain(score.Tracks.SelectMany(track => Core.Building.ScoreFacts.AllBeats(track)), beat => beat.GraceType != GraceType.None && beat.Notes.Count == 0);
        Assert.Equal(before, NoteStarts(score.Tracks));
    }

    private static List<(int Pitch, double Start)> NoteStarts(IEnumerable<Track> tracks) => tracks
        .SelectMany(TrackSongs.Notes)
        .Select(note => (DrumSounds.SoundingPitch(note), note.Beat.AbsolutePlaybackStart))
        .Order()
        .ToList();

    [Fact]
    public void SplitDrumsUsesDrumSoundNumber()
    {
        var score = TrackSongs.GuitarBassDrums();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "Drums", SplitNote = "D2" });

        Assert.Equal([36], TrackSongs.SortedPitches(score.Tracks[2]));
        Assert.Equal([38, 42], TrackSongs.SortedPitches(score.Tracks[3]));
    }

    [Fact]
    public void SplitNoteOutsideEveryRangeFails()
    {
        var score = TrackSongs.GuitarBassDrums();
        var operation = new TrackOperationSettings
        {
            Kind = TrackOperationKind.SplitByPitch,
            Rule = "Guitars",
            PitchRanges = "C3-B4",
        };

        Assert.Throws<TrackOperationException>(() => Run(score, operation));
    }

    [Theory]
    [InlineData(TrackOperationKind.Duplicate, "All", 0, "x", "C4", "", "")]
    [InlineData(TrackOperationKind.Rename, "All", 1, "", "C4", "", "")]
    [InlineData(TrackOperationKind.Reorder, "All", 1, "x", "C4", "", "Guitars, Flutes")]
    [InlineData(TrackOperationKind.SplitByPitch, "All", 1, "x", "H2", "", "")]
    [InlineData(TrackOperationKind.SplitByPitch, "All", 1, "x", "C4", "C5-, C3-B4", "")]
    [InlineData(TrackOperationKind.Remove, "Guitarz", 1, "x", "C4", "", "")]
    [InlineData(TrackOperationKind.Remove, "All", 1, "x", "C4", "", "")]
    [InlineData(TrackOperationKind.Remove, "Guitars, all", 1, "x", "C4", "", "")]
    [InlineData(TrackOperationKind.KeepOnly, "", 1, "x", "C4", "", "")]
    [InlineData(TrackOperationKind.Merge, "  ", 1, "x", "C4", "", "")]
    public void ValidateFindsProblems(
        TrackOperationKind kind, string rule, int copies, string replaceText, string splitNote, string ranges, string familyOrder)
    {
        var operation = new TrackOperationSettings
        {
            Kind = kind,
            Rule = rule,
            Copies = copies,
            ReplaceText = replaceText,
            SplitNote = splitNote,
            PitchRanges = ranges,
            FamilyOrder = familyOrder,
        };

        Assert.NotEqual("", TrackOperationRunner.Validate(operation));
        Assert.Throws<TrackOperationException>(() => Run(TrackSongs.GuitarBassDrums(), operation));
    }

    [Theory]
    [InlineData(TrackOperationKind.Merge)]
    [InlineData(TrackOperationKind.SplitByPitch)]
    [InlineData(TrackOperationKind.Duplicate)]
    public void ValidateAcceptsDefaults(TrackOperationKind kind)
    {
        Assert.Equal("", TrackOperationRunner.Validate(new TrackOperationSettings { Kind = kind }));
    }

    private static string Guitar(string name, string bars) => $"\\track \"{name}\" :4 {bars} |";

    private static IReadOnlyList<string> Merge(Score score) => Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

    private static int VoicesWithNotes(Bar bar) => bar.Voices.Count(voice => voice.Beats.Any(beat => beat.Notes.Count > 0));

    [Fact]
    public void Merge_TwoEqualGuitars_WritesTheVoiceOnce_AndSaysSo()
    {
        const string Bars = "0.6 2.6 3.6 3.6 | -.6 r r r";
        var score = TrackSongs.Build(Guitar("Guitar 1", Bars), Guitar("Guitar 2", Bars));

        var warnings = Merge(score);

        Assert.Equal(["Merge: Guitar 2 plays the same as Guitar 1 in 2 bars, which are written once."], warnings);
        Assert.All(score.Tracks[0].Staves[0].Bars, bar => Assert.Equal(1, VoicesWithNotes(bar)));
        Assert.Equal(5, TrackSongs.NoteCount(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void Merge_FiveGuitarsOfWhichThreeAreEqual_Fits()
    {
        var score = TrackSongs.Build(
            Guitar("G1", "0.6 r r r"), Guitar("G2", "0.6 r r r"), Guitar("G3", "0.6 r r r"), Guitar("G4", "2.6 r r r"), Guitar("G5", "3.6 r r r"));

        var warnings = Merge(score);

        Assert.Equal(3, VoicesWithNotes(Assert.Single(score.Tracks).Staves[0].Bars[0]));
        Assert.Equal(
            [
                "Merge: G2 plays the same as G1 in 1 bar, which is written once.", "Merge: G3 plays the same as G1 in 1 bar, which is written once.",
                "Merge: 2 notes share a string with another voice (bar 1). Check song lists them.",
            ],
            warnings);
    }

    [Fact]
    public void Merge_TheSameNotesWithABendInOne_StayTwoVoices()
    {
        var score = TrackSongs.Build(Guitar("A", "5.3 r r r"), Guitar("B", "5.3{b (0 4)} r r r"));

        var warnings = Merge(score);

        Assert.Equal(["Merge: 1 note is played by both tracks."], warnings);
        Assert.Equal(2, VoicesWithNotes(Assert.Single(score.Tracks).Staves[0].Bars[0]));
    }

    [Theory]
    [InlineData("r r r 5.3", "-.3 r r r", "-.3 r 7.3 r")]
    [InlineData("r r r 5.3{sl}", "7.3 r r r", "7.3 r 5.3 r")]
    [InlineData("r r r 5.3{h}", "7.3 r r r", "7.3 r 5.3 r")]
    public void Merge_ALinkOverTheBarLineIntoADifferentBar_KeepsBothEnds(string firstBar, string secondBar, string otherSecondBar)
    {
        var score = TrackSongs.Build(Guitar("A", $"{firstBar} | {secondBar}"), Guitar("B", $"{firstBar} | {otherSecondBar}"));
        var expected = Links(score.Tracks[0]).Concat(Links(score.Tracks[1])).Order().ToList();

        var warnings = Merge(score);

        Assert.Equal(["Merge: 2 notes are played by both tracks."], warnings);
        Assert.Equal(expected, Links(Assert.Single(score.Tracks)).Order());
        Assert.Equal(expected, Links(TrackSongs.RoundTrip(score).Tracks[0]).Order());
    }

    private static IReadOnlyList<string> Split(Score score, OperationTiming when) => TrackOperationRunner.Apply(
        score, [new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "All", SplitNote = "C4", When = when }], when);

    /// <summary>For each MIDI track with notes, in song order: its note numbers and whether the pitch wheel goes down on it.</summary>
    private static List<(string Notes, bool GlidesDown)> MidiNotes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks()
            .Where(chunk => chunk.Events.OfType<NoteOnEvent>().Any())
            .Select(chunk => (
                string.Join(" ", chunk.Events.OfType<NoteOnEvent>().Where(on => on.Velocity > 0).Select(on => (int)on.NoteNumber)),
                chunk.Events.OfType<PitchBendEvent>().Any(bend => bend.PitchValue < MiddleOfTheWheel)))];

    private const int MiddleOfTheWheel = 8192;

    [Theory]
    [InlineData(OperationTiming.BeforeSplit)]
    [InlineData(OperationTiming.AfterSplit)]
    public void Split_ALegatoSlideOverTheSplit_StrikesTheLowNotes_AndGlidesBetweenThem(OperationTiming when)
    {
        // C4 slides to B3, which slides on to A3.
        var score = TrackSongs.Build(Guitar("Guitar", "5.3{sl} 4.3{sl} 2.3 r"));

        var warnings = Split(score, when);

        // A3 is not struck again: B3 glides into it.
        Assert.Equal([("59", true), ("60", false)], MidiNotes(score));
        Assert.Equal(["Split by pitch: \"Guitar\": Dropped 1 slide or hammer-on that lost its next note."], warnings);
    }

    [Theory]
    [InlineData(OperationTiming.BeforeSplit)]
    [InlineData(OperationTiming.AfterSplit)]
    public void Split_AHammerOnOverTheSplit_LeavesNoMarkInTheSavedFile(OperationTiming when)
    {
        // C4 hammers to B3; D4 is the next high note on the string.
        var score = TrackSongs.Build(Guitar("Guitar", "5.3{h} 4.3 7.3 r"));

        var warnings = Split(score, when);

        var notes = TrackSongs.RoundTrip(score).Tracks.SelectMany(TrackSongs.Notes).ToList();
        Assert.Equal(3, notes.Count);
        Assert.All(notes, note => Assert.False(note.IsHammerPullOrigin || note.HammerPullOrigin is not null));
        Assert.Single(warnings);
    }

    [Fact]
    public void Split_ASlideInsideOneRange_IsUnchanged()
    {
        var score = TrackSongs.Build(Guitar("Guitar", "5.3{sl} 7.3 0.6 r"));

        var warnings = Split(score, OperationTiming.BeforeSplit);

        Assert.Empty(warnings);
        var high = TrackSongs.Notes(TrackSongs.RoundTrip(score).Tracks[1]).ToList();
        Assert.Equal(SlideOutType.Legato, high[0].SlideOutType);
        Assert.Same(high[0], high[1].SlideOrigin);
    }

    private static string[] ShortNames(Score score) => [.. score.Tracks.Select(track => track.ShortName)];

    [Fact]
    public void Rename_TheShortNameFollows_AndATrackThatIsNotHitKeepsItsOwn()
    {
        var score = TrackSongs.TwoGuitars();
        score.Tracks[0].ShortName = "Own";

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Rename, Rule = "All", ReplaceText = "Rhythm Guitar", WithText = "Lead" });

        Assert.Equal(["Own", "Lead"], ShortNames(score));
    }

    [Fact]
    public void MergeWithANewName_TheShortNameFollows()
    {
        var score = TrackSongs.TwoGuitars();

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All", NewName = "Lead" });

        Assert.Equal(["Lead"], ShortNames(score));
    }

    [Fact]
    public void Copy_GivesShortNamesThatDiffer_AndTheOriginalKeepsItsOwn()
    {
        var score = TrackSongs.Build(Guitar("Guitar", "0.6 r r r"), Guitar("Electric Guitar", "2.6 r r r"));
        string original = score.Tracks[1].ShortName;

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Duplicate, Rule = "All", Copies = 2 });

        Assert.Equal(["Guitar", "Guitar 1", "Guitar 2", original, "Electric 1", "Electric 2"], ShortNames(score));
    }

    [Fact]
    public void SplitByPitch_GivesShortNamesThatDiffer()
    {
        var score = TrackSongs.Build(Guitar("Bass", "0.6 5.3 r r"), Guitar("Electric Guitar", "0.6 5.3 r r"));

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "All", SplitNote = "C4" });

        // "Bass (Low)" fits in 10 letters; the longer names are cut and numbered where two would look the same.
        Assert.Equal(["Bass (Low)", "Bass (H...", "Electric 1", "Electric 2"], ShortNames(score));
    }

    private const string EmptyGuitar = "\\track \"A\" :1 r | r | r | r |";

    // Natural and artificial harmonic, a tie into a chord, a slide, a hammer-on and a tie over a bar line.
    private const string LinkedNotes =
        "\\track \"B\" :4 7.6{nh} 5.5{ah 12} 3.2 (5.3 -.2) | 7.4{sl} 9.4 5.3{h} 7.3 | r r r 3.2 | (5.3 -.2) r r r |";

    internal static Score LinkedNotesSong(string difference)
    {
        var score = TrackSongs.Build(EmptyGuitar, LinkedNotes);
        if (difference == "tuning")
        {
            Assert.True(new SetTuningCommand(1, [38, 45, 50, 55, 59, 64], 0, TuningKeep.Frets).Apply(score).Success);
        }
        else if (difference == "capo")
        {
            Assert.True(new SetCapoCommand(1, 2, TuningKeep.Frets).Apply(score).Success);
        }
        else
        {
            score.Tracks[difference == "source transposes" ? 1 : 0].Staves[0].TranspositionPitch = difference == "source transposes" ? -2 : 2;
        }

        return score;
    }

    /// <summary>Every note in time order: its place, sounding pitch and which links lead into it.</summary>
    internal static List<string> Links(Track track) =>
        [.. TrackSongs.Notes(track)
            .OrderBy(note => note.Beat.Voice.Bar.Index).ThenBy(note => note.Beat.Index).ThenBy(note => Core.Music.MusicReader.TieStart(note).RealValue)
            .Select(note => $"{note.Beat.Voice.Bar.Index}.{note.Beat.Index}:{(int)Core.Music.MusicReader.TieStart(note).RealValue}" +
                $"{(note.IsTieDestination ? " tied" : "")}{(note.HammerPullOrigin is null ? "" : " hammered")}{(note.SlideOrigin is null ? "" : " slid")}")];

    [Theory]
    [InlineData("tuning")]
    [InlineData("capo")]
    public void Merge_KeepsHarmonicsTiesSlidesAndHammerOns(string difference)
    {
        var score = LinkedNotesSong(difference);
        var expected = Links(score.Tracks[1]);

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        Assert.Equal(expected, Links(Assert.Single(score.Tracks)));
        Assert.Equal(expected, Links(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void Merge_MovesTheSecondNoteOfATrillWithItsNote()
    {
        var score = TrackSongs.Build("\\track \"A\" :1 r |", "\\track \"B\" :4 5.3{tr 7 16} r r r |");
        score.Tracks[0].Staves[0].TranspositionPitch = 2;
        static (int, int) Heard(Note note) => ((int)note.RealValue, (int)(note.TrillValue - note.Beat.Voice.Bar.Staff.TranspositionPitch));
        var expected = Heard(TrackSongs.Notes(score.Tracks[1]).Single());

        // A transposition set by hand is not in a Guitar Pro file, so the merge that works on the song itself is used.
        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);

        Assert.Equal(expected, Heard(TrackSongs.Notes(Assert.Single(score.Tracks)).Single()));
    }

    [Fact]
    public void Merge_RefusesAHarmonicTheFirstTrackCannotPlay_NamingBarAndNote()
    {
        var score = TrackSongs.Build("\\track \"A\" :1 r |", "\\track \"B\" \\tuning e4 b3 g3 d3 a2 d2 :4 12.6{nh} r r r |");

        var error = Assert.Throws<TrackOperationException>(() => Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" }));

        Assert.Contains("note D3 in bar 1", error.Message);
        Assert.Equal(2, score.Tracks.Count);
    }

    [Theory]
    [InlineData("\\tuning e4 b3 g3 d3 a2 d2")]
    [InlineData("\\instrument piano \\tuning piano")]
    public void Merge_AHarmonicTiedOverABarLine_StaysTiedAndSoundsTheSame(string firstTrack)
    {
        var score = TrackSongs.Build($"\\track \"A\" {firstTrack} :1 r | r |", "\\track \"B\" :4 r r r 5.6{nh} | -.6 r r r |");
        var expected = Links(score.Tracks[1]);

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        Assert.Equal(expected, Links(Assert.Single(score.Tracks)));
        Assert.Equal(expected, Links(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void Merge_AMutedNoteOnTheLowString_StaysOnItAtFretZero()
    {
        var score = TrackSongs.Build("\\track \"A\" :1 r |", "\\track \"B\" \\tuning e4 b3 g3 d3 a2 d2 :4 x.6 r r r |");

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        var note = TrackSongs.Notes(Assert.Single(score.Tracks)).Single();
        Assert.Equal((true, 1, 0), (note.IsDead, (int)note.String, (int)note.Fret));
    }

    [Theory]
    [InlineData("\\tuning G2 D2 A1 E1", "\\tuning G2 D2 A1 E1 B0")]
    [InlineData("\\tuning G2 D2 A1 E1", "\\tuning C3 G2 D2 A1 E1 B0")]
    [InlineData("\\tuning G2 D2 A1 E1 B0", "\\tuning G2 D2 A1 E1")]
    public void Merge_ABassWithAnotherNumberOfStrings_KeepsStringsAndFrets(string moving, string first)
    {
        var score = TrackSongs.Build($"\\track \"A\" \\instrument 33 {first} :1 r |", $"\\track \"B\" \\instrument 33 {moving} :4 5.4 3.3 7.2 2.1 |");
        static List<(int, int)> Places(Track track) => [.. TrackSongs.Notes(track).Select(note => ((int)note.StringTuning, (int)note.Fret))];
        var expected = Places(score.Tracks[1]);

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" });

        Assert.Equal(expected, Places(Assert.Single(score.Tracks)));
    }

    /// <summary>The tracks of a part carry their number of the song, as the part builder remembers it.</summary>
    private static Score Numbered(Score score, int firstNumber = 1)
    {
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            Core.Music.SongTrackNumbers.Remember(score.Tracks[index], firstNumber + index);
        }

        return score;
    }

    [Fact]
    public void ACopyMadeEarlier_IsNotHitByTheNumberOfAnotherTrack()
    {
        var score = Numbered(TrackSongs.GuitarBassDrums());

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Duplicate, Rule = "#1" });
        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "#2" });

        Assert.Equal(["Guitar", "Guitar (copy)", "Drums"], TrackSongs.Names(score));
    }

    [Fact]
    public void AMergedTrack_KeepsTheNumberOfTheFirstMergedTrack()
    {
        var score = Numbered(TrackSongs.Build(
            TrackSongs.BassTrack + " :4 0.4 3.4 r r |", "\\track \"Guitar\" :4 0.6 r r r |", "\\track \"Rhythm Guitar\" :4 3.5 r r r |"), 2);

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "#3, #4" });
        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "#2" });

        Assert.Equal(["Guitar"], TrackSongs.Names(score));
    }

    [Theory]
    [InlineData("#2", "Guitar (Low)|Guitar (High)|Drums")]
    [InlineData("#1", "Bass|Drums")]
    public void TheHalvesOfASplitTrack_HaveItsNumber(string removed, string names)
    {
        var score = Numbered(TrackSongs.GuitarBassDrums());

        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "#1", SplitNote = "C4" });
        Run(score, new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = removed });

        Assert.Equal(names.Split('|'), TrackSongs.Names(score));
    }

    // Bar 9 of "Hells Bells": a low A string rings under higher notes, the last D4 is held over one eighth.
    private const string Ringing = "\\title \"T\" . \\track \"G\" :8 0.5{lr} 5.2{lr} 2.3{lr} 3.2{lr} -.2{lr} 2.3{lr} 0.5{lr} 2.3{lr} |";

    private static readonly string[] RingingLow = ["45", "t45", "t45 57", "t45 t57", "t45 t57", "t45 57", "45", "57"];
    private static readonly string[] RingingHigh = ["r", "64", "t64", "62", "t62", "r", "r", "r"];

    /// <summary>Each beat of the track's first voices: its pitches low to high, "t" before a held one, or r.</summary>
    private static string[] Held(Track track) =>
        [.. track.Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Notes.Count == 0 ? "r" : string.Join(" ",
            beat.Notes.OrderBy(note => note.RealValue).Select(note => (note.IsTieDestination ? "t" : "") + (int)note.RealValue)))];

    private static List<(int Pitch, long Length)> MidiLengths(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).ThenBy(note => (int)note.NoteNumber)
            .Select(note => ((int)note.NoteNumber, note.Length))];

    [Fact]
    public void SplitByPitch_HoldsALetRingNoteOverTheBeatsTheSplitEmptied()
    {
        var score = TestSongs.FromAlphaTex(Ringing);

        Split(score, OperationTiming.BeforeSplit);

        Assert.Equal(RingingLow, Held(score.Tracks[0]));
        Assert.Equal(RingingHigh, Held(score.Tracks[1]));
        Assert.All(TrackSongs.Notes(score.Tracks[0]).Where(note => note.IsTieDestination), note => Assert.True(note.IsLetRing));
        var lengths = MidiLengths(score);
        Assert.Contains((45, 2880L), lengths);
        Assert.Contains((64, 960L), lengths);
        Assert.Contains((62, 960L), lengths);
        Assert.Equal(RingingLow, Held(TrackSongs.RoundTrip(score).Tracks[0]));
    }

    [Fact]
    public void ChordByPitchInTheEditor_GivesTheNotesOfTheBatchSplit_AndUndoGivesTheOldBytes()
    {
        var score = TestSongs.FromAlphaTex(Ringing);
        var before = Editing.EditTestHelper.SavedContent(score);
        var command = new SplitChordByPitchCommand(0, 60);

        Assert.True(command.Apply(score).Success);

        Assert.Equal(RingingLow, Held(score.Tracks[0]));
        Assert.Equal(RingingHigh, Held(score.Tracks[1]));
        command.Undo(score);
        Assert.Equal(before, Editing.EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("0.5{lr} 5.2 5.2 5.2", "45 t45 t45 t45")]
    [InlineData("0.5 5.2 5.2 5.2", "45 r r r")]
    [InlineData("0.5{lr pm} 5.2 5.2 5.2", "45 r r r")]
    [InlineData("0.5{lr st} 5.2 5.2 5.2", "45 r r r")]
    [InlineData("x.5{lr} 5.2 5.2 5.2", "45 r r r")]
    [InlineData("0.5{lr b (0 4)} 5.2 5.2 5.2", "45 r r r")]
    [InlineData("0.5{lr sod} 5.2 5.2 5.2", "45 r r r")]
    [InlineData("0.5{lr h} 5.2 2.5 5.2", "45 r 47 r")]
    [InlineData("0.5{lr} -.5 5.2 5.2", "45 t45 r r")]
    [InlineData("0.5{lr} r 5.2 r", "45 r r r")]
    [InlineData("5.2 5.2 0.5{lr} 5.2 | 5.2 5.2 5.2 5.2", "r r 45 t45 r r r r")]
    [InlineData("0.5{lr} :8 5.2{tu 3} 5.2{tu 3} 5.2{tu 3} :4 5.2 5.2", "45 t45 t45 t45 t45 t45")]
    [InlineData("0.5{lr gr} 5.2 5.2 5.2 5.2", "45 r r r r")]
    [InlineData("0.5{lr} 5.2 5.2{gr} 5.2 5.2", "45 t45 t45 t45")]
    [InlineData("0.5{lr} 5.2 2.3{gr} 5.2 5.2", "45 t45 57 r r")]
    public void SplitByPitch_HoldsOnlyNotesThatRing_AndNeverOverTheBarLine(string bars, string low)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :4 {bars} |");

        Split(score, OperationTiming.BeforeSplit);

        Assert.Equal(low, string.Join(" ", Held(score.Tracks[0])));
    }

    [Fact]
    public void SplitByPitch_HoldsAHarmonicWithItsSign()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 12.5{lr nh} 5.2 5.2 5.2 |");

        Split(score, OperationTiming.BeforeSplit);

        Assert.Equal(["57", "t57", "t57", "t57"], Held(score.Tracks[0]));
        Assert.All(TrackSongs.Notes(score.Tracks[0]), note => Assert.Equal(HarmonicType.Natural, note.HarmonicType));
    }

    [Fact]
    public void SplitByPitch_HoldsALetRingNoteInItsOwnVoice()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\voice :4 0.5{lr} 5.2 5.2 5.2 | \\voice :1 5.1 |");

        Split(score, OperationTiming.BeforeSplit);

        Assert.Equal(["45", "t45", "t45", "t45"], Held(score.Tracks[0]));
        Assert.DoesNotContain(TrackSongs.Notes(score.Tracks[1]), note => note.IsTieDestination);
    }

    [Fact]
    public void SplitByPitch_OfAKeyboardTrack_StopsBeforeTheSamePitchStruckAgain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument piano :4 c3{lr} c5 c3 c5 |");

        Split(score, OperationTiming.BeforeSplit);

        Assert.Equal(["48", "t48", "48", "r"], Held(score.Tracks[0]));
        Assert.Equal(["r", "72", "r", "72"], Held(score.Tracks[1]));
    }

    [Fact]
    public void SplitByPitch_OfDrums_WritesNoHeldHit()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 49{lr} 36 36 36 |");

        TrackOperationRunner.Apply(
            score, [new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "All", SplitNote = "C3" }], OperationTiming.BeforeSplit);

        Assert.Equal(2, score.Tracks.Count);
        Assert.DoesNotContain(score.Tracks.SelectMany(TrackSongs.Notes), note => note.IsTieDestination);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// What a copied roll note takes along: the marks of its beat and its tied pieces (R1-C10-007), and a note that goes to a track of another kind is
/// written anew for that kind (R2-B11-002).
/// </summary>
public class RollTrackCopyTests
{
    private const int Quarter = 960;
    private const int BarTicks = 4 * Quarter;
    private const string Header = "\\title \"T\" . ";
    private const string FourNotes = Header + ":4 0.6 2.6 3.6 5.6 | r r r r |";

    private const string GuitarPianoDrums = Header + "\\track \"G\" :4 3.6 5.5 r r | r r r r | "
        + "\\track \"P\" \\instrument piano \\tuning piano :1 r | r | "
        + "\\track \"D\" \\instrument percussion r.1 | r.1 |";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    private static RollModel ModelOf(Score score, int track = 0) => RollModel.Build(score, track, 0);

    private static List<RollNote> Sorted(Score score, int track) =>
        [.. ModelOf(score, track).NotesIn(0, ModelOf(score, track).Time.SongEnd + 1, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

    private static List<SelectedItem> PickAll(Score score, int track = 0) => [.. Sorted(score, track).Select(note => note.Item)];

    /// <summary>Every note of the track as "start+soundLength:pitch", in time order.</summary>
    private static string Text(Score score, int track) => string.Join(" ", Sorted(score, track).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

    private static List<Note> Notes(Score score, int track) =>
        [.. score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)];

    private static IReadOnlyList<RollClipboardNote> CopyAll(Score score, int track = 0) => RollOperations.Copy(score, ModelOf(score, track), PickAll(score, track));

    private static void Apply(Score score, IEditCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    private static RollChangeCommand PasteCommandFor(Score score, int track, IReadOnlyList<RollClipboardNote> clipboard, long tick = 0)
    {
        var made = RollOperations.PasteAt(ModelOf(score, track), clipboard, tick);
        Assert.False(made.IsRefused, made.Refusal);
        return made.Command!;
    }

    // ----- The marks of the beat (R1-C10-007) -----

    private static Score SongWithBeatMarks()
    {
        var score = Song(FourNotes);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Tap = true;
        beats[0].PickStroke = PickStroke.Down;
        beats[0].Golpe = GolpeType.Finger;
        beats[1].TremoloSpeed = Duration.Eighth;
        beats[1].Fade = FadeType.FadeIn;
        beats[1].WahPedal = WahPedal.Closed;
        beats[2].Slap = true;
        beats[2].Rasgueado = Rasgueado.Ii;
        beats[2].PreferredBeamDirection = AlphaTab.Rendering.Utils.BeamDirection.Down;
        beats[3].Pop = true;
        beats[3].WhammyBarType = WhammyType.Dive;
        beats[3].WhammyBarPoints = new List<BendPoint> { new(0, 0), new(60, -4) };
        beats[3].BrushType = BrushType.BrushUp;
        beats[3].Vibrato = VibratoType.Wide;
        return score;
    }

    private static List<string> Marks(Score score, int track, int bar) =>
        [.. score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
            $"{beat.Tap}/{beat.Slap}/{beat.Pop}/{beat.PickStroke}/{beat.TremoloSpeed}/{beat.Fade}/{beat.WhammyBarType}/"
            + string.Join(",", beat.WhammyBarPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? [])
            + $"/{beat.BrushType}/{beat.Vibrato}/{beat.Golpe}/{beat.Rasgueado}/{beat.WahPedal}/{beat.PreferredBeamDirection}")];

    [Fact]
    public void CutAndPaste_KeepEveryMarkOfTheBeat_AlsoAfterSaveAndOpen_AndUndoRestores()
    {
        var score = SongWithBeatMarks();
        var marks = Marks(score, 0, 0);
        var savedMarks = Marks(TestSongs.RoundTrip(score), 0, 0);
        var clipboard = CopyAll(score);
        Apply(score, new RollChangeCommand(0, 0, 0, PickAll(score), [], "Cut notes"));
        EditTestHelper.AssertUndoRestoresBytes(score, PasteCommandFor(score, 0, clipboard, BarTicks));

        Apply(score, PasteCommandFor(score, 0, clipboard, BarTicks));

        Assert.Equal(marks, Marks(score, 0, 1));
        Assert.Equal(savedMarks, Marks(TestSongs.RoundTrip(score), 0, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoveToTrackAndCopyToTracks_KeepEveryMarkOfTheBeat(bool isCopy)
    {
        var score = Song(FourNotes.Replace(":4 0.6", "\\track \"A\" :4 0.6", StringComparison.Ordinal) + " \\track \"B\" r.1 | r.1 |");
        var marked = SongWithBeatMarks();
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        for (int index = 0; index < beats.Count; index++)
        {
            var source = marked.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[index];
            (beats[index].Tap, beats[index].Slap, beats[index].Pop, beats[index].PickStroke) = (source.Tap, source.Slap, source.Pop, source.PickStroke);
            (beats[index].TremoloSpeed, beats[index].Golpe) = (source.TremoloSpeed, source.Golpe);
        }

        var marks = Marks(score, 0, 0);
        IEditCommand command = isCopy
            ? RollOperations.CopyToTracks(score, ModelOf(score), PickAll(score), [1]).Command!
            : RollOperations.MoveToTrack(score, ModelOf(score), PickAll(score), 1).Command!;

        Apply(score, command);

        Assert.Equal(marks, Marks(score, 1, 0));
    }

    [Fact]
    public void PasteAt_OfATiedNote_KeepsTheBendOfItsTiedPiece()
    {
        var score = Song(Header + ":4 r r r 5.2 | -.2{b (0 4)} r r r | r r r r | r r r r |");
        var clipboard = CopyAll(score);

        Apply(score, PasteCommandFor(score, 0, clipboard, (2 * BarTicks) + (3 * Quarter)));

        var tied = score.Tracks[0].Staves[0].Bars[3].Voices[0].Beats[0].Notes[0];
        Assert.True(tied.IsTieDestination);
        Assert.Equal([0, 4], tied.BendPoints!.Select(point => (int)point.Value));
    }

    // ----- Another kind of track (R2-B11-002) -----

    private static void AssertPianoNotes(Score score)
    {
        Assert.Equal($"0+{Quarter}:43 {Quarter}+{Quarter}:50", Text(score, 1));
        Assert.All(Notes(score, 1), note => Assert.False(note.IsStringed));
        Assert.Equal([43, 50], Notes(score, 1).Select(note => (int)note.RealValue));
    }

    [Theory]
    [InlineData("paste")]
    [InlineData("move")]
    [InlineData("copy")]
    public void GuitarNotes_InAPianoTrack_KeepEverySoundingPitch_AndSurviveASave(string way)
    {
        var score = Song(GuitarPianoDrums);
        IEditCommand command = way switch
        {
            "move" => RollOperations.MoveToTrack(score, ModelOf(score), PickAll(score), 1).Command!,
            "copy" => RollOperations.CopyToTracks(score, ModelOf(score), PickAll(score), [1]).Command!,
            _ => PasteCommandFor(score, 1, CopyAll(score)),
        };
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Apply(score, command);

        AssertPianoNotes(score);
        AssertPianoNotes(TestSongs.RoundTrip(score));
    }

    [Fact]
    public void PianoNotes_InAGuitarTrack_AreOnStringsAndSoundTheSame()
    {
        var score = Song(Header + "\\track \"P\" \\instrument piano \\tuning piano :4 g2 d3 r r | r r r r | \\track \"G\" r.1 | r.1 |");

        Apply(score, PasteCommandFor(score, 1, CopyAll(score)));

        Assert.Equal($"0+{Quarter}:43 {Quarter}+{Quarter}:50", Text(score, 1));
        Assert.All(Notes(score, 1), note => Assert.True(note.IsStringed));
    }

    [Fact]
    public void PianoNotes_InATrackWithAnotherTransposition_SoundTheSame()
    {
        const string Piano = "\\instrument piano \\tuning piano ";
        var score = Song(Header + $"\\track \"P\" {Piano}:4 g2 d3 r r | r r r r | \\track \"C\" {Piano}:4 r r r r | r r r r |");
        score.Tracks[1].Staves[0].TranspositionPitch = -12;

        Apply(score, PasteCommandFor(score, 1, CopyAll(score)));

        AssertPianoNotes(score);

        // A .gp file has no place for a sounding transposition (alphaTab's writer drops it), so only the written notes, an octave down, come back.
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(0, reopened.Tracks[1].Staves[0].TranspositionPitch);
        Assert.Equal([31, 38], Notes(reopened, 1).Select(note => (int)note.RealValue));
    }

    private static void SetKit(Score score, int track, params (int Id, int Sound)[] drums)
    {
        var kit = score.Tracks[track].PercussionArticulations;
        kit.Clear();
        foreach (var (id, sound) in drums)
        {
            kit.Add(new InstrumentArticulation { Id = id, OutputMidiNumber = sound });
        }
    }

    private static List<int> DrumIds(Score score, int track) =>
        [.. Notes(score, track).Select(note => (int)score.Tracks[track].PercussionArticulations[(int)note.PercussionArticulation].Id)];

    [Fact]
    public void GuitarNotes_InADrumTrack_BecomeTheDrumsOfTheirNumbers()
    {
        var score = Song(GuitarPianoDrums.Replace("3.6 5.5", "2.6 9.6", StringComparison.Ordinal));
        SetKit(score, 2, (36, 36), (42, 42), (49, 49));
        var command = PasteCommandFor(score, 2, CopyAll(score));
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Apply(score, command);

        Assert.Equal([42, 49], DrumIds(score, 2));
        Assert.All(Notes(score, 2), note => Assert.True(note.IsPercussion));
        Assert.Equal([42, 49], Notes(TestSongs.RoundTrip(score), 2).Select(MusicReader.SoundingPitch));
    }

    [Fact]
    public void AGuitarNote_WhoseNumberTheKitLacks_IsRefusedWithTheNumber()
    {
        var score = Song(GuitarPianoDrums);
        SetKit(score, 2, (36, 36));
        var before = EditTestHelper.SavedContent(score);

        var result = PasteCommandFor(score, 2, CopyAll(score)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("43", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private const string TwoDrumTracks = Header + "\\track \"D\" \\instrument percussion :4 36 46 r r | r r r r | \\track \"E\" \\instrument percussion r.1 | r.1 |";

    /// <summary>A kick and a half-open hi-hat (92, which plays 46) in the first track; the second lists its drums in another order.</summary>
    private static Score SongWithTwoKits()
    {
        var score = Song(TwoDrumTracks);
        SetKit(score, 0, (36, 36), (46, 46), (92, 46));
        SetKit(score, 1, (46, 46), (92, 46), (36, 36));
        var notes = Notes(score, 0);
        notes[0].PercussionArticulation = 0;
        notes[1].PercussionArticulation = 2;
        return score;
    }

    [Fact]
    public void DrumHits_InATrackWithAnotherKitOrder_KeepTheirDrums()
    {
        var score = SongWithTwoKits();
        var command = PasteCommandFor(score, 1, CopyAll(score));
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Apply(score, command);

        Assert.Equal([36, 92], DrumIds(score, 1));
        Assert.Equal([36, 46], Notes(TestSongs.RoundTrip(score), 1).Select(MusicReader.SoundingPitch));
    }

    [Fact]
    public void DrumHits_InAPianoTrack_AreRefused()
    {
        var score = Song(TwoDrumTracks + " \\track \"P\" \\instrument piano \\tuning piano :1 r | r |");

        var made = RollOperations.PasteAt(ModelOf(score, 2), CopyAll(score), 0);

        Assert.True(made.IsRefused);
        Assert.Contains("Drum notes are drum sounds", made.Refusal);
    }

    // ----- Notes of the same pitch and start on a track without strings -----

    private const string TwoPianos = Header + "\\track \"A\" \\instrument piano \\tuning piano :4 c4 e4 r r | r r r r | "
        + "\\track \"B\" \\instrument piano \\tuning piano :4 c4 r r r | r r r r |";

    private const string TwoEqualPianos = Header + "\\track \"A\" \\instrument piano \\tuning piano :4 c4 e4 r r | "
        + "\\track \"B\" \\instrument piano \\tuning piano :4 c4 e4 r r |";

    [Theory]
    [InlineData(TwoPianos, "1 note was not written twice, because the same note was there already.")]
    [InlineData(TwoEqualPianos, "2 notes were not written twice, because the same note was there already.")]
    public void MoveToTrack_OntoTheSameNotes_SaysHowMany_AndOneUndoBringsBothTracksBack(string song, string sentence)
    {
        var score = Song(song);
        var before = EditTestHelper.SavedContent(score);

        var made = RollOperations.MoveToTrack(score, ModelOf(score), PickAll(score), 1);
        Apply(score, made.Command!);

        Assert.Equal(sentence, made.Skipped);
        Assert.Equal("", Text(score, 0));
        Assert.Equal(2, Sorted(score, 1).Count);
        Assert.Equal(Sorted(score, 1).Select(note => note.Pitch), Sorted(TestSongs.RoundTrip(score), 1).Select(note => note.Pitch));
        made.Command!.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void CopyToTracks_OntoASharedNote_SaysHowMany()
    {
        var score = Song(TwoPianos);

        var made = RollOperations.CopyToTracks(score, ModelOf(score), PickAll(score), [1]);
        Apply(score, made.Command!);

        Assert.Equal("1 note was not written twice, because the same note was there already.", made.Skipped);
        Assert.Equal(2, Sorted(score, 1).Count);
    }

    [Fact]
    public void TheSameNoteOnTwoStrings_BecomesOneNoteOnThePiano()
    {
        var score = Song(GuitarPianoDrums.Replace("3.6 5.5", "(5.5 0.4)", StringComparison.Ordinal));

        var made = RollOperations.PasteAt(ModelOf(score, 1), CopyAll(score), 0);
        Apply(score, made.Command!);

        Assert.Equal(1, made.Joined);
        Assert.Equal($"0+{Quarter}:50", Text(score, 1));
    }

    private const string PianoHoldsTheNote = Header + "\\track \"G\" :2 3.6 r | r r r r | \\track \"P\" \\instrument piano \\tuning piano :4 g2 r r r | r r r r |";

    [Fact]
    public void MoveToTrack_OntoTheSameNote_LengthensTheNoteThatStandsThere()
    {
        var score = Song(PianoHoldsTheNote);
        var command = RollOperations.MoveToTrack(score, ModelOf(score), PickAll(score), 1).Command!;
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Apply(score, command);

        Assert.Equal("", Text(score, 0));
        Assert.Equal($"0+{2 * Quarter}:43", Text(score, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NotesThatAreAllThereAlready_AreOnlyTakenOutByAMove_AndACopyIsRefused(bool isCopy)
    {
        var score = Song(PianoHoldsTheNote.Replace(":2 3.6 r", ":4 3.6 r r r", StringComparison.Ordinal));
        string piano = Text(score, 1);

        if (isCopy)
        {
            var copy = RollOperations.CopyToTracks(score, ModelOf(score), PickAll(score), [1]);
            Assert.Null(copy.Command);
            Assert.Contains("already", copy.Refusal);
            return;
        }

        var command = RollOperations.MoveToTrack(score, ModelOf(score), PickAll(score), 1).Command!;
        EditTestHelper.AssertUndoRestoresBytes(score, command);
        Apply(score, command);
        Assert.Equal("", Text(score, 0));
        Assert.Equal(piano, Text(score, 1));
    }

    /// <summary>Guards what already works: a hit moved in its own track keeps its drum, and so do the other hits of the bar.</summary>
    [Fact]
    public void AKickMovedInItsBar_LeavesTheHalfOpenHiHatAsItIs()
    {
        var score = SongWithTwoKits();
        var kick = Sorted(score, 0)[0];

        Apply(score, new RollChangeCommand(0, 0, 0, [kick.Item], [new RollNoteChange(2 * Quarter, kick.WrittenTicks, kick.SoundTicks, kick.Pitch, kick.Item)], "Move"));

        Assert.Equal([92, 36], DrumIds(score, 0));
    }

    // ----- A longer note of the same pitch in the other track (R1-C10-010) -----

    private const string LongNoteInTheWay = Header + "\\track \"G\" :4 r r 3.5 r | r r r r | \\track \"H\" :1 3.5 | r |";
    private const string LongNoteOnPiano = Header + "\\track \"G\" :4 r r 3.5 r | r r r r | \\track \"P\" \\instrument piano \\tuning piano :1 C3 | r |";

    [Theory]
    [InlineData(LongNoteInTheWay)]
    [InlineData(LongNoteOnPiano)]
    public void MoveAndCopy_ShortenALongerNoteOfTheSamePitchInTheOtherTrack(string alphaTex)
    {
        var score = Song(alphaTex);
        var move = RollOperations.MoveToTrack(score, ModelOf(score), PickAll(score), 1);
        Assert.Equal("", move.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(score, move.Command!);
        var copy = RollOperations.CopyToTracks(score, ModelOf(score), PickAll(score), [1]);
        Assert.Equal("", copy.Refusal);

        Apply(score, copy.Command!);

        Assert.Equal($"0+{2 * Quarter}:48 {2 * Quarter}+{Quarter}:48", Text(score, 1));
        Assert.Equal($"{2 * Quarter}+{Quarter}:48", Text(score, 0));
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class ClipboardTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TrackA = "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 | ";
    private const string TrackB = "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | r.4 r.4 r.4 r.4 | ";
    private const string TrackC = "\\track \"C\" :4 3.6.4 3.6.4 3.6.4 3.6.4 | r.4 r.4 r.4 r.4 | ";
    private const string TwoBars = "0.6.4 2.6.8 3.6.8 5.6.4 0.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
    private const string Chords = "\\title \"T\" . :4 (0.6 2.5) 3.6 5.6 0.6 | 7.6 7.6 7.6 7.6 |";
    private static readonly int[] Ukulele = [67, 60, 64, 69];
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    /// <summary>How many beats (chords or rests) a copy holds.</summary>
    private static int BeatsIn(ClipboardContent copy) => copy.Groups.Sum(group => group.Beats.Count);

    private static SelectedItem Whole(int track, int bar, int beat) => new(new BeatPosition(track, 0, bar, 0, beat), null);

    private static List<SelectedItem> WholeBar(int track, int bar, int beats) => Enumerable.Range(0, beats).Select(beat => Whole(track, bar, beat)).ToList();

    private static PasteCommand PasteOf(string song, List<SelectedItem> items, BeatPosition cursor)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), items, out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, cursor);
    }

    private static void ProvePaste(string song, List<SelectedItem> items, BeatPosition cursor, string expectedSong)
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), PasteOf(song, items, cursor), expectedSong);
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), PasteOf(song, items, cursor));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), PasteOf(song, items, cursor));
    }

    private static void AssertRefusedWith(string song, PasteCommand command, string startOfSentence)
    {
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith(startOfSentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private const string SwingSentence = "The copied bars and these bars do not have the same swing sign, so the pasted music now plays with the swing of these bars.";
    private const string RepeatSentence = "The repeat signs and endings of the copied bars were not pasted, so this part plays once.";
    private const string TwoTracksOfTwoBars = "\\title \"T\" . " + TrackA + TrackB;

    private static Score WithSwing(TripletFeel first, TripletFeel second)
    {
        var score = TestSongs.FromAlphaTex(TwoTracksOfTwoBars);
        score.MasterBars[0].TripletFeel = first;
        score.MasterBars[1].TripletFeel = second;
        return score;
    }

    private static (EditResult Result, Score Score) PasteBars(Score from, Score into, List<SelectedItem> items, int atBar)
    {
        var copied = ClipboardContent.Copy(from, items, out string problem);
        Assert.Equal("", problem);
        var result = new PasteCommand(copied!, new BeatPosition(0, 0, atBar, 0, 0)).Apply(into);
        Assert.True(result.Success, result.Message);
        return (result, into);
    }

    private static List<TripletFeel> Feels(Score score) => [.. score.MasterBars.Select(bar => bar.TripletFeel)];

    [Theory]
    [InlineData(TripletFeel.Triplet8th, TripletFeel.NoTripletFeel)]
    [InlineData(TripletFeel.NoTripletFeel, TripletFeel.Triplet8th)]
    public void Paste_PastTheEnd_GivesNewBarsTheSwingSignOfTheCopiedBar_AndUndoTakesThemAway(TripletFeel copied, TripletFeel there)
    {
        var target = WithSwing(there, there);
        var content = ClipboardContent.Copy(WithSwing(copied, copied), WholeBar(0, 0, 4), out _)!;
        var command = new PasteCommand(content, new BeatPosition(0, 0, 2, 0, 0));
        var before = EditTestHelper.SavedContent(target);

        var result = command.Apply(target);

        Assert.True(result.Success, result.Message);
        Assert.Equal([there, there, copied], Feels(target));
        command.Undo(target);
        Assert.Equal(before, EditTestHelper.SavedContent(target));
    }

    [Fact]
    public void Paste_OverBarsWithAnotherSwingSign_KeepsTheirsAndSaysSo()
    {
        var (result, target) = PasteBars(WithSwing(TripletFeel.Triplet8th, TripletFeel.Triplet8th),
            WithSwing(TripletFeel.NoTripletFeel, TripletFeel.NoTripletFeel), WholeBar(0, 0, 4), 1);

        Assert.Equal(SwingSentence, result.Message);
        Assert.Equal([TripletFeel.NoTripletFeel, TripletFeel.NoTripletFeel], Feels(target));
    }

    [Fact]
    public void Paste_WithTheSameSwingSign_OrOnlySomeBeatsOfABar_SaysNothing()
    {
        var swung = WithSwing(TripletFeel.Triplet8th, TripletFeel.Triplet8th);
        var straight = WithSwing(TripletFeel.NoTripletFeel, TripletFeel.NoTripletFeel);

        Assert.Equal("", PasteBars(swung, WithSwing(TripletFeel.Triplet8th, TripletFeel.Triplet8th), WholeBar(0, 0, 4), 1).Result.Message);
        Assert.Equal("", PasteBars(swung, straight, WholeBar(0, 0, 2), 1).Result.Message);
    }

    private static Score Repeated()
    {
        var score = TestSongs.FromAlphaTex(TwoTracksOfTwoBars);
        score.MasterBars[0].IsRepeatStart = true;
        score.MasterBars[0].AlternateEndings = 1;
        score.MasterBars[0].RepeatCount = 2;
        score.MasterBars[1].AlternateEndings = 2;
        return score;
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    public void Paste_OfBarsWithRepeatSignsAndEndings_SaysThatTheSignsDidNotComeAlong(int trackCount, bool isSameSong)
    {
        var from = Repeated();
        var into = isSameSong ? from : TestSongs.FromAlphaTex(TwoTracksOfTwoBars);
        var items = Enumerable.Range(0, trackCount).SelectMany(track => Enumerable.Range(0, 2).SelectMany(bar => WholeBar(track, bar, 4))).ToList();

        var (result, target) = PasteBars(from, into, items, 2);

        Assert.Equal(RepeatSentence, result.Message);
        Assert.All(target.MasterBars.Skip(2), bar => Assert.False(bar.IsRepeatStart || bar.IsRepeatEnd || bar.AlternateEndings != 0));
    }

    [Fact]
    public void Paste_OfBarsWithoutSigns_OrOnlySomeBeats_SaysNothingAboutRepeats()
    {
        var plain = TestSongs.FromAlphaTex(TwoTracksOfTwoBars);

        Assert.Equal("", PasteBars(plain, TestSongs.FromAlphaTex(TwoTracksOfTwoBars), WholeBar(0, 0, 4), 1).Result.Message);
        Assert.Equal("", PasteBars(Repeated(), TestSongs.FromAlphaTex(TwoTracksOfTwoBars), WholeBar(0, 0, 2), 1).Result.Message);
    }

    [Fact]
    public void Paste_InOneTrack_KeepsNotesAndLengthsOverTheBeatsItCovers()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.8 3.6.8 5.6.4 0.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, [Whole(0, 0, 1), Whole(0, 0, 2)], new BeatPosition(0, 0, 1, 0, 1),
            Song("0.6.4 2.6.8 3.6.8 5.6.4 0.6.4 | 7.6.4 2.6.8 3.6.8 7.6.4 7.6.4 |"));
    }

    [Fact]
    public void Paste_LeavesRestsWhenTheCopyIsShorterThanTheBeatsItCovers()
    {
        // One eighth over a quarter: the other eighth of the quarter becomes a rest, so later notes keep their time.
        const string song = "\\title \"T\" . :4 0.6.8 2.6.8 3.6.4 5.6.2 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, [Whole(0, 0, 0)], new BeatPosition(0, 0, 1, 0, 2), Song("0.6.8 2.6.8 3.6.4 5.6.2 | 7.6.4 7.6.4 0.6.8 r.8 7.6.4 |"));
    }

    [Fact]
    public void Paste_PastTheEnd_AddsBarsAndUndoTakesThemAway()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, [.. WholeBar(0, 0, 4), .. WholeBar(0, 1, 4)], new BeatPosition(0, 0, 1, 0, 0),
            Song("0.6.4 2.6.4 3.6.4 5.6.4 | 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |"));
    }

    [Fact]
    public void Paste_AcrossTracks_PutsEachCopiedTrackOnTheNextTrack()
    {
        const string song = Header + TrackA + TrackB + TrackC;
        const string expected = Header + TrackA + "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | 0.6.4 2.6.4 3.6.4 5.6.4 | "
            + "\\track \"C\" :4 3.6.4 3.6.4 3.6.4 3.6.4 | 2.6.4 2.6.4 2.6.4 2.6.4 | ";
        var items = new List<SelectedItem>([.. WholeBar(0, 0, 4), .. WholeBar(1, 0, 4)]);

        ProvePaste(song, items, new BeatPosition(1, 0, 1, 0, 0), expected);
    }

    [Fact]
    public void Paste_IntoOtherStrings_KeepsEveryPitchAndSavesTheSame()
    {
        const string song = Header + TrackA + "\\track \"B\" :4 r.4 r.4 r.4 r.4 | r.4 r.4 r.4 r.4 | ";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetTuningCommand(1, DropD, 0, TuningKeep.Sound).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), WholeBar(0, 0, 4), out _);

        var command = new PasteCommand(copied!, new BeatPosition(1, 0, 1, 0, 0));
        Assert.True(command.Apply(score).Success);

        var pitches = score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue);
        Assert.Equal([40, 42, 43, 45], pitches);
        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out _));
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(ScoreReader.Load(GuitarProWriter.ToBytes(score))));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_ANoteTheTrackCannotPlay_IsRefusedNamingTheBarAndChangesNothing()
    {
        const string song = Header + TrackA + "\\track \"B\" :4 r.4 r.4 r.4 r.4 | r.4 r.4 r.4 r.4 | ";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetTuningCommand(1, Ukulele, 0, TuningKeep.Sound).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), WholeBar(0, 0, 4), out _);

        var result = new PasteCommand(copied!, new BeatPosition(1, 0, 1, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("Bar 2: the note", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_MoreThanTheBarHolds_GoesOnInTheNextBar()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, WholeBar(0, 0, 4), new BeatPosition(0, 0, 1, 0, 2),
            Song("0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 0.6.4 2.6.4 | 3.6.4 5.6.4 r.2 |"));
    }

    private const string Riff = "0.6 0.6 1.6 2.6 | 3.6 5.6 0.6 0.6 | 7.6 7.6 7.6 7.6 | 7.6 7.6 7.6 7.6 |";

    /// <summary>Beats 3 and 4 of bar 1 and beats 1 and 2 of bar 2.</summary>
    private static List<SelectedItem> OverTheBarLine() => [Whole(0, 0, 2), Whole(0, 0, 3), Whole(0, 1, 0), Whole(0, 1, 1)];

    [Theory]
    [InlineData(0, "1.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 |")]
    [InlineData(1, "7.6 1.6 2.6 3.6 | 5.6 7.6 7.6 7.6 |")]
    [InlineData(3, "7.6 7.6 7.6 1.6 | 2.6 3.6 5.6 7.6 |")]
    public void Paste_APassageOverABarLine_AtAnotherBeat_KeepsEveryDistance(int beat, string pasted)
    {
        ProvePaste(Song(Riff), OverTheBarLine(), new BeatPosition(0, 0, 2, 0, beat), Song("0.6 0.6 1.6 2.6 | 3.6 5.6 0.6 0.6 | " + pasted));
    }

    [Fact]
    public void Paste_APassageOverABarLine_AtTheBeatItWasCopiedFrom_GoesAsBefore()
    {
        ProvePaste(Song(Riff), OverTheBarLine(), new BeatPosition(0, 0, 2, 0, 2),
            Song("0.6 0.6 1.6 2.6 | 3.6 5.6 0.6 0.6 | 7.6 7.6 1.6 2.6 | 3.6 5.6 7.6 7.6 |"));
    }

    [Theory]
    [InlineData(0, "1.6 2.6 3.6 | 5.6 7.6 7.6 |")]
    [InlineData(2, "7.6 7.6 1.6 | 2.6 3.6 5.6 |")]
    public void Paste_APassageOfFourFour_IntoThreeFour_GoesByTime(int beat, string pasted)
    {
        const string song = "0.6 0.6 1.6 2.6 | 3.6 5.6 0.6 0.6 | \\ts 3 4 7.6 7.6 7.6 | 7.6 7.6 7.6 |";
        ProvePaste(Song(song), OverTheBarLine(), new BeatPosition(0, 0, 2, 0, beat),
            Song("0.6 0.6 1.6 2.6 | 3.6 5.6 0.6 0.6 | \\ts 3 4 " + pasted));
    }

    /// <summary>A named chord with a text and a syllable in bar 1; <paramref name="chosen"/> of its notes are cut and pasted into bar 2.</summary>
    private static (Beat Old, Beat Pasted) CutAndPasteOfAChord(int chosen, bool isWholeBeat)
    {
        var score = TestSongs.FromAlphaTex(Header + "\\chord (\"C\" 0 1 0 2 3 x) :4 (3.5 2.4){ch \"C\" txt \"riff\"} r r r | r r r r |");
        var old = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        old.Lyrics = ["la"];
        var position = new BeatPosition(0, 0, 0, 0, 0);
        List<SelectedItem> items = isWholeBeat
            ? [new SelectedItem(position, null)]
            : [.. old.Notes.Take(chosen).Select(note => new SelectedItem(position, Selection.NoteKey(note)))];
        var cut = new CutCommand(items);
        Assert.True(cut.Apply(score).Success);
        Assert.True(new PasteCommand(cut.Clipboard!, new BeatPosition(0, 0, 1, 0, 0)).Apply(score).Success);
        var bars = score.Tracks[0].Staves[0].Bars;
        return (bars[0].Voices[0].Beats[0], bars[1].Voices[0].Beats[0]);
    }

    [Fact]
    public void CutOfOneNoteOfAChord_LeavesNameTextAndSyllableWithTheChord()
    {
        var (old, pasted) = CutAndPasteOfAChord(chosen: 1, isWholeBeat: false);

        Assert.Single(pasted.Notes);
        Assert.Null(pasted.Chord);
        Assert.Null(pasted.Text);
        Assert.Null(pasted.Lyrics);
        Assert.Equal(("C", "riff"), (old.Chord?.Name, old.Text));
        Assert.Equal("la", Assert.Single(old.Lyrics!));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CutOfAWholeChord_ByItsBeatOrByAllItsNotes_TakesNameTextAndSyllableAlong(bool isWholeBeat)
    {
        var (_, pasted) = CutAndPasteOfAChord(chosen: 2, isWholeBeat);

        Assert.Equal(2, pasted.Notes.Count);
        Assert.Equal(("C", "riff"), (pasted.Chord?.Name, pasted.Text));
        Assert.Equal("la", Assert.Single(pasted.Lyrics!));
    }

    [Fact]
    public void Paste_AHalfNoteOverTheBarLine_IsTied_AndItsMarksStandOnce()
    {
        const string song = Header + "\\chord (\"C\" 0 1 0 2 3 x) :2 3.5{b (0 4) sod}.2{ch \"C\" txt \"riff\"} :4 5.6 5.6 | r r r r | r r r r |";
        Score Source()
        {
            var score = TestSongs.FromAlphaTex(song);
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Lyrics = ["la"];
            return score;
        }

        var copied = ClipboardContent.Copy(Source(), [Whole(0, 0, 0)], out string problem);
        Assert.Equal("", problem);
        var command = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 3));
        var score = Source();
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var first = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[3];
        var second = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0];
        Assert.Equal((Duration.Quarter, Duration.Quarter), (first.Duration, second.Duration));
        Assert.True(second.Notes[0].IsTieDestination);
        Assert.Equal((int)first.Notes[0].RealValue, (int)second.Notes[0].RealValue);
        Assert.Equal(("C", "riff", true), (first.Chord?.Name, first.Text, first.Notes[0].HasBend));
        Assert.Null(second.Chord);
        Assert.Null(second.Text);
        Assert.Null(second.Lyrics);
        Assert.False(second.Notes[0].HasBend);
        Assert.Equal("la", Assert.Single(first.Lyrics!));
        Assert.Equal(SlideOutType.None, first.Notes[0].SlideOutType);
        Assert.Equal(SlideOutType.OutDown, second.Notes[0].SlideOutType);
        Assert.True(Reopened(score).Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0].IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static string Frets(Score score, int track, int bar, int voice) => string.Join(" ",
        score.Tracks[track].Staves[0].Bars[bar].Voices[voice].Beats.Select(beat => beat.Notes.Count == 0 ? "r" : $"{beat.Notes[0].Fret}"));

    [Fact]
    public void Paste_TwoVoicesAndTwoTracks_OverABarLine_StayTogether()
    {
        const string song = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | r r r r | r r r r | \\voice :4 1.5 2.5 3.5 4.5 | 5.5 6.5 7.5 8.5 | r r r r | r r r r | "
            + "\\track \"B\" :4 11.6 12.6 13.6 14.6 | 15.6 16.6 17.6 18.6 | r r r r | r r r r |";
        List<SelectedItem> items = [];
        foreach (var (bar, beat) in new[] { (0, 2), (0, 3), (1, 0), (1, 1) })
        {
            items.Add(Whole(0, bar, beat));
            items.Add(new SelectedItem(new BeatPosition(0, 0, bar, 1, beat), null));
            items.Add(Whole(1, bar, beat));
        }

        var score = TestSongs.FromAlphaTex(song);

        var result = PasteOf(song, items, new BeatPosition(0, 0, 2, 0, 1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(("r 3 4 5", "6 r r r"), (Frets(score, 0, 2, 0), Frets(score, 0, 3, 0)));
        Assert.Equal(("r 3 4 5", "6 r r r"), (Frets(score, 0, 2, 1), Frets(score, 0, 3, 1)));
        Assert.Equal(("r 13 14 15", "16 r r r"), (Frets(score, 1, 2, 0), Frets(score, 1, 3, 0)));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), PasteOf(song, items, new BeatPosition(0, 0, 2, 0, 1)));
    }

    [Fact]
    public void Paste_AWholeRestOfASilentStretch_IsCutAtTheBarLine()
    {
        const string song = "1.6 2.6 3.6 4.6 | r.1 | :4 5.6 6.6 7.6 8.6 | 9.6 9.6 9.6 9.6 | 9.6 9.6 9.6 9.6 |";
        List<SelectedItem> items = [Whole(0, 0, 2), Whole(0, 0, 3), Whole(0, 1, 0), Whole(0, 2, 0)];

        ProvePaste(Song(song), items, new BeatPosition(0, 0, 3, 0, 0),
            Song("1.6 2.6 3.6 4.6 | r.1 | :4 5.6 6.6 7.6 8.6 | 3.6 4.6 r.2 | :2 r :4 5.6 9.6 |"));
    }

    private const string Triplets = "1.6.2 2.6.4{tu 3} 3.6.4{tu 3} 4.6.4{tu 3} | r.4 r r r | r r r r |";

    private static List<SelectedItem> TheTriplet() => [Whole(0, 0, 1), Whole(0, 0, 2), Whole(0, 0, 3)];

    [Fact]
    public void Paste_ATripletThatEndsAtTheBarLine_Works()
    {
        const string twoTriplets = "1.6.2 2.6.4{tu 3} 3.6.4{tu 3} 4.6.4{tu 3} | ";
        ProvePaste(Song(Triplets), [Whole(0, 0, 0), .. TheTriplet()], new BeatPosition(0, 0, 1, 0, 0), Song(twoTriplets + twoTriplets + "r.4 r r r |"));
        ProvePaste(Song(Triplets), TheTriplet(), new BeatPosition(0, 0, 1, 0, 2),
            Song(twoTriplets + "r.4 r 2.6.4{tu 3} 3.6.4{tu 3} 4.6.4{tu 3} | r.4 r r r |"));
    }

    [Fact]
    public void Paste_ATripletThatWouldLieOverABarLine_IsRefusedAndChangesNothing()
    {
        AssertRefused(Song(Triplets), PasteOf(Song(Triplets), TheTriplet(), new BeatPosition(0, 0, 1, 0, 3)),
            "A triplet would lie over the bar line of bar 2. Paste at beat 3, where the music was copied from, or at the start of a beat.");
    }

    [Fact]
    public void Paste_AGraceNoteBeforeANoteOfTheNextBar_GoesWithIt()
    {
        const string song = "1.6 2.6 3.6.8{gr} 5.6.4 4.6 | r r r r | r r r r |";

        ProvePaste(Song(song), [Whole(0, 0, 1), Whole(0, 0, 2), Whole(0, 0, 3)], new BeatPosition(0, 0, 1, 0, 3),
            Song("1.6 2.6 3.6.8{gr} 5.6.4 4.6 | r r r 2.6 | 3.6.8{gr} 5.6.4 r r r |"));
    }

    [Fact]
    public void Paste_FromAnOverfullBar_GoesByTimeWithoutAGap()
    {
        const string song = "1.6 2.6 3.6 4.6 5.6 | 6.6 r r r | r r r r | r r r r |";

        ProvePaste(Song(song), [Whole(0, 0, 4), Whole(0, 1, 0)], new BeatPosition(0, 0, 2, 0, 1),
            Song("1.6 2.6 3.6 4.6 5.6 | 6.6 r r r | r 5.6 6.6 r | r r r r |"));
    }

    [Fact]
    public void Paste_ByTime_IntoATrackWithoutStrings_HoldsTheNoteOverTheBarLine()
    {
        const string from = OnSixStrings + ":2 3.6 r |";
        var score = TestSongs.FromAlphaTex(EmptyNoStrings);

        var result = PasteOf(from, [Whole(0, 0, 0)], new BeatPosition(0, 0, 0, 0, 3)).Apply(score);

        Assert.True(result.Success, result.Message);
        var reopened = Reopened(score);
        var held = reopened.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.Equal(43, (int)held.RealValue);
        Assert.True(held.IsTieDestination);
    }

    [Fact]
    public void Paste_ByTime_IntoAPickup_CutsAtTheEndOfItsMusic()
    {
        const string song = Header + "\\ac :4 7.6 7.6 | 1.6 2.6 3.6 4.6 | r r r r |";

        ProvePaste(song, [Whole(0, 1, 1), Whole(0, 1, 2), Whole(0, 1, 3)], new BeatPosition(0, 0, 0, 0, 1),
            Header + "\\ac :4 7.6 2.6 | 3.6 4.6 3.6 4.6 | r r r r |");
    }

    [Fact]
    public void Paste_ByTime_PastTheEnd_AddsBarsAsLongAsTheLastOne()
    {
        const string song = "1.6 2.6 3.6 4.6 | \\ts 3 4 7.6 7.6 7.6 |";

        ProvePaste(Song(song), WholeBar(0, 0, 4), new BeatPosition(0, 0, 1, 0, 1),
            Song("1.6 2.6 3.6 4.6 | \\ts 3 4 7.6 1.6 2.6 | 3.6 4.6 r |"));
    }

    [Fact]
    public void Paste_ByTime_LeavesSectionNamesAndTempoMarksBehind()
    {
        const string song = "1.6 2.6 3.6 4.6 | \\section \"Solo\" 5.6 6.6 7.6 8.6 | r r r r | r r r r |";
        var source = TestSongs.FromAlphaTex(Song(song));
        source.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 90 });
        var copied = ClipboardContent.Copy(source, [Whole(0, 0, 2), Whole(0, 0, 3), .. WholeBar(0, 1, 4)], out string problem);
        Assert.Equal("", problem);
        var score = TestSongs.FromAlphaTex(Song(song));

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 2, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(score.MasterBars.Skip(2), bar => Assert.False(bar.IsSectionStart));
        Assert.All(score.MasterBars.Skip(2), bar => Assert.Empty(bar.TempoAutomations));
    }

    /// <summary>The song with voice 1 of one bar made silent, as an old file has it.</summary>
    private static Score WithSilentBar(string song, int track, int bar)
    {
        var score = TestSongs.FromAlphaTex(song);
        var silent = score.Tracks[track].Staves[0].Bars[bar];
        silent.Voices[0].Beats[0].IsEmpty = true;
        BarRules.Finish([silent]);
        return score;
    }

    [Fact]
    public void Paste_ByTime_ASilentBarCountsAsARestOfItsLength()
    {
        string song = Song("1.6 2.6 3.6 4.6 | r | 5.6 6.6 7.6 8.6 | 9.6 9.6 9.6 9.6 | 9.6 9.6 9.6 9.6 |");
        var copied = ClipboardContent.Copy(WithSilentBar(song, 0, 1), [Whole(0, 0, 2), Whole(0, 0, 3), Whole(0, 1, 0), Whole(0, 2, 0)], out string problem);
        Assert.Equal("", problem);

        var score = TestSongs.FromAlphaTex(song);

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 3, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("3 4 r", Frets(score, 0, 3, 0));
        Assert.Equal("r 5 9", Frets(score, 0, 4, 0));
    }

    [Fact]
    public void Paste_ByTime_ATrackThatIsSilentInTheCopy_LosesOnlyTheNotesOfThatStretch()
    {
        const string song = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | r r r r | \\track \"B\" r.1 | :4 9.6 9.6 9.6 9.6 |";
        var copied = ClipboardContent.Copy(WithSilentBar(song, 1, 0), [Whole(0, 0, 2), Whole(0, 0, 3), Whole(1, 0, 0)], out string problem);
        Assert.Equal("", problem);
        var score = TestSongs.FromAlphaTex(song);

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("3 4 r r", Frets(score, 0, 1, 0));
        Assert.Equal("r r 9 9", Frets(score, 1, 1, 0));
    }

    [Fact]
    public void Paste_AHalfNoteOverABarLine_IntoDrums_IsOneHit()
    {
        const string song = Header + "\\track \"G\" :2 3.6 r | r.1 | \\track \"D\" \\instrument percussion :4 42 42 42 42 | 42 42 42 42 |";
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), [Whole(0, 0, 0)], out string problem);
        Assert.Equal("", problem);
        var score = TestSongs.FromAlphaTex(song);

        var result = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 3), new DrumPiece(DrumKit.NameOf(42), 42)).Apply(score);

        Assert.True(result.Success, result.Message);
        var bars = score.Tracks[1].Staves[0].Bars;
        Assert.Single(bars[0].Voices[0].Beats[3].Notes);
        Assert.Empty(bars[1].Voices[0].Beats[0].Notes);
    }

    [Fact]
    public void Paste_OnTheTrackAfterTheLastOne_IsRefused()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        AssertRefusedWith(song, PasteOf(song, WholeBar(0, 0, 2), new BeatPosition(1, 0, 1, 0, 0)), "There is no such beat");
    }

    [Fact]
    public void Copy_KeepsTheSelectedBeatsAcrossBars()
    {
        var items = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), 1), Whole(0, 0, 1), Whole(0, 1, 0) };

        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Chords), items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal((1, 2, 3), (copied!.TrackCount, copied.BarCount, BeatsIn(copied)));
    }

    [Fact]
    public void Copy_WithNothingSelected_GivesNoClipboardAndAPlainSentence()
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Song(TwoBars)), [], out string problem);

        Assert.Null(copied);
        Assert.Equal("Select notes or rests to copy first.", problem);
    }

    [Fact]
    public void Cut_LeavesRestsKeepsTheCopyAndUndoGivesTheSongBack()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        var items = new List<SelectedItem> { Whole(0, 0, 1), Whole(0, 0, 2) };
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new CutCommand(items), Song("0.6.4 r.4 r.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new CutCommand(items));

        var score = TestSongs.FromAlphaTex(song);
        var notesBefore = EditTestHelper.NoteFacts(score);
        var cut = new CutCommand(items);
        Assert.Null(cut.Clipboard);
        Assert.True(cut.Apply(score).Success);
        Assert.Equal(2, BeatsIn(cut.Clipboard!));
        Assert.True(new PasteCommand(cut.Clipboard!, new BeatPosition(0, 0, 0, 0, 1)).Apply(score).Success);
        Assert.Equal(notesBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Delete_TurnsBeatsIntoRestsAndTakesSingleNotesOutOfChords()
    {
        const string song = "\\title \"T\" . :4 (0.6 2.5) 3.6 5.6 0.6 | 7.6 7.6 7.6 7.6 |";
        var items = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), 1), Whole(0, 0, 2) };

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand(items), Song("2.5 3.6 r 0.6 | 7.6 7.6 7.6 7.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand(items));
    }

    [Fact]
    public void Delete_ARestBecomesEmptySpace_TheLaterNotesOfTheBarKeepTheirStart()
    {
        const string song = Header + ":4 0.6 r 2.6 3.6 | 7.6 7.6 7.6 7.6 |";

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand([Whole(0, 0, 1)]), Song("0.6 r 2.6 3.6 | 7.6 7.6 7.6 7.6 |"));
        // A note and a rest together: the note becomes a rest where it is, the rest becomes empty space.
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand([Whole(0, 0, 0), Whole(0, 0, 1)]),
            Song("r r 2.6 3.6 | 7.6 7.6 7.6 7.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand([Whole(0, 0, 0), Whole(0, 0, 1)]));
    }

    [Fact]
    public void Delete_OneNoteOfADrumChord_LeavesTheOtherHit()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Drums\" \\instrument percussion :4 (36 42) 38 42 38 |");
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        var kept = beat.Notes[0];
        var removed = beat.Notes[1];
        var command = new DeleteSelectionCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), (int)removed.RealValue)]);

        Assert.True(command.Apply(score).Success);

        var after = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal([(int)kept.RealValue], after.Notes.Select(note => (int)note.RealValue));
    }

    private const string Plain = "0.6 2.6 3.6 0.6 |";

    private static SelectedItem OnString(int beat) => new(new BeatPosition(0, 0, 0, 0, beat), 1);

    [Theory]
    [InlineData("{gr}")]
    [InlineData("{gr ob}")]
    public void Delete_AGraceNote_TakesItsBeatOut_ByBeatByNoteAndByEveryDelete(string grace)
    {
        string song = Song($"0.6 2.6 1.6.8{grace} 3.6.4 0.6 |");
        Func<IEditCommand>[] deletes =
        [
            () => new DeleteSelectionCommand([Whole(0, 0, 2)]),
            () => new DeleteSelectionCommand([OnString(2)]),
            () => new CutCommand([Whole(0, 0, 2)]),
            () => new RemoveNoteCommand(new BeatPosition(0, 0, 0, 0, 2), 1),
            () => DeleteBeatsCommand.LeaveRests([new BeatPosition(0, 0, 0, 0, 2)]),
        ];

        foreach (var delete in deletes)
        {
            AssertProven(song, delete, Plain);
        }
    }

    [Fact]
    public void Delete_OneOrBothOfTwoGraceNotes_AndTheBeatsBehindKeepTheirPlaces()
    {
        string song = Song("0.6 2.6 1.6.8{gr} 4.6.8{gr} 3.6.4 0.6 |");

        AssertProven(song, () => new DeleteSelectionCommand([Whole(0, 0, 2), Whole(0, 0, 3)]), Plain);
        AssertProven(song, () => new DeleteSelectionCommand([OnString(2), OnString(3)]), Plain);
        AssertProven(song, () => new DeleteSelectionCommand([Whole(0, 0, 2)]), "0.6 2.6 4.6.8{gr} 3.6.4 0.6 |");
        AssertProven(song, () => new DeleteSelectionCommand([OnString(2), OnString(5)]), "0.6 2.6 4.6.8{gr} 3.6.4 r |");
    }

    [Fact]
    public void Delete_AGraceNoteThenCloseGapsWorks()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 r 1.6.8{gr} 3.6.4 0.6 |"));
        Assert.True(new DeleteSelectionCommand([Whole(0, 0, 2)]).Apply(score).Success);

        var result = new CloseGapsCommand([Whole(0, 0, 0), Whole(0, 0, 1), Whole(0, 0, 2)]).Apply(score);

        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Delete_AnEmptyGraceBeatOfAnOpenedSong_TakesItOut(bool isEmpty)
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 3.6.4 0.6 |"));
        var grace = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        grace.RemoveNote(grace.Notes[0]);
        grace.IsEmpty = isEmpty;
        var before = EditTestHelper.SavedContent(score);
        var delete = new DeleteSelectionCommand([Whole(0, 0, 2)]);

        var result = delete.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
        delete.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Delete_AGraceNoteWithATextAndASoundChange_HandsThemToTheNoteBehind()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 3.6.4 0.6 |"));
        var grace = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        grace.Text = "soft";
        grace.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 27, IsVisible = true, RatioPosition = 0.5 });
        var before = EditTestHelper.SavedContent(score);
        var delete = new DeleteSelectionCommand([OnString(2)]);

        var result = delete.Apply(score);

        Assert.True(result.Success, result.Message);
        var main = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        Assert.Equal("soft", main.Text);
        Assert.Equal(27, main.Automations.Single(automation => automation.Type == AutomationType.Instrument).Value);
        delete.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NewPartOfAMainNoteWithoutItsGraceNote_HasNoEmptyGraceBeat()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 3.6.4 0.6 |"));

        var part = NewPart.Build(score, [Whole(0, 0, 3)], out string problem);

        Assert.Equal("", problem);
        Assert.DoesNotContain(part!.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => beat.GraceType != GraceType.None);
        Assert.Contains(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => beat.GraceType != GraceType.None);
    }

    private const string ToDropD = "\\track \"B\" \\tuning e4 b3 g3 d3 a2 d2 :4 r r r r |";

    [Fact]
    public void Paste_HarmonicsOnOtherStrings_StayWhereAStringCanPlayThem_ElseBecomePlainAndAreNamed()
    {
        // G string 12th fret (the same string there), low E 5th fret (the A string plays it), low E 12th fret (no string does).
        const string song = Header + "\\track \"A\" :4 12.3{nh} 5.6{nh} 12.6{nh} r | " + ToDropD;
        var score = TestSongs.FromAlphaTex(song);
        var command = PasteOf(song, WholeBar(0, 0, 3), new BeatPosition(1, 0, 0, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("1 harmonic became a plain note: bar 1.", result.Message);
        var notes = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.Take(3).Select(beat => beat.Notes[0]).ToList();
        Assert.Equal([67, 64, 52], notes.Select(note => (int)note.RealValue));
        Assert.Equal([HarmonicType.Natural, HarmonicType.Natural, HarmonicType.None], notes.Select(note => note.HarmonicType));
        Assert.Equal([12, 7], notes.Take(2).Select(note => (int)note.Fret));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), PasteOf(song, WholeBar(0, 0, 3), new BeatPosition(1, 0, 0, 0, 0)));
    }

    [Fact]
    public void Paste_AHeldHarmonic_MovesWithTheNoteItIsHeldFrom()
    {
        const string song = Header + "\\track \"A\" :4 5.6{nh} -.6 r r | " + ToDropD;
        var source = TestSongs.FromAlphaTex(song);
        var played = source.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        played[1].Notes[0].HarmonicType = HarmonicType.Natural;
        played[1].Notes[0].HarmonicValue = 5;
        var copied = ClipboardContent.Copy(source, WholeBar(0, 0, 2), out string problem);
        Assert.Equal("", problem);
        var score = TestSongs.FromAlphaTex(song);

        var result = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        var held = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        Assert.True(held.IsTieDestination);
        Assert.Equal(7, (int)held.Fret);
        Assert.Equal(HarmonicType.Natural, held.HarmonicType);
    }

    // A Guitar Pro file gives a keyboard part guitar strings; alphaTex gives a piano none unless the tuning is named.
    private const string SixStrings = "\\instrument piano \\tuning E4 B3 G3 D3 A2 E2 ";
    private const string OnSixStrings = "\\title \"T\" . \\track \"K\" " + SixStrings;
    private const string NoStrings = "\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano ";
    private const string EmptyNoStrings = NoStrings + ":4 r r r r | r r r r |";
    private const string EmptyGuitar = "\\title \"T\" . :4 r r r r | r r r r |";

    /// <summary>The first bar of the song is copied and pasted at the start of the first bar of the other one.</summary>
    private static (Score Score, EditResult Result) PasteFirstBar(string from, string into)
    {
        var command = PasteOf(from, WholeBar(0, 0, 4), new BeatPosition(0, 0, 0, 0, 0));
        var score = TestSongs.FromAlphaTex(into);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(into), PasteOf(from, WholeBar(0, 0, 4), new BeatPosition(0, 0, 0, 0, 0)));
        return (score, result);
    }

    private static string PitchesOfFirstBar(Score score, int track = 0) => string.Join(" ",
        score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats.Select(beat => string.Join("+", beat.Notes.Select(note => (int)note.RealValue).Order())));

    private static Score Reopened(Score score)
    {
        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out var reopened));
        return reopened!;
    }

    [Theory]
    [InlineData(":4 3.6 (3.6 2.5) r r |", "43 43+47  ")]
    [InlineData(":4 (5.6 0.5) r r r |", "45   ")]
    public void Paste_APartOnStrings_IntoATrackWithoutStrings_AndBack_KeepsThePitches(string bar, string pitches)
    {
        var (piano, _) = PasteFirstBar(OnSixStrings + bar, EmptyNoStrings);

        Assert.Equal(pitches, PitchesOfFirstBar(piano));
        Assert.Equal(pitches, PitchesOfFirstBar(Reopened(piano)));
        Assert.All(piano.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes), note => Assert.False(note.IsStringed));

        var items = WholeBar(0, 0, 4);
        var copied = ClipboardContent.Copy(piano, items, out string problem);
        Assert.Equal("", problem);
        var guitar = TestSongs.FromAlphaTex(EmptyGuitar);
        var back = new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0)).Apply(guitar);
        Assert.True(back.Success, back.Message);
        Assert.Equal(pitches, PitchesOfFirstBar(Reopened(guitar)));
        Assert.All(guitar.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes), note => Assert.True(note.IsStringed));
    }

    [Fact]
    public void Paste_IntoATrackWithoutStrings_CountsTwoHammerOnsInThePlural()
    {
        var (_, result) = PasteFirstBar(OnSixStrings + ":4 5.3{h} 7.3 5.3{h} 7.3 |", EmptyNoStrings);

        Assert.Equal("A track without strings cannot hold them, so these marks were left out: 2 hammer-ons or pull-offs.", result.Message);
    }

    [Fact]
    public void Paste_IntoATrackWithoutStrings_NamesWhatOnlyAStringCanDo()
    {
        var (piano, result) = PasteFirstBar(OnSixStrings + ":4 12.1{nh} 5.3{h} 7.3{ss} 9.3 |", EmptyNoStrings);

        Assert.Equal("A track without strings cannot hold them, so these marks were left out: 1 harmonic, 1 hammer-on or pull-off, 1 slide.", result.Message);
        Assert.Equal("76 60 62 64", PitchesOfFirstBar(Reopened(piano)));
    }

    [Fact]
    public void Paste_IntoATrackWithoutStrings_KeepsABend()
    {
        var (piano, result) = PasteFirstBar(OnSixStrings + ":4 5.2{b (0 4)} r r r |", EmptyNoStrings);

        Assert.Equal("", result.Message);
        Assert.True(Reopened(piano).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].HasBend);
    }

    [Fact]
    public void Paste_AChordWithABox_IntoATrackWithoutStrings_KeepsTheName_AndSaysNothingOfBoxes()
    {
        const string song = OnSixStrings + "\\chord (\"C\" 0 1 0 2 3 x) :4 (3.5 2.4){ch \"C\"} r r r |";
        Assert.NotNull(TestSongs.FromAlphaTex(song).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Chord);

        var (piano, result) = PasteFirstBar(song, EmptyNoStrings);

        Assert.Equal("", result.Message);
        Assert.Equal("C", piano.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Chord?.Name);
    }

    [Fact]
    public void Paste_ANoteTooLowForTheGuitar_IsRefusedAndNamed()
    {
        var paste = PasteOf(NoStrings + ":4 C1 r r r |", WholeBar(0, 0, 4), new BeatPosition(0, 0, 0, 0, 0));

        AssertRefusedWith(EmptyGuitar, paste, "Bar 1: the note C1 cannot be played on the strings of this track.");
    }

    [Fact]
    public void Paste_AGuitarAndAKeyboardTogether_GoesToEachKindOfTrack()
    {
        const string from = "\\title \"T\" . \\track \"G\" :4 3.6 r r r | \\track \"K\" " + SixStrings + ":4 5.6 r r r |";
        const string into = "\\title \"T\" . \\track \"G\" :4 r r r r | \\track \"P\" \\instrument piano \\tuning piano :4 r r r r |";
        List<SelectedItem> items = [.. WholeBar(0, 0, 4), .. WholeBar(1, 0, 4)];
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(from), items, out string problem);
        Assert.Equal("", problem);
        var score = TestSongs.FromAlphaTex(into);

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        var reopened = Reopened(score);
        Assert.Equal("43   ", PitchesOfFirstBar(reopened));
        Assert.Equal("45   ", PitchesOfFirstBar(reopened, 1));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(into), new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0)));
    }

    [Fact]
    public void Paste_FromDropDPutsMutedNotesOnTheirStringsOfAStandardGuitar()
    {
        const string song = Header + "\\track \"A\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6{x} (5.6 0.4{x}) (0.5{x} 0.6{x}) r | \\track \"B\" :4 r r r r |";
        var score = TestSongs.FromAlphaTex(song);

        var result = PasteOf(song, WholeBar(0, 0, 4), new BeatPosition(1, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        var places = score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.Take(3)
            .Select(beat => string.Join(" ", beat.Notes.OrderBy(note => note.String).Select(note => $"{note.String}/{note.Fret}{(note.IsDead ? "x" : "")}")));
        Assert.Equal(["1/0x", "1/3 3/0x", "1/0x 2/0x"], places.ToList());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), PasteOf(song, WholeBar(0, 0, 4), new BeatPosition(1, 0, 0, 0, 0)));
    }

    [Theory]
    [InlineData("h")]
    [InlineData("sl")]
    [InlineData("ss")]
    public void Paste_OfANoteWithoutItsSecondNote_DropsTheHammerOnOrSlide_SaysSo_SavesAndUndoes(string mark)
    {
        using var folder = new TempFolder("pastejoins");
        string song = Header + ":4 5.3{" + mark + "} 7.3 r r | r r 9.3 r |";
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);
        var command = PasteOf(song, [Whole(0, 0, 0)], new BeatPosition(0, 0, 1, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Dropped 1 slide or hammer-on that lost its next note.", result.Message);
        var pasted = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.False(pasted.IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, pasted.SlideOutType);
        Assert.Equal("", new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("h")]
    [InlineData("sl")]
    [InlineData("sod")]
    public void Paste_OfBothNotes_OrOfASlideOut_KeepsTheMark_AndSaysNothing(string mark)
    {
        string song = Header + ":4 5.3{" + mark + "} 7.3 r r | r r r r |";
        var score = TestSongs.FromAlphaTex(song);

        var result = PasteOf(song, [Whole(0, 0, 0), Whole(0, 0, 1)], new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        var pasted = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.True(pasted.IsHammerPullOrigin || pasted.SlideOutType != SlideOutType.None);
    }

    [Fact]
    public void Delete_FiveThousandSingleNotes_InOneStep_GivesTheRightSong_AndUndoGivesTheOldOne()
    {
        const int bars = 250;
        const int beatsInABar = 4;
        const int stringsOfAChord = 6;
        string chords = string.Concat(Enumerable.Repeat("(0.1 0.2 0.3 0.4 0.5 0.6) (0.1 0.2 0.3 0.4 0.5 0.6) (0.1 0.2 0.3 0.4 0.5 0.6) (0.1 0.2 0.3 0.4 0.5 0.6) | ", bars));
        var score = TestSongs.FromAlphaTex(Song(chords));
        var before = EditTestHelper.SavedContent(score);
        // Every string but the lowest of every chord.
        var items = Enumerable.Range(0, bars).SelectMany(bar => Enumerable.Range(0, beatsInABar).SelectMany(beat =>
            Enumerable.Range(2, stringsOfAChord - 1).Select(number => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), number)))).ToList();
        var delete = new DeleteSelectionCommand(items);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = delete.Apply(score);
        var applyTime = watch.Elapsed;

        Assert.True(result.Success, result.Message);
        var expected = TestSongs.FromAlphaTex(Song(string.Concat(Enumerable.Repeat("0.6 0.6 0.6 0.6 | ", bars))));
        Assert.Equal(EditTestHelper.NoteFacts(expected), EditTestHelper.NoteFacts(score));
        watch.Restart();
        delete.Undo(score);
        var undoTime = watch.Elapsed;
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        // Loose bounds: the step is to stay far from the minutes one command for each note can take.
        Assert.True(applyTime < TimeSpan.FromSeconds(5) && undoTime < TimeSpan.FromSeconds(5), $"delete {applyTime}, undo {undoTime}");
    }

    [Fact]
    public void Delete_SingleTiedNotes_GivesTheSameAsRemovingThemOneByOne()
    {
        const string song = "\\title \"T\" . :4 (0.6 2.5) (-.6 2.5) (0.6 2.5) r |";
        var together = TestSongs.FromAlphaTex(song);
        var oneByOne = TestSongs.FromAlphaTex(song);
        BeatPosition[] places = [new(0, 0, 0, 0, 0), new(0, 0, 0, 0, 2)];

        Assert.True(new DeleteSelectionCommand([.. places.Select(place => new SelectedItem(place, 1))]).Apply(together).Success);
        Assert.All(places, place => Assert.True(new RemoveNoteCommand(place, 1).Apply(oneByOne).Success));

        Assert.Equal(EditTestHelper.NoteFacts(oneByOne), EditTestHelper.NoteFacts(together));
        Assert.Equal(EditTestHelper.TieLinks(oneByOne), EditTestHelper.TieLinks(together));
    }

    private const int NewDrumTrack = 1;

    /// <summary>Puts another drum in the place of every one with this number: the drums themselves are shared by alphaTab and are never changed.</summary>
    private static void ReplaceDrum(Score score, int sound, string name, int newSound)
    {
        var list = score.Tracks[NewDrumTrack].PercussionArticulations;
        foreach (int place in Enumerable.Range(0, list.Count).Where(index => (int)list[index].OutputMidiNumber == sound).ToList())
        {
            var drum = list[place];
            list[place] = new InstrumentArticulation(name, drum.StaffLine, newSound, drum.NoteHeadDefault, drum.NoteHeadHalf, drum.NoteHeadWhole, drum.TechniqueSymbol, drum.TechniqueSymbolPlacement, drum.Id);
        }
    }

    private static ClipboardContent CopyFirstHit(Score source)
    {
        var copied = ClipboardContent.Copy(source, [Whole(NewDrumTrack, 0, 0)], out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    [Fact]
    public void Paste_AMissingCowbell_SaysToAddItInTheKitMap()
    {
        const int cowbell = 56;
        var source = Stage2.KitMapWindowTests.OpenNewDrums(cowbell).Score;
        var target = Stage2.KitMapWindowTests.OpenNewDrums().Score;
        ReplaceDrum(target, cowbell, "Other", 34);

        var result = new PasteCommand(CopyFirstHit(source), new BeatPosition(NewDrumTrack, 0, 0, 0, 0)).Apply(target);

        Assert.Equal("This drum track has no cowbell to paste into, so nothing was pasted. Add the drum in the Kit map first.", result.Message);
    }

    [Fact]
    public void Paste_AMissingNumberThatTheAddListLacks_NamesTheNumber_AndAnUnusedDrumWithItTakesTheHit()
    {
        const int cowbell = 56;
        var source = Stage2.KitMapWindowTests.OpenNewDrums(cowbell).Score;
        ReplaceDrum(source, cowbell, "Noise", 0);
        var screen = Stage2.KitMapWindowTests.OpenNewDrums();
        var paste = new PasteCommand(CopyFirstHit(source), new BeatPosition(NewDrumTrack, 0, 0, 0, 0));

        Assert.Equal("This drum track has no noise to paste into, so nothing was pasted. To paste it, open the Kit map, give a drum that you do not use the MIDI number 0, and paste again.",
            paste.Apply(screen.Score).Message);

        var kit = new KitMapWindowState(screen, NewDrumTrack);
        kit.Rows.First(row => row.Sound == cowbell).Sound = 0;
        var committed = kit.Commit();
        Assert.True(committed.Success, committed.Message);
        var before = EditTestHelper.SavedContent(screen.Score);
        var pasted = screen.Apply(paste);

        Assert.True(pasted.Success, pasted.Message);
        Assert.Equal(0, Assert.Single(Stage2.KitMapWindowTests.Hits(screen.Score)).Sound);
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }


    private const string RestSong = "\\title \"T\" . \\track \"A\" :4 0.6 r 3.6 5.6 | r r r r | \\track \"D\" \\tuning E4 B3 G3 D3 A2 D2 :4 r r r r |";

    private static Score SongWithANameAboveARest()
    {
        var score = TestSongs.FromAlphaTex(RestSong);
        Assert.True(new SetChordNameCommand([Whole(0, 0, 1)], "Em").Apply(score).Success);
        return score;
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void Paste_OfARestWithAChordName_KeepsTheName_AlsoAfterSaveAndOpen_AndUndoTakesItOut(int track, int bar)
    {
        var score = SongWithANameAboveARest();
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(score, [Whole(0, 0, 1)], out _);
        var command = new PasteCommand(copied!, new BeatPosition(track, 0, bar, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Em", score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[0].Chord?.Name);
        Assert.Equal("Em", TestSongs.RoundTrip(score).Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[0].Chord?.Name);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_OfEmptySpace_GetsNoChordName()
    {
        var score = SongWithANameAboveARest();
        var empty = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];
        empty.IsEmpty = true;
        var copied = ClipboardContent.Copy(score, [Whole(0, 0, 1)], out _);

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Null(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Chord);
    }
}

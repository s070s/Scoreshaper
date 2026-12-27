using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What a paste does with what hangs on the copied music: held notes, silent bars of another length, marked bars, hold signs and pedals.</summary>
[Collection(AlphaTabCollection.Name)]
public class PasteCarriesTests
{
    private const string Header = "\\title \"T\" . ";
    private const string GraceSong = Header + ":4 5.3.32{gr} 1.6.4 2.6 3.6 4.6 | 7.3 -.3 r r |";
    private const string OtherStringGraceSong = Header + ":4 5.2.32{gr} 1.6.4 2.6 3.6 4.6 | 7.3 -.3 r r |";
    private const string DrumTrackStart = " \\track \"D\" \\instrument percussion :4 ";
    private const int Kick = 36;
    private const int DrumChannel = 9;
    private const int CenteredWheel = 8192;

    private static SelectedItem Whole(int bar, int beat, int track = 0) => new(new BeatPosition(track, 0, bar, 0, beat), null);

    private static List<SelectedItem> WholeBars(int bar, int beats, int track = 0) => [.. Enumerable.Range(0, beats).Select(beat => Whole(bar, beat, track))];

    private static BeatPosition At(int bar, int beat, int track = 0) => new(track, 0, bar, 0, beat);

    private static ClipboardContent Copy(Score score, List<SelectedItem> items)
    {
        var copied = ClipboardContent.Copy(score, items, out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    private static Beat BeatOf(Score score, int bar, int beat, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>One bar as text: "r" or "n", the written length and the dots of every beat.</summary>
    private static string Lengths(Score score, int bar) => string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
        $"{(beat.Notes.Count == 0 ? "r" : "n")}/{(int)beat.Duration}/{(int)beat.Dots}"));

    private static void Paste(Score score, PasteCommand command)
    {
        EditTestHelper.AssertUndoAndRedo(score, command);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData(GraceSong)]
    [InlineData(OtherStringGraceSong)]
    public void AGraceNotePastedOnAHeldNote_IsRefused_AndNothingChanges(string song)
    {
        var score = TestSongs.FromAlphaTex(song);
        var copied = Copy(score, [Whole(0, 0)]);
        var before = EditTestHelper.SavedContent(score);

        var result = new PasteCommand(copied, At(1, 1)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 2: a held note has no grace note, so nothing was pasted. Paste at a note that is struck.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AGraceNotePastedOnAStruckNote_GoesInFrontOfIt()
    {
        var score = TestSongs.FromAlphaTex(GraceSong);

        Paste(score, new PasteCommand(Copy(score, [Whole(0, 0)]), At(1, 0)));

        Assert.NotEqual(GraceType.None, BeatOf(score, 1, 0).GraceType);
        Assert.Equal(7, BeatOf(score, 1, 1).Notes[0].Fret);
    }

    [Theory]
    [InlineData("\\ts 3 4 r.1 | \\ts 4 4 :4 1.6 2.6 3.6 4.6 |", "r/2/1 n/4/0")]
    [InlineData("\\ts 3 4 r.1 | \\ts 4 4 r.1 |", "r/2/1 r/4/0")]
    [InlineData("\\ts 2 4 r.1 | \\ts 4 4 :4 1.6 2.6 3.6 4.6 |", "r/2/0 n/4/0 n/4/0")]
    [InlineData("\\ts 2 4 r.1 | \\ts 4 4 r.1 |", "r/2/0 r/2/0")]
    [InlineData("\\ts 5 4 r.1 | \\ts 6 4 :4 1.6 2.6 3.6 4.6 5.6 6.6 |", "r/1/0 r/4/0 n/4/0")]
    [InlineData("\\ts 3 4 r.1 | :4 1.6 2.6 3.6 |", "r/1/0")]
    [InlineData("r.1 | \\ts 6 4 :4 1.6 2.6 3.6 4.6 5.6 6.6 |", "r/1/0 n/4/0 n/4/0")]
    public void ASilentBarPastedIntoABarOfAnotherLength_IsWrittenAsRestsOfItsOwnLength(string bars, string pasted)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);

        Paste(score, new PasteCommand(Copy(score, [Whole(0, 0)]), At(1, 0)));

        Assert.Equal(pasted, Lengths(score, 1));
    }

    [Fact]
    public void ThreeShortBarsWithASilentOneInTheMiddle_GoOverLongerBars()
    {
        const string short3 = ":4 1.6 2.6 3.6 | r.1 | :4 1.6 2.6 3.6 | ";
        const string long4 = "\\ts 4 4 :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
        var score = TestSongs.FromAlphaTex(Header + "\\ts 3 4 " + short3 + long4);

        Paste(score, new PasteCommand(Copy(score, [.. WholeBars(0, 3), .. WholeBars(1, 1), .. WholeBars(2, 3)]), At(3, 0)));

        Assert.Equal("r/2/1 n/4/0", Lengths(score, 4));
    }

    [Fact]
    public void ASilentBarThatHoldsMusicThatDoesNotFit_IsStillRefused()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\ts 3 4 :4 1.6 2.6 3.6 | \\ts 2 4 1.6 2.6 |");
        var copied = Copy(score, WholeBars(0, 3));
        var before = EditTestHelper.SavedContent(score);

        var result = new PasteCommand(copied, At(1, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static Score WithDrums(string guitarBars) =>
        WithStandardDrumList(TestSongs.FromAlphaTex(Header + "\\track \"G\" " + guitarBars + DrumTrackStart
            + string.Concat(Enumerable.Repeat("r r r r | ", guitarBars.Count(sign => sign == '|')))));

    private static string Hits(Score score, int bar) => string.Join(" ", score.Tracks[1].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
        beat.Notes.Count == 0 ? "r" : "x"));

    private static PasteCommand IntoDrums(Score score, List<SelectedItem> items) =>
        new(Copy(score, items), At(0, 0, track: 1), new DrumPiece(DrumKit.NameOf(Kick), Kick));

    [Fact]
    public void ANoteHeldOverTheBarLine_IsOneHitAndARest()
    {
        var score = WithDrums(":4 1.6 2.6 3.6 7.6 | -.6 1.6 1.6 r |");

        Paste(score, IntoDrums(score, [.. WholeBars(0, 4), .. WholeBars(1, 4)]));

        Assert.Equal("x x x x", Hits(score, 0));
        // The held note is a rest; the note struck twice after it stays two hits.
        Assert.Equal("r x x r", Hits(score, 1));
    }

    [Fact]
    public void ACopyThatStartsOnTheHeldEnd_AndAChordWithOneStruckNote_GiveHits()
    {
        var score = WithDrums(":4 1.6 2.6 3.6 7.6 | -.6 (1.6 2.5) (-.6 3.5) r |");

        Paste(score, IntoDrums(score, WholeBars(1, 4)));

        Assert.Equal("x x x r", Hits(score, 0));
    }

    [Fact]
    public void ADiveWithTremoloPickingAndTapping_GivesAPlainHit_WithNoWheelInTheMidiFile()
    {
        var score = WithDrums(":4 5.6 r r r |");
        var source = BeatOf(score, 0, 0);
        source.WhammyBarType = WhammyType.Dive;
        source.WhammyBarPoints = [new BendPoint(0, 0), new BendPoint(60, -4)];
        source.TremoloPicking = new TremoloPickingEffect { Marks = 3 };
        source.Tap = true;

        Paste(score, IntoDrums(score, WholeBars(0, 4)));

        var hit = BeatOf(score, 0, 0, track: 1);
        Assert.Single(hit.Notes);
        Assert.Equal((WhammyType.None, false, false), (hit.WhammyBarType, hit.Tap, hit.TremoloPicking is not null));
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var drumWheel = midi.GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<PitchBendEvent>()
            .Where(bend => bend.Channel == DrumChannel && bend.PitchValue != CenteredWheel);
        Assert.Empty(drumWheel);
    }

    [Fact]
    public void DrumsPastedIntoAGuitar_LeavePlainRests()
    {
        var score = WithDrums(":4 5.6 r r r |");
        var drumBeat = BeatOf(score, 0, 0, track: 1);
        drumBeat.AddNote(new Note { PercussionArticulation = DrumKit.IndexOf(score.Tracks[1].Staves[0], Kick) });
        drumBeat.TremoloPicking = new TremoloPickingEffect { Marks = 3 };
        BarRules.Finish([drumBeat.Voice.Bar]);

        Paste(score, new PasteCommand(Copy(score, [Whole(0, 0, track: 1)]), At(0, 0)));

        Assert.Empty(BeatOf(score, 0, 0).Notes);
        Assert.Null(BeatOf(score, 0, 0).TremoloPicking);
    }

    private const string FourBars = Header + ":4 1.6 2.6 3.6 4.6 | r r r r | 7.6 7.6 7.6 7.6 | 8.6 8.6 8.6 8.6 |";

    /// <summary>The first bar copied, the cursor on one beat, the beats from the anchor to the target marked, then Ctrl+V.</summary>
    private static Score PasteWithMarks(int cursorBar, int cursorBeat, (int Bar, int Beat) anchor, (int Bar, int Beat) target)
    {
        var screen = LowerStaffSongs.Open(TestSongs.FromAlphaTex(FourBars));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        keys.Clipboard = Copy(screen.Score, WholeBars(0, 4));
        screen.Cursor.MoveTo(BeatOf(screen.Score, cursorBar, cursorBeat), screen.Cursor.Kind, null, null);
        screen.Selection.SelectRange(BeatOf(screen.Score, anchor.Bar, anchor.Beat), BeatOf(screen.Score, target.Bar, target.Beat));

        var result = keys.Do(EditorAction.Paste);

        Assert.True(result.Success, result.Message);
        return screen.Score;
    }

    private static string Frets(Score score, int bar) => string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat =>
        beat.Notes.Count == 0 ? "r" : $"{(int)beat.Notes[0].Fret}"));

    [Theory]
    [InlineData(3, 0, 3)]
    [InlineData(0, 3, 0)]
    [InlineData(2, 0, 3)]
    public void APasteInAMarkedBar_StartsAtTheFirstMarkedBeat(int cursorBeat, int anchorBeat, int targetBeat)
    {
        var score = PasteWithMarks(2, cursorBeat, (2, anchorBeat), (2, targetBeat));

        Assert.Equal("1 2 3 4", Frets(score, 2));
        Assert.Equal("8 8 8 8", Frets(score, 3));
    }

    [Theory]
    // The cursor has moved on from the marked bar; one marked beat alone.
    [InlineData(3, 0, 2, 0, 2, 3, "7 7 7 7", "1 2 3 4")]
    [InlineData(2, 2, 2, 2, 2, 2, "7 7 1 2", "3 4 8 8")]
    public void APasteOutsideTheMarkedBeats_StartsAtTheCursor(
        int cursorBar, int cursorBeat, int anchorBar, int anchorBeat, int targetBar, int targetBeat, string third, string fourth)
    {
        var score = PasteWithMarks(cursorBar, cursorBeat, (anchorBar, anchorBeat), (targetBar, targetBeat));

        Assert.Equal(third, Frets(score, 2));
        Assert.Equal(fourth, Frets(score, 3));
    }

    [Fact]
    public void APasteInTwoMarkedTracks_StartsOnTheUpperOne()
    {
        const string twoTracks = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 7.6 7.6 7.6 7.6 | \\track \"B\" :4 r r r r | 9.6 9.6 9.6 9.6 |";
        var screen = LowerStaffSongs.Open(TestSongs.FromAlphaTex(twoTracks));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        keys.Clipboard = Copy(screen.Score, WholeBars(0, 4));
        screen.Cursor.MoveTo(BeatOf(screen.Score, 1, 3, track: 1), screen.Cursor.Kind, null, null);
        screen.Selection.SelectBars(screen.Score, 0, 1, 1, 1);

        var result = keys.Do(EditorAction.Paste);

        Assert.True(result.Success, result.Message);
        Assert.Equal("1 2 3 4", Frets(screen.Score, 1));
        Assert.Equal(9, BeatOf(screen.Score, 1, 0, track: 1).Notes[0].Fret);
    }

    private const string TwoGuitars = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | r r r r | \\track \"B\" :4 r r r r | r r r r |";

    private static FermataType? Held(Score score, int bar, int beat, int track) => BeatOf(score, bar, beat, track).Fermata?.Type;

    [Theory]
    [InlineData(4, 3)]
    [InlineData(1, 0)]
    public void AFermata_GoesWithItsBarOrItsOneNote_OnEveryTrack(int copiedBeats, int pastedBeat)
    {
        var score = TestSongs.FromAlphaTex(TwoGuitars);
        Assert.True(new FermataCommand([Whole(0, 3)], FermataType.Medium).Apply(score).Success);
        var items = copiedBeats == 1 ? [Whole(0, 3)] : WholeBars(0, 4);

        Paste(score, new PasteCommand(Copy(score, items), At(1, 0)));

        Assert.Equal(FermataType.Medium, Held(score, 1, pastedBeat, 0));
        Assert.Equal(FermataType.Medium, Held(score, 1, pastedBeat, 1));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(FermataType.Medium, Held(reopened, 1, pastedBeat, 1));
    }

    [Fact]
    public void AFermataThatStandsInTheBar_StaysWhenTheCopyHasNoneOrAnother()
    {
        var score = TestSongs.FromAlphaTex(TwoGuitars);
        Assert.True(new FermataCommand([Whole(1, 3)], FermataType.Long).Apply(score).Success);

        Paste(score, new PasteCommand(Copy(score, WholeBars(0, 4)), At(1, 0)));
        Assert.Equal(FermataType.Long, Held(score, 1, 3, 0));

        Assert.True(new FermataCommand([Whole(0, 3)], FermataType.Short).Apply(score).Success);
        Paste(score, new PasteCommand(Copy(score, WholeBars(0, 4)), At(1, 0)));
        Assert.Equal(FermataType.Long, Held(score, 1, 3, 0));
    }

    private const string Keys = Header + "\\track \"P\" \\instrument piano :4 C4 D4 E4 F4 | G4 A4 B4 C5 | C4 D4 E4 F4 | \\track \"G\" :4 r r r r | r r r r | r r r r |";

    private static string Pedals(Score score) => string.Join(" ", RollSustainPedals.SpansOf(score, 0, 0, RollTimeMap.From(score)).Select(span => $"{span.Start}-{span.End}"));

    [Theory]
    [InlineData(960, 2880, "960-2880 8640-10560")]
    [InlineData(1920, 5760, "1920-5760 9600-11520")]
    public void ThePedalOfACopiedPianoBar_GoesWithIt_AndEndsAtTheEndOfThePaste(long start, long end, string pedals)
    {
        var score = TestSongs.FromAlphaTex(Keys);
        Assert.True(new SustainPedalCommand(0, 0, start, end, isOn: true).Apply(score).Success);

        Paste(score, new PasteCommand(Copy(score, WholeBars(0, 4)), At(2, 0)));

        Assert.Equal(pedals, Pedals(score));
    }

    [Fact]
    public void APedalThatStandsInThePastedBar_EndsWhereItStarts_AndTheCopiedOneDoesNotJoinIt()
    {
        var score = TestSongs.FromAlphaTex(Keys);
        Assert.True(new SustainPedalCommand(0, 0, 0, 1920, isOn: true).Apply(score).Success);
        Assert.True(new SustainPedalCommand(0, 0, 3840, 11520, isOn: true).Apply(score).Success);

        Paste(score, new PasteCommand(Copy(score, WholeBars(0, 4)), At(2, 0)));

        Assert.Equal("0-1920 3840-7680 7680-9600", Pedals(score));
    }

    [Fact]
    public void APianoBarPastedOnAGuitar_BringsNoPedal()
    {
        var score = TestSongs.FromAlphaTex(Keys);
        Assert.True(new SustainPedalCommand(0, 0, 960, 2880, isOn: true).Apply(score).Success);

        Paste(score, new PasteCommand(Copy(score, WholeBars(0, 4)), At(2, 0, track: 1)));

        Assert.All(score.Tracks[1].Staves[0].Bars, bar => Assert.Empty(bar.SustainPedals));
    }
}

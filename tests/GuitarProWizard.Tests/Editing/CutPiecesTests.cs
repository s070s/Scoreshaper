using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Every tool that cuts a beat shows each mark of it once: the chord name and its like on the first piece, what leads on, on the last.</summary>
public class CutPiecesTests
{
    private const string FirstTied = "chord text lyric whammy brush pick timer trem in bend turn finger";
    private const string LastTied = "trem out hammer";
    private const string LastStruck = "pick timer trem bend turn finger out hammer";
    private const string ChordBars = "1.6.4 r.4 2.6.2 | 3.6.2 {ch \"Am\"} 4.6.2 |";
    private const string PushBars = "1.6.4 2.6.4 3.6.4 4.6.4 {ch \"Am\"} | 5.6.4 r.2{d} |";

    private static Beat BeatAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem Item(int bar, int beat) => new(Beat(bar, beat), null);

    /// <summary>The song with every kind of mark on one beat (the chord name comes with the alphaTex).</summary>
    private static Score Marked(string bars, int bar, int beat)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        var marked = BeatAt(score, bar, beat);
        marked.Text = "T";
        marked.Lyrics = ["la"];
        marked.PickStroke = PickStroke.Down;
        marked.BrushType = BrushType.BrushDown;
        marked.BrushDuration = 120;
        marked.ShowTimer = true;
        marked.TremoloPicking = new TremoloPickingEffect { Marks = 1 };
        marked.AddWhammyBarPoint(new BendPoint(0, 0));
        marked.AddWhammyBarPoint(new BendPoint(60, -4));
        foreach (var note in marked.Notes)
        {
            note.SlideInType = SlideInType.IntoFromBelow;
            note.SlideOutType = SlideOutType.OutDown;
            note.IsHammerPullOrigin = true;
            note.Ornament = NoteOrnament.Turn;
            note.LeftHandFinger = Fingers.IndexFinger;
            note.AddBendPoint(new BendPoint(0, 0));
            note.AddBendPoint(new BendPoint(60, 4));
        }

        BarRules.Finish([marked.Voice.Bar]);
        return score;
    }

    /// <summary>The names of the marks the beat has, in one order.</summary>
    private static string Marks(Beat beat)
    {
        (string Name, bool IsThere)[] marks =
        [
            ("chord", beat.ChordId is not null),
            ("text", !string.IsNullOrEmpty(beat.Text)),
            ("lyric", beat.Lyrics is { Count: > 0 }),
            ("whammy", beat.WhammyBarPoints is { Count: > 0 }),
            ("brush", beat.BrushType != BrushType.None),
            ("pick", beat.PickStroke != PickStroke.None),
            ("timer", beat.ShowTimer),
            ("trem", beat.TremoloPicking is not null),
            ("in", beat.Notes.Any(note => note.SlideInType != SlideInType.None)),
            ("bend", beat.Notes.Any(note => note.BendPoints is { Count: > 0 })),
            ("turn", beat.Notes.Any(note => note.Ornament != NoteOrnament.None)),
            ("finger", beat.Notes.Any(note => note.LeftHandFinger == Fingers.IndexFinger)),
            ("out", beat.Notes.Any(note => note.SlideOutType != SlideOutType.None)),
            ("hammer", beat.Notes.Any(note => note.IsHammerPullOrigin)),
        ];
        return string.Join(" ", marks.Where(mark => mark.IsThere).Select(mark => mark.Name));
    }

    private static void Apply(Score score, IEditCommand command)
    {
        EditTestHelper.AssertUndoAndRedo(score, command);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void CloseGaps_ANoteCutAtTheBarLineKeepsItsMarksOnce()
    {
        var score = Marked(ChordBars, 1, 0);

        Apply(score, new CloseGapsCommand([Item(0, 0), Item(0, 1), Item(0, 2)]));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 2)));
        Assert.Equal(LastTied, Marks(BeatAt(score, 1, 0)));
    }

    [Fact]
    public void LengthenIntoGaps_ANoteCutAtTheBarLineKeepsItsMarksOnce()
    {
        var score = Marked("1.6.2 r.4 2.6.4 {ch \"Am\"} | r.2 3.6.2 |", 0, 2);

        Apply(score, new LengthenIntoGapsCommand([Item(0, 2)]));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 2)));
        // The hammer-on led into the rest that is gone now; the slide out leads nowhere, so it stays.
        Assert.Equal("trem out", Marks(BeatAt(score, 1, 0)));
    }

    [Fact]
    public void Displacement_ANoteCutAtTheBarLineKeepsItsMarksOnce()
    {
        var score = Marked("1.6.4 2.6.4 3.6.2 {ch \"Am\"} | 4.6.2 5.6.2 |", 0, 2);

        Apply(score, new DisplaceCommand([Item(0, 0), Item(0, 1), Item(0, 2), Item(1, 0), Item(1, 1)], 960, DisplaceEdge.Cut));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 3)));
        Assert.Equal(LastTied, Marks(BeatAt(score, 1, 0)));
    }

    [Fact]
    public void Displacement_ANoteThatWrapsRoundHasItsChordWhereItNowStarts()
    {
        var score = Marked("1.6.4 2.6.4 3.6.4 4.6.4 {ch \"Am\"} |", 0, 3);

        Apply(score, new DisplaceCommand([Item(0, 0), Item(0, 1), Item(0, 2), Item(0, 3)], 480, DisplaceEdge.Wrap));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 4)));
        // The hammer-on goes: the tail at the bar's start is followed by another note than before.
        Assert.Equal("pick timer trem bend turn finger out", Marks(BeatAt(score, 0, 0)));
    }

    [Fact]
    public void Retrograde_ANoteCutAtTheBarLineKeepsItsMarksOnce()
    {
        var score = Marked("1.6.4 2.6.2{d} | 3.6.1 {ch \"Am\"} |", 1, 0);

        Apply(score, new RetrogradeCommand([Item(0, 1), Item(1, 0)]));

        // Retrograde takes off what only works forward (slides, bends, the whammy bar).
        Assert.Equal("chord text lyric brush pick timer trem turn finger", Marks(BeatAt(score, 0, 1)));
        Assert.Equal("trem", Marks(BeatAt(score, 1, 0)));
    }

    [Fact]
    public void ALongerNotePushedOverTheBarLineKeepsItsMarksOnce_AndItsDiveStopsAtTheBarLine()
    {
        var score = Marked(PushBars, 0, 3);

        Apply(score, new SetLengthCommand([Beat(0, 3)], Duration.Half));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 3)));
        Assert.Equal(LastTied, Marks(BeatAt(score, 1, 0)));
        // The held part slides off in its last quarter, as it is marked; before that the wheel rests.
        const long SlideOutStart = 4560;
        var midi = MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score)));
        Assert.DoesNotContain(midi.GetTimedEvents(), timed => timed.Event is PitchBendEvent bend && bend.PitchValue != 8192 && timed.Time > 3840 && timed.Time < SlideOutStart);
    }

    [Theory]
    [InlineData(FadeType.FadeIn, FadeType.FadeIn, FadeType.None)]
    [InlineData(FadeType.VolumeSwell, FadeType.VolumeSwell, FadeType.None)]
    [InlineData(FadeType.FadeOut, FadeType.None, FadeType.FadeOut)]
    public void AFadeStandsOnOnePiece(FadeType fade, FadeType onFirst, FadeType onLast)
    {
        var score = TestSongs.FromAlphaTex(Song(PushBars));
        BeatAt(score, 0, 3).Fade = fade;

        Apply(score, new SetLengthCommand([Beat(0, 3)], Duration.Half));

        Assert.Equal(onFirst, BeatAt(score, 0, 3).Fade);
        Assert.Equal(onLast, BeatAt(score, 1, 0).Fade);
    }

    [Fact]
    public void SplitCommand_TheSecondHalfIsStruckAgainWithoutTheChord()
    {
        var score = Marked("1.6.4 {ch \"Am\"} 2.6 3.6 4.6 |", 0, 0);

        Apply(score, new SplitCommand([Beat(0, 0)]));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 0)));
        Assert.Equal(LastStruck, Marks(BeatAt(score, 0, 1)));
    }

    [Fact]
    public void JoinCommand_ATimeNoSingleLengthWritesKeepsTheMarksOnce()
    {
        var score = Marked("1.6.4 {ch \"Am\"} 1.6.16 2.6.8{d} r.2 |", 0, 0);

        Apply(score, new JoinCommand([Beat(0, 0), Beat(0, 1)]));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 0)));
        // The joined note ends as its last note did, and that one neither slid nor hammered on.
        Assert.Equal("trem", Marks(BeatAt(score, 0, 1)));
    }

    [Theory]
    [InlineData(true, LastTied)]
    [InlineData(false, LastStruck)]
    public void SplitNotes_PiecesKeepTheChordOnce_AndATiedPieceIsNotStruck(bool isTied, string second)
    {
        var score = Marked("1.6.2 {ch \"Am\"} 2.6.2 |", 0, 0);

        Apply(score, new SplitNotesCommand([Item(0, 0)], SplitPlace.Beats, 0, 0, isTied));

        Assert.Equal(FirstTied, Marks(BeatAt(score, 0, 0)));
        Assert.Equal(second, Marks(BeatAt(score, 0, 1)));
    }

    [Fact]
    public void ChordToArpeggio_EachNoteSlidesInOnce_AndSlidesOutFromItsLastPieceOnly()
    {
        var score = Marked("(1.6 2.5).2 {ch \"Am\"} 3.6.2 |", 0, 0);

        Apply(score, new ArpeggioCommand([Item(0, 0)], ArpeggioPattern.Up, ArpeggioSubdivision.Eighth, [], 1));

        // A hammer-on into a note of another string is taken off by the bar's own finishing, so it is not asked here.
        var pieces = Enumerable.Range(0, 4).Select(beat => Marks(BeatAt(score, 0, beat)).Replace(" hammer", "", StringComparison.Ordinal));
        Assert.Equal(
            [
                "chord text lyric whammy pick timer trem in bend turn finger",
                "pick timer trem in bend turn finger",
                "pick timer trem bend turn finger out",
                "pick timer trem bend turn finger out",
            ],
            pieces);
    }

    [Fact]
    public void ChordToStrum_WithARhythm_EachStrumHasItsBrushAndTheChordStandsOnce()
    {
        var score = Marked("(1.6 2.5).2 {ch \"Am\"} 3.6.2 |", 0, 0);

        Apply(score, new StrumCommand([Item(0, 0)], new StrumSettings(StrumDirection.Keep, StrumSettings.MediumTicks, LetRingChoice.Leave, "DU")));

        Assert.Equal(BrushType.BrushDown, BeatAt(score, 0, 0).BrushType);
        Assert.Equal(BrushType.BrushUp, BeatAt(score, 0, 1).BrushType);
        Assert.Contains("chord text lyric whammy", Marks(BeatAt(score, 0, 0)));
        Assert.DoesNotContain("chord", Marks(BeatAt(score, 0, 1)));
        Assert.DoesNotContain("lyric", Marks(BeatAt(score, 0, 1)));
        Assert.DoesNotContain("out", Marks(BeatAt(score, 0, 0)));
        Assert.Contains("out", Marks(BeatAt(score, 0, 1)));
    }
}

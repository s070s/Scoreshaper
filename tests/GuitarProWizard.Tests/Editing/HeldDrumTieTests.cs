using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// An opened song can hold a drum hit from a hit of another drum, or from further back than the last hit of its own drum: alphaTab links drums by their
/// place in the chord. An edit beside such a hit leaves it held.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class HeldDrumTieTests
{
    // Bar 1: a hi-hat held from the snare before it. Bar 2: the kick of beat 4 held from that of beat 1 (the second of its chord too), with a kick struck
    // between. Bar 3: no held hit.
    private const string Song = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 42 38 42 38 | (38 36) 36 r (38 36) | 42 38 42 38 |";

    private static Note Hit(Score score, int bar, int beat, int place = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[place];

    private static BeatPosition At(int bar, int beat) => new(0, 0, bar, 0, beat);

    private static SelectedItem Item(int bar, int beat) => new(At(bar, beat), null);

    private static Note HeldHiHat(Score score) => Hit(score, 0, 2);

    private static Note HeldKick(Score score) => Hit(score, 1, 3, 1);

    /// <summary>The song opened from a file in which the hi-hat and the kick are held.</summary>
    private static Score Opened()
    {
        var score = Stage2MarkHelper.WithStandardDrumList(TestSongs.FromAlphaTex(Song));
        HeldHiHat(score).IsTieDestination = true;
        HeldKick(score).IsTieDestination = true;
        var opened = TestSongs.RoundTrip(score);
        AssertHeldFrom(Hit(opened, 0, 1), HeldHiHat(opened));
        AssertHeldFrom(Hit(opened, 1, 0, 1), HeldKick(opened));
        return opened;
    }

    private static IEditCommand Edit(string change) => change switch
    {
        "nothing" => new TestEditCommand(0, 0, 0, _ => { }, "Nothing"),
        "nothing-in-bar-2" => new TestEditCommand(0, 1, 1, _ => { }, "Nothing"),
        "hi-hat-state" => new HiHatStateCommand([Item(0, 0)]),
        "rim-shot" => new RimShotCommand([Item(0, 3)], true),
        "length" => new SetLengthCommand([At(0, 3)], Duration.Eighth),
        "length-in-bar-2" => new SetLengthCommand([At(1, 1)], Duration.Eighth),
        "insert-bar" => new InsertBarsCommand(2, 1, cutsHeldNotes: true),
        _ => new DeleteBarsCommand(2, 2),
    };

    [Theory]
    [InlineData("nothing")]
    [InlineData("nothing-in-bar-2")]
    [InlineData("hi-hat-state")]
    [InlineData("rim-shot")]
    [InlineData("length")]
    [InlineData("length-in-bar-2")]
    [InlineData("insert-bar")]
    [InlineData("delete-bar")]
    public void AnEditBesideAHitHeldFromAnotherDrumOrFromFurtherBack_LeavesItHeld_AndUndoGivesTheSongBack(string change)
    {
        var score = Opened();
        var heldFromAnotherDrum = HeldHiHat(score);
        var heldFromFurtherBack = HeldKick(score);
        var (snare, firstKick) = (heldFromAnotherDrum.TieOrigin, heldFromFurtherBack.TieOrigin);

        var result = Edit(change).Apply(score);

        Assert.True(result.Success, result.Message);
        AssertHeldFrom(snare, heldFromAnotherDrum);
        AssertHeldFrom(firstKick, heldFromFurtherBack);
        EditTestHelper.AssertUndoAndRedo(Opened(), Edit(change));
    }

    [Fact]
    public void AnEditThatChangesNothing_LeavesTheSoundAsItIs()
    {
        var score = Opened();
        byte[] before = MidiWriter.ToBytes(score);

        BarRules.Finish(ScoreFacts.AllBars(score));

        Assert.Equal(before, MidiWriter.ToBytes(score));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WhenOneOfTheTwoDrumsIsChanged_TheHeldHitIsStruck_AndUndoHoldsItAgain(int beat)
    {
        var score = Opened();
        var held = HeldHiHat(score);
        var snare = held.TieOrigin;
        double kick = Hit(score, 1, 1).PercussionArticulation;
        var command = new TestEditCommand(0, 0, beat, changed => changed.Notes[0].PercussionArticulation = kick, "Another drum");

        Assert.True(command.Apply(score).Success);

        Assert.False(held.IsTieDestination);
        Assert.Null(held.TieOrigin);
        Assert.Null(snare!.TieDestination);
        command.Undo(score);
        AssertHeldFrom(snare, held);
    }

    [Fact]
    public void ABarPutBetweenTheTwoHits_StrikesTheHeldOne()
    {
        var song = Stage2MarkHelper.WithStandardDrumList(TestSongs.FromAlphaTex(Song));
        Hit(song, 2, 0).IsTieDestination = true;
        var score = TestSongs.RoundTrip(song);
        var held = Hit(score, 2, 0);
        AssertHeldFrom(Hit(score, 1, 3), held);

        var result = new InsertBarsCommand(2, 1, cutsHeldNotes: true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(held.IsTieDestination);
    }

    private static void AssertHeldFrom(Note? start, Note held)
    {
        Assert.NotNull(start);
        Assert.True(held.IsTieDestination);
        Assert.Same(start, held.TieOrigin);
        Assert.Same(held, start.TieDestination);
    }
}

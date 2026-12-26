using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Several triplets taken off at once find their time behind the last of them.</summary>
public class TripletRowTests
{
    private const string Triplet = "0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} ";
    private const string Plain = "0.6.8 2.6.8 3.6.8 ";
    private const string RestsInFront = "0.6.8{tu 3} 2.6.8{tu 3} r.8{tu 3} r.8{tu 3} r.8{tu 3} 3.6.8{tu 3} r.8{tu 3} 5.6.8{tu 3} 7.6.8{tu 3} ";
    private const string RestsPlain = "0.6.8 2.6.8 r.8 r.8 r.8 3.6.8 r.8 5.6.8 7.6.8 ";

    private static List<BeatPosition> First(int count) => Enumerable.Range(0, count).Select(beat => Beat(0, beat)).ToList();

    /// <summary>As AssertProven, for bars that start with their own time signature.</summary>
    private static void Prove(string bars, Func<IEditCommand> command, string expectedBars)
    {
        const string Header = "\\title \"T\" . ";
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(Header + bars), command(), Header + expectedBars);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Header + bars), command());
    }

    [Theory]
    [InlineData("\\ts 4 4 :4 " + Triplet + Triplet + "r.2 |", 6, "\\ts 4 4 :4 " + Plain + Plain + "r.4 |")]
    [InlineData("\\ts 5 4 :4 " + RestsInFront + "r.2 |", 9, "\\ts 5 4 :4 " + RestsPlain + "r.8 |")]
    public void TripletsInARow_TakeTheirTimeFromTheRestBehindThem_AndKeepTheirOwnRests(string song, int chosen, string expected)
    {
        Prove(song, () => new RemoveTupletCommand(First(chosen)), expected);
    }

    [Fact]
    public void TwoRowsWithANoteBetweenThem_EachUseTheirOwnRest()
    {
        Prove("\\ts 6 4 :4 " + Triplet + "r.4 5.6.4 " + Triplet + "r.4 0.6.4 |",
            () => new RemoveTupletCommand([Beat(0, 0), Beat(0, 5)]),
            "\\ts 6 4 :4 " + Plain + "r.8 5.6.4 " + Plain + "r.8 0.6.4 |");
    }

    [Fact]
    public void ATripletThatIsNotChosen_AndBeginsWithARest_IsLeftAlone()
    {
        AssertRefused(Song(Triplet + "r.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} r.2 |"), new RemoveTupletCommand([Beat(0, 0)]), "Bar 1 is full: shorten a note first.");
    }

    [Theory]
    [InlineData(Triplet + Triplet + "r.8 5.6.8 5.6.4 |", 6)]
    [InlineData(RestsInFront + "r.4 |", 9)]
    public void WithoutRoomForAllOfThem_TheRowIsRefused(string song, int chosen)
    {
        AssertRefused(Song(song), new RemoveTupletCommand(First(chosen)), "Bar 1 is full: shorten a note first.");
    }
}

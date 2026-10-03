using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Midi;

public class TabPlannerTests
{
    private static readonly Tuning Guitar = TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 40);

    [Fact]
    public void ChooseTuning_AddsLowStringsOnlyWhenNeeded()
    {
        Assert.Equal(6, Guitar.OpenStrings.Length);
        Assert.Equal(7, TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 38).OpenStrings.Length);
        Assert.Equal(8, TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 31).OpenStrings.Length);
        Assert.Equal(4, TabPlanner.ChooseTuning(InstrumentFamily.Bass, 28).OpenStrings.Length);
        Assert.Equal(5, TabPlanner.ChooseTuning(InstrumentFamily.Bass, 26).OpenStrings.Length);
        Assert.False(TabPlanner.ChooseTuning(InstrumentFamily.Keys, 60).IsFretted);
    }

    [Fact]
    public void ChooseTuning_TunesDownForMusicBelowTheExtraStrings()
    {
        // Lowest bass note A0 (21) is below a 5-string's B0 (23): all five strings go down 2 semitones.
        Assert.Equal([41, 36, 31, 26, 21], TabPlanner.ChooseTuning(InstrumentFamily.Bass, 21).OpenStrings);
        Assert.Equal(28, TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 28).OpenStrings[^1]);
    }

    [Fact]
    public void PlaceChord_PlaysOpenEMajorAsAGuitaristWould()
    {
        int[] eMajor = [40, 47, 52, 56, 59, 64];

        var places = TabPlanner.PlaceChord(eMajor, Guitar, handPosition: 1);

        Assert.Equal([0, 2, 2, 1, 0, 0], places.Select(place => place!.Fret));
        Assert.Equal([6, 5, 4, 3, 2, 1], places.Select(place => place!.String));
    }

    [Fact]
    public void PlaceChord_LeavesOutNotesThatFitNowhere()
    {
        var places = TabPlanner.PlaceChord([100, 64], Guitar, handPosition: 0);

        Assert.Null(places[0]);
        Assert.Equal(new FretPlace(1, 0), places[1]);
    }

    [Fact]
    public void PlaceChord_StaysNearTheHand()
    {
        // A4 (69) can be fret 5 on string 1 or fret 10 on string 2; a hand at fret 9 takes string 2.
        var place = TabPlanner.PlaceChord([69], Guitar, handPosition: 9)[0];

        Assert.Equal(new FretPlace(2, 10), place);
    }
}

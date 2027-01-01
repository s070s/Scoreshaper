using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Midi;

public class TabPlannerTests
{
    private static readonly Tuning Guitar = TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 40);

    [Fact]
    public void PlaceVoice_ChordsOfEveryNoteOfTheNeck_ArePlacedAtOnce()
    {
        int[] all = [.. Enumerable.Range(40, 49)];
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var chords = Enumerable.Range(0, 50)
            .Select(start => new VoiceMoment(start, all, [.. all.Select(_ => start + 1)], Guitar, []))
            .ToList();

        var places = TabPlanner.PlaceVoice(chords)[0];

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
        Assert.Equal([1, 2, 3, 4, 5, 6], places.OfType<FretPlace>().Select(place => place.String).Order());
    }

    [Fact]
    public void ChooseTuning_AddsLowStringsOnlyWhenNeeded()
    {
        Assert.Equal(6, Guitar.OpenStrings.Length);
        Assert.Equal(6, TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 38).OpenStrings.Length);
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
    public void PlaceChord_KeepsAChordWithinTheStretchOfAHand()
    {
        // F2 and F3 with the hand at fret 6: frets 1 and 3, not a reach of five frets or more.
        var places = TabPlanner.PlaceChord([41, 53], Guitar, handPosition: 6);

        Assert.Equal([1, 3], places.Select(place => place!.Fret));
    }

    [Fact]
    public void PlaceChord_StillPlacesTwoNotesFarApart()
    {
        var places = TabPlanner.PlaceChord([41, 86], Guitar, handPosition: 1);

        Assert.All(places, Assert.NotNull);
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

    [Theory]
    [InlineData(39, new[] { 63, 58, 54, 49, 44, 39 })]
    [InlineData(38, new[] { 62, 57, 53, 48, 43, 38 })]
    [InlineData(36, new[] { 60, 55, 51, 46, 41, 36 })]
    [InlineData(35, new[] { 64, 59, 55, 50, 45, 40, 35 })]
    [InlineData(31, new[] { 64, 59, 55, 50, 45, 40, 35, 30 })]
    public void ChooseTuning_TunesSixStringsDownBeforeItAddsAString(int lowestPitch, int[] openStrings)
    {
        Assert.Equal(openStrings, TabPlanner.ChooseTuning(InstrumentFamily.Guitars, lowestPitch).OpenStrings);
    }

    // One moment per pitch, each ringing until the next one starts.
    private static List<FretPlace> PlaceLine(Tuning tuning, IEnumerable<int> pitches)
    {
        var moments = pitches.Select((pitch, index) => new VoiceMoment(index, [pitch], [index + 1], tuning, [])).ToList();
        return [.. TabPlanner.PlaceVoice(moments).Select(places => places[0]!)];
    }

    [Fact]
    public void PlaceVoice_PlaysARepeatedRiffOnTheSameLowFrets()
    {
        // A4 F4, then D4 D#4 C4 G3 eight times: note by note this climbed up the low string.
        int[] figure = [62, 63, 60, 55];
        List<int> riff = [69, 65, .. Enumerable.Range(0, 8).SelectMany(_ => figure)];

        var places = PlaceLine(Guitar, riff);

        Assert.All(places, place => Assert.InRange(place.Fret, 0, 5));
        var repeats = places.Skip(2).Chunk(figure.Length).ToList();
        Assert.All(repeats, repeat => Assert.Equal(repeats[0], repeat));
        Assert.Equal(places, PlaceLine(Guitar, riff));
    }

    [Fact]
    public void PlaceVoice_KeepsARepeatedArpeggioBelowFretSixteen()
    {
        int[] arpeggio = [58, 61, 64, 70, 73, 76, 79, 76, 73, 70, 64, 61, 58];

        var places = PlaceLine(TabPlanner.ChooseTuning(InstrumentFamily.Guitars, 35), [.. arpeggio, .. arpeggio, .. arpeggio]);

        Assert.All(places, place => Assert.InRange(place.Fret, 0, 15));
    }

    [Fact]
    public void PlaceVoice_KeepsTheShapeOfOpenEMajor()
    {
        int[] eMajor = [40, 47, 52, 56, 59, 64];

        var places = TabPlanner.PlaceVoice([new VoiceMoment(0, eMajor, [1, 1, 1, 1, 1, 1], Guitar, [])])[0];

        Assert.Equal([0, 2, 2, 1, 0, 0], places.Select(place => place!.Fret));
        Assert.Equal([6, 5, 4, 3, 2, 1], places.Select(place => place!.String));
    }

    [Fact]
    public void PlaceVoice_TakesALongLineAcrossTheStrings()
    {
        var places = PlaceLine(Guitar, Enumerable.Range(40, 49));

        Assert.Equal(places.Select(place => place.String).OrderDescending(), places.Select(place => place.String));
        Assert.Equal(new FretPlace(1, 24), places[^1]);
    }

    [Fact]
    public void PlaceVoice_AvoidsAStringThatIsHeld_ButLeavesNoNoteOutForIt()
    {
        var ringing = TabPlanner.PlaceVoice([new VoiceMoment(0, [64], [10], Guitar, []), new VoiceMoment(1, [69], [2], Guitar, [])]);
        var known = TabPlanner.PlaceVoice([new VoiceMoment(0, [69], [1], Guitar, [1])]);
        var onlyOneString = TabPlanner.PlaceVoice([new VoiceMoment(0, [40], [10], Guitar, []), new VoiceMoment(1, [41], [2], Guitar, [])]);

        Assert.NotEqual(ringing[0][0]!.String, ringing[1][0]!.String);
        Assert.Equal(new FretPlace(2, 10), known[0][0]);
        Assert.Equal(new FretPlace(6, 1), onlyOneString[1][0]);
    }

    [Fact]
    public void PlaceVoice_PlansTwentyThousandMomentsInGoodTime()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var places = PlaceLine(Guitar, Enumerable.Range(0, 20_000).Select(index => 40 + (index * 7 % 45)));

        Assert.Equal(20_000, places.Count);
        // Only to catch a runaway: it takes well under a second.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"{watch.Elapsed}");
    }

    private static readonly Tuning SevenStrings = new([64, 59, 55, 50, 45, 40, 35]);

    [Fact]
    public void PlaceChord_PutsAHighOpenStringOverFrettedNotes()
    {
        var places = TabPlanner.PlaceChord([73, 66, 64, 62], SevenStrings, handPosition: 12);

        Assert.Equal([14, 11, 0, 12], places.Select(place => place!.Fret));
        Assert.Equal([2, 3, 1, 4], places.Select(place => place!.String));
    }

    [Fact]
    public void PlaceChord_NoOrderWithinTheStretchOfAHand_KeepsTheFirstResult()
    {
        var places = TabPlanner.PlaceChord([41, 86], Guitar, handPosition: 1);

        Assert.Equal([1, 22], places.Select(place => place!.Fret));
        Assert.Equal([6, 1], places.Select(place => place!.String));
    }

    [Fact]
    public void PlaceChord_TenNotesThatNoOrderCanHold_AreAnsweredAtOnce()
    {
        var tenStrings = new Tuning([64, 59, 55, 50, 45, 40, 35, 30, 25, 20]);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var places = TabPlanner.PlaceChord([88, 21, 64, 59, 55, 50, 45, 40, 35, 30], tenStrings, handPosition: 1);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
        Assert.Equal([24, 1, 5, 4, 5, 5, 5, 5, 5, 5], places.Select(place => place!.Fret));
    }
}

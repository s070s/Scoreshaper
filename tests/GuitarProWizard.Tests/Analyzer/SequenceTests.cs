using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>What follows what in a track: symbols, chances, frequent runs, and the length after which it repeats.</summary>
[Collection(AlphaTabCollection.Name)]
public class SequenceTests
{
    private static NoteTable Table(string tex) => NoteTable.Read(TestSongs.FromAlphaTex(tex));

    private static string[] Lines(string tex, SequenceKind kind) =>
        [.. SequenceReader.Read(Table(tex), kind).Select(line => string.Join(' ', line.Symbols.Select(symbol => SequenceReader.TextOf(kind, symbol))))];

    /// <summary>Bars of eighths on the third string (open = G3) with these frets.</summary>
    private static string Bars(params string[] frets) => ":8 " + string.Join(" | ", frets.Select(bar => string.Join(' ', bar.Split(' ').Select(fret => fret == "r" ? "r" : fret + ".3"))));

    private static TransitionTable Transitions(params int[] symbols) => TransitionTable.Of(SequenceKind.Pitch, [new SymbolLine(0, symbols, symbols)]);

    [Fact]
    public void AMelodyInTwoKeys_HasTheSameIntervals_AndOtherPitches()
    {
        const string low = ":4 3.5 (0.4 3.5) 2.4 x.4 | 3.4 r.2 r.4";
        const string high = ":4 5.5 (2.4 5.5) 4.4 x.4 | 5.4 r.2 r.4";

        Assert.Equal(["+2 +2 +1"], Lines(low, SequenceKind.Interval));
        Assert.Equal(Lines(low, SequenceKind.Interval), Lines(high, SequenceKind.Interval));
        Assert.Equal(["C3 D3 E3 F3"], Lines(low, SequenceKind.Pitch));
        Assert.Equal(["D3 E3 F#3 G3"], Lines(high, SequenceKind.Pitch));
    }

    [Fact]
    public void RhythmAndChords_AreReadAsSymbols_AndARestOfABarStartsANewLine()
    {
        Assert.Equal(["1/4 1/8 1/8 1/4", "1/8 triplet 1/8 triplet 1/8 triplet 1/2 dotted"],
            Lines(":4 3.5 :8 3.5 3.5 :4 3.5 r | r.1 | :8 3.5{tu 3} 3.5{tu 3} 3.5{tu 3} 3.5.2{d}", SequenceKind.Rhythm));
        Assert.Equal(["Am F C"], Lines(""":4 0.5 {ch "Am"} 0.5 {ch "Am"} 0.5 {ch "F"} 0.5 | 0.5.1 {ch "C"}""", SequenceKind.Chord));
        Assert.Empty(Lines(":4 0.5 0.5 r.2", SequenceKind.Chord));
        Assert.Empty(Lines("""\track "D" \instrument percussion :1 36""", SequenceKind.Pitch));
        Assert.Equal(["Whole"], Lines("""\track "D" \instrument percussion :1 36""", SequenceKind.Rhythm));
    }

    [Fact]
    public void WhatComesNext_HasItsChance_AndTheChancesAddUpTo100()
    {
        var table = Transitions(1, 2, 1, 2, 1, 3, 1, 2);

        Assert.Equal([new NextSymbol(2, 3, 75), new NextSymbol(3, 1, 25)], table.After(1));
        Assert.Equal([new NextSymbol(1, 2, 100)], table.After(2));
        Assert.Empty(table.After(9));

        var joined = Transitions(1, 3);
        joined.Add(table);
        Assert.Equal([new NextSymbol(2, 3, 60), new NextSymbol(3, 2, 40)], joined.After(1));
        Assert.Equal(5, joined.Symbols[1]);
    }

    [Fact]
    public void OneRepeatedNote_IsNotVaried_AndRandomNotesAreHardToGuess()
    {
        var same = Transitions([.. Enumerable.Repeat(5, 40)]).Predictability();
        Assert.Equal((0, 100), (same.Varied, same.Predictable));

        var random = new Random(3);
        var mixed = Transitions([.. Enumerable.Range(0, 5000).Select(_ => random.Next(8))]).Predictability();
        Assert.InRange(mixed.Varied!.Value, 99, 100);
        Assert.InRange(mixed.Predictable!.Value, 0, 1);
        Assert.Equal("All symbols come about equally often, and what comes next is hard to guess.", mixed.Sentence);

        var scale = Transitions([.. Enumerable.Range(0, 70).Select(note => note % 7)]).Predictability();
        Assert.Equal((100, 100), (scale.Varied, scale.Predictable));

        var few = Transitions(1, 2, 3).Predictability();
        Assert.Equal((null, null, "Too few notes to say how varied this is."), (few.Varied, few.Predictable, few.Sentence));
    }

    [Fact]
    public void APlantedRun_ComesFirst_WithItsPlaces_AndItsPartsAreLeftOut()
    {
        // 5 7 8 is planted three times between notes that occur once.
        var table = Table(Bars("5 7 8 1 2 3 4 6", "9 5 7 8 10 11 12 13", "14 15 16 17 18 5 7 8"));
        var runs = SequenceRuns.Find(table, SequenceReader.Read(table, SequenceKind.Pitch));

        var run = Assert.Single(runs);
        Assert.Equal(["C4", "D4", "D#4"], run.Symbols.Select(symbol => SequenceReader.TextOf(SequenceKind.Pitch, symbol)));
        Assert.Equal([(0, 0), (0, 1), (0, 2)], run.Places.Select(place => (place.Track, place.Bar)));
    }

    [Fact]
    public void OfALongRiff_OnlyItsStartIsListed_AndAShorterRunThatComesMoreOftenStays()
    {
        var table = Table(Bars("1 2 3 4 5 6 7 8", "9 10 11 12 13 14 15 16", "1 2 3 4 5 6 7 8", "9 10 11 12 13 14 15 16", "17 18 1 2 19 20 21 22"));
        var runs = SequenceRuns.Find(table, SequenceReader.Read(table, SequenceKind.Pitch));

        Assert.Equal([(2, 3), (8, 2)], runs.Select(run => (run.Symbols.Count, run.Count)));
        Assert.Equal([0, 2], runs[1].Places.Select(place => place.Bar));
        Assert.Single(SequenceRuns.Find(table, SequenceReader.Read(table, SequenceKind.Pitch), shortest: 3));
    }

    [Theory]
    [InlineData(1, "1 2 3 4 5 6 7 8")]
    [InlineData(2, "1 2 3 4 5 6 7 8", "8 7 6 5 4 3 2 1")]
    [InlineData(4, "1 2 3 4 5 6 7 8", "9 9 10 10 11 11 12 12", "1 3 5 7 9 11 13 15", "8 7 6 5 4 3 2 1")]
    public void TheLengthOfARiff_IsFound(int bars, params string[] riff)
    {
        string[] song = [.. Enumerable.Repeat(riff, 8 / bars * 2).SelectMany(bar => bar)];

        Assert.Equal(new RepeatLength(bars, 1), RepeatLength.Of(Table(Bars(song)), 0));
    }

    [Fact]
    public void ARiffOfABarAndAHalf_IsFound_AndMusicWithoutARepeatHasNone()
    {
        string[] riff = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12"];
        string[] eighths = [.. Enumerable.Repeat(riff, 6).SelectMany(notes => notes)];
        Assert.Equal(1.5, RepeatLength.Of(Table(Bars([.. eighths.Chunk(8).Select(bar => string.Join(' ', bar))])), 0)!.Bars);

        var random = new Random(1);
        string[] free = [.. Enumerable.Range(0, 16).Select(_ => string.Join(' ', Enumerable.Range(0, 8).Select(_ => random.Next(20))))];
        Assert.Null(RepeatLength.Of(Table(Bars(free)), 0));
        Assert.Null(RepeatLength.Of(Table("r.1"), 0));
    }
}

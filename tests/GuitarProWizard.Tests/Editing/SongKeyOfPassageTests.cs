using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>In a song that changes key, "Song key" is the key of the selected passage.</summary>
[Collection(AlphaTabCollection.Name)]
public class SongKeyOfPassageTests
{
    // One bar each of the E major and the B flat major scale, on a guitar.
    private const string EBar = ":8 7.5 9.5 6.4 7.4 9.4 6.3 8.3 9.3";
    private const string BFlatBar = ":8 1.5 3.5 5.5 6.5 3.4 5.4 7.4 8.4";
    // One C and rests: on its own this bar is in another key than E major.
    private const string CBar = ":4 8.6 r r r";

    private const string ChangeSentence = "The key changes in bar 9. For the key of each part, select the bars before and after it on their own.";

    private static readonly int[] DAndF = [50, 53];

    private static string Bars(string bar, int count) => string.Join(" | ", Enumerable.Repeat(bar, count));

    /// <summary>Eight bars of E major, then eight of B flat major.</summary>
    private static string TwoKeys => $"\\title \"T\" . \\ks E {Bars(EBar, 8)} | \\ks Bb {Bars(BFlatBar, 8)}";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatOf(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static EditorTool Harmonize() => EditorTools.Registry.ForAction(EditorAction.Harmonize)!;

    private static string HarmonizePreview(EditorScreen screen) => Harmonize().Preview!(screen, ToolValues.Defaults(Harmonize().Fields));

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    private static void MarkMinor(EditorScreen screen, int bars)
    {
        foreach (var masterBar in screen.Score.MasterBars.Take(bars))
        {
            masterBar.KeySignatureType = KeySignatureType.Minor;
        }
    }

    [Fact]
    public void ADInTheBFlatPart_GetsFAsItsThirdAbove()
    {
        var screen = Open(TwoKeys);
        screen.Selection.SelectBeat(BeatOf(screen, 8, 2));

        Assert.Equal("1 beat gets a third above in Bb/Gm.", HarmonizePreview(screen));
        Assert.True(Harmonize().Run(screen, ToolValues.Defaults(Harmonize().Fields)).Success);

        Assert.Equal(DAndF, BeatOf(screen, 8, 2).Notes.Select(note => (int)note.RealValue).Order());
    }

    [Fact]
    public void TheWholeTrack_GetsTheKeyOfTheWholeSong_AndSaysWhereTheKeyChanges()
    {
        var screen = Open(TwoKeys);
        var found = KeyFinder.Find(screen.Score);
        var wholeSong = found.Key ?? found.FileSignatureKey ?? found.LikeliestKey;
        screen.Selection.SelectTrack(screen.Score.Tracks[0]);

        string preview = HarmonizePreview(screen);

        Assert.Contains($"above in {wholeSong!.Value.Text}", preview);
        Assert.EndsWith(ChangeSentence, preview);
    }

    [Fact]
    public void EachPart_KeepsItsOwnSpellingAndItsMinor()
    {
        var screen = Open(TwoKeys);
        MarkMinor(screen, 8);
        var key = new KeptSongKey();

        SelectBar(screen, 0);
        Assert.Contains("above in E/C#m.", HarmonizePreview(screen));
        SelectBar(screen, 8);
        Assert.Contains("above in Bb/Gm.", HarmonizePreview(screen));

        screen.Selection.Clear();
        key.Read(screen);
        Assert.Equal((1, "Natural Minor"), (key.Scale.Root, key.Scale.Scale.Name));
        screen.Cursor.GoToBar(8);
        Assert.False(key.IsOutOfDate(screen));
        Assert.Equal((10, "Major"), (key.Scale.Root, key.Scale.Scale.Name));
    }

    [Fact]
    public void AShortSecondPassage_GetsTheKeyOfAllBarsWithItsSignature()
    {
        var screen = Open($"\\title \"T\" . \\ks E {Bars(EBar, 8)} | \\ks Bb {Bars(BFlatBar, 12)} | \\ks E {Bars(CBar, 2)}");

        SelectBar(screen, 20);

        Assert.Contains("above in E/C#m.", HarmonizePreview(screen));
    }

    [Fact]
    public void APassageWithoutNotes_GetsItsWrittenSignature()
    {
        var screen = Open($"\\title \"T\" . \\ks E {EBar} | \\ks Bb :1 r");
        var key = new KeptSongKey();
        screen.Cursor.GoToBar(1);

        key.Read(screen);

        Assert.Equal(10, key.Scale.Root);
    }

    [Fact]
    public void ASongWithOneSignature_GivesTheSameKeyFromEveryBar()
    {
        var screen = Open($"\\title \"T\" . {Bars(BFlatBar, 2)}");

        SelectBar(screen, 1);

        Assert.Contains("above in Bb/Gm.", HarmonizePreview(screen));
        Assert.DoesNotContain("The key changes", HarmonizePreview(screen));
    }

    [Fact]
    public void ChordNames_AreSpelledWithTheSignsOfTheirOwnBar()
    {
        var screen = Open("\\title \"T\" . \\ks E :1 (6.5 5.4 3.3) | \\ks Bb (6.5 5.4 3.3)");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var result = ChordNameTool.RunNameFromNotes(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.Equal(["D#", "Eb"], [BeatOf(screen, 0, 0).Chord!.Name, BeatOf(screen, 1, 0).Chord!.Name]);
        Assert.Equal("Looks like: D#", new ChordBoxWindowState(BeatOf(screen, 0, 0)).LooksLike());
        Assert.Equal("Looks like: Eb", new ChordBoxWindowState(BeatOf(screen, 1, 0)).LooksLike());
    }

    [Fact]
    public void RomanNumerals_AreWrittenInTheKeyOfTheirBar()
    {
        var screen = Open($"\\title \"T\" . \\ks E {EBar} | \\ks Bb {BFlatBar}");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        string dSharp = ChordBuilderTool.Fields.Single(field => field.Key == "root").Choices![4];
        var values = ToolValues.Defaults(ChordBuilderTool.Fields).With("root", dSharp).With("label", "Roman numeral");

        var result = ChordBuilderTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["VII", "IV"], [BeatOf(screen, 0, 0).Chord!.Name, BeatOf(screen, 1, 0).Chord!.Name]);
    }

    [Fact]
    public void ARomanNumeralAboveABeat_IsReadInTheKeyOfItsBar()
    {
        var screen = Open($"\\title \"T\" . \\ks E {Bars(EBar, 8)} | \\ks Bb :1 1.5 {{ch \"IV\"}} | {Bars(BFlatBar, 7)}");

        var chords = BarChords.Read(screen.Score, screen.Score.Tracks[0].Staves[0], 8, 1, "", [], DiatonicStep.SongScaleOf(screen.Score));

        Assert.Equal(3, chords.Single()!.Root);
    }
}

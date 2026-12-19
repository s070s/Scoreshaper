using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class PaneHighlightTests
{
    private const int C = 0;
    private const int G = 7;
    private const int A = 9;

    // G major: G A B C D E F# G, twice.
    private const string GMajorSong = "\\title \"T\" . \\track \"G\" :4 3.6 5.6 7.6 3.5 | 5.5 2.4 4.4 3.6 | 3.6 5.6 7.6 3.5 | 5.5 2.4 4.4 3.6 |";

    private static readonly int[] CMajorChord = [60, 64, 67];
    private static readonly int[] G7Chord = [55, 59, 62, 65];
    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, C);

    private static PaneHighlight Scale(string name, int root, ScaleChoice? songScale = null) =>
        PaneHighlight.Build(name, root, songScale ?? CMajor, PaneHighlight.Off, C);

    private static PaneHighlight Chord(string name, int root, string scaleName = PaneHighlight.Off) =>
        PaneHighlight.Build(scaleName, C, CMajor, name, root);

    [Fact]
    public void SongKey_IsTheMajorScaleOfTheKeyTheNotesSuggest()
    {
        var songScale = PaneHighlight.SongScaleOf(TestSongs.FromAlphaTex(GMajorSong));

        Assert.Equal(new ScaleChoice(ScaleTable.Find("Major")!, G), songScale);
    }

    [Fact]
    public void SongKey_MarksItsNotesInEveryOctave_AndItsRootApart()
    {
        var highlight = Scale(PaneHighlight.SongKey, C, new ScaleChoice(ScaleTable.Find("Major")!, G));

        Assert.Equal(PaneMark.ScaleRoot, highlight.MarkOf(55));
        Assert.Equal(PaneMark.ScaleRoot, highlight.MarkOf(79));
        Assert.Equal(PaneMark.Scale, highlight.MarkOf(69));
        Assert.Equal(PaneMark.Scale, highlight.MarkOf(66));
        Assert.Equal(PaneMark.None, highlight.MarkOf(65));
        Assert.Equal(PaneMark.None, highlight.MarkOf(61));
    }

    [Fact]
    public void AChosenScale_UsesItsOwnRoot_NotTheSongKey()
    {
        var highlight = Scale("Minor Pentatonic", A);

        int[] marked = [.. Enumerable.Range(57, 12).Where(pitch => highlight.MarkOf(pitch) != PaneMark.None)];
        Assert.Equal([57, 60, 62, 64, 67], marked);
        Assert.Equal(PaneMark.ScaleRoot, highlight.MarkOf(57));
        Assert.Equal(PaneMark.Scale, highlight.MarkOf(60));
    }

    [Fact]
    public void ScaleOffOrAnUnknownName_MarkNothing()
    {
        Assert.All(Enumerable.Range(0, 128), pitch => Assert.Equal(PaneMark.None, Scale(PaneHighlight.Off, C).MarkOf(pitch)));
        Assert.All(Enumerable.Range(0, 128), pitch => Assert.Equal(PaneMark.None, Scale("No such scale", C).MarkOf(pitch)));
        Assert.All(Enumerable.Range(0, 128), pitch => Assert.Equal(PaneMark.None, PaneHighlight.None.MarkOf(pitch)));
    }

    [Fact]
    public void AChord_MarksItsTonesInEveryOctave_AndItsRootApart()
    {
        var major = Chord("Major", C);
        var dominant = Chord("Dominant 7", G);

        Assert.Equal([PaneMark.ChordRoot, PaneMark.Chord, PaneMark.Chord], CMajorChord.Select(major.MarkOf));
        Assert.Equal(PaneMark.ChordRoot, major.MarkOf(36));
        Assert.Equal(PaneMark.None, major.MarkOf(62));
        Assert.Equal([PaneMark.ChordRoot, PaneMark.Chord, PaneMark.Chord, PaneMark.Chord], G7Chord.Select(dominant.MarkOf));
        Assert.Equal(PaneMark.None, dominant.MarkOf(60));
    }

    [Fact]
    public void AChordToneWinsOverTheScale_AndTheScaleStillMarksTheRest()
    {
        var highlight = Chord("Minor", A, "Major");

        Assert.Equal(PaneMark.ChordRoot, highlight.MarkOf(57));
        Assert.Equal(PaneMark.Chord, highlight.MarkOf(60));
        Assert.Equal(PaneMark.Scale, highlight.MarkOf(62));
        Assert.Equal(PaneMark.None, highlight.MarkOf(61));
    }

    [Fact]
    public void ChordOffOrAnUnknownName_MarkNoChord()
    {
        Assert.Equal(PaneMark.None, Chord(PaneHighlight.Off, C).MarkOf(60));
        Assert.Equal(PaneMark.None, Chord("No such chord", C).MarkOf(60));
    }

    [Fact]
    public void TheChoiceLists_StartWithOff_AndRootsAreTheTwelveNotesFromC()
    {
        Assert.Equal([PaneHighlight.Off, PaneHighlight.SongKey, PaneHighlight.SelectedNotes, "Major"], PaneHighlight.ScaleChoices.Take(4));
        Assert.Equal([PaneHighlight.Off, "Major", "Minor"], PaneHighlight.ChordChoices.Take(3));
        Assert.Equal(12, PaneHighlight.RootChoices.Count);
        Assert.Equal("C", PaneHighlight.RootChoices[0]);
        Assert.Equal(6, PaneHighlight.RootOf(PaneHighlight.RootChoices[6]));
        Assert.Equal(0, PaneHighlight.RootOf("not a note"));
    }
}

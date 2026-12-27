using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Splitting.SplitTestData;
using Section = AlphaTab.Model.Section;

namespace GuitarProWizard.Tests.Splitting;

/// <summary>Made-up section names take no letter the song uses itself.</summary>
[Collection(AlphaTabCollection.Name)]
public class OwnSectionLettersTests
{
    /// <summary>A mark every four bars; null = no mark there.</summary>
    private static List<string> NamesFor(string?[] marks, string? firstLetter = null)
    {
        var bars = PlainBars(marks.Length * 4);
        for (int index = 0; index < marks.Length; index++)
        {
            bars[index * 4] = Bar(index * 4, marks[index]) with { MarkerLetter = index == 0 ? firstLetter : null };
        }

        var split = new SplitSettings
        {
            UseSectionMarkers = true,
            FindSectionsFromMusic = false,
            MinimumBarsPerPart = 4,
            MaximumBarsPerPart = 32,
        };
        return SectionFinder.Find(Analysis(bars), split, new MatchSettings()).Select(section => section.Name).ToList();
    }

    [Fact]
    public void LettersOfTheSongsOwnNames_AreSkipped()
    {
        Assert.Equal(["Section C", "A", "Section D", "B"], NamesFor(["", "A", "", "B"]));
        Assert.Equal(["[A]", "Section B"], NamesFor(["[A]", ""]));
        Assert.Equal(["Verse", "Section A"], NamesFor(["Verse", ""]));
        Assert.Equal(["A Verse", "Section B"], NamesFor(["A Verse", ""], firstLetter: "A"));
        Assert.Equal(["Section A", "Section B"], NamesFor(["", ""]));
    }

    [Theory]
    [InlineData("I'", "I")]
    [InlineData("A1", "A")]
    [InlineData("Section A:", "A")]
    [InlineData("A - part 1", "A")]
    [InlineData("A: Intro", "A")]
    [InlineData("A-2", "A")]
    [InlineData("A (0:00)", "A")]
    [InlineData("A 82 bpm", "A")]
    [InlineData("D 2:04 75bpm", "D")]
    [InlineData("[c]", "C")]
    [InlineData("A Living Reflection", "")]
    [InlineData("A Bit Of Finger", "")]
    [InlineData("I am the power", "")]
    [InlineData("Verse A", "")]
    [InlineData("Bridge", "")]
    public void LetterIn_TakesOnlyANameThatIsALetter(string name, string letter)
    {
        Assert.Equal(letter, SectionLetterNames.LetterIn(name));
    }

    [Fact]
    public void TheNextFreeLetter_CountsNamesThatAreALetter()
    {
        var score = TestSongs.FromAlphaTex(":1 r | r | r |");
        score.MasterBars[0].Section = new Section { Marker = "", Text = "A" };
        score.MasterBars[1].Section = new Section { Marker = "", Text = "B" };
        score.MasterBars[2].Section = new Section { Marker = "", Text = "[C]" };

        Assert.Equal("D", SectionLetters.NextFree(score));
    }
}

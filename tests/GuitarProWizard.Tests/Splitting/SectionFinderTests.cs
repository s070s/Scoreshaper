using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using static GuitarProWizard.Tests.Splitting.SplitTestData;

namespace GuitarProWizard.Tests.Splitting;

public class SectionFinderTests
{
    private static SplitSettings SectionSettings(bool useMarkers, bool fromMusic, int minimum, int maximum) => new()
    {
        UseSectionMarkers = useMarkers,
        FindSectionsFromMusic = fromMusic,
        MinimumBarsPerPart = minimum,
        MaximumBarsPerPart = maximum,
    };

    private static List<Section> FindSections(SongAnalysis analysis, SplitSettings split) =>
        SectionFinder.Find(analysis, split, new MatchSettings());

    [Fact]
    public void BothOptionsOff_WholeSongIsSectionA()
    {
        var analysis = Analysis(10);

        var sections = FindSections(analysis, SectionSettings(false, false, 4, 32));

        Assert.Equal([new Section(0, 9, "Section A", BoundaryReason.SongStart)], sections);
    }

    [Fact]
    public void FromMusic_NoGoodBoundary_GivesEvenSections()
    {
        var sections = FindSections(Analysis(15), SectionSettings(false, true, 5, 7));

        Assert.Equal([0, 5, 10], sections.Select(section => section.StartBar));
    }

    [Fact]
    public void FromMusic_SecondEndingIsNotANewSection()
    {
        // |: 0 1 2 | 1st ending 3 :| 2nd ending 4 | 5 6 7 ...
        var bars = PlainBars(12);
        bars[0] = Bar(0, repeatStart: true);
        bars[3] = Bar(3, repeatEnd: true, alternateEndings: 1);
        bars[4] = Bar(4, alternateEndings: 2);
        var analysis = Analysis(bars);
        analysis.RepeatBlocks = Core.Analysis.RepeatBlockFinder.Find(bars);

        var sections = FindSections(analysis, SectionSettings(false, true, 2, 32));

        Assert.DoesNotContain(4, sections.Select(section => section.StartBar));
    }

    [Fact]
    public void Markers_AreBoundariesAndNames()
    {
        var bars = PlainBars(12);
        bars[0] = Bar(0, marker: "Intro");
        bars[4] = Bar(4, marker: "Verse");
        bars[10] = Bar(10, marker: "Chorus");

        var sections = FindSections(Analysis(bars), SectionSettings(true, false, 4, 32));

        Assert.Equal(
            [
                new Section(0, 3, "Intro", BoundaryReason.Marker),
                new Section(4, 9, "Verse", BoundaryReason.Marker),
                new Section(10, 11, "Chorus", BoundaryReason.Marker),
            ],
            sections);
    }

    [Fact]
    public void Markers_NoMarkerAtStart_FirstSectionIsNamedByLetter()
    {
        var bars = PlainBars(8);
        bars[4] = Bar(4, marker: "Verse");

        var sections = FindSections(Analysis(bars), SectionSettings(true, false, 4, 32));

        Assert.Equal(
            [
                new Section(0, 3, "Section A", BoundaryReason.SongStart),
                new Section(4, 7, "Verse", BoundaryReason.Marker),
            ],
            sections);
    }

    [Fact]
    public void Music_RepeatEdgesScoreHighest()
    {
        var bars = PlainBars(12);
        bars[5] = Bar(5, repeatStart: true);
        bars[9] = Bar(9, repeatEnd: true);
        var analysis = Analysis(bars);
        analysis.RepeatBlocks = [new RepeatBlock(5, 9, 2)];

        var sections = FindSections(analysis, SectionSettings(false, true, 2, 8));

        Assert.Equal([0, 5, 10], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.Repeat, sections[1].Reason);
        Assert.Equal(BoundaryReason.Repeat, sections[2].Reason);
    }

    [Fact]
    public void Music_GridTie_TakesEarliest()
    {
        var sections = FindSections(Analysis(12), SectionSettings(false, true, 4, 8));

        Assert.Equal([0, 4, 8], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.EveryN, sections[1].Reason);
        Assert.Equal(11, sections[^1].EndBar);
    }

    [Fact]
    public void Music_NoCandidate_CutsAtMaximum()
    {
        var sections = FindSections(Analysis(14), SectionSettings(false, true, 5, 7));

        Assert.Equal([0, 7], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.Maximum, sections[1].Reason);
    }

    [Fact]
    public void Music_EmptyRunEdge_IsBoundary()
    {
        var analysis = Analysis(12);
        analysis.EmptyBars[6] = true;
        analysis.EmptyBars[7] = true;

        var sections = FindSections(analysis, SectionSettings(false, true, 2, 16));

        Assert.Equal([0, 8], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.EmptyBars, sections[1].Reason);
    }

    [Fact]
    public void Music_PatternStart_CountsOnlyWhenLongEnough()
    {
        var analysis = Analysis(8);
        analysis.Patterns =
        [
            new PatternOccurrence("P1", 3, 2, -1, 0),
            new PatternOccurrence("P2", 5, 1, -1, 0),
        ];

        var sections = FindSections(analysis, SectionSettings(false, true, 2, 6));

        Assert.Equal([0, 3], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.Music, sections[1].Reason);
    }

    [Fact]
    public void Music_MarkersAndMusicTogether_FindsBoundariesInsideMarkerStretch()
    {
        var bars = PlainBars(12);
        bars[0] = Bar(0, marker: "Intro");

        var sections = FindSections(Analysis(bars), SectionSettings(true, true, 4, 8));

        Assert.Equal(["Intro", "Section A", "Section B"], sections.Select(section => section.Name));
    }

    [Fact]
    public void Names_SameMusicSharesLetterAndGetsNumber()
    {
        int[] musicIds = [1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4];
        var analysis = Analysis(PlainBars(12), musicIds);

        var sections = FindSections(analysis, SectionSettings(false, true, 4, 8));

        Assert.Equal(["Section A", "Section B", "Section A 2"], sections.Select(section => section.Name));
    }
}

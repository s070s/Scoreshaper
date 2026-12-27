using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Splitting.SplitTestData;
using Automation = AlphaTab.Model.Automation;
using AutomationType = AlphaTab.Model.AutomationType;
using Score = AlphaTab.Model.Score;

namespace GuitarProWizard.Tests.Splitting;

[Collection(AlphaTabCollection.Name)]
public class SectionFinderTests
{
    private static Score SongOfBars(IEnumerable<string> bars) => TestSongs.FromAlphaTex("\\tempo 120 . " + string.Join(" | ", bars) + " |");

    /// <summary>Sixteen bars of rests; <paramref name="signatureOfBar"/> writes the time signature of a bar (0 is the first).</summary>
    private static Score SongOfTimes(Func<int, string> signatureOfBar) =>
        SongOfBars(Enumerable.Range(0, 16).Select(bar => $"\\ts {signatureOfBar(bar)} r.1"));

    private static void SetTempo(Score score, int bar, double tempo, float place) =>
        score.MasterBars[bar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = place });

    private static List<int> StartsOf(Score score) =>
        FindSections(Analysis(BarInfoReader.Read(score)), SectionSettings(false, true, 4, 32)).Select(section => section.StartBar).ToList();

    [Fact]
    public void Music_ATempoChangeInsideABar_IsNoSignOfASection()
    {
        var score = SongOfTimes(_ => "4 4");
        var plainStarts = StartsOf(score);

        SetTempo(score, 6, 126, 0.5f);

        var bars = BarInfoReader.Read(score);
        Assert.False(bars[6].TempoChange);
        Assert.Equal(126, bars[7].Tempo);
        Assert.False(bars[7].TempoChange);
        Assert.Equal(plainStarts, StartsOf(score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Music_ANewTempoAtTheStartOfABar_IsAChange(bool alsoChangesInside)
    {
        var score = SongOfTimes(_ => "4 4");
        SetTempo(score, 6, 126, 0);
        if (alsoChangesInside)
        {
            SetTempo(score, 6, 100, 0.5f);
        }

        Assert.True(BarInfoReader.Read(score)[6].TempoChange);
    }

    [Fact]
    public void Music_TheOldTempoBackAtABarLine_IsAChangeThere()
    {
        var score = SongOfTimes(_ => "4 4");
        SetTempo(score, 7, 90, 0.5f);
        SetTempo(score, 8, 120, 0);

        var bars = BarInfoReader.Read(score);

        Assert.False(bars[7].TempoChange);
        Assert.True(bars[8].TempoChange);
    }

    [Fact]
    public void Music_AfterOneOddBar_TheSectionStartsWhereTheOldTimeComesBack()
    {
        var starts = StartsOf(SongOfTimes(bar => bar == 8 ? "2 4" : "4 4"));

        Assert.Contains(9, starts);
        Assert.DoesNotContain(8, starts);
    }

    [Fact]
    public void Music_ATimeThatStays_StartsASectionAtOnce()
    {
        Assert.Contains(8, StartsOf(SongOfTimes(bar => bar < 8 ? "4 4" : "3 4")));
    }

    [Fact]
    public void Music_TimesThatChangeWithEveryBar_GiveNoPoints()
    {
        var alternating = SongOfTimes(bar => bar % 2 == 0 ? "7 8" : "4 4");

        Assert.Equal(StartsOf(SongOfTimes(_ => "4 4")), StartsOf(alternating));
    }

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
    public void Music_NoSign_CutsAfterTheLongestWholeGroups()
    {
        var sections = FindSections(Analysis(12), SectionSettings(false, true, 4, 8));

        Assert.Equal([0, 8], sections.Select(section => section.StartBar));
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
    public void Music_AOneBarBreak_BelongsToTheSectionBeforeIt()
    {
        var analysis = Analysis(16);
        analysis.EmptyBars[8] = true;

        var sections = FindSections(analysis, SectionSettings(false, true, 4, 16));

        Assert.Equal([0, 9], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.EmptyBars, sections[1].Reason);
    }

    [Fact]
    public void Music_ABreakOfFourBars_IsCutAtBothEnds()
    {
        var analysis = Analysis(16);
        for (int bar = 8; bar < 12; bar++)
        {
            analysis.EmptyBars[bar] = true;
        }

        var sections = FindSections(analysis, SectionSettings(false, true, 4, 16));

        Assert.Equal([0, 8, 12], sections.Select(section => section.StartBar));
    }

    [Fact]
    public void Music_AShortBreakThatStartsWithANewTempo_IsStillCutThere()
    {
        var bars = PlainBars(16);
        bars[8] = bars[8] with { TempoChange = true };
        var analysis = Analysis(bars);
        analysis.EmptyBars[8] = true;

        var starts = FindSections(analysis, SectionSettings(false, true, 4, 16)).Select(section => section.StartBar).ToList();

        Assert.Contains(8, starts);
        Assert.DoesNotContain(9, starts);
    }

    [Fact]
    public void Music_AShortBreakAtTheEndOfTheSong_StaysWithTheLastSection()
    {
        var analysis = Analysis(11);
        analysis.EmptyBars[9] = true;
        analysis.EmptyBars[10] = true;

        var sections = FindSections(analysis, SectionSettings(false, true, 2, 16));

        Assert.DoesNotContain(9, sections.Select(section => section.StartBar));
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
    public void Music_MarkersAndMusicTogether_NeverCutsInsideAMarkedSection()
    {
        var bars = PlainBars(12);
        bars[0] = Bar(0, marker: "Intro");

        var sections = FindSections(Analysis(bars), SectionSettings(true, true, 4, 8));

        Assert.Equal([new Section(0, 11, "Intro", BoundaryReason.Marker)], sections);
    }

    [Fact]
    public void Music_MarkersAndMusicTogether_FindsBoundariesBeforeTheFirstMarker()
    {
        var bars = BarsWithDoubleLines(12, 4);
        bars[8] = Bar(8, marker: "Verse");

        var sections = FindSections(Analysis(bars), SectionSettings(true, true, 4, 8));

        Assert.Equal([0, 4, 8], sections.Select(section => section.StartBar));
        Assert.Equal(["Section A", "Section B", "Verse"], sections.Select(section => section.Name));
    }

    [Fact]
    public void Music_EightMarkedSectionsWithARepeatInEach_GiveExactlyTheEightSections()
    {
        // 8 markers of 10 bars; bars 9-10 of each section repeat its bars 1-2 (a 2-bar Pattern).
        var bars = PlainBars(80);
        string[] names = ["Intro", "Verse", "Pre-chorus", "Chorus", "Bridge", "Interlude", "Solo", "Outro"];
        for (int section = 0; section < names.Length; section++)
        {
            bars[section * 10] = Bar(section * 10, marker: names[section]);
        }

        var analysis = Analysis(bars);
        analysis.Patterns = Enumerable.Range(0, names.Length)
            .Select(section => new PatternOccurrence("P" + (section + 1), section * 10 + 8, 2, -1, 0))
            .ToList();

        var sections = FindSections(analysis, new SplitSettings());

        Assert.Equal(names, sections.Select(section => section.Name));
        Assert.Equal([0, 10, 20, 30, 40, 50, 60, 70], sections.Select(section => section.StartBar));
    }

    [Fact]
    public void Names_SameMusicSharesLetterAndGetsNumber()
    {
        int[] musicIds = [1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4];
        var analysis = Analysis(BarsWithDoubleLines(12, 4, 8), musicIds);

        var sections = FindSections(analysis, SectionSettings(false, true, 4, 8));

        Assert.Equal(["Section A", "Section B", "Section A 2"], sections.Select(section => section.Name));
    }

    [Theory]
    [InlineData(40, 4, 32, -1, "0 16 32")]
    [InlineData(12, 4, 32, -1, "0")]
    [InlineData(17, 4, 32, -1, "0 12")]
    [InlineData(40, 4, 32, 6, "0 6 22 34")]
    [InlineData(15, 4, 6, -1, "0 4 10")]
    [InlineData(15, 5, 7, -1, "0 5 10")]
    [InlineData(14, 5, 7, -1, "0 7")]
    [InlineData(40, 20, 32, -1, "0 20")]
    public void Music_NoSign_CutsOnlyWhereTheStretchIsLong(int count, int minimum, int maximum, int doubleLine, string expected)
    {
        var bars = doubleLine < 0 ? PlainBars(count) : BarsWithDoubleLines(count, doubleLine);

        var sections = FindSections(Analysis(bars), SectionSettings(false, true, minimum, maximum));

        Assert.Equal(expected, string.Join(' ', sections.Select(section => section.StartBar)));
    }

    [Fact]
    public void Music_NoSign_CountsTheSixteenBarsAfterThePickup()
    {
        var bars = PlainBars(33);
        bars[0] = bars[0] with { IsAnacrusis = true };

        var sections = FindSections(Analysis(bars), SectionSettings(false, true, 4, 32));

        Assert.Equal([0, 17], sections.Select(section => section.StartBar));
        Assert.Equal(BoundaryReason.EveryN, sections[1].Reason);
    }

    private static int[] StartBarsFromMusic(List<BarInfo> bars, params PatternOccurrence[] patterns)
    {
        var analysis = Analysis(bars);
        analysis.Patterns = [.. patterns];
        return [.. FindSections(analysis, SectionSettings(true, true, 4, 32)).Select(section => section.StartBar)];
    }

    private static List<BarInfo> BarsWithDoubleLines(int count, params int[] indexes)
    {
        var bars = PlainBars(count);
        foreach (int index in indexes)
        {
            bars[index] = bars[index] with { IsDoubleBar = true };
        }

        return bars;
    }

    [Fact]
    public void Music_DoubleLinesBeforeTheBestPlace_AreBoundariesToo()
    {
        var starts = StartBarsFromMusic(BarsWithDoubleLines(32, 8, 16, 24), new PatternOccurrence("P1", 24, 4, -1, 0));

        // The 8 bars after bar 25 have no sign, so they stay one section.
        Assert.Equal([0, 8, 16, 24], starts);
    }

    [Fact]
    public void Music_ADoubleLineTooCloseToAnotherOne_IsNoBoundary()
    {
        var starts = StartBarsFromMusic(BarsWithDoubleLines(32, 8, 10, 24), new PatternOccurrence("P1", 24, 4, -1, 0));

        Assert.Contains(8, starts);
        Assert.DoesNotContain(10, starts);
    }

    [Fact]
    public void Music_ASongWithNames_GivesExactlyItsNames()
    {
        var bars = BarsWithDoubleLines(24, 8, 16);
        bars[0] = bars[0] with { Marker = "Intro" };
        bars[20] = bars[20] with { Marker = "Outro" };

        Assert.Equal([0, 20], StartBarsFromMusic(bars));
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(32, false)]
    public void Music_AMarkWithoutAName_IsSearchedOnlyWhenItsStretchIsTooLong(int barCount, bool isSearched)
    {
        var bars = BarsWithDoubleLines(barCount, 20);
        bars[0] = bars[0] with { Marker = "" };

        Assert.Equal(isSearched, StartBarsFromMusic(bars).Contains(20));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("Intro", 1)]
    public void Markers_OnlyAMarkWithAName_NamesAPart(string marker, int namesOfTheSong)
    {
        var bars = PlainBars(16);
        bars[0] = bars[0] with { Marker = marker };
        bars[8] = bars[8] with { Marker = "" };
        var analysis = Analysis(bars);
        analysis.Sections = FindSections(analysis, SectionSettings(true, true, 4, 32));
        var boundaries = new SplitBoundaries(analysis);

        Assert.Equal([0, 8], analysis.Sections.Select(section => section.StartBar));
        Assert.Equal(namesOfTheSong, boundaries.SectionNamesIn(Enumerable.Range(0, 16), markersOnly: true).Count);
        // By sections still names each of them.
        Assert.Equal(2, boundaries.SectionNamesIn(Enumerable.Range(0, 16), markersOnly: false).Count);
    }

    [Fact]
    public void Markers_OneMarkWithoutAName_LeavesTheSectionsOfALongSongAsWithoutIt()
    {
        var plain = BarsWithDoubleLines(48, 16, 32);
        var marked = BarsWithDoubleLines(48, 16, 32);
        marked[0] = marked[0] with { Marker = "" };

        Assert.Equal(StartBarsFromMusic(plain), StartBarsFromMusic(marked));
    }

    [Fact]
    public void FromMusic_TheGridLeavesNoCrumb()
    {
        var sections = FindSections(Analysis(15), SectionSettings(false, true, 4, 6));

        Assert.Equal([0, 4, 10], sections.Select(section => section.StartBar));
    }
}

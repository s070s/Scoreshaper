using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R9-K19-001: notes that follow each other on paper do not sound together, also after a grace note and in an uneven tuplet group.</summary>
[Collection(AlphaTabCollection.Name)]
public class WrittenNoteSpanTests
{
    private static SelectedItem[] AllNotesOf(Score score) =>
        [.. ScoreFacts.AllNotes(score).Select(note => new SelectedItem(BeatPosition.Of(note.Beat), null)).Distinct()];

    private static string Run(int count, string length) =>
        string.Join(" ", Enumerable.Range(1, count).Select(fret => $"{fret}.6.{length}"));

    public static TheoryData<string, int> Melodies() => new()
    {
        { "1.6.32{gr ob} 3.6.4 5.6 7.6 8.6 |", 5 },
        { "1.6.8{gr ob} 3.6.4 5.6 7.6 8.6 |", 5 },
        { Run(7, "4{tu 7}") + " |", 7 },
        { Run(7, "32{tu 7}") + " r.8 r.4 r.2 |", 7 },
        { Run(9, "8{tu 9}") + " |", 9 },
        { Run(13, "16{tu 13 8}") + " r.2 |", 13 },
    };

    [Theory]
    [MemberData(nameof(Melodies))]
    public void NotesThatFollowEachOther_AreNotTakenOutOrSplit(string bars, int notes)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        var items = AllNotesOf(score);
        Assert.Equal(notes, items.Length);

        var soloized = new SoloizeCommand(items, SoloizeKeep.Highest).Apply(score);
        var split = new SplitIntoVoicesCommand(items).Apply(score);

        Assert.Equal("No selected notes sound together, so nothing was changed.", soloized.Message);
        Assert.Equal("No selected note sounds on past the start of a later note, so nothing was split.", split.Message);
    }

    [Fact]
    public void RemoveOverlap_DoesNotNameANoteThatOnlyFollowsTheSamePitchInAnotherVoice()
    {
        var score = TestSongs.FromAlphaTex(Song("3.5.32{gr ob} 3.6.4 r r r | r.1 | \\voice r.4 3.6 r r | r.1 |"));

        var result = new RemoveOverlapCommand(AllNotesOf(score)).Apply(score);

        Assert.Equal("No selected note rings past the next note.", result.Message);
    }
}

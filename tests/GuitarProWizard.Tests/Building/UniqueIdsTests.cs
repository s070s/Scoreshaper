using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Building;

/// <summary>Two things of one song with the same id: the Guitar Pro file links by id, so one of them would stand at two places.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class UniqueIdsTests
{
    // Two voices in two bars, every note different, so a mix-up shows.
    private const string Song = "\\voice :4 0.6 2.6 3.6 5.6 | :1 7.6 \\voice :2 5.1 7.1 | :1 9.1 |";

    private static List<Bar> Bars(Score score) => ScoreFacts.AllBars(score).ToList();

    private static List<Voice> Voices(Score score) => Bars(score).SelectMany(bar => bar.Voices).ToList();

    private static List<Beat> Beats(Score score) => Voices(score).SelectMany(voice => voice.Beats).ToList();

    private static List<Note> Notes(Score score) => ScoreFacts.AllNotes(score).ToList();

    private static List<double> Ids(Score score) =>
    [
        .. Bars(score).Select(bar => bar.Id),
        .. Voices(score).Select(voice => voice.Id),
        .. Beats(score).Select(beat => beat.Id),
        .. Notes(score).Select(note => note.Id),
    ];

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(5, 3)]
    public void AReadingWithADoubleNoteNumber_IsReadAgain_ThreeTimesAtMost(int spoiled, int expectedReadings)
    {
        int readings = 0;

        var score = ScoreReader.ReadUntilNotesAreNumberedOnce(() =>
        {
            var read = TestSongs.FromAlphaTex(Song);
            if (readings++ < spoiled)
            {
                Notes(read)[^1].Id = Notes(read)[0].Id;
            }

            return read;
        });

        Assert.Equal(expectedReadings, readings);
        Assert.Equal(spoiled >= expectedReadings, UniqueIds.HasDoubleNoteNumber(score));
    }

    [Theory]
    [InlineData("note")]
    [InlineData("beat")]
    [InlineData("voice")]
    [InlineData("bar")]
    public void ADoubleId_IsSavedWithEveryNoteAtItsOwnPlace(string kind)
    {
        var score = TestSongs.FromAlphaTex(Song);
        var facts = EditTestHelper.NoteFacts(score);
        switch (kind)
        {
            case "note":
                Notes(score)[^1].Id = Notes(score)[0].Id;
                break;
            case "beat":
                Beats(score)[^1].Id = Beats(score)[0].Id;
                break;
            case "voice":
                Voices(score)[^1].Id = Voices(score)[0].Id;
                break;
            default:
                Bars(score)[^1].Id = Bars(score)[0].Id;
                break;
        }

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal(facts, EditTestHelper.NoteFacts(reopened));
    }

    [Fact]
    public void ASongWithoutDoubleIds_KeepsEveryId()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var notes = Notes(score);
        for (int index = 0; index < notes.Count; index++)
        {
            notes[index].Id = 1000 - index;
        }

        var before = Ids(score);
        UniqueIds.Ensure(score);

        Assert.Equal(before, Ids(score));
    }

    [Fact]
    public void Undo_AfterASaveThatRenumbered_GivesTheOldNotes()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var facts = EditTestHelper.NoteFacts(score);
        Notes(score)[0].Id = Notes(score)[^1].Id;
        var history = new EditHistory(score);
        Assert.True(history.Do(new TestEditCommand(0, 0, 0, beat => beat.Notes[0].Fret = 12, "Change")).Success);
        var changed = EditTestHelper.NoteFacts(score);

        Assert.Equal(changed, EditTestHelper.NoteFacts(ScoreReader.Load(GuitarProWriter.ToBytes(score))));
        Assert.True(history.Undo().Success);

        Assert.Equal(facts, EditTestHelper.NoteFacts(score));
        Assert.Equal(facts, EditTestHelper.NoteFacts(ScoreReader.Load(GuitarProWriter.ToBytes(score))));
    }

    [Fact]
    public void AnImport_WhileAnotherThreadMakesNotes_HasNoDoubleId()
    {
        using var stop = new CancellationTokenSource();
        var maker = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                _ = new Note();
                _ = new Beat();
            }
        });
        maker.Start();
        try
        {
            for (int round = 0; round < 20; round++)
            {
                var score = TestSongs.FromAlphaTex(Song);

                Assert.Equal(Notes(score).Count, Notes(score).Select(note => note.Id).Distinct().Count());
                Assert.Equal(Beats(score).Count, Beats(score).Select(beat => beat.Id).Distinct().Count());
            }
        }
        finally
        {
            stop.Cancel();
            maker.Join();
        }
    }
}

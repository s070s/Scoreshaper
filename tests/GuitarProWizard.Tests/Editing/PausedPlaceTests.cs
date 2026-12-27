using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class PausedPlaceTests
{
    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    // Two bars played twice, then one more: at 120 beats per minute a bar takes two seconds.
    private const string Repeat = "\\tempo 120 . \\ro :4 1.6 1.6 1.6 1.6 | \\rc 2 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |";
    private const double SecondRound = 6500;
    private const double FirstRound = 2500;

    private static (EditorScreen Screen, EditorTransport Transport) PausedInTheSecondRound()
    {
        var screen = Open(Repeat);
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var transport = new EditorTransport(screen);
        Assert.Equal("", transport.Begin().Problem);
        transport.Tick(SecondRound + 10);
        transport.Pause();
        return (screen, transport);
    }

    [Fact]
    public void PlayAfterPause_GoesOnInTheSameRound()
    {
        var (screen, transport) = PausedInTheSecondRound();
        using (screen)
        using (transport)
        {
            Assert.Equal(SecondRound, transport.Begin().Start!.Milliseconds, 1.0);
        }
    }

    [Fact]
    public void AfterACursorMove_PlayStartsInTheFirstRound()
    {
        var (screen, transport) = PausedInTheSecondRound();
        using (screen)
        using (transport)
        {
            screen.Cursor.NextBeat();

            Assert.Equal(FirstRound + 500, transport.Begin().Start!.Milliseconds, 1.0);
        }
    }

    [Fact]
    public void ASongWithoutATitle_GoesByItsFileName_OnTheSheetAndThePrintJob()
    {
        var score = TestSongs.FromAlphaTex("\\title \"\" . :4 1.6 r r r |");

        Assert.Equal("Lesson 3", SongParts.PrintedHeading(score, null, "Lesson 3").Title);
        Assert.Equal("Untitled", SongParts.PrintedHeading(score, null).Title);
        Assert.Equal("Lesson 3", EditorPrint.Make(score, [], new PrintRequest([null]) { SongName = "Lesson 3" }, new GuitarProWizard.Core.Settings.SheetSettings(), isDemo: false).Title);
        score.Title = "Real";
        Assert.Equal("Real", SongParts.TitleOr(score, "Lesson 3"));
    }

    [Fact]
    public void TheApp_PassesTheFileNameToPrint_AndThePdfWithAllPartsUsesTheRule()
    {
        Assert.Contains("EditorPrint.Make(current.Score, items, named,", AppSource.File("ViewModels", "EditorViewModel.Print.cs"));
    }
}

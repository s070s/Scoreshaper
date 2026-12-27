using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Parts: a named choice of whole tracks, kept beside the song, shown one at a time and printed with only its tracks.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class Stage3PartsTests : IDisposable
{
    private const string Band = "\\title \"Band\" . \\track \"Guitar\" :4 5.6 6.6 7.6 8.6 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | "
        + "\\track \"Piano\" \\instrument 0 :4 c4 d4 e4 f4 |";

    private readonly TempFolder folder = new("parts");

    public Stage3PartsTests() => SongParts.Store = new PartStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static Score Song() => TestSongs.FromAlphaTex(Band);

    private static EditorScreen Open(Score score, string path = "") => new(new EditorSong(score, path, SongPlace.New, [], []));

    private static SongSaver Saver() => new(path => { File.Delete(path); return ""; }, _ => true, null, false);

    private static SongPart Make(Score score, string name, params int[] trackNumbers)
    {
        Assert.Equal("", SongParts.Add(score, name, out var part));
        foreach (var track in score.Tracks.Where((_, index) => !trackNumbers.Contains(index)))
        {
            Assert.Equal("", SongParts.SetTrack(part!, track, false));
        }

        return part!;
    }

    private static string Names(IEnumerable<Track> tracks) => string.Join(",", tracks.Select(track => track.Name));

    // The singer's words stand under the first bar only, so the second bar alone does not tell that they sing.
    private const string FourGuitarsAndASinger = "\\title \"Band\" . \\track \"A\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | "
        + "\\track \"B\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\track \"C\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | "
        + "\\track \"D\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\track \"Timo\" \\lyrics \"one two three four\" :4 0.3 2.3 3.3 2.3 | 0.3 2.3 3.3 2.3 |";

    [Fact]
    public void APartsSheet_NamesItsTracksAsTheFullScoreDoes_AndTheSongIsUnchanged()
    {
        var score = TestSongs.FromAlphaTex(FourGuitarsAndASinger);
        var part = Make(score, "Second band", 2, 3);
        var before = EditTestHelper.SavedContent(score);

        var (families, names) = SongParts.PrintNames(score, part);
        var (_, allNames) = SongParts.PrintNames(score, null);

        Assert.Equal(["Gtr. 1", "Gtr. 2", "Gtr. 3", "Gtr. 4", "Voc."], allNames);
        Assert.Equal(["Gtr. 3", "Gtr. 4"], names);
        var sheet = ScoreReader.Load(SongParts.PrintableBytes(score, part));
        SheetRenderer.Draw(sheet, new SheetSettings(), 1200, families, shortNames: names);
        Assert.Equal(["Gtr. 3", "Gtr. 4"], sheet.Tracks.Select(track => track.ShortName));
        Assert.NotEmpty(SongParts.PrintedSheet(score, part, new SheetSettings()).Bytes);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ASingerKnownByTheWords_StaysOneInBarsWithoutWords()
    {
        var score = TestSongs.FromAlphaTex(FourGuitarsAndASinger);
        var part = Make(score, "Singer", 4);

        var (families, names) = SongParts.PrintNames(score, part);
        var sheet = ScoreReader.Load(SongParts.PrintableBytes(score, part, (2, 2)));
        SheetRenderer.Draw(sheet, new SheetSettings(), 1200, families, shortNames: names);

        Assert.Equal([InstrumentFamily.Vocals], families);
        Assert.Equal("Voc.", sheet.Tracks[0].ShortName);
    }

    [Fact]
    public void ThePartSentence_GoesWithAnUndo_AndComesOnceWithARedo()
    {
        var screen = Open(Song());
        Make(screen.Score, "Bass only", 1);

        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);
        Assert.True(screen.Undo().Success);
        Assert.Empty(screen.TakePartNotes());

        Assert.True(screen.Redo().Success);
        Assert.Single(screen.TakePartNotes());
    }

    [Fact]
    public void ThePartSentence_OfAChangeThatWasOnlyShown_GoesWithIt_AndThreeTriesAndOneOkSayItOnce()
    {
        var screen = Open(Song());
        Make(screen.Score, "Bass only", 1);

        for (int tries = 0; tries < 3; tries++)
        {
            Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);
            Assert.True(screen.Withdraw(1).Success);
        }

        Assert.Empty(screen.TakePartNotes());
        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);
        Assert.Single(screen.TakePartNotes());
    }

    [Fact]
    public void NewRenameDuplicateDelete_MakeAPartOfEveryTrackRenameItCopyItAndRemoveIt_NamesAreChecked()
    {
        var score = Song();

        Assert.Equal("", SongParts.Add(score, " Rhythm ", out var rhythm));
        Assert.Equal("Rhythm", rhythm!.Name);
        Assert.Equal("Guitar,Bass,Piano", Names(rhythm.Tracks));

        Assert.Equal("", SongParts.Rename(score, rhythm, "Rhythm section"));
        Assert.Equal("", SongParts.Duplicate(score, rhythm, "", out var copy));
        Assert.Equal("Rhythm section copy", copy!.Name);
        Assert.Equal("", SongParts.Duplicate(score, rhythm, "Other", out var other));
        Assert.Equal("Other", other!.Name);
        Assert.Equal(["Rhythm section", "Rhythm section copy", "Other"], SongParts.Of(score).Select(part => part.Name));

        SongParts.Delete(score, copy);
        Assert.Equal(["Rhythm section", "Other"], SongParts.Of(score).Select(part => part.Name));

        Assert.Contains("already", SongParts.Add(score, "other", out _));
        Assert.Contains("Type a name", SongParts.Add(score, "  ", out _));
        Assert.Contains("at most", SongParts.Add(score, new string('x', SongParts.MostNameCharacters + 1), out _));
    }

    [Fact]
    public void AllTracks_IsNeverAListedPart_SoItCannotBeMadeRenamedOrDeleted_AndItIsEveryTrack()
    {
        var score = Song();

        Assert.Contains("already", SongParts.Add(score, "All tracks", out var added));
        Assert.Null(added);
        Assert.Empty(SongParts.Of(score));
        Assert.Equal([0, 1, 2], SongParts.IndexesOf(score, null));

        Assert.Equal("", SongParts.Add(score, "Solo", out var solo));
        Assert.Contains("already", SongParts.Rename(score, solo!, "all TRACKS"));
        Assert.Equal("Solo", solo!.Name);
    }

    [Fact]
    public void APart_ListsItsTracks_AndTheLastTrackOfAPartStays()
    {
        var score = Song();
        var part = Make(score, "Low end", 1);

        Assert.Equal("Bass", Names(part.Tracks));
        Assert.Equal([1], SongParts.IndexesOf(score, part));
        Assert.Contains("at least one track", SongParts.SetTrack(part, score.Tracks[1], false));
        Assert.Equal("", SongParts.SetTrack(part, score.Tracks[2], true));
        Assert.Equal([1, 2], SongParts.IndexesOf(score, part));
    }

    [Fact]
    public void APart_SurvivesASaveAndReopen_WithItsNameAndTracks_AndAPartDeletedBeforeASaveIsGone()
    {
        string path = Path.Combine(folder.Path, "band.gp");
        var screen = Open(Song(), path);
        Make(screen.Score, "Guitar and piano", 0, 2);
        Make(screen.Score, "Bass only", 1);

        Assert.Equal("", Saver().Save(screen.Score, path));
        var reopened = Open(ScoreReader.LoadFile(path), path);

        var parts = SongParts.Of(reopened.Score);
        Assert.Equal(["Guitar and piano", "Bass only"], parts.Select(part => part.Name));
        Assert.Equal("Guitar,Piano", Names(parts[0].Tracks));
        Assert.Equal("Bass", Names(parts[1].Tracks));

        SongParts.Delete(reopened.Score, parts[1]);
        Assert.Equal("", Saver().Save(reopened.Score, path));
        Assert.Equal(["Guitar and piano"], SongParts.Of(Open(ScoreReader.LoadFile(path), path).Score).Select(part => part.Name));
    }

    [Fact]
    public void ShowPart_ShowsOnlyItsTracksAndTheCursorMovesIn_AllTracksBringsThemBack()
    {
        var screen = Open(Song());
        var part = Make(screen.Score, "Bass and piano", 1, 2);

        screen.ShowPart(part);
        Assert.Equal([1, 2], screen.ShownTracks);
        Assert.Equal(1, screen.Cursor.Track);
        Assert.Same(part, SongParts.PartShowing(screen.Score, screen.ShownTracks));

        screen.ShowPart(null);
        Assert.Equal([0, 1, 2], screen.ShownTracks);
        Assert.Null(SongParts.PartShowing(screen.Score, screen.ShownTracks));
    }

    [Fact]
    public void DeletingTheLastTrackOfAPart_DeletesThePartWithAPlainNote_APartWithOtherTracksKeepsThem()
    {
        var screen = Open(Song());
        Make(screen.Score, "Bass only", 1);
        Make(screen.Score, "Bass and piano", 1, 2);

        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);

        var note = Assert.Single(screen.TakePartNotes());
        Assert.Equal("The part \"Bass only\" had no track left, so it was deleted.", note);
        Assert.Empty(screen.TakePartNotes());
        var left = Assert.Single(SongParts.Of(screen.Score));
        Assert.Equal("Bass and piano", left.Name);
        Assert.Equal("Piano", Names(left.Tracks));
    }

    [Fact]
    public void UndoOfDeletingTheLastTrackOfAPart_BringsThePartBackWithItsTracks_AndRedoDeletesItAgain()
    {
        var screen = Open(Song());
        Make(screen.Score, "Bass only", 1);
        Make(screen.Score, "Bass and piano", 1, 2);

        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);
        Assert.Equal(["Bass and piano"], SongParts.Of(screen.Score).Select(part => part.Name));

        Assert.True(screen.Undo().Success);
        Assert.Equal(["Bass only", "Bass and piano"], SongParts.Of(screen.Score).Select(part => part.Name));
        Assert.Equal("Bass", Names(SongParts.Of(screen.Score)[0].Tracks));
        Assert.Equal("Bass,Piano", Names(SongParts.Of(screen.Score)[1].Tracks));

        Assert.True(screen.Redo().Success);
        Assert.Equal(["Bass and piano"], SongParts.Of(screen.Score).Select(part => part.Name));
        Assert.Equal("Piano", Names(SongParts.Of(screen.Score)[0].Tracks));
    }

    [Fact]
    public void Printing_ShowsOnlyThePartsTracks_AndItsNameIsOnTheHeading()
    {
        var score = Song();
        var part = Make(score, "Guitar and piano", 0, 2);

        var printed = ScoreReader.Load(SongParts.PrintableBytes(score, part));
        Assert.Equal("Guitar,Piano", Names(printed.Tracks));
        Assert.Equal(3, score.Tracks.Count);
        Assert.Equal("Guitar,Bass,Piano", Names(ScoreReader.Load(SongParts.PrintableBytes(score, null)).Tracks));

        var sheet = SongParts.PrintedSheet(score, part, new SheetSettings());
        Assert.True(sheet.PageCount >= 1);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(sheet.Bytes, 0, 4));
    }

    [Fact]
    public void Menus_HavePartsInFileAndPartInView_AndTheWindowAndTheListAreOnWhenASongIsOpen()
    {
        var state = new EditorMenuState(true, true, true, true, true, true, true, true, true);
        var parts = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Setting == MenuSetting.PartsWindow);
        var choice = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Lines.Single(item => item.Setting == MenuSetting.PartChoice);

        Assert.Equal(EditorMenuBar.PartsLine, parts.Label);
        Assert.Equal("Part", choice.Label);
        Assert.True(EditorMenuBar.IsEnabled(parts, state));
        Assert.True(EditorMenuBar.IsEnabled(choice, state));
        Assert.False(EditorMenuBar.IsEnabled(parts, state with { HasSong = false }));
    }

    [Fact]
    public void UndoOfDeletingATrack_KeepsThePartsMadeTickedAndDeletedSince_AndPutsTheTrackBackInItsParts()
    {
        var screen = Open(Song());
        Make(screen.Score, "Rhythm", 0, 1);
        var ticked = Make(screen.Score, "Ticked", 0, 2);
        var deletedSince = Make(screen.Score, "Deleted since", 0, 1);
        Make(screen.Score, "Low", 1);
        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);
        Make(screen.Score, "Solo", 0);
        Make(screen.Score, "Low", 1);
        Assert.Equal("", SongParts.SetTrack(ticked, screen.Score.Tracks[0], false));
        SongParts.Delete(screen.Score, deletedSince);
        string[] expected = ["Rhythm: Guitar,Bass", "Ticked: Piano", "Solo: Guitar", "Low 2: Bass", "Low: Piano"];
        string[] Parts() => [.. SongParts.Of(screen.Score).Select(part => $"{part.Name}: {Names(part.Tracks)}")];

        Assert.True(screen.Undo().Success);
        Assert.Equal(expected, Parts());

        Assert.True(screen.Redo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(expected, Parts());
    }

    private const string Trio = "\\title \"T\" . \\track \"One\" :4 5.6 6.6 7.6 8.6 | \\track \"Two\" :4 5.5 6.5 7.5 8.5 | \\track \"Three\" :4 5.4 6.4 7.4 8.4 |";

    [Fact]
    public void UndoOfMergingTracksAsVoices_PutsTheTracksBackIntoTheirParts_AndKeepsThePartsMadeSince()
    {
        var score = TestSongs.FromAlphaTex(Trio);
        var lead = Make(score, "Lead", 1);
        var both = Make(score, "Both", 0, 1);
        using var screen = Open(score);
        Assert.True(screen.Apply(new MergeTracksAsVoicesCommand([0, 1])).Success);
        Assert.Equal(["Both"], SongParts.Of(score).Select(part => part.Name));
        var since = Make(score, "Since", 0);

        Assert.True(screen.Undo().Success);

        Assert.Equal(["Lead", "Both", "Since"], SongParts.Of(score).Select(part => part.Name));
        Assert.Equal("Two", Names(lead.Tracks));
        Assert.Equal("One,Two", Names(both.Tracks));
        Assert.Equal("One", Names(since.Tracks));
    }

    [Fact]
    public void UndoAndRedoOfAddingATrack_KeepItsColourAndItsParts()
    {
        var score = TestSongs.FromAlphaTex(Trio);
        using var screen = Open(score);
        Assert.True(screen.Apply(new AddTrackCommand(InstrumentFamily.Guitars, 25, "Extra")).Success);
        var added = score.Tracks[^1];
        var alone = Make(score, "Alone", 3);
        var two = Make(score, "Two parts", 0, 3);
        TrackColours.Set(added, 2);

        Assert.True(screen.Undo().Success);
        Assert.Equal(["Two parts"], SongParts.Of(score).Select(part => part.Name));
        Assert.True(screen.Redo().Success);

        Assert.Same(added, score.Tracks[^1]);
        Assert.Equal(2, TrackColours.Of(score.Tracks[^1]));
        Assert.Equal(["Alone", "Two parts"], SongParts.Of(score).Select(part => part.Name));
        Assert.Equal("Extra", Names(alone.Tracks));
        Assert.Equal("One,Extra", Names(two.Tracks));
    }

}

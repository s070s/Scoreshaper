using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;
using static GuitarProWizard.Tests.Audio.UnsureSongs;

namespace GuitarProWizard.Tests.Audio;

/// <summary>R1-U08-003 and R18-VU08-001: what only carries music along keeps the same notes unsure, and Undo puts the old list back.</summary>
public sealed class UnsureMarkCarryTests : IDisposable
{
    private const string FourNotes = "0.6 2.6 3.6 5.6 |";
    private const string Song = "\\title \"T\" . \\track \"A\" \\instrument 25 :4 " + FourNotes + FourNotes + FourNotes + FourNotes + FourNotes
        + " \\track \"B\" \\instrument 25 :1 r | r | r | r | r |";

    private const string ToolSong = "\\title \"T\" . \\track \"G\" \\instrument 25 :8 r 1.6.4 3.6.8 5.6.2 | r.1 | r.1 | r.1 |";
    private const int Quarter = 960;

    // Every note has a place for the same pitch further up the neck.
    private const string LowSong = "\\title \"T\" . \\track \"G\" \\instrument 25 :4 5.5 3.5 2.5 r |";

    private static readonly Dictionary<string, Func<IEditCommand>> Carriers = new()
    {
        ["time signature"] = () => new TimeSignatureCommand(0, 3, 4),
        ["split bar"] = () => new SplitBarCommand(new BeatPosition(0, 0, 0, 0, 2)),
        ["join bars"] = () => new JoinBarsCommand(0, 1),
        ["duplicate section"] = () => new DuplicateSectionCommand(0),
        ["move track down"] = () => new MoveTrackCommand(0, 1),
        ["duplicate track"] = () => new DuplicateTrackCommand(0),
        ["delete the other track"] = () => new DeleteTrackCommand(1),
        ["tuning, keep the sound"] = () => new SetTuningCommand(0, [38, 40, 45, 50, 55, 59], 0, TuningKeep.Sound),
    };

    private static readonly Dictionary<string, Func<IReadOnlyList<SelectedItem>, IEditCommand>> Tools = new()
    {
        ["half time"] = items => new HalfDoubleCommand(items, halfTime: true),
        ["double time"] = items => new HalfDoubleCommand(items, halfTime: false),
        ["quantize with written notes"] = items => new QuantizeCommand(items, new QuantizeSettings(Quarter, 100, MoveWritten: true)),
        ["close gaps"] = items => new CloseGapsCommand(items),
        ["transpose by 2"] = items => new TransposeNotesCommand(items, 2),
        ["diatonic transpose"] = items => new TransposeDiatonicallyCommand(items, new ScaleChoice(ScaleTable.Find("Major")!, 0), 2, OutsideDirection.Up),
        ["halve lengths"] = items => new ScaleLengthsCommand(PositionsOfNotes(items), longer: false),
        ["double lengths"] = items => new ScaleLengthsCommand(PositionsOfNotes(items), longer: true),
        ["shorten by a half"] = items => new LengthByCommand(PositionsOfNotes(items), longer: false, LengthByUnit.Percent, 50),
    };

    /// <summary>The beats of <see cref="ToolSong"/> that hold a note: a whole rest cannot be doubled.</summary>
    private static List<BeatPosition> PositionsOfNotes(IReadOnlyList<SelectedItem> items) =>
        [.. items.Select(item => item.Position).Where(position => position is { Bar: 0, Beat: > 0 })];

    private readonly TempFolder temp = new("unsure-carry");

    public void Dispose() => temp.Dispose();

    public static TheoryData<string> CarrierNames => [.. Carriers.Keys];

    public static TheoryData<string> ToolNames => [.. Tools.Keys];

    /// <summary>Unsure notes in bars 1 and 5.</summary>
    private static EditorScreen OpenSong()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);
        return Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 2), NoteAt(score, 4, 1));
    }

    [Theory]
    [MemberData(nameof(CarrierNames))]
    public void WhatCarriesTheMusicAlong_KeepsTheSameNotesUnsure_AlsoAfterSaving_AndUndoPutsTheListBack(string name)
    {
        using var screen = OpenSong();
        var unsure = Marked(screen).ToArray();
        var before = Marks(screen);
        var song = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Carriers[name]());

        Assert.True(result.Success, result.Message);
        AssertMarked(screen, unsure);
        var after = Marks(screen);
        AssertKeptAfterReopening(screen);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(after, Marks(screen));
    }

    /// <summary>The saved file's marks stand on notes of the same place and pitch.</summary>
    private void AssertKeptAfterReopening(EditorScreen screen)
    {
        string path = Path.Combine(temp.Path, "song.gp");
        Assert.Equal("", new SongSaver(isDemo: false).Save(screen.Score, path, new SaveOptions(AudioCheck: screen.Review!.Check)));

        using var reopened = new EditorScreen(EditorSongs.Open(path, "", "").Song!);

        Assert.Equal(Marks(screen), Marks(reopened));
        Assert.All(Marks(reopened), mark => Assert.NotNull(AudioReview.FindNote(reopened.Score, mark)));
    }

    [Fact]
    public void DeletingTheTrackOfTheNotes_TakesTheirMarks_AndUndoGivesThemBack()
    {
        using var screen = OpenSong();
        var before = Marks(screen);

        Assert.True(screen.Apply(new DeleteTrackCommand(0)).Success);

        Assert.Empty(Marks(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
    }

    private static EditorScreen OpenToolSong()
    {
        var score = TestSongs.FromAlphaTex(ToolSong);
        return Open(score, NoteAt(score, 0, 1), NoteAt(score, 0, 2), NoteAt(score, 0, 3));
    }

    private static IReadOnlyList<SelectedItem> WholeSong(Score score) =>
    [
        .. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => new SelectedItem(BeatPosition.Of(beat), null)),
    ];

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void AToolForEveryNote_KeepsThemUnsure_F8ReachesEach_AndOneUndoGivesTheListBack(string name)
    {
        using var screen = OpenToolSong();
        var unsure = Marked(screen).ToArray();
        var before = Marks(screen);
        var song = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Tools[name](WholeSong(screen.Score)));

        Assert.True(result.Success, result.Message);
        AssertMarked(screen, unsure);
        var reached = Enumerable.Range(0, unsure.Length).Select(_ => screen.Review!.Next()).ToList();
        Assert.Equal(unsure.Length, reached.Distinct().Count());
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 3)]
    public void HalvingLengths_MakesOneChosenNoteSure_ButNotSeveral(int chosen, int stillUnsure)
    {
        using var screen = OpenToolSong();
        var before = Marks(screen);
        var song = EditTestHelper.SavedContent(screen.Score);
        var places = PositionsOfNotes(WholeSong(screen.Score)).Take(chosen).ToList();

        var result = screen.Apply(new ScaleLengthsCommand(places, longer: false));

        Assert.True(result.Success, result.Message);
        Assert.Equal(stillUnsure, Marked(screen).Count);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Refret_KeepsTheNotesUnsureOnTheirNewStrings_AndOneUndoGivesTheListBack()
    {
        var score = TestSongs.FromAlphaTex(LowSong);
        using var screen = Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 1), NoteAt(score, 0, 2));
        var unsure = Marked(screen).ToArray();
        var before = Marks(screen);
        var song = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new RefretCommand(WholeSong(screen.Score), highestString: 1, lowestString: 6, lowestFret: 7, highestFret: 15));

        Assert.True(result.Success, result.Message);
        AssertMarked(screen, unsure);
        Assert.All(before.Zip(Marks(screen)), pair => Assert.NotEqual(pair.First.String, pair.Second.String));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));
    }
}

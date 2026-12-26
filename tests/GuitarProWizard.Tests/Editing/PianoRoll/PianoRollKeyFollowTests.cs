using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public sealed class PianoRollKeyFollowTests : IDisposable
{
    private const int Quarter = 960;
    private const string Guitar = "\\title \"T\" . :4 0.6 r r r | r r r r | r r r r |";
    private const string FourNotes = "\\title \"T\" . :4 0.6 1.6 2.6 3.6 | r r r r |";

    private static readonly RollKeyContext Context = new(0, 0, 0, false, Quarter, false);

    private readonly List<IDisposable> opened = [];

    public void Dispose() => opened.ForEach(item => item.Dispose());

    private EditorScreen Open(string alphaTex)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        var sync = new RollSync(screen);
        screen.RollSync = sync;
        opened.Add(sync);
        opened.Add(screen);
        return screen;
    }

    private static List<SelectedItem> Items(EditorScreen screen) =>
        [.. RollModel.Build(screen.Score, 0, 0).NotesInBar(0).Select(note => note.Item)];

    private static string Apply(EditorScreen screen, RollKeyEdit edit, bool isPlaying = false)
    {
        var command = Assert.IsType<RollChangeCommand>(edit.Command);
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
        return RollKeyFollow.Follow(screen, command.Placed, isPlaying);
    }

    [Fact]
    public void AfterRightTheCursorIsOnTheMovedNoteAndItsSentenceNamesIt()
    {
        var screen = Open(Guitar);
        var model = RollModel.Build(screen.Score, 0, 0);

        string answer = Apply(screen, RollKeyEdits.MoveInTime(model, Items(screen), Context, 1, byBeat: false));

        Assert.Equal("", answer);
        Assert.Equal(1, screen.Cursor.Beat);
        Assert.Contains("beat 2", SpokenCursor.Sentence(screen.Score, screen.Cursor), StringComparison.Ordinal);
        Assert.Contains("fret 0, quarter note, E", SpokenCursor.Sentence(screen.Score, screen.Cursor), StringComparison.Ordinal);
    }

    [Fact]
    public void AfterUpOnAStaffTheSentenceHasTheNewNoteName()
    {
        var screen = Open("\\title \"T\" . \\track \"P\" \\tuning piano :4 c4 r r r | r r r r |");
        screen.Cursor.MoveTo(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], StaffKind.Standard, null, 60);
        var model = RollModel.Build(screen.Score, 0, 0);

        Apply(screen, RollKeyEdits.MoveInPitch(model, Items(screen), Context, 1));

        Assert.Contains("C sharp 4", SpokenCursor.Sentence(screen.Score, screen.Cursor), StringComparison.Ordinal);
    }

    [Fact]
    public void WithFourNotesTheSentenceHasTheCountThePlaceAndTheLowestNote()
    {
        var screen = Open(FourNotes);
        var model = RollModel.Build(screen.Score, 0, 0);

        string answer = Apply(screen, RollKeyEdits.MoveInTime(model, Items(screen), Context, 4, byBeat: true));

        Assert.Equal("4 notes moved to bar 2, beat 1, lowest E 2", answer);
    }

    [Fact]
    public void AnEditDuringPlayAndARefusedMoveLeaveTheCursor()
    {
        var screen = Open(Guitar);
        var model = RollModel.Build(screen.Score, 0, 0);
        var refused = RollKeyEdits.MoveInTime(model, Items(screen), Context, -1, byBeat: false);

        Apply(screen, RollKeyEdits.MoveInTime(model, Items(screen), Context, 1, byBeat: false), isPlaying: true);

        Assert.Null(refused.Command);
        Assert.Equal(0, screen.Cursor.Beat);
    }

    [Fact]
    public void TheEditorPlacesTheCursorBeforeItFinishesTheEdit()
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs");
        int method = source.IndexOf("public bool ApplyRollEdit", StringComparison.Ordinal);

        int follow = source.IndexOf("RollKeyFollow.Follow", method, StringComparison.Ordinal);
        int finished = source.IndexOf("Finished(result)", method, StringComparison.Ordinal);

        Assert.InRange(follow, method, finished);
    }
}

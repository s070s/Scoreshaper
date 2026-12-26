using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The roll's status line: how long a sentence stays (SS-QB13-C13-C06), a double-click behind the end (SS-QB9-C10-C07) and what a finished Repeat or
/// stretch says (SS-QB6-C13-C03). The view model cannot be referenced, so its wiring is read from its source.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class RollStatusLineTests
{
    private const string Sentence = "Key guessed from the notes: E minor.";
    private const string Song = "\\title \"T\" . :4 3.5 r r r | r r r r | r r r r | 3.5 r r r |";

    private static readonly SelectedItem First = new(new BeatPosition(0, 0, 0, 0, 0), 2);

    private static string ViewModel(string part) => AppSource.File("ViewModels", $"PianoRollViewModel{part}.cs");

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));

    private static RollNoticeState StateOf(EditorScreen screen) => new(0, screen.Cursor.Place, [], "Off C", screen.History.SongRevision);

    private static RollNotice Said(RollNoticeState state)
    {
        var notice = new RollNotice();
        notice.Say(Sentence);
        Assert.Equal(Sentence, notice.SentenceIn(state, isPlaying: false));
        return notice;
    }

    [Fact]
    public void ASentence_StaysWhileNothingChanges()
    {
        var screen = Open();
        var notice = Said(StateOf(screen));

        Assert.Equal(Sentence, notice.SentenceIn(StateOf(screen), isPlaying: false));
        Assert.Equal(Sentence, notice.SentenceIn(StateOf(screen), isPlaying: false));
    }

    [Theory]
    [InlineData("scale")]
    [InlineData("track")]
    [InlineData("cursor")]
    [InlineData("selection")]
    [InlineData("playing")]
    public void ASentence_GoesWhenTheStateItWasSaidInIsGone(string change)
    {
        var state = StateOf(Open());
        var notice = Said(state);
        var later = change switch
        {
            "scale" => state with { Scale = "Major D" },
            "track" => state with { Track = 1 },
            "cursor" => state with { Cursor = state.Cursor with { Beat = 2 } },
            "selection" => state with { Selected = [First] },
            _ => state,
        };

        Assert.Equal("", notice.SentenceIn(later, isPlaying: change == "playing"));
        Assert.Equal("", notice.SentenceIn(state, isPlaying: false));
    }

    [Fact]
    public void ASentence_GoesAfterAnUndo()
    {
        var screen = Open();
        Assert.True(screen.Apply(new PalmMuteCommand([First with { NoteKey = null }])).Success);
        var notice = Said(StateOf(screen));

        screen.Undo();

        Assert.Equal("", notice.SentenceIn(StateOf(screen), isPlaying: false));
    }

    [Fact]
    public void TheSameSentenceSaidAgain_StandsInTheNewState()
    {
        var state = StateOf(Open());
        var notice = Said(state);

        notice.Say(Sentence);

        Assert.Equal(Sentence, notice.SentenceIn(state with { Track = 1 }, isPlaying: false));
    }

    [Fact]
    public void TheRoll_AsksTheNotice_AndGoesOnToTheChordName()
    {
        string idle = AppSource.Method(ViewModel(""), "private void ShowIdleStatus(");

        Assert.Contains("editNotice.SentenceIn(", AppSource.Method(ViewModel(""), "private string NoticeToShow("));
        Assert.True(idle.IndexOf("NoticeToShow()", StringComparison.Ordinal) < idle.IndexOf("ChordStatusText()", StringComparison.Ordinal));
        Assert.Contains("editNotice.Say(command.Notice);", ViewModel(".Guitar"));
    }

    [Fact]
    public void ADoubleClickBehindTheEnd_IsRefused_AndTheLastBarSelectsItsNotes()
    {
        var model = RollModel.Build(Open().Score, 0, 0);
        long lastBar = model.Time.BarStart(model.Time.BarCount - 1);

        Assert.Equal("The song ends before this place.", RollSelectionExtras.BarDoubleClickRefusal(model, model.Time.SongEnd + 100));
        Assert.Equal("", RollSelectionExtras.BarDoubleClickRefusal(model, lastBar));
        Assert.Single(RollSelectionExtras.NotesOfBarAt(model, lastBar));
    }

    [Fact]
    public void TheDoubleClick_LeavesTheSelectionAloneBehindTheEnd()
    {
        string doubleClick = AppSource.Method(ViewModel(".Extras"), "private void SelectBarByDoubleClick(");

        Assert.Contains("RollSelectionExtras.BarDoubleClickRefusal(", doubleClick);
        Assert.True(doubleClick.IndexOf("return;", StringComparison.Ordinal) < doubleClick.IndexOf("host.SelectFromRoll(", StringComparison.Ordinal));
    }

    [Fact]
    public void AFinishedRepeatOrStretch_SaysWhatWasLeftOutAsNews_AndARefusedOneKeepsItsReason()
    {
        string release = AppSource.Method(ViewModel(".Extras"), "private void ExtrasMouseUp(");

        Assert.Contains("if (!ApplyToEditor(command))", release);
        Assert.Contains("host.ShowNotice(RollEditorKeys.JoinedMessage(command.Notice, result.Skipped));", release);
        Assert.DoesNotContain("host.ShowMessage(result.Skipped)", release);
    }
}

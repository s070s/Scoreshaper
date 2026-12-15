using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

public class NoteMarkCommandTests
{
    private const string PalmMuteSentence = "Palm mute does not apply to a drum track.";

    private static readonly int[] AllBeats = [0, 1, 2, 3];

    private static string Palms(Score score) =>
        string.Join(",", AllBeats.Select(beat => NoteAt(score, GuitarTrack, beat).IsPalmMute ? "p" : "-"));

    [Fact]
    public void PalmMute_IsKeptByASave_AndUndoPutsTheFileBack()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new PalmMuteCommand(Beats(GuitarTrack, 0, 2)), Palms);

        Assert.Equal("p,-,p,-", applied);
    }

    [Fact]
    public void ASelection_IsOneUndoStep_NamedInPlainWords()
    {
        var score = Song();
        var history = new EditHistory(score);

        var result = history.Do(new PalmMuteCommand(Beats(GuitarTrack, 0, 1, 2, 3)));

        Assert.True(result.Success, result.Message);
        Assert.Equal("p,p,p,p", Palms(score));
        Assert.Equal("Undo Add palm mute", history.UndoText);
        history.Undo();
        Assert.Equal("-,-,-,-", Palms(score));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void RemovingTheMark_IsNamedAndTakesItOff()
    {
        var score = Song();
        Assert.True(new PalmMuteCommand(Beats(GuitarTrack, 0, 1)).Apply(score).Success);
        var remove = new PalmMuteCommand(Beats(GuitarTrack, 0), isOn: false);

        Assert.Equal("Remove palm mute", remove.Description);
        Assert.True(remove.Apply(score).Success);
        Assert.Equal("-,p,-,-", Palms(score));
    }

    [Fact]
    public void MarkAlreadyThere_IsRefusedWithAPlainSentence()
    {
        var score = Song();
        Assert.True(new PalmMuteCommand(Beats(GuitarTrack, 0)).Apply(score).Success);

        var result = new PalmMuteCommand(Beats(GuitarTrack, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The selected notes have palm mute already.", result.Message);
    }

    [Fact]
    public void OnlyDrumHits_AreRefused_NamingTheTrackKind_AndTheSongIsUnchanged()
    {
        var score = Song();
        var before = EditTestHelper.SavedContent(score);

        var result = new PalmMuteCommand(Beats(DrumTrack, 0, 1)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(PalmMuteSentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void GuitarAndDrumHits_MarkTheGuitar_SkipTheDrums_AndNameThem()
    {
        var score = Song();
        var history = new EditHistory(score);

        var result = history.Do(new PalmMuteCommand([.. Beats(GuitarTrack, 1), .. Beats(DrumTrack, 0, 2)]));

        Assert.True(result.Success, result.Message);
        Assert.Equal("-,p,-,-", Palms(score));
        Assert.StartsWith("Skipped 2 beats on a drum track: bar 1 beat 1, bar 1 beat 3.", result.Message);
        Assert.False(NoteAt(score, DrumTrack, 0).IsPalmMute);
        history.Undo();
        Assert.Equal("-,-,-,-", Palms(score));
    }

    [Fact]
    public void AMarkThatExcludesAnother_ReplacesIt_AndOtherMarksStay()
    {
        var score = Song();
        var note = NoteAt(score, GuitarTrack, 0);
        note.IsPalmMute = true;
        note.IsGhost = true;
        var staccato = NoteFlag.LetRing with { Excludes = [NoteFlag.PalmMute.Name] };
        var command = new TestMarkCommand(Beats(GuitarTrack, 0), staccato, [NoteFlag.PalmMute, staccato]);

        Assert.True(command.Apply(score).Success);

        Assert.True(note.IsLetRing);
        Assert.False(note.IsPalmMute);
        Assert.True(note.IsGhost);
        command.Undo(score);
        note = NoteAt(score, GuitarTrack, 0); // Undo puts the snapshot back, so the note object is a new one
        Assert.True(note.IsPalmMute);
        Assert.False(note.IsLetRing);
    }

    private sealed class TestMarkCommand(IReadOnlyList<SelectedItem> items, NoteFlag mark, IReadOnlyList<NoteFlag> known) : NoteMarkCommand(items, mark, true, known);
}

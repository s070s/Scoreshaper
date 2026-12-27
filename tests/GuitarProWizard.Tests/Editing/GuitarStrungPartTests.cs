using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A piano or strings part that a Guitar Pro file keeps on guitar strings says why a note does not fit, and what to do (R7-VU04-002).</summary>
[Collection(AlphaTabCollection.Name)]
public class GuitarStrungPartTests
{
    private const int LowC = 36;
    private const int Quarter = 960;
    private const string SixStrings = "\\tuning E4 B3 G3 D3 A2 E2 ";
    private const string Sentence = "this Guitar Pro track is stored on guitar strings. Add a track with the same sound and paste its bars there; that track takes every note.";

    private static EditorScreen Screen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static string Part(int program, string bar = ":4 r r r r |") =>
        $"\\title \"T\" . \\track \"K\" \\instrument {program} {SixStrings}{bar}";

    private static EditResult Play(EditorScreen screen, params int[] pitches) =>
        screen.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [.. pitches.Select(pitch => new PlayedKey(pitch, 90))]));

    [Theory]
    [InlineData(0, " For a keyboard, Double staff is the shorter way.")]
    [InlineData(40, "")]
    public void APlayedKeyThePartCannotHold_SaysWhyAndWhatToDo(int program, string shorterWay)
    {
        var result = Play(Screen(Part(program)), LowC);

        Assert.False(result.Success);
        Assert.Equal($"The note C2 does not fit: {Sentence}{shorterWay}", result.Message);
    }

    [Fact]
    public void TwoPlayedKeysThatDoNotFit_AreBothNamed()
    {
        var result = Play(Screen(Part(40)), LowC, LowC + 2);

        Assert.Equal($"The notes C2, D2 do not fit: {Sentence}", result.Message);
    }

    [Fact]
    public void AGuitar_KeepsItsSentence()
    {
        var result = Play(Screen(Part(25)), LowC);

        Assert.Equal("The note C2 cannot be played on a free string of this track, so nothing was entered.", result.Message);
    }

    [Fact]
    public void TheBarsPastedIntoANewPianoTrack_TakeTheNote()
    {
        var source = TestSongs.FromAlphaTex(Part(0, ":4 3.6 r r r |"));
        var items = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();
        var copied = ClipboardContent.Copy(source, items, out string problem);
        Assert.Equal("", problem);
        var screen = Screen("\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano :4 r r r r |");
        var pasted = screen.Apply(new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0)));
        Assert.True(pasted.Success, pasted.Message);

        var drawn = screen.Apply(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(Quarter, Quarter, Quarter, LowC)], "Add note"));

        Assert.True(drawn.Success, drawn.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([43, LowC], beats.Take(2).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
    }
}

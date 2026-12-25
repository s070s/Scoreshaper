using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R7-U04-003: the tie button works on tracks without strings (piano, strings, flute).</summary>
public class PitchedTieTests
{
    private static Score Piano(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Piano\" \\instrument piano :4 " + bars);

    private static IList<Beat> Beats(Score score, int bar = 0, int staff = 0) => score.Tracks[0].Staves[staff].Bars[bar].Voices[0].Beats;

    private static string Notes(Beat beat) => string.Join("+", beat.Notes.OrderBy(note => note.RealValue).Select(note => $"{(note.IsTieDestination ? "~" : "")}{(int)note.RealValue}"));

    private static void AssertTies(Score score, TieCommand command, BeatPosition tied, string expected)
    {
        EditTestHelper.AssertUndoAndRedo(score, command);
        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Notes(Beats(score, tied.Bar, tied.Staff)[tied.Beat]));
        Assert.Equal(expected, Notes(Beats(TestSongs.RoundTrip(score), tied.Bar, tied.Staff)[tied.Beat]));
        Assert.Equal("", GuitarProWizard.Core.Validation.OutputValidator.CheckMidi(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score)));
    }

    [Theory]
    [InlineData("C4 C4 r r |", "~60")]
    [InlineData("C4 D4 r r |", "~60")]
    [InlineData("(C4 E4) (C4 E4) r r |", "~60+~64")]
    [InlineData("(C4 E4) r r r |", "~60+~64")]
    public void Tie_OnAPiano_HoldsTheNotesBefore(string bar, string expected)
    {
        AssertTies(Piano(bar), new TieCommand([Beat(0, 1)]), Beat(0, 1), expected);
    }

    [Fact]
    public void Tie_OverABarLine_AndOneNoteOfAChord()
    {
        AssertTies(Piano("C4 C4 C4 C4 | C4 r r r |"), new TieCommand([Beat(1, 0)]), Beat(1, 0), "~60");
        var chosen = new Dictionary<BeatPosition, IReadOnlyCollection<int>> { [Beat(0, 1)] = [64] };
        AssertTies(Piano("(C4 E4) (C4 E4) r r |"), new TieCommand([Beat(0, 1)], null, chosen), Beat(0, 1), "60+~64");
    }

    [Fact]
    public void Tie_NoNoteOfThePitch_IsRefused()
    {
        var score = Piano("(C4 E4) G4 r r |");

        var result = new TieCommand([Beat(0, 1)]).Apply(score);

        Assert.Equal("There is no note of this pitch before it to tie to.", result.Message);
    }

    [Fact]
    public void Tie_OnTheLowerStaffOfAPiano()
    {
        var screen = LowerStaffSongs.OpenPiano("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c3 c3 e4 g2 |");
        var second = new BeatPosition(0, 1, 0, 0, 1);
        var first = Beats(screen.Score, 0, 1)[0];
        var held = string.Join("+", first.Notes.OrderBy(note => note.RealValue).Select(note => $"~{(int)note.RealValue}"));

        AssertTies(screen.Score, new TieCommand([second]), second, held);
    }

    [Fact]
    public void TieButton_OnOneSelectedNoteOfAChord_TiesThatNoteOnly()
    {
        var screen = new EditorScreen(new EditorSong(Piano("(C4 E4) (C4 E4) r r |"), "", SongPlace.New, [], []));
        screen.Selection.SelectNotes([Beats(screen.Score)[1].Notes.Single(note => (int)note.RealValue == 64)]);

        var result = new EditorToolbar(screen).Tie();

        Assert.True(result.Success, result.Message);
        Assert.Equal("60+~64", Notes(Beats(screen.Score)[1]));
    }

    [Fact]
    public void RollTieToNext_OnAPiano_Ties()
    {
        var screen = new EditorScreen(new EditorSong(Piano("C4 C4 r r |"), "", SongPlace.New, [], []));

        var edit = RollTies.TieToNext(screen.Score, RollNoteTools.ModelOf(screen), [new SelectedItem(Beat(0, 0), 60)]);

        Assert.True(screen.Apply(edit.Command!).Success);
        Assert.Equal("~60", Notes(Beats(screen.Score)[1]));
    }
}

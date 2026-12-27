using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-OCTAVE: 8va and 15ma (8vb and 15mb are not offered: alphaTab draws no line for them) from the first to the last selected note over barlines, kept by a Guitar Pro save, undone by undo, the same line takes it off,
/// and the sound (the MIDI notes the player gets) is the same with the line on.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3OctaveTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private static readonly string[] OctaveIds = ["octave-8va", "octave-15ma"];

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static string Lines(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Select(beat => OctaveTools.Octave.Read(beat) ?? "-"));

    private static string Sound(Score score) => string.Join(",", MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes()
        .OrderBy(note => note.Time).ThenBy(note => note.NoteNumber).Select(note => $"{note.Time}:{note.NoteNumber}"));

    [Theory]
    [InlineData(Ottavia._8va, "_8va")]
    [InlineData(Ottavia._8vb, "_8vb")]
    [InlineData(Ottavia._15ma, "_15ma")]
    [InlineData(Ottavia._15mb, "_15mb")]
    public void AnOctaveLine_RunsFromTheFirstToTheLastSelectedNoteOverABarline_IsKeptByASave_AndUndone(Ottavia line, string word)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new OctaveLineCommand([Item(0, 0, 2), Item(1, 0, 1)], line);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string expected = $"-,-,{word},{word},{word},{word},-,-";
        Assert.Equal(expected, Lines(score));
        Assert.Equal(expected, Lines(TestSongs.RoundTrip(score)));
        command.Undo(score);
        Assert.Equal("-,-,-,-,-,-,-,-", Lines(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void OneSelectedNote_GetsTheLine_AndASecondVoiceHasItsOwn()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new OctaveLineCommand([Item(0, 0, 1), Item(0, 1, 0), Item(0, 1, 2)], Ottavia._8va).Apply(score).Success);

        Assert.Equal("-,_8va,-,-,-,-,-,-", Lines(score));
        Assert.Equal("_8va,_8va,_8va,-", string.Join(",", BeatOf(score, 0, 1, 0).Voice.Beats.Select(beat => OctaveTools.Octave.Read(beat) ?? "-")));
    }

    [Theory]
    [InlineData(Ottavia._8va)]
    [InlineData(Ottavia._8vb)]
    [InlineData(Ottavia._15ma)]
    [InlineData(Ottavia._15mb)]
    public void TheSoundIsTheSameWithTheLineOn_AfterASaveAndReopenToo(Ottavia line)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        string plain = Sound(score);

        Assert.True(new OctaveLineCommand([Item(0, 0, 0), Item(1, 0, 3)], line).Apply(score).Success);

        Assert.Equal(plain, Sound(score));
        Assert.Equal(plain, Sound(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ALineOverAChangedLine_ReplacesIt_AndUndoPutsTheOldOneBack()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new OctaveLineCommand([Item(0, 0, 0), Item(0, 0, 3)], Ottavia._8va).Apply(score).Success);
        var command = new OctaveLineCommand([Item(0, 0, 1), Item(0, 0, 2)], Ottavia._15ma);

        Assert.True(command.Apply(score).Success);
        Assert.Equal("_8va,_15ma,_15ma,_8va,-,-,-,-", Lines(score));
        command.Undo(score);
        Assert.Equal("_8va,_8va,_8va,_8va,-,-,-,-", Lines(score));
    }

    [Fact]
    public void TheSameLine_TakesTheOctaveLineOff_AndTheLinesAreOnTheMarksMenu()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 2));
        var up = EditorTools.Registry.ForId("octave-8va")!;
        var down = EditorTools.Registry.ForId("octave-15ma")!;

        Assert.True(up.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("_8va,_8va,_8va,-,-,-,-,-", Lines(screen.Score));
        Assert.True(down.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("_15ma,_15ma,_15ma,-,-,-,-,-", Lines(screen.Score));
        Assert.True(down.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Lines(screen.Score));
        var marks = TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds;
        Assert.All(OctaveIds, id => Assert.Contains(id, marks));
        // alphaTab 1.8.4 draws no 8vb or 15mb line (its score staff has only the band above the staff), so they are not offered.
        Assert.Null(EditorTools.Registry.ForId("octave-8vb"));
        Assert.Null(EditorTools.Registry.ForId("octave-15mb"));
    }

    [Fact]
    public void AnOctaveLine_IsKeptByTheSaveCheck_AndShowsInTheHoverTip()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new OctaveLineCommand([Item(0, 0, 0), Item(0, 0, 1)], Ottavia._15mb).Apply(score).Success);

        Assert.Equal("Octave line: _15mb", Stage3Marks.TipFor(BeatOf(score, 0, 0, 1)));
        Assert.Contains(OctaveTools.Octave, Stage3Marks.All);
        Assert.Null(OctaveTools.Octave.RoundedWhat);
    }

    [Theory]
    [InlineData(Ottavia._8va, MusicFontSymbol.OttavaAlta)]
    [InlineData(Ottavia._15ma, MusicFontSymbol.QuindicesimaAlta)]
    [InlineData(Ottavia._8vb, MusicFontSymbol.OttavaBassaVb)]
    [InlineData(Ottavia._15mb, MusicFontSymbol.Quindicesima)]
    public void ThePageDrawsTheLabelOf8vaAnd15maOnly(Ottavia line, MusicFontSymbol label)
    {
        // Measured with alphaTab 1.8.4: its score staff has only the octave band above the staff, so 8vb and 15mb draw no label (and are not offered).
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new OctaveLineCommand([Item(0, 0, 0), Item(0, 0, 3)], line).Apply(score).Success);

        bool drawn = Stage3Drawing.Symbols(score).Contains(label);

        Assert.Equal(line is Ottavia._8va or Ottavia._15ma, drawn);
        Assert.Equal(drawn, EditorTools.Registry.ForId(line switch { Ottavia._8va => "octave-8va", Ottavia._15ma => "octave-15ma", Ottavia._8vb => "octave-8vb", _ => "octave-15mb" }) != null);
    }

    [Fact]
    public void NothingSelected_IsRefused_AndRemovingWhereThereIsNoLineSaysSo()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.False(new OctaveLineCommand([], Ottavia._8va).Apply(score).Success);
        var result = new OctaveLineCommand([Item(0, 0, 0)], Ottavia.Regular).Apply(score);
        Assert.False(result.Success);
        Assert.Contains("no octave line", result.Message);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 0)]
    public void AnOctaveLineOnOnePartOfAHeldNote_GoesOnAndOffBothParts(int bar, int beat)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | -.6 6.6 7.6 8.6 |");
        var before = EditTestHelper.SavedContent(score);
        var on = new OctaveLineCommand([Item(bar, 0, beat)], Ottavia._8va);

        Assert.True(on.Apply(score).Success);

        Assert.Equal("-,-,-,_8va,_8va,-,-,-", Lines(score));
        Assert.True(new OctaveLineCommand([Item(bar, 0, beat)], Ottavia.Regular).Apply(score).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Lines(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}

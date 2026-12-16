using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-RESPELL: the Note menu lines Spell sharp and Spell flat (SpellingCommand) write a black key as a sharp or a flat. A Guitar Pro save keeps both (probe EDT-032),
/// the page draws the chosen sign, every sounding pitch is the same before and after (also after a save and reopen), and a note of a flat key is spelled flat with no edit.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3RespellTests
{
    // String 6 is E: frets 2, 4, 6, 9 are F#, G#, A#, C# (black keys).
    private const string Song = "\\title \"T\" . \\track \"G\" :4 2.6 4.6 6.6 9.6 |";

    private static readonly int[] Beats = [0, 1, 2, 3];

    private static Bar BarOf(Score score) => score.Tracks[0].Staves[0].Bars[0];

    private static List<double> Sounds(Score score) => BarOf(score).Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => note.RealValue).ToList();

    private static int Count(Score score, MusicFontSymbol symbol) => Stage3Drawing.Symbols(score).Count(drawn => drawn == symbol);

    private static IEnumerable<SpellingCommand> Respell(NoteAccidentalMode mode) =>
        Beats.Select(beat => new SpellingCommand(new BeatPosition(0, 0, 0, 0, beat), LowestString, mode));

    [Theory]
    [InlineData(NoteAccidentalMode.ForceSharp, MusicFontSymbol.AccidentalSharp, MusicFontSymbol.AccidentalFlat)]
    [InlineData(NoteAccidentalMode.ForceFlat, MusicFontSymbol.AccidentalFlat, MusicFontSymbol.AccidentalSharp)]
    public void Respell_ChangesTheDrawnSign_KeepsEverySoundingPitchAfterASaveAndReopen_AndUndoPutsItBack(NoteAccidentalMode mode, MusicFontSymbol drawn, MusicFontSymbol notDrawn)
    {
        var score = TestSongs.FromAlphaTex(Song);
        var before = EditTestHelper.SavedContent(score);
        var soundsBefore = Sounds(score);
        var commands = Respell(mode).ToList();

        Assert.All(commands, command => Assert.True(command.Apply(score).Success));

        Assert.Equal(soundsBefore, Sounds(score));
        Assert.Equal(soundsBefore, Sounds(TestSongs.RoundTrip(score)));
        Assert.All(BarOf(TestSongs.RoundTrip(score)).Voices[0].Beats, beat => Assert.Equal(mode, beat.Notes[0].AccidentalMode));
        Assert.Equal(4, Count(score, drawn));
        Assert.Equal(0, Count(score, notDrawn));
        commands.AsEnumerable().Reverse().ToList().ForEach(command => command.Undo(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ThePageSpellsABlackKeyBySharpsInASharpKey_AndByFlatsInAFlatKey_WithNoEdit()
    {
        var sharpKey = TestSongs.FromAlphaTex(Song);
        var flatKey = TestSongs.FromAlphaTex(Song);
        flatKey.MasterBars[0].KeySignature = KeySignature.F;
        BarOf(flatKey).KeySignature = KeySignature.F;

        Assert.Equal(4, Count(sharpKey, MusicFontSymbol.AccidentalSharp));
        Assert.Equal(4, Count(flatKey, MusicFontSymbol.AccidentalFlat));
        Assert.Equal(0, Count(flatKey, MusicFontSymbol.AccidentalSharp));
    }

    [Fact]
    public void ANewNote_OfAFlatKey_IsSpelledByTheKey_AndTheSpellLinesAreInTheNoteMenu()
    {
        var score = TestSongs.FromAlphaTex(Song);
        score.MasterBars[0].KeySignature = KeySignature.F;
        BarOf(score).KeySignature = KeySignature.F;
        // Bb3 (pitch 58) on the second lowest string (A2 = 45, fret 13).
        Assert.True(new SetPitchCommand(new BeatPosition(0, 0, 0, 0, 0), 58, SecondLowestString).Apply(score).Success);

        // The key sign, then Gb, Ab and Db; the new Bb is a note of the key, so it needs no sign of its own, and no sharp is drawn.
        Assert.Equal(4, Count(score, MusicFontSymbol.AccidentalFlat));
        Assert.Equal(0, Count(score, MusicFontSymbol.AccidentalSharp));
        Assert.Equal(NoteAccidentalMode.Default, BarOf(score).Voices[0].Beats[0].GetNoteOnString(SecondLowestString)!.AccidentalMode);
        var lines = EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Lines.Select(line => line.Label).ToList();
        Assert.Contains("Spell sharp", lines);
        Assert.Contains("Spell flat", lines);
    }
}

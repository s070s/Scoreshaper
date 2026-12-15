using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Copy, Paste and New part carry what sits on a beat: its free text, chord name, chord box and lyrics, also into another instrument; a beat that is not copied keeps none of it in the new part.</summary>
[Collection(AlphaTabCollection.Name)]
public class CopyPartCarryTests
{
    // Two guitar tracks, two bars of four notes each.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 1.6 2.5 3.4 4.3 | 5.6 6.5 7.4 8.3 | \\track \"H\" :4 1.6 2.5 3.4 4.3 | 5.6 6.5 7.4 8.3 |";

    private static Beat BeatOf(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem Item(Score score, int track, int bar, int beat) => new(BeatPosition.Of(BeatOf(score, track, bar, beat)), null);

    /// <summary>The first track's second beat has a text, a chord name with a box, and two verses; its first beat has a text only.</summary>
    private static Score Marked()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetBeatTextCommand(BeatPosition.Of(BeatOf(score, 0, 0, 1)), "riff").Apply(score).Success);
        Assert.True(new SetBeatTextCommand(BeatPosition.Of(BeatOf(score, 0, 0, 0)), "start").Apply(score).Success);
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0, 1)], ChordBox.FromNotes(BeatOf(score, 0, 0, 1), "Em")).Apply(score).Success);
        Assert.True(new SetLyricsCommand(0, 0, 0, "- la").Apply(score).Success);
        Assert.True(new SetLyricsCommand(0, 1, 0, "- lo").Apply(score).Success);
        return score;
    }

    /// <summary>The marks of a beat as one text: text, chord name, whether it has a box, and its lyric lines.</summary>
    private static string Marks(Beat beat) => $"{beat.Text}|{beat.Chord?.Name}|{(beat.Chord is { } chord && chord.Strings.Any(fret => fret >= 0) ? "box" : "no box")}|{string.Join("/", beat.Lyrics ?? [])}";

    [Fact]
    public void CopyAndPaste_CarryTheTextNameBoxAndLyricsOfABeat_ToAnotherBarOfTheSameTrack()
    {
        var score = Marked();
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0, 1)], out string problem);
        Assert.Equal("", problem);
        var paste = new PasteCommand(copied!, BeatPosition.Of(BeatOf(score, 0, 1, 2)));

        Assert.True(paste.Apply(score).Success);

        Assert.Equal("riff|Em|box|la/lo", Marks(BeatOf(score, 0, 1, 2)));
        Assert.Equal(Marks(BeatOf(score, 0, 0, 1)), Marks(BeatOf(score, 0, 1, 2)));
        Assert.Equal(Marks(BeatOf(score, 0, 0, 1)), Marks(BeatOf(TestSongs.RoundTrip(score), 0, 1, 2)));
        paste.Undo(score);
        Assert.Equal("||no box|", Marks(BeatOf(score, 0, 1, 2)));
    }

    [Fact]
    public void Paste_IntoAnotherInstrument_KeepsTheTextNameAndLyrics_WithTheBeat()
    {
        var score = Marked();
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0, 0), Item(score, 0, 0, 1)], out string problem);
        Assert.Equal("", problem);

        Assert.True(new PasteCommand(copied!, BeatPosition.Of(BeatOf(score, 1, 1, 0))).Apply(score).Success);

        var saved = TestSongs.RoundTrip(score);
        Assert.Equal("start||no box|", Marks(BeatOf(saved, 1, 1, 0)));
        Assert.Equal("riff|Em|box|la/lo", Marks(BeatOf(saved, 1, 1, 1)));
    }

    [Fact]
    public void NewPart_KeepsTheMarksOfTheSelectedBeats_AndNotOfTheOthers()
    {
        var score = Marked();

        var part = NewPart.Build(score, [Item(score, 0, 0, 1)], out string problem);

        Assert.Equal("", problem);
        Assert.NotNull(part);
        Assert.Equal("riff|Em|box|la/lo", Marks(BeatOf(part, 0, 0, 1)));
        Assert.Equal("||no box|", Marks(BeatOf(part, 0, 0, 0)));
    }
}

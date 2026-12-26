using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class ChordPlacementTests
{
    // Standard tuning (string 1 is the lowest here, as alphaTab numbers them): two bars of four quarter notes on the G string area.
    private const string Standard = "\\title \"C\" . :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |";
    private const string DropD = "\\title \"C\" . \\track \"G\" \\tuning E4 B3 G3 D3 A2 D2 :4 3.6 3.6 3.6 3.6 |";
    private const string Bass = "\\title \"C\" . \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 3.4 3.4 3.4 3.4 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatOf(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static ChordSpec Spec(string quality, int root, ChordVoicing voicing) => new(root, ChordQualities.Find(quality)!) { Voicing = voicing };

    /// <summary>Every note of the beat as (string, fret, sounding pitch), lowest string first.</summary>
    private static (int String, int Fret, int Pitch)[] NotesOf(Beat beat) =>
        beat.Notes.OrderBy(note => note.String).Select(note => ((int)note.String, (int)note.Fret, (int)note.RealValue)).ToArray();

    private static EditResult Build(EditorScreen screen, ChordSpec spec)
    {
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen.Apply(new ChordBuilderCommand(screen.Selection.Items, spec));
    }

    [Fact]
    public void GuitarShape_OnStandardTuning_IsTheOpenCMajorChord_OnEveryBeat_WithTheSameRhythm()
    {
        var screen = Open(Standard);
        var lengths = BeatOf(screen, 0, 0).Duration;

        var result = Build(screen, Spec("Major", 0, ChordVoicing.GuitarShape));

        Assert.True(result.Success, result.Message);
        // x32010: A string fret 3 (C3), D string 2 (E3), G string 0 (G3), B string 1 (C4), high E string 0 (E4).
        (int, int, int)[] expected = [(2, 3, 48), (3, 2, 52), (4, 0, 55), (5, 1, 60), (6, 0, 64)];
        for (int beat = 0; beat < 4; beat++)
        {
            Assert.Equal(expected, NotesOf(BeatOf(screen, 0, beat)));
            Assert.Equal(lengths, BeatOf(screen, 0, beat).Duration);
        }

        Assert.Single(BeatOf(screen, 1, 0).Notes);
    }

    [Fact]
    public void GuitarShape_OnDropD_UsesTheLowDString_ForDMajor()
    {
        var screen = Open(DropD);

        var result = Build(screen, Spec("Major", 2, ChordVoicing.GuitarShape));

        Assert.True(result.Success, result.Message);
        // 000232 in drop D: D2 A2 D3 A3 D4 F#4.
        Assert.Equal([(1, 0, 38), (2, 0, 45), (3, 0, 50), (4, 2, 57), (5, 3, 62), (6, 2, 66)], NotesOf(BeatOf(screen, 0, 0)));
    }

    [Fact]
    public void GuitarShape_UsesTheSlashBassAsTheLowestNote()
    {
        var screen = Open(Standard);

        var result = Build(screen, Spec("Major", 0, ChordVoicing.GuitarShape) with { Bass = 7 });

        Assert.True(result.Success, result.Message);
        // 320010: G2 C3 E3 G3 C4 E4, a C chord over G.
        Assert.Equal([(1, 3, 43), (2, 3, 48), (3, 2, 52), (4, 0, 55), (5, 1, 60), (6, 0, 64)], NotesOf(BeatOf(screen, 0, 0)));
    }

    [Fact]
    public void CloseVoicing_PlacesExactlyTheVoicingPitches_OnDistinctStrings()
    {
        var screen = Open(Standard);

        var result = Build(screen, Spec("Major", 0, ChordVoicing.Close));

        Assert.True(result.Success, result.Message);
        var notes = NotesOf(BeatOf(screen, 0, 0));
        Assert.Equal([48, 52, 55], notes.Select(note => note.Pitch).Order());
        Assert.Equal(3, notes.Select(note => note.String).Distinct().Count());
    }

    [Fact]
    public void AVoicingThatNeedsMoreTonesThanTheChordHas_FallsToTheNextVoicing()
    {
        var screen = Open(Standard);
        var other = Open(Standard);

        // Drop 3 needs four tones; a triad has three, so the guitar shape (the next voicing) is built.
        Assert.True(Build(screen, Spec("Major", 0, ChordVoicing.Drop3)).Success);
        Assert.True(Build(other, Spec("Major", 0, ChordVoicing.GuitarShape)).Success);

        Assert.Equal(NotesOf(BeatOf(other, 0, 0)), NotesOf(BeatOf(screen, 0, 0)));
    }

    [Fact]
    public void AChordThatNoVoicingCanPlay_IsRefusedAndListed_AndTheSongStaysTheSame()
    {
        var screen = Open(Bass);
        var before = EditTestHelper.SavedContent(screen.Score);

        // A major 13 has six notes; a four-string bass cannot play it in any voicing.
        var result = Build(screen, Spec("Major 13", 0, ChordVoicing.GuitarShape));

        Assert.False(result.Success);
        Assert.Equal("Skipped 4 beats with a note that cannot be played there: bar 1, beat 1; bar 1, beat 2; bar 1, beat 3; bar 1, beat 4. Choose a smaller step or another octave, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TiedBeats_AreSkippedAndListed_WhileTheOtherBeatsAreBuilt()
    {
        var screen = Open(Standard);
        Assert.True(screen.Apply(new TieCommand([NoteCommandTests.Beat(0, 1)])).Success);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Spec("Major", 0, ChordVoicing.GuitarShape)));

        Assert.True(result.Success, result.Message);
        // The tie joins beats 1 and 2: neither can be rebuilt without breaking it.
        Assert.Equal("Skipped 2 beats with a tied note: bar 1, beat 1; bar 1, beat 2. Select both notes of the tie, or untie them first (L).", result.Message);
        Assert.Equal([1, 1, 5, 5], Enumerable.Range(0, 4).Select(beat => BeatOf(screen, 0, beat).Notes.Count));
    }

    [Fact]
    public void Undo_PutsTheBeatsBackExactlyAsSaved()
    {
        var screen = Open(Standard);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Build(screen, Spec("Dominant 7", 7, ChordVoicing.Open)).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.False(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));

        Assert.True(screen.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void ARest_BecomesTheChord_AndAnInvalidChordIsRefused()
    {
        var screen = Open("\\title \"C\" . :4 r r r r |");

        Assert.True(Build(screen, Spec("Minor", 9, ChordVoicing.GuitarShape)).Success);
        // Am: x02210 = A2 E3 A3 C4 E4.
        Assert.Equal([(2, 0, 45), (3, 2, 52), (4, 2, 57), (5, 1, 60), (6, 0, 64)], NotesOf(BeatOf(screen, 0, 0)));

        var refused = Build(screen, Spec("Major", 0, ChordVoicing.Close) with { OmitThird = true, OmitFifth = true });
        Assert.False(refused.Success);
        Assert.Equal("A chord needs at least two notes: leave fewer tones out.", refused.Message);
    }
}

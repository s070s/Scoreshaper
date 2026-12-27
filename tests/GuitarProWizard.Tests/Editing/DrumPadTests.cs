using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

public class DrumPadTests
{
    private const string Rests = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 r r r r | 36 42 38 42 |";
    private const string Guitar = "\\title \"T\" . \\track \"G\" :4 0.6 r r r |";
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ClosedHiHat = 42;

    private static EditorScreen Open(string song = Rests) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    /// <summary>The song with the track's drum list replaced by these drum sounds, in this order.</summary>
    private static EditorScreen OpenWithList(params int[] sounds)
    {
        var screen = Open();
        var list = StaffOf(screen).Track.PercussionArticulations;
        list.Clear();
        foreach (int sound in sounds)
        {
            list.Add(new InstrumentArticulation { OutputMidiNumber = sound });
        }

        return screen;
    }

    private static Staff StaffOf(EditorScreen screen) => screen.Score.Tracks[0].Staves[0];

    /// <summary>The sounds of the beat's hits, in the order they were put there.</summary>
    private static int[] HitsOf(EditorScreen screen, int bar, int beat) =>
        [.. StaffOf(screen).Bars[bar].Voices[0].Beats[beat].Notes.Select(MusicReader.SoundingPitch)];

    [Fact]
    public void PiecesOf_AnEmptyDrumList_IsTheStandardKitOf18_KickFirst_AndATrackWithoutDrumsHasNone()
    {
        var screen = Open();
        StaffOf(screen).Track.PercussionArticulations.Clear();

        var pieces = DrumKit.PiecesOf(StaffOf(screen));

        Assert.Equal(18, pieces.Count);
        Assert.Equal(new DrumPiece("Kick", Kick), pieces[0]);
        Assert.Contains(new DrumPiece("Snare", Snare), pieces);
        Assert.Contains(new DrumPiece("Ride", 51), pieces);
        Assert.Empty(DrumKit.PiecesOf(StaffOf(Open(Guitar))));
    }

    [Fact]
    public void PiecesOf_ADrumList_HoldsOnlyTheDrumsThatListHas_AndIndexOfIsTheirPlaceInIt()
    {
        var screen = OpenWithList(Snare, Kick);

        var pieces = DrumKit.PiecesOf(StaffOf(screen));

        Assert.Equal([new DrumPiece("Kick", Kick), new DrumPiece("Snare", Snare)], pieces);
        Assert.Equal(1, DrumKit.IndexOf(StaffOf(screen), Kick));
        Assert.Equal(0, DrumKit.IndexOf(StaffOf(screen), Snare));
        Assert.Equal(-1, DrumKit.IndexOf(StaffOf(screen), ClosedHiHat));
        StaffOf(screen).Track.PercussionArticulations.Clear();
        Assert.Equal(Kick, DrumKit.IndexOf(StaffOf(screen), Kick));
        Assert.Equal("Snare", DrumKit.NameOf(Snare));
        Assert.Equal("Drum 31", DrumKit.NameOf(31));
    }

    [Fact]
    public void AClickOnADrum_PutsAHitOnTheRestAtTheCursor_KeepingItsLength_AndASecondClickTakesItOff()
    {
        var screen = Open();
        var empty = EditTestHelper.SavedContent(screen.Score);

        var added = PaneEntry.ToggleDrum(screen, Kick);

        Assert.True(added.Success, added.Message);
        Assert.Equal([Kick], HitsOf(screen, 0, 0));
        Assert.Equal(Duration.Quarter, StaffOf(screen).Bars[0].Voices[0].Beats[0].Duration);
        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(1, screen.History.UndoSteps);

        var removed = PaneEntry.ToggleDrum(screen, Kick);

        Assert.True(removed.Success, removed.Message);
        Assert.Empty(HitsOf(screen, 0, 0));
        Assert.Equal(Duration.Quarter, StaffOf(screen).Bars[0].Voices[0].Beats[0].Duration);
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal([Kick], HitsOf(screen, 0, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(empty, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClicksOnOtherDrums_AddHitsToTheSameBeat_AndTakingOneOffLeavesTheOthers()
    {
        var screen = Open();
        screen.Cursor.NextBar();
        Assert.Equal([Kick], HitsOf(screen, 1, 0));

        Assert.True(PaneEntry.ToggleDrum(screen, Snare).Success);
        Assert.Equal([Kick, Snare], HitsOf(screen, 1, 0).Order());

        Assert.True(PaneEntry.ToggleDrum(screen, Kick).Success);
        Assert.Equal([Snare], HitsOf(screen, 1, 0));
        Assert.Equal([ClosedHiHat], HitsOf(screen, 1, 1));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void WithADrumList_TheNoteStoresTheListPlace_AndStillSoundsTheDrum()
    {
        var screen = OpenWithList(Snare, Kick);

        Assert.True(PaneEntry.ToggleDrum(screen, Kick).Success);

        var note = StaffOf(screen).Bars[0].Voices[0].Beats[0].Notes.Single();
        Assert.Equal(1, (int)note.PercussionArticulation);
        Assert.Equal(Kick, MusicReader.SoundingPitch(note));
        Assert.Equal([Kick], PaneNotes.PitchesAtCursor(screen));
    }

    [Fact]
    public void AClickThatCannotBeDone_SaysWhy_AndChangesNothing()
    {
        var screen = OpenWithList(Snare);
        var before = EditTestHelper.SavedContent(screen.Score);

        var noSuchDrum = PaneEntry.ToggleDrum(screen, Kick);
        var notDrums = PaneEntry.ToggleDrum(Open(Guitar), Kick);

        Assert.False(noSuchDrum.Success);
        Assert.Equal("This drum track has no such drum.", noSuchDrum.Message);
        Assert.False(notDrums.Success);
        Assert.Equal("The cursor is not in a drum track.", notDrums.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AClickPastTheEnd_AddsABarAndTheHit_InOneUndoStep()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);

        var result = PaneEntry.ToggleDrum(screen, Snare);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal([Snare], HitsOf(screen, 2, 0));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    // ----- "a" or "an" before a drum's name (SS-QB10-C17-C01) -----

    [Theory]
    [InlineData("Open hi-hat", "Open hi-hat", "an open hi-hat")]
    [InlineData("Kick", "Kick", "a kick")]
    [InlineData("My Boom", "Kick", "a My Boom")]
    public void ADrumInASentence_HasItsArticle_AndATypedNameKeepsItsLetters(string name, string usual, string words) =>
        Assert.Equal(words, Counts.DrumWithArticle(name, usual));

    [Theory]
    [InlineData(46, "an open hi-hat")]
    [InlineData(36, "a kick")]
    public void BothRefusalsOfAHitThatIsThere_UseTheArticle(int sound, string drum)
    {
        // The song's drum list holds only the drums it uses, the open hi-hat among them.
        var screen = Open(Rests.Replace("36 42 38 42", "36 46 38 42", StringComparison.Ordinal));
        var first = new BeatPosition(0, 0, 0, 0, 0);
        Assert.True(screen.Apply(new AddDrumHitCommand(first, sound)).Success);
        Assert.True(screen.Apply(new AddDrumHitCommand(first, Snare)).Success);
        string sentence = $"This beat has {drum} hit already.";

        Assert.Equal(sentence, screen.Apply(new AddDrumHitCommand(first, sound)).Message);
        Assert.Equal(sentence, screen.Apply(new SetDrumCommand([new SelectedItem(first, null)], sound)).Message);
    }

    [Fact]
    public void TheDrumPaneTooltip_UsesTheSameWords() => Assert.Contains(
        "$\"Put {Counts.DrumWithArticle(piece.Name, DrumKit.NameOf(piece.Sound))} hit at the cursor",
        AppSource.File("ViewModels", "PercussionPaneViewModel.cs"), StringComparison.Ordinal);
}

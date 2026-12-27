using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Fingering dialog: one character per selected note in order (a chord low to high), left or right hand, keyboard notes too; a save keeps the fingers and undo puts the file back.</summary>
[Collection(AlphaTabCollection.Name)]
public class FingeringDialogTests
{
    private const string Chord = "\\title \"T\" . \\track \"G\" :4 (5.6 5.5 5.4) 7.6 r r |";
    private const string Keys = "\\title \"T\" . \\track \"K\" \\instrument 0 :4 c4 d4 e4 f4 |";

    private static EditorScreen Open(string alphaTex = GuitarAndDrums) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string typed)
    {
        var tool = EditorTools.Registry.ForId("fingering")!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields).With("fingers", typed));
    }

    private static List<Note> Notes(Score score, int track = 0) =>
        [.. score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).OrderBy(note => note.Beat.Index).ThenBy(note => note.RealValue)];

    private static string Fingers(Score score, int track = 0) =>
        string.Join(",", Notes(score, track).Select(note => $"{FingerWord(note.LeftHandFinger)}/{FingerWord(note.RightHandFinger)}"));

    private static string FingerWord(AlphaTab.Model.Fingers finger) => finger == AlphaTab.Model.Fingers.Unknown ? "-" : finger.ToString();

    [Fact]
    public void TheFingeringGroup_HasTheFingeringDialogLine_ThenTheBarreLineAndTheStringNumber()
    {
        var group = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(entry => entry.Label == "Fingering");

        Assert.Equal(["Fingering…", "Barre line…", "Circled string number"], group.Children!.Select(line => line.Label));
    }

    [Fact]
    public void AChord_GetsItsFingersLowToHigh_AndASaveKeepsThemAndUndoPutsTheFileBack()
    {
        var screen = Open(Chord);
        screen.Selection.SelectNotes([.. Notes(screen.Score).Take(3)]);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "1 2 3");

        Assert.True(result.Success, result.Message);
        Assert.Equal("IndexFinger/-,MiddleFinger/-,AnnularFinger/-,-/-", Fingers(screen.Score));
        Assert.Equal(Fingers(screen.Score), Fingers(TestSongs.RoundTrip(screen.Score)));
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal("-/-,-/-,-/-,-/-", Fingers(screen.Score));
    }

    [Fact]
    public void EachCharacter_IsTheFingerItNames_ForTheLeftAndTheRightHand()
    {
        var screen = Open(Chord);
        screen.Selection.SelectNotes([.. Notes(screen.Score)]);

        Assert.True(Run(screen, "T p 4 m").Success);

        Assert.Equal("Thumb/-,-/Thumb,LittleFinger/-,-/MiddleFinger", Fingers(screen.Score));
        Assert.Equal(Fingers(screen.Score), Fingers(TestSongs.RoundTrip(screen.Score)));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void AMinus_TakesOffOnlyTheHandOfTheOtherCharacters_AndTheSentenceSaysHowManyLoseOne()
    {
        var screen = Open(Chord);
        screen.Selection.SelectNotes([.. Notes(screen.Score)]);
        Assert.True(Run(screen, "1 2 3 4").Success);
        var values = ToolValues.Defaults(FingeringTool.Fields).With(FingeringTool.Fields[0].Key, "p - i -");

        Assert.Equal("2 notes get a finger and 0 lose one.", FingeringTool.Preview(screen, values));
        Assert.True(Run(screen, "p - i -").Success);

        Assert.Equal("IndexFinger/Thumb,MiddleFinger/-,AnnularFinger/IndexFinger,LittleFinger/-", Fingers(screen.Score));
    }

    [Fact]
    public void ALineOfOnlyMinusSigns_ClearsBothHands_InOneUndoStep()
    {
        var screen = Open(Chord);
        screen.Selection.SelectNotes([.. Notes(screen.Score)]);
        Assert.True(Run(screen, "1 2 3 4").Success);
        Assert.True(Run(screen, "p i m a").Success);
        var both = Fingers(screen.Score);
        var values = ToolValues.Defaults(FingeringTool.Fields).With(FingeringTool.Fields[0].Key, "- - - -");

        Assert.Equal("0 notes get a finger and 4 lose one.", FingeringTool.Preview(screen, values));
        Assert.True(Run(screen, "- - - -").Success);

        Assert.Equal("-/-,-/-,-/-,-/-", Fingers(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(both, Fingers(screen.Score));
    }

    [Fact]
    public void AMinusTakesTheFingerOfThatHand_AndACharacterForOneHandLeavesTheOtherHand()
    {
        var screen = Open();
        screen.Selection.SelectNotes([NoteAt(screen.Score, GuitarTrack, 0), NoteAt(screen.Score, GuitarTrack, 1)]);
        Assert.True(Run(screen, "2 i").Success);
        Assert.True(Run(screen, "p -").Success);

        Assert.Equal("MiddleFinger/Thumb,-/-,-/-,-/-", Fingers(screen.Score));
    }

    [Fact]
    public void OnAKeyboard_TheFingersAreNumberedOneToFive_WithTheThumbAsOne()
    {
        var screen = Open(Keys);
        screen.Selection.SelectNotes([.. Notes(screen.Score)]);

        Assert.True(Run(screen, "1 2 4 5").Success);

        Assert.Equal("Thumb/-,IndexFinger/-,AnnularFinger/-,LittleFinger/-", Fingers(screen.Score));
        Assert.Equal(Fingers(screen.Score), Fingers(TestSongs.RoundTrip(screen.Score)));
    }

    [Theory]
    [InlineData("O")]
    [InlineData("0")]
    public void AnOpenStringMark_IsNotOffered_BecauseAGuitarProSaveDoesNotKeepIt(string typed)
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        var result = Run(screen, typed);

        Assert.False(result.Success);
        Assert.Contains("Use 1 to 4", result.Message);
    }

    [Theory]
    [InlineData("1 2", "Type 3 characters")]
    [InlineData("1 2 3 4", "you typed 4")]
    [InlineData("1 2 x", "Use 1 to 4")]
    [InlineData("", "Type one character")]
    public void ACountOrCharacterThatDoesNotFit_IsRefused_WithAPlainSentence_AndNothingChanges(string typed, string sentence)
    {
        var screen = Open(Chord);
        screen.Selection.SelectNotes([.. Notes(screen.Score).Take(3)]);

        var result = Run(screen, typed);

        Assert.False(result.Success);
        Assert.Contains(sentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void FiveOnAGuitar_IsRefused_AndADrumTrackHasNoFingering()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));
        Assert.Contains("1 to 4", Run(screen, "5").Message);

        screen.ActiveTrack = DrumTrack;
        screen.Selection.SelectNote(NoteAt(screen.Score, DrumTrack, 0));
        var drums = Run(screen, "1");

        Assert.False(drums.Success);
        Assert.Equal("Fingering does not apply to a drum track.", drums.Message);
    }

    [Fact]
    public void TheSameFingersAgain_ChangeNothing_AndAreSaidSo()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));
        Assert.True(Run(screen, "3").Success);

        var again = Run(screen, "3");

        Assert.False(again.Success);
        Assert.Equal("The selected notes have this fingering already.", again.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }
    [Fact]
    public void OnAnOrganSoundWithStrings_OneIsTheThumb_AndFiveTheLittleFinger()
    {
        var screen = Open("\\title \"T\" . \\track \"O\" \\instrument 19 \\tuning E4 B3 G3 D3 A2 E2 :4 (5.6 5.5 5.4) r r r |");
        Assert.True(screen.Score.Tracks[0].Staves[0].IsStringed);
        screen.Selection.SelectNotes([.. Notes(screen.Score)]);

        var result = Run(screen, "1 2 5");

        Assert.True(result.Success, result.Message);
        Assert.Equal("Thumb/-,IndexFinger/-,LittleFinger/-", Fingers(screen.Score));
    }

    [Fact]
    public void OnAViolinSoundWithoutStrings_OneIsTheIndexFinger_AndFiveIsRefused()
    {
        var screen = Open("\\title \"T\" . \\track \"V\" \\instrument 40 :4 c4 d4 e4 f4 |");
        Assert.False(screen.Score.Tracks[0].Staves[0].IsStringed);
        screen.Selection.SelectNotes([.. Notes(screen.Score)]);

        Assert.True(Run(screen, "1 2 3 4").Success);
        Assert.Equal("IndexFinger/-,MiddleFinger/-,AnnularFinger/-,LittleFinger/-", Fingers(screen.Score));
        Assert.True(Run(screen, "T - - -").Success);
        Assert.StartsWith("Thumb/-,", Fingers(screen.Score));
        var refused = Run(screen, "5 - - -");
        Assert.False(refused.Success);
        Assert.Contains("1 to 4", refused.Message);
    }

    [Fact]
    public void TheThumbIsOne_ForExactlyThePianoAndOrganSounds()
    {
        var programs = Enumerable.Range(0, 128).Where(GuitarProWizard.Core.Music.InstrumentFamilies.CountsThumbAsOne);

        Assert.Equal(Enumerable.Range(0, 8).Concat(Enumerable.Range(16, 8)), programs);
    }
}

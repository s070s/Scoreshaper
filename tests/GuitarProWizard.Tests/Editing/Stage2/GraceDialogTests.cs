using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// The Grace notes dialog: acciaccatura and appoggiatura, up to four grace notes in order, drum hits too; a save keeps them and undo puts the file back.
/// The length of a grace note is set by alphaTab from the number of grace notes on the beat (1/8, 1/16, then 1/32), so the dialog has no length choice.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class GraceDialogTests
{
    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    private static EditorScreen OpenBar(string bar) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"G\" . :4 " + bar), "", SongPlace.New, [], []));

    [Theory]
    [InlineData("3.6 0.6 r r |", "-1 2", "Bar 1: 1 grace note of -1 semitone has no place on the strings.")]
    [InlineData("3.6 (24.1 0.6) r r |", "2", "Bar 1: 1 grace note of 2 semitones has no place on the strings.")]
    public void AStepWithoutAPlaceOnTheStrings_IsNamed(string bar, string steps, string sentence)
    {
        var screen = OpenBar(bar);
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1]);

        var result = Run(screen, "Acciaccatura (before the beat)", steps);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sentence, result.Message);
    }

    [Fact]
    public void AGraceNoteBesideAHeldNote_LeavesTheHeldNoteItsFret()
    {
        // The grace note of the open B string would fit best on the G string, which the held note uses.
        const int HeldString = 4;
        const int OpenString = 5;
        var screen = OpenBar("4.3 (-.3 0.2) r r |");
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].GetNoteOnString(OpenString)!);

        var result = Run(screen, "Acciaccatura (before the beat)", "-1");

        Assert.True(result.Success, result.Message);
        foreach (var score in new[] { screen.Score, TestSongs.RoundTrip(screen.Score) })
        {
            var held = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].GetNoteOnString(HeldString)!;
            Assert.Equal((true, 4.0), (held.IsTieDestination, held.Fret));
        }
    }

    private static EditResult Run(EditorScreen screen, string kind, string steps)
    {
        var tool = EditorTools.Registry.ForId("grace-notes")!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields).With("kind", kind).With("steps", steps));
    }

    /// <summary>Every beat of the first bar of a track: a grace beat as "type length frets or drums", a plain beat as "-".</summary>
    private static string Graces(Score score, int track) =>
        string.Join(",", score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats.Select(beat =>
            beat.GraceType == GraceType.None ? "-" : $"{beat.GraceType} {beat.Duration} {string.Join("+", beat.Notes.Select(note => note.IsPercussion ? $"d{(int)note.PercussionArticulation}" : $"f{(int)note.Fret}"))}"));

    [Fact]
    public void TheGraceNotesGroup_HasOneLineThatOpensTheDialog_OnGuitarAndOnDrums()
    {
        var group = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(entry => entry.Label == "Grace notes");

        Assert.Equal(["Grace notes…"], group.Children!.Select(line => line.Label));
        Assert.Equal(["Acciaccatura (before the beat)", "Appoggiatura (on the beat)"], GraceKind.All.Select(kind => kind.Name));
        Assert.Equal(["Kind", "Semitones from the note"], EditorTools.Registry.ForId("grace-notes")!.Fields.Select(field => field.Label));
    }

    [Theory]
    [InlineData("Appoggiatura (on the beat)", "-2 -1", "-,OnBeat Sixteenth f4,OnBeat Sixteenth f5,-,-,-")]
    [InlineData("Acciaccatura (before the beat)", "2", "-,BeforeBeat Eighth f8,-,-,-")]
    [InlineData("Acciaccatura (before the beat)", "-1, -2, 1, 2", "-,BeforeBeat ThirtySecond f5,BeforeBeat ThirtySecond f4,BeforeBeat ThirtySecond f7,BeforeBeat ThirtySecond f8,-,-,-")]
    public void TheGraceNotes_ComeBeforeTheNoteInTheChosenOrder_KeptByASave_AndUndoPutsTheFileBack(string kind, string steps, string expected)
    {
        var screen = Open();
        var score = screen.Score;
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 1));
        var before = EditTestHelper.SavedContent(score);

        Assert.True(Run(screen, kind, steps).Success);

        Assert.Equal(expected, Graces(score, GuitarTrack));
        Assert.Equal(Graces(score, GuitarTrack), Graces(TestSongs.RoundTrip(score), GuitarTrack));
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(1, screen.History.RedoSteps);
    }

    [Fact]
    public void ADrumHit_GetsAsManyGraceHitsOnTheSameDrumAsThereAreSteps_AndASaveKeepsThem()
    {
        var screen = Open();
        screen.ActiveTrack = DrumTrack;
        screen.Selection.SelectNote(NoteAt(screen.Score, DrumTrack, 1));

        var result = Run(screen, "Appoggiatura (on the beat)", "0 0");

        Assert.True(result.Success, result.Message);
        string hit = $"d{(int)NoteAt(screen.Score, DrumTrack, 1).PercussionArticulation}";
        Assert.Equal($"-,OnBeat Sixteenth {hit},OnBeat Sixteenth {hit},-,-,-", Graces(screen.Score, DrumTrack));
        Assert.Equal(Graces(screen.Score, DrumTrack), Graces(TestSongs.RoundTrip(screen.Score), DrumTrack));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void AcciaccaturaOnTheFirstBeatOfABar_IsPlacedOnTheBeat_AndTheMessageSaysSo()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        var result = Run(screen, "Acciaccatura (before the beat)", "-1");

        Assert.True(result.Success, result.Message);
        Assert.Contains("on the beat", result.Message);
        Assert.StartsWith("OnBeat Eighth f4", Graces(screen.Score, GuitarTrack));
    }

    [Theory]
    [InlineData("", "Type the semitones")]
    [InlineData("1 2 3 4 5", "at most 4")]
    [InlineData("1 x", "whole number")]
    [InlineData("30", "whole number")]
    public void WrongSteps_AreRefused_WithAPlainSentence_AndNothingChanges(string steps, string sentence)
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 1));

        var result = Run(screen, "Appoggiatura (on the beat)", steps);

        Assert.False(result.Success);
        Assert.Contains(sentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AddGraceNote_OfTheRoll_StillRefusesDrums_AndPutsTheOldGraceBeforeTheBeat()
    {
        var score = Song();

        Assert.False(new GraceNoteCommand(Beats(DrumTrack, 1)).Apply(score).Success);
        Assert.True(new GraceNoteCommand(Beats(GuitarTrack, 2)).Apply(score).Success);
        Assert.Equal("-,-,BeforeBeat Eighth f6,-,-", Graces(score, GuitarTrack));
    }

    [Fact]
    public void TheNamesFollowTheTiming_AndARememberedChoiceKeepsItsTiming()
    {
        Assert.Equal(GraceType.BeforeBeat, GraceKind.Acciaccatura.GraceType);
        Assert.Equal(GraceType.OnBeat, GraceKind.Appoggiatura.GraceType);
        Assert.Equal(GraceKind.Acciaccatura, GraceSettings.Default.Kind);
        var keys = EditorTools.Registry.ForId("grace-notes")!.Fields[0].ChoiceKeys!;
        var savedByTiming = GraceKind.All.Select((kind, place) => (keys[place], kind.GraceType));
        Assert.Equal([("appoggiatura", GraceType.BeforeBeat), ("acciaccatura", GraceType.OnBeat)], savedByTiming);
    }
}

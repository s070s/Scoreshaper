using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The articulation lines of the Technique menu (Accent, Heavy accent, Staccato, Tenuto): the toggle rule, one accent type per note, drum hits too, a save keeps each mark and undo puts the file back.</summary>
[Collection(AlphaTabCollection.Name)]
public class AccentMenuTests
{
    public static TheoryData<string, string> Lines => new()
    {
        { "accent-mark", "Accent" },
        { "heavy-accent-mark", "Heavy accent" },
        { "staccato-mark", "Staccato" },
        { "tenuto-mark", "Tenuto" },
    };

    private static NoteFlag FlagOf(string markName) => NoteFlag.Articulations.First(mark => mark.Name == markName);

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId) => EditorTools.Registry.ForId(toolId)!.Run(screen, ToolValues.Defaults([]));

    private static string Marks(Score score, int track, string markName) =>
        string.Join(",", Enumerable.Range(0, 4).Select(beat => FlagOf(markName).Has(NoteAt(score, track, beat)) ? "x" : "-"));

    [Fact]
    public void TheAccentsGroup_ListsTheFourLinesInOrder_InTheMenu()
    {
        var lines = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(group => group.Label == "Accents").Children!.Select(line => line.Label).ToList();

        Assert.Equal(["Accent", "Heavy accent", "Staccato", "Tenuto"], lines);
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public void EachMark_IsKeptByASave_AndUndoPutsTheFileBack_OnGuitarAndOnDrums(string toolId, string markName)
    {
        foreach (int track in new[] { GuitarTrack, DrumTrack })
        {
            var score = Song();

            string applied = AssertKeptByASaveAndUndoneByUndo(score, new ArticulationCommand(Beats(track, 0, 2), FlagOf(markName)), song => Marks(song, track, markName));

            Assert.Equal("x,-,x,-", applied);
        }

        Assert.NotNull(EditorTools.Registry.ForId(toolId));
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public void AMixedSelection_GetsTheMarkOnAll_ThenAFullyMarkedOneLosesIt_OnDrumsToo(string toolId, string markName)
    {
        var screen = Open();
        screen.ActiveTrack = DrumTrack;
        FlagOf(markName).Set(NoteAt(screen.Score, DrumTrack, 0), true);
        screen.Selection.SelectNotes([NoteAt(screen.Score, DrumTrack, 0), NoteAt(screen.Score, DrumTrack, 1)]);

        Assert.True(Run(screen, toolId).Success);
        Assert.Equal("x,x,-,-", Marks(screen.Score, DrumTrack, markName));
        Assert.Equal("x,x,-,-", Marks(TestSongs.RoundTrip(screen.Score), DrumTrack, markName));
        Assert.True(Run(screen, toolId).Success);
        Assert.Equal("-,-,-,-", Marks(screen.Score, DrumTrack, markName));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void ANoteHasOneAccentType_ButStaccatoStaysWithAnyOfThem()
    {
        var screen = Open();
        var note = NoteAt(screen.Score, GuitarTrack, 0);
        screen.Selection.SelectNote(note);

        Assert.True(Run(screen, "staccato-mark").Success);
        Assert.True(Run(screen, "accent-mark").Success);
        Assert.True(Run(screen, "heavy-accent-mark").Success);
        Assert.Equal(AccentuationType.Heavy, note.Accentuated);
        Assert.True(Run(screen, "tenuto-mark").Success);
        Assert.Equal(AccentuationType.Tenuto, note.Accentuated);
        Assert.True(note.IsStaccato);
        Assert.Equal("Undo Add tenuto", screen.History.UndoText);
    }

    [Fact]
    public void TakingAnAccentOff_LeavesADifferentAccentTypeAlone()
    {
        var score = Song();
        var note = NoteAt(score, GuitarTrack, 0);
        note.Accentuated = AccentuationType.Tenuto;

        Assert.False(new ArticulationCommand(Beats(GuitarTrack, 0), NoteFlag.Accent, isOn: false).Apply(score).Success);
        Assert.Equal(AccentuationType.Tenuto, note.Accentuated);
    }
}

using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A moved chord stays playable: when one of its notes needs another string, the strings are chosen for the whole chord.</summary>
[Collection(AlphaTabCollection.Name)]
public class RollChordMoveTests
{
    private const string OpenC = ":4 (3.5 2.4 0.3 1.2 0.1) r r r |";
    private const int WidestHand = 4;

    private static readonly int[] OpenCPitches = [48, 52, 55, 60, 64];

    private static List<SelectedItem> All(EditorScreen screen) => [.. RollModel.Build(screen.Score, 0, 0).NotesInBar(0).Select(note => note.Item)];

    private static void AssertPlayableChord(EditorScreen screen, int semitones)
    {
        var notes = NoteBeats(screen.Score)[0].Notes;
        Assert.Equal(OpenCPitches.Select(pitch => pitch + semitones), notes.Select(note => (int)note.RealValue).Order());
        var held = notes.Select(note => (int)note.Fret).Where(fret => fret > 0).ToList();
        Assert.True(held.Max() - held.Min() <= WidestHand, string.Join(",", held));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AnOpenChordMovedByAKey_HasAStretchAHandCanPlay(int semitones)
    {
        var screen = Screen(OpenC);
        var context = new RollKeyContext(0, 0, 0, false, 480, default);
        var edit = RollKeyEdits.MoveInPitch(RollModel.Build(screen.Score, 0, 0), All(screen), context, semitones);

        Assert.True(screen.Apply(edit.Command!).Success);

        AssertPlayableChord(screen, semitones);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AnOpenChordDragged_HasAStretchAHandCanPlay(int semitones)
    {
        var rig = new Rig(Screen(OpenC), Quarter, default);
        rig.Gestures.Tool = RollTool.Select;
        rig.Gestures.Selection = All(rig.Screen).ToHashSet();

        var action = rig.Drag(rig.X(0) + 8, rig.Y(60), rig.X(0) + 8, rig.Y(60 + semitones));
        rig.Apply(action);

        AssertPlayableChord(rig.Screen, semitones);
    }

    [Fact]
    public void ANoteAtTheLastFretOfACapoStaff_MovedUp_GoesToAnotherString()
    {
        // With the capo on 2 the frets end at 22.
        var screen = Screen("\\capo 2 :4 22.3 r r r |");
        var note = Assert.Single(NoteBeats(screen.Score)[0].Notes);
        int stringBefore = (int)note.String;
        int pitchBefore = (int)note.RealValue;
        var context = new RollKeyContext(0, 0, 0, false, 480, default);
        var edit = RollKeyEdits.MoveInPitch(RollModel.Build(screen.Score, 0, 0), All(screen), context, 1);

        var applied = screen.Apply(edit.Command!);

        Assert.True(applied.Success, applied.Message);
        var moved = Assert.Single(NoteBeats(screen.Score)[0].Notes);
        Assert.Equal(pitchBefore + 1, (int)moved.RealValue);
        Assert.NotEqual(stringBefore, (int)moved.String);
    }
}

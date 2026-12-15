using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// The tuning label: the name the Tuning window shows is the name of the track's tuning in the song, which alphaTab prints above the tab
/// (its tuning text, for any tuning that is not standard it also lists the strings). A Guitar Pro save keeps it and undo gives the same file.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class TuningLabelTests
{
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];
    private static readonly int[] Dadgad = [38, 45, 50, 55, 57, 62];

    private static string Label(Score score) =>
        $"{score.Tracks[GuitarTrack].Staves[0].StringTuning.Name} [{string.Join(" ", score.Tracks[GuitarTrack].Staves[0].Tuning)}]";

    [Theory]
    [InlineData("Drop D", "Drop D [64 59 55 50 45 38]")]
    [InlineData("DADGAD", "DADGAD [62 57 55 50 45 38]")]
    public void TheWindowsTuningName_IsThePrintedLabel_KeptByASave_AndUndoPutsTheFileBack(string windowName, string expected)
    {
        int[] pitches = windowName == "DADGAD" ? Dadgad : DropD;
        var window = new TuningWindowState(Song(), GuitarTrack);
        for (int index = 0; index < pitches.Length; index++)
        {
            Assert.True(window.SetString(index, NoteNames.ToName(pitches[index])).Success);
        }

        Assert.Equal(windowName, window.TuningName);

        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetTuningCommand(GuitarTrack, pitches, 0, TuningKeep.Sound), Label);

        Assert.Equal(expected, applied);
    }

    [Fact]
    public void ACapoChange_KeepsTheLabel()
    {
        var score = Song();
        Assert.True(new SetTuningCommand(GuitarTrack, DropD, 0, TuningKeep.Sound).Apply(score).Success);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetCapoCommand(GuitarTrack, 2, TuningKeep.Sound), song => song.Tracks[GuitarTrack].Staves[0].StringTuning.Name);

        Assert.Equal("Drop D", applied);
    }

    [Fact]
    public void ANotesOnlyTuning_IsPrintedAsItsNotes()
    {
        int[] odd = [40, 45, 50, 55, 59, 63];

        string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetTuningCommand(GuitarTrack, odd, 0, TuningKeep.Frets), song => song.Tracks[GuitarTrack].Staves[0].StringTuning.Name);

        Assert.Equal(Tunings.NameOf(odd, false), applied);
    }
}

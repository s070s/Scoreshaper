using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB10-C09-C05: the roll, the status line and Set pitch name a note as the key of its bar spells it.</summary>
[Collection(AlphaTabCollection.Name)]
public class KeyNoteNamesTests
{
    // A sharp or B flat above middle C.
    private const int Pitch = 70;

    // The high E string: strings count from the lowest.
    private const int HighestString = 6;

    private static AlphaTab.Model.Score Load(string key) => TestSongs.FromAlphaTex($"\\title \"T\" . \\ks {key} :4 6.1 r r r |");

    [Theory]
    [InlineData("F", "Bb4")]
    [InlineData("C", "A#4")]
    public void SetPitch_NamesTheUndoStepByTheKey(string key, string expected)
    {
        var score = Load(key);
        var command = new SetPitchCommand(new BeatPosition(0, 0, 0, 0, 1), Pitch, HighestString);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"Set note {expected}", command.Description);
    }

    [Theory]
    [InlineData("F", "Bb4")]
    [InlineData("C", "A#4")]
    public void TheRoll_NamesAPitchByTheKeyOfTheBar(string key, string expected)
    {
        var model = RollModel.Build(Load(key), 0, 0);

        Assert.Equal(expected, model.PitchName(Pitch, 0));
    }

    [Fact]
    public void TheOutOfScaleList_SpellsBothNamesByTheKey()
    {
        var score = Load("F");
        var model = RollModel.Build(score, 0, 0);
        var note = model.NotesIn(0, model.Time.SongEnd, 0, 127).First();
        var outside = new OutOfScaleNote(note, RollScale.FromKeySignature(score.MasterBars[0])) { Bar = score.Tracks[0].Staves[0].Bars[0] };

        Assert.StartsWith("Bb4 to ", outside.Label);
    }
}

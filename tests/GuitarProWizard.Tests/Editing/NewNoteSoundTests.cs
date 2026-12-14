using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The notes Harmonize, Chord Builder and Remap Pitches (voice 2) add play as loud and as marked as the note they come from (QA-L09-005).</summary>
public class NewNoteSoundTests
{
    private const string InC = "\\title \"S\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";
    private const string RestAndNote = "\\title \"S\" . :4 r 5.6 7.6 8.6 |";
    private const string TwoOnLowString = "\\title \"S\" . :4 (0.6 0.4) 0.6 0.6 0.6 |";
    private const int SourceVelocity = 33;
    private const int D3 = 50;

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static void MakeSoftPalmMuted(Note note)
    {
        note.Beat.Dynamics = DynamicValue.PP;
        note.Dynamics = DynamicValue.PP;
        note.IsPalmMute = true;
        note.IsLetRing = true;
        note.IsStaccato = true;
        note.Accentuated = AccentuationType.Normal;
        note.IsGhost = true;
        NotePerformances.Set(note, new NotePerformance(Velocity: SourceVelocity));
    }

    private static void AssertSameSound(Note actual)
    {
        Assert.True(actual.IsPalmMute);
        Assert.True(actual.IsLetRing);
        Assert.True(actual.IsStaccato);
        Assert.Equal(AccentuationType.Normal, actual.Accentuated);
        Assert.True(actual.IsGhost);
        Assert.Equal(SourceVelocity, NotePerformances.Get(actual)?.Velocity);
        Assert.Equal(DynamicValue.PP, actual.Dynamics);
    }

    [Fact]
    public void Harmonize_GivesTheNewNoteTheLoudnessAndTechniquesOfTheNoteItComesFrom()
    {
        var screen = Open(InC);
        var source = BeatOf(screen.Score, 0, 0).Notes[0];
        MakeSoftPalmMuted(source);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForAction(EditorAction.Harmonize)!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.True(result.Success, result.Message);
        AssertSameSound(BeatOf(screen.Score, 0, 0).Notes.Single(note => note != source));
        Assert.All(BeatOf(screen.Score, 0, 1).Notes, note => Assert.False(note.IsPalmMute));
    }

    [Fact]
    public void ChordBuilder_GivesEveryChordNoteTheSoundOfTheBeatsFirstNote_AndARestsChordTheBeatsDynamics()
    {
        var screen = Open(RestAndNote);
        MakeSoftPalmMuted(BeatOf(screen.Score, 0, 1).Notes[0]);
        BeatOf(screen.Score, 0, 0).Dynamics = DynamicValue.PPP;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var spec = new ChordSpec(0, ChordQualities.Find("Major")!) { Voicing = ChordVoicing.GuitarShape };

        var result = screen.Apply(new ChordBuilderCommand(screen.Selection.Items, spec));

        Assert.True(result.Success, result.Message);
        Assert.All(BeatOf(screen.Score, 0, 1).Notes, AssertSameSound);
        Assert.All(BeatOf(screen.Score, 0, 0).Notes, note => Assert.Equal(DynamicValue.PPP, note.Dynamics));
        Assert.All(BeatOf(screen.Score, 0, 0).Notes, note => Assert.False(note.IsPalmMute));
    }

    [Fact]
    public void RemapPitches_ANoteMovedToVoice2KeepsItsLoudnessAndTechniques()
    {
        // D3 becomes E2, whose only string is taken, so it goes to voice 2.
        var score = TestSongs.FromAlphaTex(TwoOnLowString);
        MakeSoftPalmMuted(BeatOf(score, 0, 0).Notes.Single(note => (int)note.RealValue == D3));
        Assert.True(PitchRemap.TryParse("D3>E2", out var table, out string error), error);
        var command = new RemapPitchesCommand([new SelectedItem(NoteCommandTests.Beat(0, 0), null)], table);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        AssertSameSound(score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes.Single());
    }

    [Fact]
    public void ResizedBeat_NewNotesWithNoSourceNoteTakeTheDynamicsOfTheBeat()
    {
        // Reverse puts the two-note chord on the last beat, which had one soft note: the added note is soft too.
        var screen = Open("\\title \"S\" . :4 (3.6 5.5) 5.6 7.6 0.6 |");
        var last = BeatOf(screen.Score, 0, 3);
        last.Dynamics = DynamicValue.PP;
        last.Notes[0].Dynamics = DynamicValue.PP;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ReversePitchesCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, last.Notes.Count);
        Assert.All(last.Notes, note => Assert.Equal(DynamicValue.PP, note.Dynamics));
    }
}

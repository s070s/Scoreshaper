using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// An edit of a triplet in the roll keeps the texts, chord names, lyrics and sound changes of its places, and the untouched notes keep their start
/// and loudness (R4-E14-002). The place is 320 ticks in a triplet over a quarter and 640 in one over a half.
/// </summary>
public class RollTripletMarkTests
{
    private const int LowPitch = 48; // "3.5"
    private const int MiddlePitch = 50; // "5.5"
    private const int HighPitch = 52; // "7.5"

    private static EditorScreen Triplet(int place, string middle = "5.5")
    {
        string value = place == 320 ? "8" : "4";
        string rests = place == 320 ? ":4 r r r" : ":4 r r";
        var screen = Screen($":{value} 3.5 {{tu 3}} {middle} {{tu 3}} 7.5 {{tu 3}} {rests} | r |");
        var bar = screen.Score.Tracks[0].Staves[0].Bars[0];
        var beats = bar.Voices[0].Beats;
        for (int index = 0; index < 3; index++)
        {
            bar.Staff.AddChord($"c{index}", new Chord { Name = $"C{index}", ShowDiagram = false });
            beats[index].Text = $"t{index}";
            beats[index].ChordId = $"c{index}";
            beats[index].Lyrics = new List<string> { $"l{index}" };
            beats[index].Automations.Clear();
            beats[index].Automations.Add(new Automation { Type = AutomationType.Instrument, Value = index + 1 });
        }

        foreach (var beat in beats)
        {
            beat.Dynamics = DynamicValue.P;
            foreach (var note in beat.Notes)
            {
                note.Dynamics = DynamicValue.P;
            }
        }

        return screen;
    }

    /// <summary>Every beat of the first bar that has a mark, as "tick:text,chord,lyric,sound".</summary>
    private static string Marks(Score score)
    {
        var parts = new List<string>();
        double cursor = 0;
        foreach (var beat in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats)
        {
            string lyrics = string.Join("+", beat.Lyrics ?? new List<string>());
            string sounds = string.Join("+", beat.Automations.Select(automation => (int)automation.Value));
            if (!string.IsNullOrEmpty(beat.Text) || !string.IsNullOrEmpty(beat.ChordId) || lyrics.Length > 0 || sounds.Length > 0)
            {
                parts.Add($"{Math.Round(cursor)}:{beat.Text},{beat.ChordId},{lyrics},{sounds}");
            }

            cursor += beat.DisplayDuration;
        }

        return string.Join(" ", parts);
    }

    private static string AllMarks(long second, long third) => $"0:t0,c0,l0,1 {second}:t1,c1,l1,2 {third}:t2,c2,l2,3";

    /// <summary>Every note beat is still soft, and every note sounds at the velocity the first one had.</summary>
    private static void AssertStillSoft(EditorScreen screen, int velocity)
    {
        Assert.All(NoteBeats(screen.Score), beat => Assert.Equal(DynamicValue.P, beat.Dynamics));
        Assert.All(ModelOf(screen).NotesInBar(0), note => Assert.Equal(velocity, note.Velocity));
    }

    private static int VelocityOfFirst(EditorScreen screen) => ModelOf(screen).NotesInBar(0)[0].Velocity;

    private static List<long> Starts(EditorScreen screen, params int[] pitches) =>
        [.. pitches.Select(pitch => ModelOf(screen).NotesInBar(0).First(note => note.Pitch == pitch).Start)];

    [Theory]
    [InlineData(320, 480, -160, 300, 660)]
    [InlineData(640, 960, -320, 660, 1260)]
    public void DraggingANoteOffTheTriplet_KeepsEveryMarkAndTheLoudness(int place, int straight, int moveBy, long second, long third)
    {
        var screen = Triplet(place);
        int velocity = VelocityOfFirst(screen);
        var rig = new Rig(screen, place, GridTuplet.Triplet);
        rig.UseGrid(straight, default);

        var edit = Assert.IsType<RollEdit>(rig.DragNote(2 * place, HighPitch, moveBy));
        ApplyAndCheckUndo(screen, edit.Command);

        Assert.Equal(AllMarks(second, third), Marks(screen.Score));
        Assert.Equal([0, place, (2 * place) + moveBy], Starts(screen, LowPitch, MiddlePitch, HighPitch));
        AssertStillSoft(screen, velocity);
    }

    [Theory]
    [InlineData(320, 480, 300, 660)]
    [InlineData(640, 960, 660, 1260)]
    public void DrawingAStraightNoteIntoTheTriplet_KeepsEveryMarkAndTheLoudness(int place, int straight, long second, long third)
    {
        var screen = Triplet(place);
        int velocity = VelocityOfFirst(screen);

        ApplyAndCheckUndo(screen, Command([NewNote(straight, straight, 55)], straight, default));

        Assert.Equal(AllMarks(second, third), Marks(screen.Score));
        Assert.Equal([0, place, 2 * place], Starts(screen, LowPitch, MiddlePitch, HighPitch));
        AssertStillSoft(screen, velocity);
    }

    [Theory]
    [InlineData(320, "0+320:Eighth:48[3:2] 320+320:Eighth:r[3:2] 640+320:Eighth:r[3:2] 960+960:Quarter:r 1920+1920:Half:r")]
    [InlineData(640, "0+640:Quarter:48[3:2] 640+640:Quarter:r[3:2] 1280+640:Quarter:r[3:2] 1920+1920:Half:r")]
    public void DeletingTheSecondAndThirdNote_KeepsEveryMarkAtItsPlace(int place, string bar)
    {
        var screen = Triplet(place);
        var gone = new[] { ItemOf(screen, MiddlePitch), ItemOf(screen, HighPitch) };

        ApplyAndCheckUndo(screen, RollKeyEdits.Delete(ModelOf(screen), gone, Keys).Command);

        Assert.Equal(bar, Describe(screen.Score));
        Assert.Equal(AllMarks(place, 2 * place), Marks(screen.Score));
    }

    [Theory]
    [InlineData(320, "0+320:Eighth:48[3:2] 320+320:Eighth:48[3:2] 640+320:Eighth:52[3:2] 960+960:Quarter:r 1920+1920:Half:r")]
    [InlineData(640, "0+640:Quarter:48[3:2] 640+640:Quarter:48[3:2] 1280+640:Quarter:52[3:2] 1920+1920:Half:r")]
    public void LengtheningTheFirstNoteOverARest_TiesItAcrossTheMarkedPlace(int place, string bar)
    {
        var screen = Triplet(place, middle: "r");
        int velocity = VelocityOfFirst(screen);
        var longer = new RollNoteChange(0, 2 * place, 2 * place, LowPitch, ItemOf(screen, LowPitch), WrittenStart: 0);

        ApplyAndCheckUndo(screen, new RollChangeCommand(0, 0, 0, [longer.From!], [longer], "Resize note", place, GridTuplet.Triplet));

        Assert.Equal(bar, Describe(screen.Score));
        Assert.True(NoteBeats(screen.Score)[1].Notes[0].IsTieDestination);
        Assert.Equal(AllMarks(place, 2 * place), Marks(screen.Score));
        AssertStillSoft(screen, velocity);
    }
}

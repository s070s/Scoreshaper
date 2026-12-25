using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.LowerStaffSongs;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The roll of a song as the window holds it, for the two-staff tests: the keeper that follows the cursor, a viewport with 0.1 pixel per tick (a quarter is
/// 96 px) and the gesture machine. A press changes to the staff of the hand first, as the window does.
/// </summary>
internal sealed class PianoRollTwoStaffRig : IDisposable
{
    public const int Quarter = 960;

    // Two guitar staves with strings: a track with two staves that is no keyboard.
    public const string TwoStaffGuitar =
        "\\title \"G\" . \\track \"G\" \\instrument 25 \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 5.1 r r r | \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 3.2 r r r |";

    public PianoRollTwoStaffRig(EditorScreen screen, RollTool tool = RollTool.Pencil)
    {
        Screen = screen;
        Sync = new RollSync(screen) { FollowsActiveVoice = true, FollowsCursorStaff = true };
        screen.RollSync = Sync;
        View = new RollViewport { Width = 900, Height = 700 };
        View.SetSong(Sync.Model!.Time);
        View.BeatWidth = 96;
        View.RowHeight = 14;
        View.TopPitch = 76;
        Gestures = new RollGestures(Sync.Model!, View) { Tool = tool, GridStepTicks = Quarter, PencilTicks = Quarter };
    }

    public EditorScreen Screen { get; }

    public RollSync Sync { get; }

    public RollViewport View { get; }

    public RollGestures Gestures { get; }

    public static EditorScreen OpenSong(string alphaTex) => Open(TestSongs.FromAlphaTex(alphaTex));

    public double X(long tick) => View.XOf(tick) + 1;

    public double Y(int pitch) => View.YOf(pitch) + (View.RowHeight / 2);

    /// <summary>The pitches of the roll's notes (not the faint ones), in time order.</summary>
    public IReadOnlyList<int> RollPitches() => [.. RollKeyEdits.EditedNotes(Sync.Model!).OrderBy(note => note.Start).Select(note => note.Pitch)];

    /// <summary>The pitches of the faint notes of one staff of a track, in time order.</summary>
    public IReadOnlyList<int> FaintPitches(int staff, int track = 0) =>
    [
        .. Sync.OtherTracks.NotesIn(0, Sync.Model!.Time.SongEnd, 0, RollViewport.MaxPitch)
            .Where(note => note.Position.Track == track && note.Position.Staff == staff)
            .OrderBy(note => note.Start)
            .Select(note => note.Pitch),
    ];

    public void Press(long tick, int pitch, int clickCount = 1, RollModifiers modifiers = RollModifiers.None)
    {
        ReadyGestures();
        double x = X(tick);
        double y = Y(pitch);
        if (Gestures.NewNotePitchAt(x, y, RollButton.Left, modifiers, clickCount) is { } drawn && Sync.ChangeToStaffOfHand(drawn, View.TickAt(x)))
        {
            ReadyGestures();
        }

        Gestures.Press(x, y, RollButton.Left, modifiers, clickCount);
    }

    /// <summary>A click or a drag; the finished edit is applied to the song.</summary>
    public RollAction? Draw(long tick, int pitch, long? toTick = null, int? toPitch = null, int clickCount = 1)
    {
        Press(tick, pitch, clickCount);
        double x = X(toTick ?? tick);
        double y = Y(toPitch ?? pitch);
        Gestures.Move(x, y, RollModifiers.None);
        Gestures.Release(x, y);
        var finished = Gestures.Finished;
        if (finished is RollEdit edit)
        {
            Apply(edit);
        }

        return finished;
    }

    public void Apply(RollEdit edit)
    {
        var result = Screen.Apply(edit.Command);
        Assert.True(result.Success, result.Message);
    }

    public void ReadyGestures()
    {
        Gestures.Model = Sync.Model!;
        Gestures.TrackIndex = Sync.Model!.TrackIndex;
        Gestures.StaffIndex = Sync.StaffIndex;
        Gestures.VoiceIndex = Sync.VoiceIndex;
    }

    /// <summary>One Undo gives the song back exactly.</summary>
    public void AssertUndoGivesBack(Dictionary<string, string> before)
    {
        Assert.True(Screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(Screen.Score));
    }

    public void Dispose()
    {
        Screen.RollSync = null;
        Sync.Dispose();
        Screen.Dispose();
    }
}

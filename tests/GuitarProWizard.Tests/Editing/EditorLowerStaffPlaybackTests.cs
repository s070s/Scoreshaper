using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.LowerStaffSongs;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C09-006, part C: playback, the highlight and the Song check follow the staff of the cursor.</summary>
public class EditorLowerStaffPlaybackTests
{
    private const double TheSameMillisecond = 2;

    // Quarter notes above, half notes below: the same beat number is another time on each staff. At 120 bpm a quarter is 500 ms.
    private const string Hands =
        "\\title \"H\" \\tempo 120 . \\track \"P\" \\instrument 0 \\staff{score} :4 c5 c5 c5 c5 | c5 c5 c5 c5 | \\staff{score} \\clef F4 :2 c3 e3 | g3 b3 |";

    [Fact]
    public void Play_StartsAtTheBeatOfTheLowerStaff_AndPauseLeavesTheCursorThere()
    {
        using var screen = Open(TestSongs.FromAlphaTex(Hands));
        using var transport = new EditorTransport(screen);
        GoLower(screen, 0, 1);

        var (start, problem) = transport.Begin();
        transport.Tick(2100);
        var highlight = transport.Highlight!;
        transport.Pause();

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 1000), 0, TheSameMillisecond);
        Assert.Equal(new BeatPosition(0, Lower, 1, 0, 0), screen.Cursor.Position);
        Assert.Equal(new BeatPosition(0, Lower, 1, 0, 0), highlight.LineBeat);
        Assert.Equal([new BeatPosition(0, Lower, 1, 0, 0)], highlight.Beats);
    }

    [Fact]
    public void TheSoundOfAnEnteredNote_IsThatOfTheLowerStaff()
    {
        using var screen = OpenPiano();
        using var transport = new EditorTransport(screen);
        transport.HearsEntries = true;
        GoLower(screen, 1, 3);

        var sound = transport.EntrySound(EditorAction.Letter, null);

        Assert.Equal(EditorPlayback.PreviewMidi(BeatAt(screen, Lower, 1, 3)), sound);
    }

    [Theory]
    [InlineData(Lower, "c5 c5 c5 c5", "c3 c3 c3")]
    [InlineData(Upper, "c5 c5 c5", "c3 c3 c3 c3")]
    public void ASongCheckRow_PutsTheCursorOnTheStaffWithTheProblem(int staff, string upper, string lower)
    {
        using var screen = Open(TestSongs.FromAlphaTex($"\\title \"C\" . \\track \"P\" \\instrument 0 \\staff{{score}} :4 c5 c5 c5 c5 | {upper} | \\staff{{score}} :4 c3 c3 c3 c3 | {lower} |"));
        screen.Cursor.MoveTo(BeatAt(screen, 1 - staff, 0, 0), StaffKind.Standard, null, null);
        var check = new SongCheckWindowState(screen, onlyBarLengths: true);

        check.GoTo(Assert.Single(check.Rows));

        Assert.Equal(staff, screen.Cursor.Position!.Staff);
    }
}

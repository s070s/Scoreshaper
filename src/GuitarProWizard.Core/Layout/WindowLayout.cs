using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Layout;

/// <summary>How much room the window has for its columns: Wide (a big screen), Narrow (a 1366 or 1280 px laptop) or Compact (down to the smallest window).</summary>
public enum LayoutMode { Wide, Narrow, Compact }

/// <summary>What the split view of the Editor shows and how high its two views are (window units).</summary>
public sealed record SplitRoom(bool ShowsOverview, bool ShowsTrackStrip, double ScoreHeight, double RollHeight);

/// <summary>
/// What shows while the Fretboard pane is open, and how high the pane may be: less than it wants means that the part below its row of boxes scrolls.
/// </summary>
public sealed record PaneRoom(bool ShowsKeyboard, bool ShowsOverview, bool ShowsTrackStrip, double PaneHeight);

/// <summary>
/// The one place for the window sizes where the layout changes (width and height to layout mode), and for the panel widths each mode uses.
/// The windows ask this class and never hold a size of their own.
/// </summary>
public static class WindowLayout
{
    /// <summary>The smallest height of the music: of the score in the split view.</summary>
    public const double SmallestMusicHeight = 80;

    // The split view keeps this many rows of notes in the roll, at the row height the roll starts with.
    private const int FewestRollRows = 4;
    private const double RollRowHeight = 14;

    /// <summary>The smallest height of the roll: what stands around its ruler and notes (<paramref name="barsHeight"/>), the ruler and a few rows.</summary>
    public static double SmallestRollHeight(double barsHeight) => barsHeight + RollViewport.RulerHeight + (FewestRollRows * RollRowHeight);

    /// <summary>
    /// The heights of the split view. The roll gets its share, but never less than it needs, and the score at least
    /// <see cref="SmallestMusicHeight"/>. When both do not fit, the overview strip gives way first, then the track strip, and only then the
    /// score. <paramref name="height"/> is the room of score and roll while both strips show.
    /// </summary>
    public static SplitRoom Split(double height, double rollShare, double smallestRoll, double overviewHeight, double trackStripHeight)
    {
        double needed = SmallestMusicHeight + smallestRoll;
        bool showsOverview = height >= needed;
        double room = showsOverview ? height : height + overviewHeight;
        bool showsTrackStrip = room >= needed;
        room += showsTrackStrip ? 0 : trackStripHeight;
        double roll = Math.Min(Math.Max(room * rollShare, smallestRoll), room - SmallestMusicHeight);
        roll = Math.Max(roll, Math.Min(smallestRoll, room));
        return new SplitRoom(showsOverview, showsTrackStrip, room - roll, roll);
    }

    /// <summary>The height of one string's row on the fretboard: its round marks are 20 wide and would run into each other in a lower row.</summary>
    public const double FretboardStringRowHeight = 22;

    /// <summary>The height of the fret numbers under the strings.</summary>
    public const double FretboardNumberRowHeight = 18;

    /// <summary>
    /// The heights around the Fretboard pane, so that the music keeps <see cref="SmallestMusicHeight"/>. When the parts do not fit, the piano
    /// keyboard gives way first (not on a track without strings), then the overview strip, then the track strip, and only then does the pane
    /// scroll, down to one string's row. <paramref name="height"/> is the room of overview, music and pane while the track strip shows. Every
    /// height is the wanted one, never that of a part as it is now, or the layout would flip to and fro.
    /// </summary>
    public static PaneRoom FretboardRoom(double height, double paneHeight, double keyboardHeight, double overviewHeight, double trackStripHeight, int stringCount)
    {
        bool showsKeyboard = stringCount == 0 || height - overviewHeight - paneHeight >= SmallestMusicHeight;
        double pane = showsKeyboard ? paneHeight : paneHeight - keyboardHeight;
        bool showsOverview = height - overviewHeight - pane >= SmallestMusicHeight;
        double room = showsOverview ? height - overviewHeight : height;
        bool showsTrackStrip = room - pane >= SmallestMusicHeight;
        room += showsTrackStrip ? 0 : trackStripHeight;

        // What stays of the pane when all rows but one are scrolled away.
        double scrolledAway = stringCount == 0 ? keyboardHeight : ((stringCount - 1) * FretboardStringRowHeight) + FretboardNumberRowHeight + keyboardHeight;
        double smallestPane = Math.Min(pane, paneHeight - scrolledAway);
        return new PaneRoom(showsKeyboard, showsOverview, showsTrackStrip, Math.Clamp(room - SmallestMusicHeight, smallestPane, pane));
    }

    /// <summary>The smallest window the app can be dragged to.</summary>
    public const double MinimumWidth = 900;
    public const double MinimumHeight = 600;

    /// <summary>Narrower than this the Start page stacks the results under the steps, and the editor shows only the music.</summary>
    public const double CompactBelowWidth = 1100;

    /// <summary>Narrower than this (1366 and 1280 px screens) the panels are narrower and the files panel is behind a button.</summary>
    public const double NarrowBelowWidth = 1400;

    /// <summary>Lower than this the step cards on the Start page drop their one-line descriptions.</summary>
    public const double ShortBelowHeight = 800;

    /// <summary>
    /// Lower than this the Editor is low: it leaves out the overview strip, and the window its header, so that music and piano roll keep
    /// room (a small laptop at 125%).
    /// </summary>
    public const double LowBelowHeight = 640;

    /// <summary>True for a low window. A height of 0 (not laid out yet) is not low.</summary>
    public static bool IsLow(double windowHeight) => windowHeight > 0 && windowHeight < LowBelowHeight;

    /// <summary>A notice (InfoBar) narrower than this puts its button under its text.</summary>
    public const double NoticeStacksBelowWidth = 640;

    /// <summary>The check bar of a song made from audio has three buttons, so it puts them under its text sooner.</summary>
    public const double CheckBarStacksBelowWidth = 1100;

    public const double WideStartColumnWidth = 440;
    public const double NarrowStartColumnWidth = 400;
    public const double StartGapWidth = 16;

    /// <summary>The results column next to the steps never gets narrower than this.</summary>
    public const double ResultsMinimumWidth = 480;

    public const double WideSidePanelWidth = 268;
    public const double NarrowSidePanelWidth = 236;

    public const double WideStagesWidth = 260;
    public const double NarrowStagesWidth = 220;
    public const double CompactStagesWidth = 190;

    /// <summary>A results card narrower than this puts the practice controls of the Now playing bar on a second line and drops the drag hint above the table.</summary>
    public const double NowPlayingTwoLinesBelowWidth = 800;

    /// <summary>The height the second line (Loop, Speed, Count-in) adds to the Now playing bar.</summary>
    public const double PracticeLineHeight = 40;

    public const double NowPlayingTitleWidth = 200;
    public const double NarrowNowPlayingTitleWidth = 160;

    /// <summary>True for a results card too narrow for the one-line Now playing bar. A width of 0 (not laid out yet) is not narrow.</summary>
    public static bool NowPlayingNeedsTwoLines(double cardWidth) => cardWidth > 0 && cardWidth < NowPlayingTwoLinesBelowWidth;

    /// <summary>The width of the title column of the Now playing bar: shorter when the bar has two lines, so the notes strip keeps its room.</summary>
    public static double NowPlayingTitleColumnWidth(bool hasTwoLines) => hasTwoLines ? NarrowNowPlayingTitleWidth : NowPlayingTitleWidth;

    public static LayoutMode ModeForWidth(double windowWidth)
    {
        if (windowWidth < CompactBelowWidth)
        {
            return LayoutMode.Compact;
        }

        return windowWidth < NarrowBelowWidth ? LayoutMode.Narrow : LayoutMode.Wide;
    }

    /// <summary>The one-line layout (compact width) leaves the descriptions out too, whatever the height.</summary>
    public static bool HidesStepDescriptions(LayoutMode mode, double windowHeight) =>
        mode == LayoutMode.Compact || windowHeight < ShortBelowHeight;

    public static double StartColumnWidth(LayoutMode mode) =>
        mode == LayoutMode.Wide ? WideStartColumnWidth : NarrowStartColumnWidth;

    /// <summary>The editor's files panel is behind a folder button from the narrow width on.</summary>
    public static bool FilesBehindButton(LayoutMode mode) => mode != LayoutMode.Wide;

    /// <summary>The editor's side panel is behind the Details button from the narrow width on (1366 px): it floats over the music, so the music has the room.</summary>
    public static bool SidePanelBehindButton(LayoutMode mode) => mode != LayoutMode.Wide;

    public static double SidePanelWidth(LayoutMode mode) =>
        mode == LayoutMode.Wide ? WideSidePanelWidth : NarrowSidePanelWidth;

    public static double StagesWidth(LayoutMode mode) => mode switch
    {
        LayoutMode.Wide => WideStagesWidth,
        LayoutMode.Narrow => NarrowStagesWidth,
        _ => CompactStagesWidth,
    };
}

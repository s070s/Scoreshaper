namespace GuitarProWizard.Core.Layout;

/// <summary>How much room the window has for its columns: Wide (a big screen), Narrow (a 1366 or 1280 px laptop) or Compact (down to the smallest window).</summary>
public enum LayoutMode { Wide, Narrow, Compact }

/// <summary>
/// The one place for the window sizes where the layout changes (width and height to layout mode), and for the panel widths each mode uses.
/// The windows ask this class and never hold a size of their own.
/// </summary>
public static class WindowLayout
{
    /// <summary>The smallest window the app can be dragged to.</summary>
    public const double MinimumWidth = 900;
    public const double MinimumHeight = 600;

    /// <summary>Narrower than this the Start page stacks the results under the steps, and the editor shows only the music.</summary>
    public const double CompactBelowWidth = 1100;

    /// <summary>Narrower than this (1366 and 1280 px screens) the panels are narrower and the files panel is behind a button.</summary>
    public const double NarrowBelowWidth = 1400;

    /// <summary>Lower than this the step cards on the Start page drop their one-line descriptions.</summary>
    public const double ShortBelowHeight = 800;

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

using AlphaTab.Model;
using AlphaTab.Rendering.Utils;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The three Stem menu lines (Technique menu, Marks) and the stem direction as a mark the shared stage 3 rules know (hover tip, copy, Guitar Pro save check).
/// Up and Down are kept exactly by a Guitar Pro save (probe RHY-015). A stem turned over in Guitar Pro is kept too but has no menu line of its own, and
/// hidden stems are lost, so they are not built. Auto takes the choice off.
/// </summary>
public static class StemTool
{
    /// <summary>The Tools menu group (the Techniques group and the Tools menu are full at 20 lines); the Technique menu lists the lines under Marks.</summary>
    public const string Group = "Note length";

    private const string UpText = "up";
    private const string DownText = "down";
    private const string TurnedText = "turned over";

    public static Stage3Mark Stem { get; } = new(
        "stem",
        beat => beat.PreferredBeamDirection switch
        {
            BeamDirection.Up => UpText,
            BeamDirection.Down => DownText,
            _ => beat.InvertBeamDirection ? TurnedText : null,
        },
        (beat, value) =>
        {
            beat.InvertBeamDirection = value == TurnedText;
            if (value != TurnedText)
            {
                beat.PreferredBeamDirection = value == UpText ? BeamDirection.Up : BeamDirection.Down;
            }
        },
        beat =>
        {
            beat.PreferredBeamDirection = null;
            beat.InvertBeamDirection = false;
        });

    /// <summary>Stem up or down on the selected notes' beats; the same line again (every beat has it) goes back to automatic.</summary>
    public static Func<EditorScreen, ToolValues, EditResult> RunUp { get; } = (screen, _) => Stage3MarkTool.Run(screen, Stem, UpText);

    public static Func<EditorScreen, ToolValues, EditResult> RunDown { get; } = (screen, _) => Stage3MarkTool.Run(screen, Stem, DownText);

    /// <summary>Automatic: the stem direction of the selected beats is taken off, so the page chooses it again.</summary>
    public static EditResult RunAuto(EditorScreen screen, ToolValues values) => screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Stem, null));
}

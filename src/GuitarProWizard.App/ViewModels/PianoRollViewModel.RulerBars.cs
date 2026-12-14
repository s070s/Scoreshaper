using System.Windows.Threading;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The song structure from the ruler's right-click menu (FR-S17 to FR-S19: a time signature, a key signature, bars put in or taken out from the bar under the mouse),
/// the menu line that opens the roll's help (FR-P11: the Shortcuts window, typed with "Piano roll") and the menu line that opens a song in the roll (FR-T15). The rules are in Core (<see cref="RollBarTools"/>,
/// <see cref="RollHelp"/>); the Editor applies each bar command like any other edit (one undo step), so this part only builds the menu lines.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string HelpLabel = "Piano roll help";
    private const string OpenInRollLabel = "Open in piano roll";
    private const string SameAsBeforeLabel = "Same as the bar before";
    private const string OtherSignatureLabel = "Other time signature...";
    private const string MajorLabel = "Major";
    private const string MinorLabel = "Minor";

    /// <summary>The time signatures the ruler's menu lists: the Editor's ready choices, then two more that songs often use.</summary>
    private static readonly IReadOnlyList<(int Beats, int Unit)> RulerSignatures = [.. TimeSignatureCommand.Presets, (5, 4), (7, 8)];

    /// <summary>Opens the Shortcuts window with "Piano roll" typed, so it lists the roll's keys and mouse gestures.</summary>
    EditResult IRollViewHost.ShowHelp() => OpenPopup(Model is null || !isShown ? NoRollShown : "", () => Dialogs.ShowShortcuts(EditorKeys.RollGroup));

    /// <summary>Opens the Editor's song dialog a moment later: the song that opens replaces the one this tool runs in.</summary>
    EditResult IRollViewHost.OpenSongInRoll()
    {
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, host.OpenSongInRoll);
        return EditResult.Done([]);
    }

    /// <summary>The roll's own menu lines for the help list and for opening a song in the roll.</summary>
    private void AddHelpLines(List<RollMenuLine> lines)
    {
        lines.Add(new RollMenuLine(HelpLabel, Run: () => RunKeyTool(((IRollViewHost)this).ShowHelp)));
        lines.Add(new RollMenuLine(OpenInRollLabel, Run: () => RunKeyTool(((IRollViewHost)this).OpenSongInRoll)));
    }

    /// <summary>The lines the ruler's menu adds for the bar under the mouse: its time signature, its key, and bars put in or taken out.</summary>
    private IEnumerable<RollMenuLine> RulerBarLines(int bar)
    {
        int number = bar + 1;
        yield return new RollMenuLine($"Bar time signature (bar {number})", Children: TimeSignatureLines(bar));
        yield return new RollMenuLine($"Bar key signature (bar {number})", Children:
        [
            new RollMenuLine(MajorLabel, Children: KeyLines(bar, KeyQuality.Major)),
            new RollMenuLine(MinorLabel, Children: KeyLines(bar, KeyQuality.Minor)),
            .. SameAsBeforeLines(bar, KeySignatureCommand.Remove(bar)),
        ]);
        yield return new RollMenuLine($"Insert bars before bar {number}", Run: () => ApplyBarChange(new InsertBarsCommand(bar, 1)));
        yield return new RollMenuLine($"Insert bars after bar {number}", Run: () => ApplyBarChange(new InsertBarsCommand(bar + 1, 1)));
        yield return new RollMenuLine($"Delete bars (bar {number})", Run: () => ApplyBarChange(new DeleteBarsCommand(bar, bar)));
    }

    private List<RollMenuLine> TimeSignatureLines(int bar)
    {
        var lines = RulerSignatures
            .Select(signature => new RollMenuLine($"{signature.Beats}/{signature.Unit}", Run: () => ApplyStructureChange(new TimeSignatureCommand(bar, signature.Beats, signature.Unit))))
            .ToList();
        lines.AddRange(SameAsBeforeLines(bar, TimeSignatureCommand.Remove(bar)));
        lines.Add(new RollMenuLine(OtherSignatureLabel, Run: () => host.RunToolAtBar(EditorAction.TimeSignatureFromBar, bar)));
        return lines;
    }

    private List<RollMenuLine> KeyLines(int bar, KeyQuality quality) => KeyPick.Roots
        .Select(root => new KeyPick(root, quality))
        .Select(pick => new RollMenuLine(pick.Text, Run: () => ApplyStructureChange(new KeySignatureCommand(bar, pick.Key, pick.IsMinor))))
        .ToList();

    /// <summary>The first bar always has a signature of its own, so "same as the bar before" is offered from the second bar on.</summary>
    private IEnumerable<RollMenuLine> SameAsBeforeLines(int bar, IEditCommand remove)
    {
        if (bar > 0)
        {
            yield return new RollMenuLine(SameAsBeforeLabel, Run: () => ApplyStructureChange(remove));
        }
    }

    /// <summary>A signature change: one undo step, a refusal shows on the Editor's message line.</summary>
    private void ApplyStructureChange(IEditCommand command) => host.ApplyRollCurve(command);

    /// <summary>Bars put in or taken out wait while notes of a song made from audio are still to check; the sentence says so.</summary>
    private void ApplyBarChange(IEditCommand command)
    {
        string refusal = screen is null ? "" : RollBarTools.BarChangeRefusal(screen);
        if (refusal.Length > 0)
        {
            host.ShowMessage(refusal);
            return;
        }

        host.ApplyRollCurve(command);
    }
}

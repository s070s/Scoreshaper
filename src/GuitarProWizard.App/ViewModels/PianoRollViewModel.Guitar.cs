using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The roll on a guitar or bass track and the roll's view commands as tools. The strings go to the painter (open strings, shaded rows, capo: FR-Q05 to Q07);
/// the note menu gets a "Guitar" submenu of the guitar tools (<see cref="RollGuitarTools"/>) on stringed tracks only; the roll answers the view tools
/// (<see cref="RollViewTools"/>) as <see cref="IRollViewHost"/>; and the sentence a roll edit leaves (techniques dropped) shows on the status line.
/// </summary>
public sealed partial class PianoRollViewModel : IRollViewHost
{
    private const string NoTimeSelection = "Drag on the ruler to choose a stretch of time first.";
    private const string NoLoop = "There is no loop to clear.";
    private const string NotADrumTrack = "The track in the roll is not a drum track.";
    private const string NoRollShown = RollViewTools.ShowRollFirst;
    private const string AppliesInRoll = " It applies when the piano roll is shown (F3).";
    private const string GuitarMenuTitle = "Guitar";
    private const string DialogMark = "…";

    /// <summary>The guitar tools in the order the "Guitar" submenu lists them.</summary>
    private static readonly EditorAction[] GuitarMenuTools =
    [
        EditorAction.ChangeStringUp, EditorAction.ChangeStringDown, EditorAction.MoveToString, EditorAction.SetFret,
        EditorAction.HammerPullOff, EditorAction.PalmMute, EditorAction.LetRing, EditorAction.DeadNote,
        EditorAction.RollSlide, EditorAction.TieToNext, EditorAction.Untie,
    ];

    /// <summary>The sentence the last roll edit left (techniques dropped); the status line keeps it until the next edit.</summary>
    private string editNotice = "";

    /// <summary>The strings of the track in the roll, or null when it has none. The Editor keeps no fret count per track (FR-Q35), so the song's own highest fret rules.</summary>
    private RollStringView? StringsOfTrack(int track) =>
        screen is null || track < 0 || track >= screen.Score.Tracks.Count ? null : RollStrings.ViewOf(screen.Score.Tracks[track].Staves[StaffIndex]);

    /// <summary>The "Guitar" submenu of the note menu, or null when the track in the roll has no strings.</summary>
    private RollMenuLine? GuitarMenuLine()
    {
        if (StringsOfTrack(ModelTrack) is null)
        {
            return null;
        }

        var lines = new List<RollMenuLine>();
        foreach (var action in GuitarMenuTools)
        {
            var tool = EditorTools.Registry.ForAction(action);
            if (tool is not null)
            {
                string label = tool.Fields.Count > 0 ? tool.Label + DialogMark : tool.Label;
                lines.Add(new RollMenuLine(label, Run: () => host.RunTool(action)));
            }
        }

        return new RollMenuLine(GuitarMenuTitle, Children: lines);
    }

    /// <summary>Gives a roll edit to the Editor, then shows the sentence it left (FR-Q33) on the roll's status line.</summary>
    private void ApplyToEditor(RollChangeCommand command)
    {
        PerfLog.Time(PerfLog.RollKind, "Roll edit (apply, read and paint)", () => host.ApplyRollEdit(command));
        editNotice = command.Notice;
        if (editNotice.Length > 0)
        {
            StatusText = editNotice;
        }
    }

    // ----- The view commands as tools (IRollViewHost) -----

    EditResult IRollViewHost.LoopTimeSelection()
    {
        if (TimeSelection is not { } selection)
        {
            return EditResult.Refused(NoTimeSelection);
        }

        SetLoop(selection);
        return EditResult.Done([]);
    }

    EditResult IRollViewHost.ClearLoop()
    {
        if (EffectiveLoop() is null && !host.IsLooping)
        {
            return EditResult.Refused(NoLoop);
        }

        ClearLoop();
        return EditResult.Done([]);
    }

    EditResult IRollViewHost.StopAllSound()
    {
        host.StopAllSound();
        return EditResult.Done([]);
    }

    EditResult IRollViewHost.ToggleHideEmptyDrumRows()
    {
        if (Model is null)
        {
            return EditResult.Refused(NoRollShown);
        }

        if (!IsDrumTrack)
        {
            return EditResult.Refused(NotADrumTrack);
        }

        ToggleHideEmptyDrumRows();
        return EditResult.Done([]);
    }
}

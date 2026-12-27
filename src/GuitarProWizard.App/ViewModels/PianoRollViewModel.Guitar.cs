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
    private const string NoTimeSelection = RollOperations.NoTimeSelection;
    private const double LaneHeightStep = 24;
    private const string NoLoop = "There is no loop to clear.";
    private const string NotADrumTrack = "The track in the roll is not a drum track.";
    private static string NoRollShown => RollViewTools.ShowRollFirst;
    private const string GuitarMenuTitle = "Guitar";

    private static readonly EditorAction[] TieActions = [EditorAction.TieToNext, EditorAction.Untie];

    /// <summary>The sentence the status line shows alone (what an edit dropped, the guessed key, the first tip), until something else is looked at.</summary>
    private readonly RollNotice editNotice = new();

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

        return new RollMenuLine(GuitarMenuTitle, Children: ToolLines(RollNoteTools.GuitarMenuActions));
    }

    /// <summary>Tie and untie for a pitched track without strings; a stringed track has them in the Guitar submenu.</summary>
    private List<RollMenuLine> PitchedTieLines()
    {
        bool isPitched = screen is not null && ModelTrack >= 0 && ModelTrack < screen.Score.Tracks.Count && !screen.Score.Tracks[ModelTrack].IsPercussion;
        return isPitched && StringsOfTrack(ModelTrack) is null ? ToolLines(TieActions) : [];
    }

    private List<RollMenuLine> ToolLines(IEnumerable<EditorAction> actions)
    {
        var lines = new List<RollMenuLine>();
        foreach (var action in actions)
        {
            var tool = EditorTools.Registry.ForAction(action);
            if (tool is not null)
            {
                string label = tool.Fields.Count > 0 ? tool.Label + EditorMenuBar.DialogMark : tool.Label;
                lines.Add(new RollMenuLine(label, Run: () => host.RunTool(action)));
            }
        }

        return lines;
    }

    /// <summary>Gives a roll edit to the Editor, then shows the sentence it left (FR-Q33) on the roll's status line. False when the edit was refused.</summary>
    private bool ApplyToEditor(IRollEditCommand command, bool cursorFollows = false)
    {
        bool isDone = false;
        PerfLog.Time(PerfLog.RollKind, "Roll edit (apply, read and paint)", () => isDone = host.ApplyRollEdit(command, cursorFollows));
        string notice = isDone ? WithHiddenNotes(command) : command.Notice;
        editNotice.Say(notice);
        RememberLoudness(isDone && command.Placed.Count > 0 ? command.Placed[0] : null);
        if (notice.Length > 0)
        {
            // Remembers the state after the edit at once, so a later move of the cursor takes the sentence away.
            ShowIdleStatus();
            StatusText = notice;
        }

        return isDone;
    }

    /// <summary>The note that was touched last: the next new note of the roll takes its loudness.</summary>
    private void RememberLoudness(SelectedItem? touched)
    {
        if (touched is { } item && screen is not null && Model is not null)
        {
            screen.RollLoudness.Touch(screen.Score, ModelTrack, Model.EditedVoice, item);
        }
    }

    /// <summary>The edit's own sentence, then the one about placed notes that Fold hides.</summary>
    private string WithHiddenNotes(IRollEditCommand command)
    {
        // The hidden rows are named by the key of the bar the first note went to.
        long tick = command.Placed.Count > 0 ? Model!.Time.BarStart(command.Placed[0].Position.Bar) : 0;
        string hidden = RollSelectionExtras.HiddenByFoldSentence(Model!, View, command.Placed, pitch => PitchName(pitch, tick));
        return string.Join(" ", new[] { command.Notice, hidden }.Where(sentence => sentence.Length > 0));
    }

    /// <summary>Says what an edit left out together with its notice; with nothing left out the Editor's message of the edit stays as it is.</summary>
    private void ShowSkipped(RollChangeCommand command, string skipped)
    {
        if (skipped.Length > 0)
        {
            host.ShowMessage(RollEditorKeys.JoinedMessage(command.Notice, skipped));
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

    EditResult IRollViewHost.SetTimeSelectionEnd(bool isStart)
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        long from = CursorTick();
        long beatTicks = (long)Math.Round(screen!.Cursor.CurrentBeat?.DisplayDuration ?? 0);
        if (beatTicks <= 0)
        {
            return EditResult.Refused("Put the cursor on a beat first.");
        }

        var range = RollLoopRules.WithEnd(TimeSelection, new RollTimeRange(from, from + beatTicks), isStart);
        // No notes stay selected, so the arrow keys go on moving the cursor to the other end.
        host.ClearSelectionFromRoll();
        SetTimeSelection(range);
        return EditResult.DoneSaying($"Time selection: {Model!.Time.BarBeatText(range.Start)} to {Model.Time.BarBeatText(range.End)}");
    }

    EditResult IRollViewHost.ChangeRowHeight(bool isTaller)
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        double middle = (RollViewport.RulerHeight + View.LaneTop) / 2;
        View.ZoomPitchAt(middle, isTaller ? MiddleZoomFactor : 1 / MiddleZoomFactor);
        ScrolledByHand();
        RememberZoom();
        Repaint();
        return EditResult.Done([]);
    }

    EditResult IRollViewHost.ChangeLaneHeight(bool isTaller)
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        double height = editorSettings().RollLaneHeight;
        if (height <= 0)
        {
            return EditResult.Refused("Show the velocity lane first.");
        }

        ResizeLane(height + (isTaller ? LaneHeightStep : -LaneHeightStep));
        saveSettings();
        return EditResult.Done([]);
    }

    EditResult IRollViewHost.StopAllSound()
    {
        host.StopAllSound();
        return EditResult.Done([]);
    }

    /// <summary>What a tool of the roll asks before it runs: "" when the roll is on screen, else the sentence to show it.</summary>
    private string RollRefusal() => RollShown.Refusal(Model, isShown);

    EditResult IRollViewHost.ToggleHideEmptyDrumRows()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        if (!IsDrumTrack)
        {
            return EditResult.Refused(NotADrumTrack);
        }

        ToggleHideEmptyDrumRows();
        return EditResult.Done([]);
    }
}

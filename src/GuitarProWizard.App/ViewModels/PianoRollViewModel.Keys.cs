using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The keyboard of the piano roll: the view passes a key of the roll's scope (<see cref="EditorKeys"/> rows with <see cref="EditorKeyScope.Roll"/>) here.
/// The rules of the edits are in <see cref="RollKeyEdits"/>; this part picks the selection, hands the edit to the Editor, scrolls to the moved notes and
/// plays them. With nothing selected the arrows move the Editor's cursor and the roll follows it (BR-GE19).
/// </summary>
public sealed partial class PianoRollViewModel
{
    private RollMoveRun? moveRun;

    /// <summary>The key of a row of the roll's scope was pressed. False when the key is not used now (Esc with nothing selected), so the Editor may use it.</summary>
    public bool RunRollKey(EditorKey row, string keyName)
    {
        var rollModel = Model;
        var editor = screen;
        if (rollModel is null || editor is null)
        {
            return false;
        }

        return row.Action switch
        {
            EditorAction.RollPencil => ChoosePencilByKey(),
            EditorAction.RollSelect => ChooseToolByKey(RollTool.Select),
            EditorAction.RollCut => ChooseCutOrBrushByKey(RollTool.Cut),
            EditorAction.RollBrush => ChooseCutOrBrushByKey(RollTool.Brush),
            EditorAction.RollStamp => ChooseStampByKey(),
            EditorAction.RollPoint => ChoosePointByKey(),
            EditorAction.RollStampPlace => PlaceStampByKey(),
            EditorAction.RollErase => HoldErase(keyName),
            EditorAction.RollZoomFit => ZoomToFit(),
            EditorAction.RollScrollBack => ScrollByShownWidth(-1),
            EditorAction.RollScrollOn => ScrollByShownWidth(1),
            EditorAction.RollUp => MoveNotesOrCursor(row, () => MoveInPitch(1)),
            EditorAction.RollDown => MoveNotesOrCursor(row, () => MoveInPitch(-1)),
            EditorAction.RollLeft => MoveNotesOrCursor(row, () => RollKeyEdits.MoveInTime(rollModel, SelectedNotes(), KeyContext(), -1, byBeat: false, MoveRun())),
            EditorAction.RollRight => MoveNotesOrCursor(row, () => RollKeyEdits.MoveInTime(rollModel, SelectedNotes(), KeyContext(), 1, byBeat: false, MoveRun())),
            EditorAction.RollBeatLeft => MoveNotesOrScroll(-1),
            EditorAction.RollBeatRight => MoveNotesOrScroll(1),
            EditorAction.RollDelete => ApplyKeyEdit(RollKeyEdits.Delete(rollModel, SelectedNotes(), KeyContext())),
            EditorAction.RollCancel => CancelByKey(),
            EditorAction.RollInsertNote => AddNoteAtCursor(),
            EditorAction.RollOctaveDown => ShiftKeyboardOctave(-1),
            EditorAction.RollOctaveUp => ShiftKeyboardOctave(1),
            EditorAction.RollQuantize or EditorAction.RollQuantizeSettings or EditorAction.RollStrum or EditorAction.RollStrumSettings => RunRollToolKey(row.Action),
            _ => RunToolKey(row.Action),
        };
    }

    /// <summary>Insert, and the menu line of the same name.</summary>
    private bool AddNoteAtCursor() => Model is { } model && screen is { } editor
        && ApplyKeyEdit(RollKeyEdits.InsertAtCursor(model, KeyContext(), CursorTick(), editor.Cursor, host.PencilTicks, ScaleLockAt(CursorTick())), hearsOwnVelocity: false);

    /// <summary>Q, Shift+Q, G, Shift+G: the Editor runs the roll's line for the Quantize or Strum tool on the selected notes, with its last settings or with its dialog.</summary>
    private bool RunRollToolKey(EditorAction action)
    {
        host.RunRollTool(action);
        return true;
    }

    /// <summary>A key of the roll that stands for a registered tool (J: Join notes): the Editor runs the tool like its menu line.</summary>
    private bool RunToolKey(EditorAction action)
    {
        if (EditorTools.Registry.ForAction(action) is null)
        {
            return false;
        }

        if (action == EditorAction.JoinRollNotes)
        {
            host.SayEditedNotes(() => host.RunTool(action), () => [.. SelectedNotes()], "joined in");
            return true;
        }

        host.RunTool(action);
        return true;
    }

    // ----- Curve points (FR-F14) -----

    /// <summary>Shift+P, the Tools menu and Find a tool: the points of the pitch curves are hidden, or shown again. The curves stay; only the roll's picture changes.</summary>
    EditResult IRollViewHost.ToggleCurvePoints()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        View.ShowCurvePoints = !View.ShowCurvePoints;
        Repaint();
        return EditResult.Done([]);
    }

    /// <summary>Show technique only (FR-Q31): the notes that carry it stay lit and the others step back; the song is not changed.</summary>
    EditResult IRollViewHost.HighlightTechnique(RollMark marks)
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        View.HighlightMarks = marks;
        Repaint();
        return EditResult.Done([]);
    }

    /// <summary>The roll's own menu line for the curve points; it shows its key and is greyed out on a drum track, which has no pitch curves (BR-GC18).</summary>
    private RollMenuLine CurvePointsLine() =>
        new("Curve points", EditorKeys.ShortcutOf(EditorAction.ToggleCurvePoints), IsChecked: View.ShowCurvePoints, Run: () => RunKeyTool(((IRollViewHost)this).ToggleCurvePoints), IsEnabled: !IsDrumTrack);

    /// <summary>Ctrl+Up or Ctrl+Down: the selected notes an octave up or down; with nothing selected the Editor's cursor goes an octave (FR-E02).</summary>
    public bool MoveByOctave(int direction)
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        if (SelectedNotes().Count == 0)
        {
            host.RunEditorAction(RollEditorKeys.OctaveActionFor(direction));
            RevealCursor(includePitch: true);
            return true;
        }

        return ApplyKeyEdit(MoveInPitch(direction * RollKeyEdits.OctaveSemitones));
    }

    /// <summary>Selects the one note under the cursor and says it (R1-U09-005). False when there is none, so the Editor may use the key.</summary>
    private bool SelectNoteAtCursor()
    {
        if (screen?.Cursor.MatchingNote is not { } note)
        {
            return false;
        }

        screen.Selection.SelectNote(note);
        host.ShowCursorFromRoll();
        StatusText = $"{PitchName(EditorCursor.SoundOf(note), CursorTick())} selected.";
        return true;
    }

    /// <summary>Ctrl+A: every note of the active track is selected (BR-GE38).</summary>
    public bool SelectAllNotes()
    {
        if (Model is null || screen is null)
        {
            return false;
        }

        host.SelectFromRoll(RollKeyEdits.SelectAll(Model), SelectionMode.New);
        return true;
    }

    /// <summary>A key went up; the held tool ends when it is the key that switched it on.</summary>
    public void ReleaseHeldTool(string keyName)
    {
        if (held.KeyUp(keyName))
        {
            NotifyToolChanged();
        }
    }

    /// <summary>The keyboard left the roll: the tool before the held one comes back.</summary>
    public void ReleaseHeldTool()
    {
        if (held.Release())
        {
            NotifyToolChanged();
        }
    }

    /// <summary>The run of arrow presses of the open song: notes moved press after press are worked out from where the first press found them.</summary>
    private RollMoveRun MoveRun()
    {
        if (moveRun is null || !moveRun.IsOf(screen!.History))
        {
            moveRun = new RollMoveRun(screen!.History);
        }

        return moveRun;
    }

    private RollKeyContext KeyContext()
    {
        var step = GridStep;
        return new RollKeyContext(ModelTrack, StaffIndex, EditedVoice, IsDrumTrack, step.Ticks, step.Tuplet, View.DrumRows);
    }

    // ----- Tools -----

    private bool ChoosePencilByKey()
    {
        ChooseTool(RollTool.Pencil, true);
        return true;
    }

    private bool ChooseToolByKey(RollTool tool)
    {
        ChooseTool(tool, true);
        return true;
    }

    /// <summary>P: the Point tool, unless the track is a drum track (like S for the Stamp).</summary>
    private bool ChoosePointByKey()
    {
        if (CanUsePoint)
        {
            ChooseTool(RollTool.Point, true);
        }
        else if (IsFolded && !IsDrumTrack)
        {
            host.ShowMessage(PointNeedsAllRows);
        }

        return true;
    }

    /// <summary>C and B: the Cut or Brush tool, unless the track is a drum track (like S for the Stamp).</summary>
    private bool ChooseCutOrBrushByKey(RollTool tool)
    {
        if (CanUseCutAndBrush)
        {
            ChooseTool(tool, true);
        }

        return true;
    }

    /// <summary>X held: Erase works while the key is down (FR-B14); the chosen tool is not changed, so it is back when the key goes up.</summary>
    private bool HoldErase(string keyName)
    {
        if (held.Hold(RollTool.Erase, keyName))
        {
            NotifyToolChanged();
        }

        return true;
    }

    /// <summary>Z: shows all the notes of the track, or the selected ones (FR-A18).</summary>
    private bool ZoomToFit()
    {
        var selected = SelectedNotes().Select(Model!.Find).OfType<RollNote>().ToList();
        View.FitTo(selected.Count > 0 ? selected : RollKeyEdits.EditedNotes(Model), Model.Time);
        RememberZoom();
        Repaint();
        return true;
    }

    // ----- Edits and moves -----

    /// <summary>With notes selected the edit moves them; with none the key is the Editor's own arrow and the roll follows the cursor.</summary>
    private bool MoveNotesOrCursor(EditorKey row, Func<RollKeyEdit> moveNotes)
    {
        if (SelectedNotes().Count > 0)
        {
            return ApplyKeyEdit(moveNotes());
        }

        host.RunEditorAction(RollEditorKeys.CursorActionFor(row.Action));
        bool movesUpOrDown = row.Action is EditorAction.RollUp or EditorAction.RollDown;
        RevealCursor(includePitch: movesUpOrDown);
        return true;
    }

    /// <summary>Shift+Left or Shift+Right: the selected notes a beat; with none selected the roll scrolls a bar (FR-E05, FR-E07).</summary>
    private bool MoveNotesOrScroll(int direction)
    {
        if (SelectedNotes().Count > 0)
        {
            return ApplyKeyEdit(RollKeyEdits.MoveInTime(Model!, SelectedNotes(), KeyContext(), direction, byBeat: true, MoveRun()));
        }

        var time = Model!.Time;
        if (time.BarCount == 0)
        {
            return true;
        }

        int bar = time.BarAt(View.ScrollTick);
        bool isInsideBar = View.ScrollTick > time.BarStart(bar);
        int target = direction < 0 && isInsideBar ? bar : Math.Clamp(bar + direction, 0, time.BarCount - 1);
        View.ScrollTick = time.BarStart(target);
        ScrolledByHand();
        Repaint();
        return true;
    }

    /// <summary>Esc: the time selection goes, and the selected notes with it. False when there was nothing to clear.</summary>
    private bool ClearSelectionByKey()
    {
        bool hadTimeSelection = ClearTimeSelection();
        // The Editor's own selection: a selected note of another voice shows as not selected, but Esc still lets it go.
        if (screen is null || screen.Selection.IsEmpty)
        {
            return hadTimeSelection;
        }

        host.ClearSelectionFromRoll();
        return true;
    }

    /// <summary>
    /// Gives the edit to the Editor (one undo step), then scrolls to the moved notes and plays one of them (at the loudness of the selected note when
    /// <paramref name="hearsOwnVelocity"/>, FR-C13). A key that has nothing to do is still the roll's.
    /// </summary>
    private bool ApplyKeyEdit(RollKeyEdit edit, bool hearsOwnVelocity = true)
    {
        if ((edit.Step ?? edit.Command) is not { } command)
        {
            if (edit.Message.Length > 0)
            {
                host.ShowMessage(edit.Message);
            }

            return true;
        }

        int? velocity = hearsOwnVelocity ? SelectedNoteVelocity() : null;
        ApplyToEditor(command, cursorFollows: true);
        if (edit.Message.Length > 0)
        {
            host.ShowMessage(edit.Message);
        }

        if (command.Placed.Count == 0)
        {
            return true;
        }

        if (edit.Area is { } area)
        {
            RollFollow.Reveal(View, area);
            Repaint();
        }

        if (edit.PitchToHear is { } pitch)
        {
            Hear([pitch], velocity, edit.Area?.FromTick ?? CursorTick());
        }

        return true;
    }

    /// <summary>How hard the first selected note is played, or null with nothing selected.</summary>
    private int? SelectedNoteVelocity() => SelectedNotes().Select(Model!.Find).OfType<RollNote>().FirstOrDefault()?.Velocity;

    private bool ScrollByShownWidth(int direction)
    {
        View.ScrollByShownWidth(direction);
        ScrolledByHand();
        Repaint();
        return true;
    }

    /// <summary>
    /// The Editor moved its cursor by itself: the roll goes to it when it is outside. With <paramref name="includePitches"/> (Undo, Redo) the rows of the
    /// selected notes of the cursor's bar, the changed ones that are back, come into view too.
    /// </summary>
    public void RevealCursorInView(bool includePitches)
    {
        if (!isShown || Model is null || screen is null || Model.Time.BarCount == 0 || View.Width < 1 || View.Height < 1)
        {
            return;
        }

        List<int> pitches = includePitches
            ? [.. SelectedNotes().Select(Model.Find).OfType<RollNote>().Where(note => note.Position.Bar == screen.Cursor.Bar).Select(note => note.Pitch)]
            : [];
        if (RollFollow.RevealCursor(View, CursorTick(), pitches))
        {
            Repaint();
        }
    }

    /// <summary>After the Editor moved its cursor: scrolls so the cursor shows, and its pitch row too when it moved up or down.</summary>
    private void RevealCursor(bool includePitch)
    {
        if (Model is null || screen is null || Model.Time.BarCount == 0)
        {
            return;
        }

        long tick = CursorTick();
        RollFollow.RevealTicks(View, tick, tick);
        bool hasPitchRow = screen.Cursor.Kind == StaffKind.Standard || screen.Cursor.IsOnDrums;
        if (includePitch && hasPitchRow)
        {
            RollFollow.RevealPitches(View, screen.Cursor.Pitch, screen.Cursor.Pitch);
        }

        Repaint();
    }
}

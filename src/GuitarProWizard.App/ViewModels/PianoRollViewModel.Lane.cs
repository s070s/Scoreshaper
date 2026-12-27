using System.Windows.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The velocity lane under the notes (FR-K01 to K04, K17, K25 to K28): its shown state and height are kept in the settings, the mouse in the lane goes to a
/// <see cref="RollLaneGestures"/> (which holds every rule), and the splitter above it changes its height. The lane is drawn inside the roll's picture.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const double MinNotesHeight = 80;
    private const string LaneHint = "Drag a bar up or down. Shift: small steps. Alt: paint many bars. Drag on empty space to draw a line of velocities.";
    private const string SplitterHint = "Drag to change the height of the lane";

    private RollLaneGestures? laneGestures;
    private (double Y, double Height)? splitterDrag;
    private IReadOnlyList<(SelectedItem Item, int Velocity)> lanePreview = [];
    private IReadOnlyList<RollDynamicsMark> dynamics = [];

    /// <summary>The velocity lane is shown under the notes (View menu and tool bar); kept in the settings (K25).</summary>
    public bool IsLaneShown
    {
        get => editorSettings().RollLaneShown;
        set
        {
            if (editorSettings().RollLaneShown == value)
            {
                return;
            }

            editorSettings().RollLaneShown = value;
            saveSettings();
            OnPropertyChanged();
            needsPaint = true;
            Update();
        }
    }

    private bool IsLaneActive => laneGestures?.IsActive == true || splitterDrag is not null;

    /// <summary>The lane's height now: 0 when it is hidden or the picture is too short for it; else the saved height inside the limits (K28).</summary>
    private void ApplyLaneHeight()
    {
        double room = View.Height - RollViewport.RulerHeight - MinNotesHeight;
        double wanted = RollLane.ClampHeight(editorSettings().RollLaneHeight);
        double height = !IsLaneShown || room < RollLane.MinHeight ? 0 : Math.Min(wanted, room);
        if (View.LaneHeight != height)
        {
            KeepingMiddleRow(() => View.LaneHeight = height);
        }
    }

    // ----- Mouse in the lane -----

    /// <summary>A press in the lane or on its splitter. False when the press is somewhere else.</summary>
    private bool LaneMouseDown(RollHit hit, double x, double y, RollButton button, RollModifiers modifiers)
    {
        if (hit.Kind == RollHitKind.LaneSplitter && button == RollButton.Left)
        {
            splitterDrag = (y, View.LaneHeight);
            return true;
        }

        if (hit.Kind != RollHitKind.Lane)
        {
            return false;
        }

        if (IsDynamicsLaneHover(hit))
        {
            return true;
        }

        var lane = ReadyLane();
        lane.Press(x, y, button, modifiers);
        ShowLaneFeedback(lane.Feedback);
        return lane.IsActive;
    }

    /// <summary>The mouse moved while a lane drag is under way, or over the lane. False when the lane has nothing to do with it.</summary>
    private bool LaneMouseMove(RollHit hit, double x, double y, RollModifiers modifiers)
    {
        if (splitterDrag is { } drag)
        {
            ResizeLane(drag.Height + (drag.Y - y));
            return true;
        }

        if (IsDynamicsLaneHover(hit))
        {
            isHovering = true;
            PointerCursor = Cursors.Arrow;
            return true;
        }

        bool isOverLane = hit.Kind is RollHitKind.Lane or RollHitKind.LaneSplitter;
        if (laneGestures?.IsActive != true && !isOverLane)
        {
            return false;
        }

        if (hit.Kind == RollHitKind.LaneSplitter && laneGestures?.IsActive != true)
        {
            isHovering = true;
            PointerCursor = Cursors.SizeNS;
            StatusText = SplitterHint;
            return true;
        }

        var lane = ReadyLane();
        lane.Move(x, y, modifiers);
        isHovering = true;
        ShowLaneFeedback(lane.Feedback);
        return true;
    }

    /// <summary>The button went up after a lane drag: a finished velocity edit is applied (one undo step); a moved splitter is saved.</summary>
    private bool LaneMouseUp(double x, double y, RollModifiers modifiers)
    {
        if (splitterDrag is not null)
        {
            splitterDrag = null;
            saveSettings();
            return true;
        }

        if (laneGestures is not { IsActive: true } lane)
        {
            return false;
        }

        lane.Release(x, y, modifiers);
        if (lane.Finished is { } edit)
        {
            PerfLog.Time(PerfLog.RollKind, "Roll velocity edit (apply, read and paint)", () => host.ApplyRollVelocity(edit.Command));
            if (lanePreview.Count > 0 && screen is not null && Model is not null)
            {
                screen.RollLoudness.Touch(ModelTrack, Model.EditedVoice, lanePreview[^1].Velocity);
            }
        }

        ShowLaneFeedback(lane.Feedback);
        return true;
    }

    /// <summary>Esc or a lost mouse during a lane drag: the drag is dropped and nothing is changed; a splitter drag puts the old height back.</summary>
    private bool CancelLaneDrag()
    {
        if (splitterDrag is { } drag)
        {
            splitterDrag = null;
            ResizeLane(drag.Height);
            saveSettings();
            return true;
        }

        if (laneGestures is not { IsActive: true } lane)
        {
            return false;
        }

        lane.Cancel();
        ShowLaneFeedback(lane.Feedback);
        return true;
    }

    private RollLaneGestures ReadyLane()
    {
        laneGestures ??= new RollLaneGestures(Model!, View);
        if (!laneGestures.IsActive)
        {
            laneGestures.Model = Model!;
            laneGestures.View = View;
            laneGestures.Selection = SelectedNotes();
        }

        return laneGestures;
    }

    private void ResizeLane(double height)
    {
        editorSettings().RollLaneHeight = RollLane.ClampHeight(height);
        needsPaint = true;
        Repaint();
    }

    /// <summary>Shows what the lane answered: the pointer, the status (the hovered or dragged value, K26) and the velocities a drag would set.</summary>
    private void ShowLaneFeedback(RollLaneFeedback feedback)
    {
        PointerCursor = CursorOf(feedback.Pointer);
        StatusText = feedback.Status.Length > 0 ? feedback.Status : LaneHint;
        if (GhostRects.Count > 0)
        {
            GhostRects = [];
        }

        bool changes = feedback.Preview.Count > 0 || lanePreview.Count > 0;
        lanePreview = feedback.Preview;
        if (changes)
        {
            needsPaint = true;
            Repaint();
        }
    }
}

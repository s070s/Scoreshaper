using System.Windows.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The mouse on the ruler (FR-M04, FR-D07, FR-M06, FR-M07): <see cref="RollRulerDrag"/> holds the rules; this part shows the selection and the
/// flags while they are dragged, and carries out the result: a click moves the Editor's cursor (where playing starts), a drag selects time and the notes
/// that start in it, a flag drag changes the loop, and the right button opens the loop menu.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private readonly RollRulerDrag rulerDrag = new();

    private bool IsOnRuler(double x, double y) =>
        y >= 0 && y < RollViewport.RulerHeight && x >= RollViewport.KeyColumnWidth && x < View.Width;

    /// <summary>A button went down on the ruler. True when a drag is under way, so the view keeps the mouse captured; the right button opens the loop menu instead.</summary>
    private bool RulerMouseDown(double x, double y, RollButton button, int clickCount)
    {
        if (button == RollButton.Right)
        {
            OpenRulerMenu(x);
            return false;
        }

        if (button == RollButton.Left && TimeHandleMouseDown(x, y, out bool keepsMouse))
        {
            return keepsMouse;
        }

        if (button == RollButton.Left && clickCount == 2)
        {
            SelectBarByDoubleClick(x);
            return false;
        }

        var step = GridStep;
        rulerDrag.Press(x, View, Model!.Time, new RollRulerSettings(EffectiveLoop(), step.ExactTicks, SnapsToGrid));
        return true;
    }

    /// <summary>The mouse moved over the ruler or during a ruler drag: the selection or the flag follows it, the pointer shows a flag that can be dragged.</summary>
    private void RulerMouseMove(double x, double y, RollModifiers modifiers)
    {
        if (rulerDrag.IsActive)
        {
            rulerDrag.Move(x, modifiers.HasFlag(RollModifiers.Alt));
            ShowPlayMarks();
            ShowRulerDragStatus();
            return;
        }

        PointerCursor = RulerCursorAt(x, y);
    }

    /// <summary>The arrows of the time selection and the loop flags resize (the x clears), anything else on the ruler is the plain arrow.</summary>
    private Cursor RulerCursorAt(double x, double y) => RollSelectionExtras.TimeHandleAt(View, TimeSelection, x, y) switch
    {
        RollTimeHandle.Start or RollTimeHandle.End => Cursors.SizeWE,
        RollTimeHandle.Clear => Cursors.Hand,
        _ => RollRulerDrag.IsOnFlag(View, EffectiveLoop(), x) ? Cursors.SizeWE : Cursors.Arrow,
    };

    private void RulerMouseUp(double x)
    {
        var result = rulerDrag.Release(x, lastModifiers.HasFlag(RollModifiers.Alt));
        switch (result.Action)
        {
            case RollRulerAction.MovePlay:
                MovePlayTo(result.Tick);
                break;
            case RollRulerAction.SelectTime:
                SelectTime(result.Range!);
                break;
            case RollRulerAction.MoveLoop:
                screen!.SetLoop(result.Range);
                break;
        }

        ShowPlayMarks();
        ShowIdleStatus();
    }

    private void CancelRulerDrag()
    {
        rulerDrag.Cancel();
        ShowPlayMarks();
    }

    private void ShowRulerDragStatus()
    {
        if (rulerDrag.Preview is not { } range)
        {
            return;
        }

        string label = rulerDrag.IsLoopDrag ? "Loop" : "Time selection";
        StatusText = $"{label}: bar.beat {Model!.Time.BarBeatText(range.Start)} to {Model.Time.BarBeatText(range.End)}";
    }

    /// <summary>A click on the ruler: the Editor's cursor goes to the beat at the tick, and playing that goes on starts again there (FR-M04).</summary>
    private void MovePlayTo(long tick)
    {
        var position = RollPlayLine.BeatAt(screen!.Score, Model!.Time, ModelTrack, tick, StaffIndex, screen.Cursor.ActiveVoice);
        if (position is not null)
        {
            host.MovePlayPosition(position);
        }
    }

    /// <summary>A drag on the ruler: the stretch is the time selection and the notes that start in it are selected (FR-D07).</summary>
    private void SelectTime(RollTimeRange range)
    {
        TimeSelection = range;
        host.SelectFromRoll(RollLoopRules.NotesIn(Model!, range), SelectionMode.New);
        Repaint();
    }

    /// <summary>Esc: the time selection goes away with the note selection. True when there was something to clear.</summary>
    private bool ClearTimeSelection()
    {
        if (TimeSelection is null)
        {
            return false;
        }

        SetTimeSelection(null);
        return true;
    }

    /// <summary>The ruler's right-click menu: loop the time selection, loop the bar under the mouse, loop to the end, clear the loop (FR-M07), then the bar's time signature, key and bars put in or taken out (FR-S17 to FR-S19).</summary>
    private void OpenRulerMenu(double x)
    {
        var time = Model!.Time;
        long tick = View.TickAt(x);
        int bar = time.BarAt(tick);
        var lines = new List<RollMenuLine>();
        if (TimeSelection is { } selection)
        {
            lines.Add(new RollMenuLine("Loop selection", Run: () => SetLoop(selection)));
        }

        lines.Add(new RollMenuLine($"Loop bar {bar + 1}", Run: () => SetLoop(RollLoopRules.Bar(time, bar))));
        lines.Add(new RollMenuLine("Loop to the end", Run: () => SetLoop(RollLoopRules.ToEnd(time, tick))));
        if (EffectiveLoop() is not null || host.IsLooping)
        {
            lines.Add(new RollMenuLine("Clear the loop", Run: ClearLoop));
        }

        lines.Add(PlayMenuLine());
        lines.AddRange(RulerBarLines(bar));
        MenuAnchor = null;
        MenuRequested?.Invoke(lines);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// Budget (owner 2026-12-11): an Editor edit from input to the new screen takes under 50 ms at p95, per kind of edit, on the 1000-bar song.
/// The measured path is the Core part of what the app times as "input to render": the edit through <see cref="EditorScreen.Apply"/> (or the typed entry with <see cref="EditorScreen.Finish"/>, as the key actions do), the
/// music picture drawn again (<see cref="EditorScreen.Draw"/>) and the overlay worked out (<see cref="EditorOverlay.Build"/>); for the piano roll: the edit
/// through <see cref="RollSync"/>, the roll's read of the changed bars and one painted frame. WPF's own work (bitmap copy, layout) is not in it.
/// Not guarded here (the hidden-desktop script .claude/project/ScoreShaper/media-pipeline/capture-perf-baseline.ps1 measures them, no UI test is built for them):
/// cold start to the first window, UI freezes over 100 ms, and the WPF part of an edit.
/// </summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class EditBudgetTests(ITestOutputHelper output)
{
    private const double BudgetMilliseconds = 50;
    private const int EditedBar = 500;
    private const int ViewWidth = 1400;
    private const int ViewHeight = 800;
    private const int RollWidth = 1600;
    private const int RollHeight = 800;
    private const int RollWindowBars = 8;
    private const int RollWindowPitches = 48;
    private const int RollLowestPitch = 36;
    private const int BeatsPerBar = 4;
    private const int RollGridTicks = 240;
    private const int QuarterTicks = 960;
    private const int NewNotePitch = 52;
    private const int NewNoteVelocity = 90;
    private const int SoftVelocity = 40;
    private const int LoudVelocity = 100;

    private sealed class Rig : IDisposable
    {
        public Rig()
        {
            BudgetSupport.UseNormalPriority();
            Screen = new EditorScreen(new EditorSong(BudgetSupport.ThousandBarScore(), "", SongPlace.New, [], []));
            Screen.SetViewport(ViewWidth, ViewHeight, 1);
            Screen.ScrollToBar(EditedBar);
            Screen.Cursor.GoToBar(EditedBar);
            Screen.Draw().Dispose();
        }

        public EditorScreen Screen { get; }

        public RollSync? Sync { get; private set; }

        public Bar BarAt(int bar) => Screen.Score.Tracks[0].Staves[0].Bars[bar];

        public IReadOnlyList<SelectedItem> BeatsOf(int bar) => [.. BarAt(bar).Voices[0].Beats.Select(beat => new SelectedItem(BeatPosition.Of(beat), null))];

        /// <summary>The score view's picture and overlay after an edit, as the Editor shows them.</summary>
        public void Render()
        {
            Screen.Draw().Dispose();
            EditorOverlay.Build(Screen);
        }

        public void StartRoll()
        {
            Sync = new RollSync(Screen);
            Screen.RollSync = Sync;
        }

        public void Dispose()
        {
            Sync?.Dispose();
            Screen.Dispose();
        }
    }

    /// <summary>Runs the edit WarmUps + Samples times; each edit is timed with what follows it, and taken back (not timed) so the song stays as it was.</summary>
    private static List<double> Measure(Rig rig, Func<int, EditResult> edit, Action render, bool takesBack)
    {
        var times = new List<double>();
        for (int run = -BudgetSupport.WarmUps; run < BudgetSupport.Samples; run++)
        {
            EditResult result = EditResult.Refused("not run");
            double milliseconds = BudgetSupport.Milliseconds(() =>
            {
                result = edit(run);
                render();
            });
            Assert.True(result.Success, result.Message);
            if (run >= 0)
            {
                times.Add(milliseconds);
            }

            if (takesBack)
            {
                Assert.True(rig.Screen.Undo().Success);
                rig.Render();
                // The roll reads the undo as the app does (it would else read it together with the next edit).
                rig.Sync?.Refresh();
            }
        }

        return times;
    }

    private void Judge(string label, List<double> times)
    {
        output.WriteLine(BudgetSupport.Line(label, times));
        double p95 = BudgetSupport.P95Of(times);
        Assert.True(p95 < BudgetMilliseconds, $"{label}: p95 {p95:0.0} ms is not under the {BudgetMilliseconds:0} ms budget.");
    }

    [BudgetFact]
    public void TypingAFret_IsDrawnWithin50Ms()
    {
        using var rig = new Rig();
        var cursor = rig.Screen.Cursor;
        var times = Measure(rig, run => rig.Screen.Finish(rig.Screen.Entry.EnterFret(cursor.StringNumber, 1 + (run % 2 == 0 ? 0 : 5))), rig.Render, takesBack: false);
        Judge("Type a fret", times);
    }

    [BudgetFact]
    public void ChangingALength_IsDrawnWithin50Ms()
    {
        using var rig = new Rig();
        var times = Measure(rig, _ => rig.Screen.Finish(rig.Screen.Entry.SetLength(Duration.Sixteenth)), rig.Render, takesBack: true);
        Judge("Change a length", times);
    }

    [BudgetFact]
    public void DeletingASelection_IsDrawnWithin50Ms()
    {
        using var rig = new Rig();
        rig.Screen.Selection.SelectBeat(rig.BarAt(EditedBar).Voices[0].Beats[0]);
        var times = Measure(rig, _ => rig.Screen.Apply(new DeleteSelectionCommand(rig.Screen.Selection.Items)), rig.Render, takesBack: true);
        Judge("Delete the selection", times);
    }

    [BudgetFact]
    public void Pasting_IsDrawnWithin50Ms()
    {
        using var rig = new Rig();
        var copied = ClipboardContent.Copy(rig.Screen.Score, rig.BeatsOf(EditedBar - 1), out string problem);
        Assert.True(copied is not null, problem);
        var times = Measure(rig, _ => rig.Screen.Apply(new PasteCommand(copied, rig.Screen.Cursor.Position!)), rig.Render, takesBack: true);
        Judge("Paste", times);
    }

    [BudgetFact]
    public void ARollPencilEdit_IsPaintedWithin50Ms()
    {
        using var rig = new Rig();
        rig.StartRoll();
        using var roll = new RollFrame(rig);
        long start = rig.Sync!.TickOfBar(EditedBar) + QuarterTicks;
        var times = Measure(rig,
            _ => rig.Screen.Apply(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(start, QuarterTicks, QuarterTicks, NewNotePitch, null, null, NewNoteVelocity)], "Add note", RollGridTicks)),
            roll.ReadAndPaint, takesBack: true);
        Judge("Roll pencil edit", times);
    }

    [BudgetFact]
    public void ARollVelocityEdit_IsPaintedWithin50Ms()
    {
        using var rig = new Rig();
        rig.StartRoll();
        using var roll = new RollFrame(rig);
        var beats = rig.BeatsOf(EditedBar);
        var times = Measure(rig,
            run => rig.Screen.Apply(new SetVelocitiesCommand([.. beats.Select(beat => (beat, run % 2 == 0 ? SoftVelocity : LoudVelocity))])),
            roll.ReadAndPaint, takesBack: true);
        Judge("Roll velocity edit", times);
    }

    /// <summary>The roll side of an edit: the keeper reads the changed bars, then one frame of the roll is painted (8 bars and 48 pitches in view, as the roll benchmark does).</summary>
    private sealed class RollFrame : IDisposable
    {
        private readonly Rig rig;
        private readonly SKBitmap bitmap = new(RollWidth, RollHeight);
        private readonly SKCanvas canvas;
        private readonly RollViewport view = new() { Width = RollWidth, Height = RollHeight };

        public RollFrame(Rig rig)
        {
            this.rig = rig;
            canvas = new SKCanvas(bitmap);
            var model = rig.Sync!.Model!;
            view.SetSong(model.Time);
            view.BeatWidth = view.GridWidth / (RollWindowBars * BeatsPerBar);
            view.RowHeight = view.GridHeight / RollWindowPitches;
            view.ScrollTick = model.Time.BarStart(EditedBar);
            view.TopPitch = RollLowestPitch + RollWindowPitches - 1;
        }

        public void ReadAndPaint()
        {
            rig.Sync!.Refresh();
            var model = rig.Sync.Model!;
            var input = new RollPaintInput(model, view, RollColours.Dark, new HashSet<SelectedItem>(), RollGridTicks, RollRulerMarks.From(rig.Screen.Score));
            RollPainter.Paint(canvas, input);
        }

        public void Dispose()
        {
            canvas.Dispose();
            bitmap.Dispose();
        }
    }
}

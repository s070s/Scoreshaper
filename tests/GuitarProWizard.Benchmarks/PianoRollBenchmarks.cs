using AlphaTab.Model;
using BenchmarkDotNet.Attributes;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using SkiaSharp;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The piano-roll spike (PIANO-ROLL-SPEC 2.4): building the model of one track of the long stress song, and one frame
/// painted by the real RollPainter in software rendering (8 bars and 48 pitches in view, dark colours).
/// </summary>
[MemoryDiagnoser]
public class PianoRollBenchmarks : IDisposable
{
    private const string CaseName = "long-1000-bars-6-tracks";
    private const int FrameWidth = 1600;
    private const int FrameHeight = 800;
    private const int WindowBars = 8;
    private const int WindowPitches = 48;
    private const int FirstWindowBar = 400;
    private const int LowestWindowPitch = 36;
    private const int BeatsPerBar = 4;
    private const int GridStepTicks = 240;

    private Score score = null!;
    private RollModel model = null!;
    private RollPaintInput input = null!;
    private SKBitmap bitmap = null!;
    private SKCanvas canvas = null!;

    [GlobalSetup]
    public void LoadSong()
    {
        string alphaTex = StressSongs.Cases().Single(stressCase => stressCase.Name == CaseName).AlphaTex;
        score = ScoreReader.ImportAlphaTex(alphaTex);
        model = RollModel.Build(score, 0, 0);
        bitmap = new SKBitmap(FrameWidth, FrameHeight);
        canvas = new SKCanvas(bitmap);
        input = new RollPaintInput(model, WindowView(), RollColours.Dark, new HashSet<SelectedItem>(), GridStepTicks, RollRulerMarks.From(score));
    }

    [GlobalCleanup]
    public void Dispose()
    {
        canvas.Dispose();
        bitmap.Dispose();
        GC.SuppressFinalize(this);
    }

    [Benchmark]
    public RollModel BuildModel() => RollModel.Build(score, 0, 0);

    /// <summary>"Open" (BR-GF26): build the model of the track, then paint its first frame.</summary>
    [Benchmark]
    public int Open()
    {
        var openedModel = RollModel.Build(score, 0, 0);
        var openedInput = input with { Model = openedModel };
        RollPainter.Paint(canvas, openedInput);
        return bitmap.Width;
    }

    /// <summary>"Redraw" (BR-GF26): one frame of the model that is already built.</summary>
    [Benchmark]
    public int Redraw()
    {
        RollPainter.Paint(canvas, input);
        return bitmap.Width;
    }

    /// <summary>A view of the frame's size that shows WindowBars bars from FirstWindowBar and WindowPitches pitches from LowestWindowPitch.</summary>
    private RollViewport WindowView()
    {
        var view = new RollViewport { Width = FrameWidth, Height = FrameHeight };
        view.SetSong(model.Time);
        view.BeatWidth = view.GridWidth / (WindowBars * BeatsPerBar);
        view.RowHeight = view.GridHeight / WindowPitches;
        view.ScrollTick = model.Time.BarStart(FirstWindowBar);
        view.TopPitch = LowestWindowPitch + WindowPitches - 1;
        return view;
    }
}

using AlphaTab.Model;
using BenchmarkDotNet.Attributes;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using SkiaSharp;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The piano-roll spike (PIANO-ROLL-SPEC 2.4): building the model of one track of the long stress song, and one frame
/// with a stand-in painter (a rectangle per note and a line per beat) in software rendering.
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

    private Score score = null!;
    private RollModel model = null!;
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

    [Benchmark]
    public int DrawFrame()
    {
        var time = model.Time;
        long fromTick = time.BarStart(FirstWindowBar);
        long toTick = time.BarEnd(FirstWindowBar + WindowBars - 1);
        int highPitch = LowestWindowPitch + WindowPitches - 1;
        float pixelsPerTick = FrameWidth / (float)(toTick - fromTick);
        float rowHeight = FrameHeight / (float)WindowPitches;

        using var backgroundPaint = new SKPaint { Color = SKColors.White };
        using var gridPaint = new SKPaint { Color = SKColors.LightGray, StrokeWidth = 1 };
        using var notePaint = new SKPaint { Color = SKColors.SteelBlue, IsAntialias = false };
        canvas.DrawRect(0, 0, FrameWidth, FrameHeight, backgroundPaint);

        for (int bar = FirstWindowBar; bar < FirstWindowBar + WindowBars; bar++)
        {
            foreach (long beatTick in time.GridSteps(bar, time.BeatTicks(bar)))
            {
                float x = (beatTick - fromTick) * pixelsPerTick;
                canvas.DrawLine(x, 0, x, FrameHeight, gridPaint);
            }
        }

        int drawn = 0;
        foreach (var note in model.NotesIn(fromTick, toTick, LowestWindowPitch, highPitch))
        {
            float left = (note.Start - fromTick) * pixelsPerTick;
            float top = (highPitch - note.Pitch) * rowHeight;
            canvas.DrawRect(left, top, Math.Max(3f, note.SoundTicks * pixelsPerTick), rowHeight - 1, notePaint);
            drawn++;
        }

        return drawn;
    }
}

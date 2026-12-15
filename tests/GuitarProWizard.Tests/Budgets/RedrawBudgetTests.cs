using System.Diagnostics;
using System.Runtime.Versioning;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// Budget (owner 2026-12-15, SS-ED2-SPEED): after a mark is applied the Editor draws the changed line again in a median of 100 ms and at most 150 ms, on a 4-core
/// limited run, on the large band song (the 6-track, 1000-bar stress song, every track shown) that has every kind of mark: bends, harmonics, ghost, let ring, vibrato,
/// accents, lyrics, chord names, text, tremolo picking, whammy bar and section markers. The measured path is the edit through <see cref="EditorScreen.Apply"/> and the
/// bitmap of the window (<see cref="EditorScreen.Draw"/>); the drawing of the rest of the window (<see cref="EditorScreen.Settle"/>) is measured and written to the
/// output. Lyrics and chord names are the costly marks: when they miss the target the Editor draws fewer bars per step (<c>EditorPage.BarsPerStep</c>).
/// </summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class RedrawBudgetTests(ITestOutputHelper output)
{
    private const double MedianBudgetMilliseconds = 100;
    private const double WorstBudgetMilliseconds = 150;
    private const int FourCores = 0xF;
    private const int ViewWidth = 1400;
    private const int ViewHeight = 800;
    private const int EditedBar = 500;
    private const int Edits = 30;
    private const int SectionEvery = 8;
    private const int BendPeak = 4;
    private const int HarmonicFret = 12;
    private const int WhammyDip = -4;
    private const int TremoloMarks = 2;
    private const int MarkKinds = 6;
    private const int RandomSeed = 1;

    /// <summary>The large band song with every mark on every pitched track (drums keep their hits).</summary>
    private static Score BandWithAllMarks()
    {
        var score = BudgetSupport.ThousandBarScore();
        foreach (var master in score.MasterBars.Where(master => master.Index % SectionEvery == 0))
        {
            master.Section = new Section { Marker = "Part " + master.Index, Text = "" };
        }

        foreach (var track in score.Tracks.Where(track => !track.IsPercussion))
        {
            foreach (var bar in track.Staves[0].Bars)
            {
                MarkBar(bar, track.Index == 0);
            }
        }

        score.Finish(ScoreReader.CreateAlphaTabSettings()); // works out the bend types and the like, as a loaded song has them
        return score;
    }

    private static void MarkBar(Bar bar, bool withTextMarks)
    {
        var beats = bar.Voices[0].Beats;
        for (int index = 0; index < beats.Count; index++)
        {
            var beat = beats[index];
            if (withTextMarks)
            {
                beat.Lyrics = ["la"];
            }

            foreach (var note in beat.Notes)
            {
                MarkNote(note, index);
            }
        }

        if (withTextMarks && beats.Count > 0)
        {
            beats[0].Text = "riff";
            string chordId = $"budget:{bar.Index}";
            bar.Staff.AddChord(chordId, new Chord { Name = "Am", ShowDiagram = false });
            beats[0].ChordId = chordId;
            beats[^1].TremoloPicking = new TremoloPickingEffect { Marks = TremoloMarks };
            beats[^1].AddWhammyBarPoint(new BendPoint(0, 0));
            beats[^1].AddWhammyBarPoint(new BendPoint(30, WhammyDip));
            beats[^1].AddWhammyBarPoint(new BendPoint(60, 0));
        }
    }

    private static void MarkNote(Note note, int index)
    {
        switch (index % MarkKinds)
        {
            case 0:
                note.AddBendPoint(new BendPoint(0, 0));
                note.AddBendPoint(new BendPoint(30, BendPeak));
                note.AddBendPoint(new BendPoint(60, BendPeak));
                break;
            case 1:
                note.HarmonicType = HarmonicType.Natural;
                note.HarmonicValue = HarmonicFret;
                break;
            case 2:
                note.IsGhost = true;
                break;
            case 3:
                note.IsLetRing = true;
                break;
            case 4:
                note.Vibrato = VibratoType.Slight;
                break;
            default:
                note.Accentuated = AccentuationType.Normal;
                break;
        }
    }

    private static double Median(List<double> times)
    {
        var sorted = times.Order().ToList();
        return sorted[sorted.Count / 2];
    }

    [BudgetFact]
    [SupportedOSPlatform("windows")]
    public void ARedrawAfterAMark_TakesAMedianOf100MsAndAtMost150Ms_OnFourCores()
    {
        BudgetSupport.UseNormalPriority();
        var process = Process.GetCurrentProcess();
        var allCores = process.ProcessorAffinity;
        process.ProcessorAffinity = (IntPtr)FourCores;
        try
        {
            using var screen = new EditorScreen(new EditorSong(BandWithAllMarks(), "", SongPlace.New, [], []));
            screen.SetViewport(ViewWidth, ViewHeight, 1);
            screen.SetTracks(Enumerable.Range(0, screen.Score.Tracks.Count));
            screen.ScrollToBar(EditedBar);
            screen.Draw().Dispose();
            var random = new Random(RandomSeed);
            var muted = new HashSet<int>();
            var redrawTimes = new List<double>();
            var settleTimes = new List<double>();
            for (int edit = -BudgetSupport.WarmUps; edit < Edits; edit++)
            {
                int bar = screen.Placed[random.Next(screen.Placed.Count)].Line.FirstBar;
                var beat = screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0];
                var items = new List<SelectedItem> { new(BeatPosition.Of(beat), null) };
                bool turnOn = muted.Add(bar); // a bar edited again turns its mark off, so every edit changes something
                if (!turnOn)
                {
                    muted.Remove(bar);
                }

                EditResult result = EditResult.Refused("not run");
                double redraw = BudgetSupport.Milliseconds(() =>
                {
                    result = screen.Apply(new PalmMuteCommand(items, turnOn));
                    screen.Draw().Dispose();
                });
                double settle = BudgetSupport.Milliseconds(() => screen.Settle());
                Assert.True(result.Success, result.Message);
                if (edit >= 0)
                {
                    redrawTimes.Add(redraw);
                    settleTimes.Add(settle);
                }
            }

            output.WriteLine($"{screen.Score.Tracks.Count} tracks, {screen.Score.MasterBars.Count} bars, {screen.Placed.Count} lines in view");
            output.WriteLine(BudgetSupport.Line("Redraw after a mark", redrawTimes));
            output.WriteLine(BudgetSupport.Line("Settle the window after it", settleTimes));
            Assert.True(Median(redrawTimes) < MedianBudgetMilliseconds, $"Redraw after a mark: median {Median(redrawTimes):0.0} ms is not under {MedianBudgetMilliseconds:0} ms.");
            Assert.True(redrawTimes.Max() < WorstBudgetMilliseconds, $"Redraw after a mark: worst {redrawTimes.Max():0.0} ms is not under {WorstBudgetMilliseconds:0} ms.");
        }
        finally
        {
            process.ProcessorAffinity = allCores;
        }
    }
}

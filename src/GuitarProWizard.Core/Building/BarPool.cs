using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Hands out bars for building parts. alphaTab has no clone, so each bar object can go into one part only;
/// the second use of a bar loads another fresh copy of the song.
/// Facts needed after bars are moved (bar info, markers, note counts) are read once at creation.
/// </summary>
public sealed class BarPool
{
    private readonly ScoreSource source;
    private readonly List<Score> copies = [];
    private readonly Dictionary<int, int> barUses = [];

    public BarPool(ScoreSource source, Score? firstCopy = null)
    {
        this.source = source;
        Template = firstCopy ?? source.LoadFresh();
        copies.Add(Template);
        BarInfos = BarInfoReader.Read(Template);
        Sections = Template.MasterBars.Select(masterBar => masterBar.Section).ToList();
        NoteCounts = Template.Tracks.Select(CountNotesPerBar).ToList();
        SoundsAtBarStart = Template.Tracks.Select(SoundCarrier.ReadSoundsAtBarStarts).ToList();
        RepeatBlocks = Analysis.RepeatBlockFinder.Find(BarInfos);
        HasJumps = Template.MasterBars.Any(masterBar => masterBar.Directions != null && masterBar.Directions.Any());
    }

    /// <summary>First copy: use it for song info and track settings, never for bars after building started.</summary>
    public Score Template { get; }

    public IReadOnlyList<BarInfo> BarInfos { get; }

    public IReadOnlyList<Section?> Sections { get; }

    /// <summary>NoteCounts[track][bar] = notes in that bar of that track (all staves and voices).</summary>
    public IReadOnlyList<int[]> NoteCounts { get; }

    /// <summary>SoundsAtBarStart[track][bar] = instrument, volume and pan changes in effect when the bar starts.</summary>
    public IReadOnlyList<Dictionary<AutomationType, double>[]> SoundsAtBarStart { get; }

    /// <summary>The song's repeat blocks, which say where a repeat without a start sign begins.</summary>
    public IReadOnlyList<Analysis.RepeatBlock> RepeatBlocks { get; }

    /// <summary>True when the song has D.C./D.S./Coda style jumps.</summary>
    public bool HasJumps { get; }

    public int BarCount => BarInfos.Count;

    public int CopiesLoaded => copies.Count;

    /// <summary>Returns the song copy whose bar barIndex is still unused.</summary>
    public Score TakeCopyFor(int barIndex)
    {
        int use = barUses.GetValueOrDefault(barIndex);
        barUses[barIndex] = use + 1;
        while (copies.Count <= use)
        {
            copies.Add(source.LoadFresh());
        }

        // Bars are about to be moved out, so this copy no longer equals its source bytes.
        ScoreCopier.ForgetSourceBytes(copies[use]);
        return copies[use];
    }

    public int CountNotes(IReadOnlyList<int> bars, IReadOnlyList<int> trackIndexes)
    {
        int total = 0;
        foreach (int trackIndex in trackIndexes)
        {
            foreach (int barIndex in bars)
            {
                total += NoteCounts[trackIndex][barIndex];
            }
        }

        return total;
    }

    private static int[] CountNotesPerBar(Track track)
    {
        int barCount = track.Score.MasterBars.Count;
        var counts = new int[barCount];
        foreach (var staff in track.Staves)
        {
            for (int barIndex = 0; barIndex < barCount && barIndex < staff.Bars.Count; barIndex++)
            {
                counts[barIndex] += ScoreFacts.CountNotes(staff.Bars[barIndex]);
            }
        }

        return counts;
    }
}

public static class ScoreFacts
{
    public static int CountNotes(Bar bar)
    {
        int count = 0;
        foreach (var voice in bar.Voices)
        {
            foreach (var beat in voice.Beats)
            {
                count += beat.Notes.Count;
            }
        }

        return count;
    }

    public static int CountNotes(Score score)
    {
        int count = 0;
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                foreach (var bar in staff.Bars)
                {
                    count += CountNotes(bar);
                }
            }
        }

        return count;
    }
}

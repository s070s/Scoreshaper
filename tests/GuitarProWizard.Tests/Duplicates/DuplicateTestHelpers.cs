using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Duplicates;

/// <summary>Builds music and song analyses by hand for the Pattern and duplicate tests.</summary>
public static class DuplicateTestHelpers
{
    public const int QuarterTicks = BeatChunker.TicksPerQuarter;

    public static MatchSettings Settings(int minimumBars = 1, int maximumBars = 4) => new()
    {
        MinimumPatternBars = minimumBars,
        MaximumPatternBars = maximumBars,
    };

    /// <summary>Music of track 0 of a score (Exact compare fills techniques).</summary>
    public static SongMusic ReadMusic(Score score, MatchSettings match) => MusicReader.Read(score, [0], match.Compare);

    /// <summary>Bar = four quarter notes of the given pitch (or one technique per note); empty array = rest bar.</summary>
    public static BarMusic QuarterBar(int pitch, string technique = "")
    {
        var notes = Enumerable.Range(0, 4)
            .Select(beat => new NoteEvent(beat * QuarterTicks, QuarterTicks, pitch, technique))
            .ToList();
        return new BarMusic(notes);
    }

    public static BarMusic RestBar() => new([]);

    public static TrackMusic Track(int trackIndex, bool isDrums, params BarMusic[] bars) => new()
    {
        TrackIndex = trackIndex,
        Name = "Track " + trackIndex,
        IsDrums = isDrums,
        Bars = bars,
    };

    public static SongMusic Song(params TrackMusic[] tracks) =>
        new() { Tracks = tracks, BarCount = tracks[0].Bars.Count, Meters = [.. Enumerable.Repeat((4, 4), tracks[0].Bars.Count)] };

    /// <summary>Analysis of track 0 with Patterns found by PatternFinder and repeat blocks given by hand.</summary>
    public static SongAnalysis Analysis(Score score, MatchSettings match, params RepeatBlock[] repeatBlocks)
    {
        var music = ReadMusic(score, match);
        return new SongAnalysis
        {
            Bars = BarInfoReader.Read(score),
            AnalysisMusic = music,
            OutputMusic = music,
            EmptyBars = EmptyBarFinder.Find(music),
            EmptyInOutputTracks = EmptyBarFinder.Find(music),
            RepeatBlocks = [.. repeatBlocks],
            Patterns = PatternFinder.Find(music, match),
            Comparer = new PatternMatcher(music, match),
        };
    }
}

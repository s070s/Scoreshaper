using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Proves a tidied sheet copy still holds exactly the part's music: the same tracks, staves, bars and time signatures,
/// and every note with the same start, string, fret, pitch (or drum sound) and tie. A note may only get longer when
/// "close small gaps" is on, by at most the gap limit.
/// </summary>
public static class SheetVerifier
{
    internal readonly record struct NoteFact(int Track, int Staff, int Bar, int Voice, int Start, int String, int Fret, int Pitch, int Drum, bool TiedIn, int Length);

    /// <summary>What a score holds, recorded before the sheet copy is tidied (so the part is loaded only once).</summary>
    public sealed class Snapshot
    {
        internal List<NoteFact> Notes { get; init; } = [];
        internal List<(double Numerator, double Denominator)> TimeSignatures { get; init; } = [];
        internal List<int> StavesPerTrack { get; init; } = [];
    }

    public static Snapshot Record(Score score) => new()
    {
        Notes = Facts(score),
        TimeSignatures = [.. score.MasterBars.Select(bar => (bar.TimeSignatureNumerator, bar.TimeSignatureDenominator))],
        StavesPerTrack = [.. score.Tracks.Select(track => track.Staves.Count)],
    };

    /// <summary>"" when the copy matches the original, otherwise what differs.</summary>
    public static string Compare(Score original, Score copy, SheetGapLimit gapLimit) => Compare(Record(original), copy, gapLimit);

    /// <summary>"" when the tidied copy still holds what was recorded, otherwise what differs.</summary>
    public static string Compare(Snapshot before, Score copy, SheetGapLimit gapLimit)
    {
        var after = Record(copy);
        string layout = CompareLayout(before, after);
        if (layout.Length > 0)
        {
            return layout;
        }

        if (before.Notes.Count != after.Notes.Count)
        {
            return $"{before.Notes.Count} notes in the part, {after.Notes.Count} on the sheet";
        }

        int longestGrowth = SheetCleaner.GapTicks(gapLimit);
        for (int index = 0; index < before.Notes.Count; index++)
        {
            string problem = CompareNote(before.Notes[index], after.Notes[index], longestGrowth);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    private static string CompareLayout(Snapshot before, Snapshot after)
    {
        if (before.TimeSignatures.Count != after.TimeSignatures.Count || before.StavesPerTrack.Count != after.StavesPerTrack.Count)
        {
            return "the number of bars or tracks changed";
        }

        for (int bar = 0; bar < before.TimeSignatures.Count; bar++)
        {
            if (before.TimeSignatures[bar] != after.TimeSignatures[bar])
            {
                return $"the time signature of bar {bar + 1} changed";
            }
        }

        for (int track = 0; track < before.StavesPerTrack.Count; track++)
        {
            if (before.StavesPerTrack[track] != after.StavesPerTrack[track])
            {
                return $"the staves of track {track + 1} changed";
            }
        }

        return "";
    }
    private static string CompareNote(NoteFact before, NoteFact after, int longestGrowth)
    {
        if (before with { Length = 0 } != after with { Length = 0 })
        {
            return $"a note in bar {before.Bar + 1} of track {before.Track + 1} moved or changed";
        }

        int growth = after.Length - before.Length;
        if (growth != 0 && (growth < 0 || growth > longestGrowth))
        {
            return $"a note in bar {before.Bar + 1} of track {before.Track + 1} changed its length";
        }

        return "";
    }

    /// <summary>Every note in a fixed order (track, staff, bar, voice, start, string, pitch).</summary>
    private static List<NoteFact> Facts(Score score)
    {
        var facts = new List<NoteFact>();
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                foreach (var bar in staff.Bars)
                {
                    int barStart = (int)bar.MasterBar.Start;
                    foreach (var voice in bar.Voices)
                    {
                        foreach (var beat in voice.Beats)
                        {
                            foreach (var note in beat.Notes)
                            {
                                facts.Add(new NoteFact((int)track.Index, (int)staff.Index, (int)bar.Index, (int)voice.Index,
                                    barStart + (int)beat.PlaybackStart, (int)note.String, (int)note.Fret,
                                    note.IsPercussion ? 0 : (int)note.RealValue, note.IsPercussion ? (int)note.PercussionArticulation : -1,
                                    note.IsTieDestination, (int)beat.PlaybackDuration));
                            }
                        }
                    }
                }
            }
        }

        return [.. facts.OrderBy(fact => fact.Track).ThenBy(fact => fact.Staff).ThenBy(fact => fact.Bar).ThenBy(fact => fact.Voice)
            .ThenBy(fact => fact.Start).ThenBy(fact => fact.String).ThenBy(fact => fact.Pitch).ThenBy(fact => fact.Drum)];
    }
}

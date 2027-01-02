using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>Why a phrase begins at a note.</summary>
public enum PhraseSign
{
    TrackStart,
    Section,

    /// <summary>A rest of a whole bar or more.</summary>
    LongRest,
    Rest,
    LongNote,
    Leap,
    RepeatedRun,
    SlurEnd,
    BarLine,
}

/// <summary>A note that a phrase could begin with.</summary>
/// <param name="Row">The row of its highest note.</param>
/// <param name="Strength">How much speaks for it, the sum of its signs.</param>
/// <param name="IsFixed">True at a section, after a long rest and at the start of the track: a phrase begins here in any case.</param>
internal sealed record PhraseGap(int Row, int Start, double Strength, IReadOnlyList<PhraseSign> Signs, bool IsFixed);

/// <summary>Gives every gap between two notes of a track a strength. No sign is enough alone; those that come together at the end of a phrase add up.</summary>
internal static class PhraseSigns
{
    /// <summary>A rest of half a measure or more; a shorter one counts for less.</summary>
    private const double RestWeight = 0.6;

    private const double LongNoteWeight = 0.4;
    private const double LeapWeight = 0.2;
    private const double RepeatedRunWeight = 0.3;
    private const double SlurEndWeight = 0.1;
    private const double BarLineWeight = 0.1;

    private const int ShortestRest = MapRuler.TicksPerWhole / 8;
    private const int LongNoteTimes = 2;
    private const int Fifth = 7;
    private const int RunLength = 4;

    public static List<PhraseGap> Read(NoteTable table, int track, SongMap map)
    {
        var starts = TrackStarts.Read(table).Where(start => table.Value(NoteProperty.Track, start.First) == track).ToList();
        // Drums have no melody, and so has a track of muted notes only.
        if (!starts.Any(start => table.Value(NoteProperty.Pitch, start.Highest) != NoteTable.None))
        {
            return [];
        }

        var view = new TrackView(table, starts);
        var sections = map.Sections.Select(section => section.Bar).ToHashSet();
        var repeats = RepeatedRuns(view);
        var gaps = new List<PhraseGap>(starts.Count);
        for (int index = 0; index < starts.Count; index++)
        {
            gaps.Add(GapAt(view, index, sections, repeats));
        }

        return gaps;
    }

    private static PhraseGap GapAt(TrackView track, int index, HashSet<int> sections, HashSet<int> repeats)
    {
        int row = track.Row(index);
        var signs = new List<PhraseSign>();
        double strength = 0;
        void Note(PhraseSign sign, double weight, bool isThere)
        {
            if (isThere)
            {
                signs.Add(sign);
                strength += weight;
            }
        }

        bool isNewBar = index == 0 || track.BarStart(index) > track.BarStart(index - 1);
        Note(PhraseSign.TrackStart, 1, index == 0);
        Note(PhraseSign.Section, 1, isNewBar && track.PassesSection(index, sections));
        Note(PhraseSign.LongRest, 1, index > 0 && track.Starts[index].BeginsLine);
        bool isFixed = signs.Count > 0;
        if (index > 0)
        {
            int rest = track.Start(index) - track.SoundsUntil(index - 1);
            double restShare = Math.Min(1, 2.0 * rest / track.Measure(index));
            Note(PhraseSign.Rest, RestWeight * restShare, rest >= ShortestRest);
            Note(PhraseSign.LongNote, LongNoteWeight, track.Length(index - 1) >= LongNoteTimes * track.UsualLength && track.Length(index - 1) > track.Length(index));
            Note(PhraseSign.Leap, LeapWeight, Math.Abs(track.Step(index)) >= Fifth);
            Note(PhraseSign.RepeatedRun, RepeatedRunWeight, repeats.Contains(index));
            Note(PhraseSign.SlurEnd, SlurEndWeight, track.IsSlurred(index - 1) && !track.IsSlurred(index));
        }

        Note(PhraseSign.BarLine, BarLineWeight, track.PlaceInBar(index) == 0);
        return new PhraseGap(row, track.Start(index), strength, signs, isFixed);
    }

    /// <summary>
    /// The notes at which a run of steps and lengths begins that was there before: what stood in front of it is another note, or the earlier one was such a
    /// start too. A figure that comes back within a measure is a pattern, not the start of something.
    /// </summary>
    private static HashSet<int> RepeatedRuns(TrackView track)
    {
        var found = new HashSet<int>();
        var earlier = new Dictionary<string, SeenRun>();
        for (int index = 0; index + RunLength < track.Count; index++)
        {
            string run = string.Join(' ', Enumerable.Range(index, RunLength).Select(track.StepAndTime));
            string before = index == 0 ? "" : track.StepAndTime(index - 1);
            bool isStart = index == 0;
            if (earlier.TryGetValue(run, out var seen))
            {
                bool isFarEnough = track.Start(index) - seen.LastStart >= track.Measure(index);
                isStart = isFarEnough && (seen.WasStart || seen.Before != before);
                if (isStart)
                {
                    found.Add(index);
                }
            }

            earlier[run] = new SeenRun(track.Start(index), before, isStart || (seen?.WasStart ?? false));
        }

        return found;
    }

    private sealed record SeenRun(int LastStart, string Before, bool WasStart);

    /// <summary>The starts of one track with what is asked of them.</summary>
    private sealed class TrackView
    {
        private readonly NoteTable table;
        private readonly int[] soundsUntil;

        public TrackView(NoteTable table, List<TrackStart> starts)
        {
            this.table = table;
            Starts = starts;
            soundsUntil = new int[starts.Count];
            int latest = 0;
            for (int index = 0; index < starts.Count; index++)
            {
                for (int row = starts[index].First; row < starts[index].End; row++)
                {
                    latest = Math.Max(latest, table.Value(NoteProperty.Start, row) + table.Value(NoteProperty.Length, row));
                }

                soundsUntil[index] = latest;
            }

            int[] lengths = [.. Enumerable.Range(0, starts.Count).Select(Length).Order()];
            UsualLength = lengths[lengths.Length / 2];
        }

        public List<TrackStart> Starts { get; }

        public int Count => Starts.Count;

        /// <summary>The median of the lengths.</summary>
        public int UsualLength { get; }

        public int Row(int index) => Starts[index].Highest;

        public int Start(int index) => table.Value(NoteProperty.Start, Row(index));

        public int Length(int index) => table.Value(NoteProperty.Length, Row(index));

        public int PlaceInBar(int index) => table.Value(NoteProperty.PlaceInBar, Row(index));

        public int BarStart(int index) => Start(index) - PlaceInBar(index);

        public int Measure(int index) => TrackStarts.MeasureTicks(table, Row(index));

        public int SoundsUntil(int index) => soundsUntil[index];

        /// <summary>The first note of a hammer-on or pull-off has the mark and the last one too.</summary>
        public bool IsSlurred(int index) => ((NoteTechnique)table.Value(NoteProperty.Technique, Row(index))).HasFlag(NoteTechnique.HammerOnOrPullOff);

        /// <summary>Semitones from the note before; 0 when one of the two has no pitch.</summary>
        public int Step(int index)
        {
            int from = table.Value(NoteProperty.Pitch, Row(index - 1));
            int to = table.Value(NoteProperty.Pitch, Row(index));
            return from == NoteTable.None || to == NoteTable.None ? 0 : to - from;
        }

        /// <summary>What lies between this note and the next one.</summary>
        public string StepAndTime(int index) => $"{Step(index + 1)}/{Start(index + 1) - Start(index)}";

        /// <summary>True when a section begins in the bar of this note or in a bar since the note before it.</summary>
        public bool PassesSection(int index, HashSet<int> sections)
        {
            int bar = table.Value(NoteProperty.Bar, Row(index));
            int barBefore = index == 0 ? bar - 1 : table.Value(NoteProperty.Bar, Row(index - 1));
            bool goesOn = bar > barBefore;
            return goesOn ? sections.Any(section => section > barBefore && section <= bar) : sections.Contains(bar);
        }
    }
}

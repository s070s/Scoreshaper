using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Notes of different voices that hold the same string at the same time, by their written times; grace notes are left out. Read by the Song check and by both
/// merges of tracks, which put voices on one staff that were written without looking at each other.
/// </summary>
internal static class SharedStrings
{
    private const int MostBarsNamed = 8;
    private const int SameTime = 1;

    /// <summary>Two such notes; <paramref name="Earlier"/> starts first (at the same start: it is in the lower voice).</summary>
    public sealed record Pair(Note Earlier, Note Later, bool StartTogether);

    private sealed record Timed(Note Note, double Start, double End);

    public static List<Pair> Overlaps(Staff staff)
    {
        var pairs = new List<Pair>();
        if (!staff.IsStringed)
        {
            return pairs;
        }

        var sounding = new Dictionary<int, List<Timed>>();
        foreach (var current in InTimeOrder(staff))
        {
            int stringNumber = (int)current.Note.String;
            if (!sounding.TryGetValue(stringNumber, out var onString))
            {
                onString = [];
                sounding[stringNumber] = onString;
            }

            onString.RemoveAll(other => other.End <= current.Start + SameTime);
            int voice = (int)current.Note.Beat.Voice.Index;
            pairs.AddRange(onString.Where(other => (int)other.Note.Beat.Voice.Index != voice)
                .Select(other => new Pair(other.Note, current.Note, current.Start - other.Start <= SameTime)));
            onString.Add(current);
        }

        return pairs;
    }

    /// <summary>What a merge says about the voices it put on the staff: none, one or two sentences.</summary>
    public static List<string> MergeSentences(Staff staff, IReadOnlySet<Voice> joined)
    {
        var pairs = Overlaps(staff).Where(pair => joined.Contains(pair.Earlier.Beat.Voice) || joined.Contains(pair.Later.Beat.Voice)).ToList();
        var clashes = pairs.Where(pair => pair.Earlier.Fret != pair.Later.Fret).Select(pair => pair.Later).Distinct().ToList();
        var twins = pairs.Where(pair => pair.StartTogether && pair.Earlier.Fret == pair.Later.Fret)
            .Select(pair => joined.Contains(pair.Later.Beat.Voice) ? pair.Later : pair.Earlier).Distinct().Count();

        var sentences = new List<string>();
        if (clashes.Count > 0)
        {
            sentences.Add(ClashSentence(clashes));
        }

        if (twins > 0)
        {
            sentences.Add(twins == 1 ? "1 note is played by both tracks." : $"{twins} notes are played by both tracks.");
        }

        return sentences;
    }

    private static string ClashSentence(List<Note> clashes)
    {
        var bars = clashes.Select(note => (int)note.Beat.Voice.Bar.Index + 1).Distinct().Order().ToList();
        string list = (bars.Count == 1 ? "bar " : "bars ") + string.Join(", ", bars.Take(MostBarsNamed)) + (bars.Count > MostBarsNamed ? " …" : "");
        return clashes.Count == 1
            ? $"1 note shares a string with another voice ({list}). Check song lists it."
            : $"{clashes.Count} notes share a string with another voice ({list}). Check song lists them.";
    }

    private static List<Timed> InTimeOrder(Staff staff) =>
        [.. staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.GraceType == GraceType.None)
            .SelectMany(TimedNotes).OrderBy(timed => timed.Start).ThenBy(timed => (int)timed.Note.Beat.Voice.Index)];

    private static IEnumerable<Timed> TimedNotes(Beat beat)
    {
        double barStart = beat.Voice.Bar.MasterBar.Start;
        var (start, end) = TupletTime.WrittenSpan(beat);
        return beat.Notes.Where(note => note.IsStringed).Select(note => new Timed(note, barStart + start, barStart + end));
    }
}

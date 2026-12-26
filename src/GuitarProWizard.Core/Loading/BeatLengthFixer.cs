using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader gives a beat a fixed length (OverrideDisplayDuration) that wins over its note value, dots and tuplet, and writes a pause as one empty
/// 256th with the pause's length. A Guitar Pro file has no such field, and no edit command changes it. So after reading, every beat gets a note value, dots and
/// tuplet that give its length (several beats when no single one does), and the fixed length is taken off.
/// </summary>
public static class BeatLengthFixer
{
    // alphaTab counts tuplet lengths in whole ticks or fractions of them; a difference of one tick is the same length.
    private const double SlackTicks = 1;
    private const double TicksPerWholeNote = 3840;

    // A file with coarse divisions rounds the notes of a tuplet; they keep their written value when they are this close to it.
    private const double TupletRoundingShare = 0.1;

    private static readonly (int Notes, int InTimeOf)[] Tuplets = [(1, 1), (3, 2), (5, 4), (6, 4), (7, 4), (9, 8), (10, 8), (11, 8), (12, 8), (13, 8)];

    private static readonly Duration[] Values =
    [
        Duration.DoubleWhole, Duration.Whole, Duration.Half, Duration.Quarter, Duration.Eighth, Duration.Sixteenth,
        Duration.ThirtySecond, Duration.SixtyFourth, Duration.OneHundredTwentyEighth, Duration.TwoHundredFiftySixth,
    ];

    private sealed record Length(BeatLength Value, double Ticks);

    /// <summary>For each tuplet (the first is none) the lengths it can write, longest first; only plain notes take dots.</summary>
    private static readonly List<List<Length>> Families = Tuplets.Select(LengthsOf).ToList();

    public static void Fix(Score score)
    {
        var voices = Building.ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices)
            .Where(voice => voice.Beats.Any(beat => beat.OverrideDisplayDuration.HasValue))
            .ToList();
        if (voices.Count == 0)
        {
            return;
        }

        voices.ForEach(FixVoice);
        score.Finish(ScoreReader.CreateAlphaTabSettings());
    }

    /// <summary>
    /// Splits a finished beat at the places (ticks from its start, in rising order) and returns the beat that starts at each place; null when the beat cannot be
    /// split there, as inside a triplet. The caller finishes the song again.
    /// </summary>
    internal static List<Beat>? Cut(Beat beat, IReadOnlyList<double> places)
    {
        double[] ends = [.. places, beat.DisplayDuration];
        var parts = ends.Select((end, index) => LengthsFor(end - (index == 0 ? 0 : ends[index - 1]))).ToList();
        if (beat.HasTuplet || parts.Exists(part => part.Count == 0 || part.Exists(length => length.TupletNumerator != 1)))
        {
            return null;
        }

        var voice = beat.Voice;
        var beats = voice.Beats.ToList();
        int position = beats.IndexOf(beat);
        var lengths = parts.SelectMany(part => part).ToList();
        var pieces = beat.Notes.Count == 0 ? SplitPause(beat, lengths) : SplitNotes(beat, lengths);
        beats.RemoveAt(position);
        beats.InsertRange(position, pieces);
        ReplaceBeats(voice, beats);

        var starts = new List<Beat>();
        int first = 0;
        foreach (var part in parts.SkipLast(1))
        {
            first += part.Count;
            starts.Add(pieces[first]);
        }

        return starts;
    }

    private static void FixVoice(Voice voice)
    {
        var beats = voice.Beats.ToList();
        // A pause shorter than a tick is only a rounding left over of the reader; it goes when the voice keeps another beat.
        if (beats.Any(beat => !IsRoundingRest(beat)))
        {
            beats.RemoveAll(IsRoundingRest);
        }

        ReplaceBeats(voice, beats.SelectMany(PiecesOf).ToList());
    }

    private static void ReplaceBeats(Voice voice, List<Beat> beats)
    {
        voice.Beats.Clear();
        foreach (var piece in beats)
        {
            // alphaTab links the beats again while it finishes; an old link could point at a beat that is gone.
            piece.PreviousBeat = null;
            piece.NextBeat = null;
            voice.AddBeat(piece);
        }
    }

    private static bool IsRoundingRest(Beat beat) => beat.Notes.Count == 0 && beat.OverrideDisplayDuration < SlackTicks;

    /// <summary>The beat with its written length, or the beats that take its place.</summary>
    private static List<Beat> PiecesOf(Beat beat)
    {
        if (beat.OverrideDisplayDuration is not { } ticks)
        {
            return [beat];
        }

        // A whole rest that is alone in its voice fills the bar, whatever its length says. The reader makes every rest without a type such a whole rest.
        bool fillsBar = beat.IsFullBarRest;
        beat.OverrideDisplayDuration = null;
        if (fillsBar || HasWrittenLength(beat, ticks))
        {
            return [beat];
        }

        var lengths = LengthsFor(ticks);
        if (lengths.Count == 0)
        {
            return [beat];
        }

        return beat.Notes.Count == 0 ? SplitPause(beat, lengths) : SplitNotes(beat, lengths);
    }

    private static bool HasWrittenLength(Beat beat, double ticks)
    {
        double plain = TicksOf(beat.Duration, (int)beat.Dots);
        if (!beat.HasTuplet)
        {
            return Math.Abs(ticks - plain) <= SlackTicks;
        }

        double written = plain * beat.TupletDenominator / beat.TupletNumerator;
        double slack = beat.Notes.Count > 0 ? written * TupletRoundingShare : SlackTicks;
        return Math.Abs(ticks - written) <= Math.Max(slack, SlackTicks);
    }

    private static double TicksOf(Duration duration, int dots)
    {
        // A negative value counts whole notes (a double whole is -2).
        double ticks = duration > 0 ? TicksPerWholeNote / (int)duration : TicksPerWholeNote * -(int)duration;
        return ticks * (2 - Math.Pow(0.5, dots));
    }

    private static List<Length> LengthsOf((int Notes, int InTimeOf) tuplet)
    {
        int mostDots = tuplet.Notes == 1 ? 2 : 0;
        return Values
            .SelectMany(value => Enumerable.Range(0, mostDots + 1).Select(dots =>
                new Length(new BeatLength(value, dots, tuplet.Notes, tuplet.InTimeOf), TicksOf(value, dots) * tuplet.InTimeOf / tuplet.Notes)))
            .OrderByDescending(length => length.Ticks)
            .ToList();
    }

    /// <summary>
    /// The written lengths that add up to <paramref name="ticks"/> to less than a tick: one value if there is one, else plain values until the rest of the time
    /// can be written in one kind of tuplet. Empty when the time is shorter than the shortest value.
    /// </summary>
    private static List<BeatLength> LengthsFor(double ticks)
    {
        var single = Families.SelectMany(family => family).FirstOrDefault(length => Math.Abs(length.Ticks - ticks) < SlackTicks);
        if (single is not null)
        {
            return [single.Value];
        }

        var lengths = new List<BeatLength>();
        double left = ticks;
        while (left >= SlackTicks)
        {
            var exact = Families.Select(family => Fill(left, family)).FirstOrDefault(filled => filled.Left < SlackTicks);
            if (exact.Lengths is not null)
            {
                return [.. lengths, .. exact.Lengths];
            }

            var largest = Families.Select(family => family.Find(length => length.Ticks <= left)).FirstOrDefault(length => length is not null);
            if (largest is null)
            {
                break;
            }

            lengths.Add(largest.Value);
            left -= largest.Ticks;
        }

        return lengths;
    }

    /// <summary>Takes the longest lengths of one family that still fit, and says how much time is left.</summary>
    private static (List<BeatLength> Lengths, double Left) Fill(double ticks, List<Length> family)
    {
        var lengths = new List<BeatLength>();
        double left = ticks;
        while (family.Find(length => length.Ticks < left + SlackTicks) is { } next)
        {
            lengths.Add(next.Value);
            left -= next.Ticks;
        }

        return (lengths, left);
    }

    private static void Write(Beat beat, BeatLength length)
    {
        beat.Duration = length.Duration;
        beat.Dots = length.Dots;
        beat.TupletNumerator = length.TupletNumerator;
        beat.TupletDenominator = length.TupletDenominator;
    }

    /// <summary>The pause as beats of real lengths; the first is the old beat, so its text and marks stay at its start.</summary>
    private static List<Beat> SplitPause(Beat beat, List<BeatLength> lengths)
    {
        var pieces = lengths.Skip(1).Select(_ => new Beat { IsEmpty = beat.IsEmpty, Dynamics = beat.Dynamics }).Prepend(beat).ToList();
        for (int index = 0; index < pieces.Count; index++)
        {
            Write(pieces[index], lengths[index]);
        }

        return pieces;
    }

    /// <summary>The note or chord as tied beats; text, chord name, tempo and the like stay on the first, the slide or hammer-on into the next note goes to the last.</summary>
    private static List<Beat> SplitNotes(Beat beat, List<BeatLength> lengths)
    {
        var pieces = lengths.Skip(1).Select(_ => TiedCopy(beat)).Prepend(beat).ToList();
        for (int index = 0; index < pieces.Count; index++)
        {
            Write(pieces[index], lengths[index]);
        }

        if (pieces.Count == 1)
        {
            return pieces;
        }

        foreach (var note in pieces.SkipLast(1).SelectMany(piece => piece.Notes))
        {
            note.IsHammerPullOrigin = false;
            note.SlideOutType = SlideOutType.None;
        }

        // A tie that went on from the old beat now starts at the last piece; alphaTab finds it again.
        foreach (var note in beat.Notes.Where(note => note.TieDestination is not null))
        {
            note.TieDestination!.TieOrigin = null;
            note.TieDestination = null;
        }

        return pieces;
    }

    private static Beat TiedCopy(Beat source)
    {
        var copy = BeatSnapshot.Copy(source);
        copy.OverrideDisplayDuration = null;
        copy.Automations.Clear();
        copy.Text = null;
        copy.ChordId = null;
        copy.Lyrics = null;
        copy.BrushType = BrushType.None;
        foreach (var note in copy.Notes)
        {
            note.IsTieDestination = true;
            note.TieOrigin = null;
            note.TieDestination = null;
            note.SlideInType = SlideInType.None;
            note.BendType = BendType.None;
            note.BendPoints?.Clear();
            note.MaxBendPoint = null;
        }

        return copy;
    }
}

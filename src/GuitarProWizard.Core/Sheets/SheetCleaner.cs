using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Makes a sheet copy of a part easy to read: no voices of only rests, no strings of tiny rests, and (when asked) no
/// tiny gaps after notes. Only rests change; every note keeps its start, string, fret and pitch (SheetVerifier proves it).
/// </summary>
public static class SheetCleaner
{
    private const int ThirtySecondTicks = MeterGrid.QuarterTicks / 8;
    private const int SixteenthTicks = MeterGrid.QuarterTicks / 4;

    public static void Clean(Score score, SheetSettings sheet)
    {
        var bars = ScoreFacts.AllBars(score).ToList();
        foreach (var bar in bars)
        {
            if (sheet.HideEmptyVoices)
            {
                HideRestOnlyVoices(bar);
            }

            if (!CanRewrite(bar))
            {
                continue;
            }

            foreach (var voice in bar.Voices.Where(HasMusic))
            {
                if (sheet.CloseGaps != SheetGapLimit.Off)
                {
                    CloseGaps(voice, GapTicks(sheet.CloseGaps));
                }

                if (sheet.TidyRests)
                {
                    TidyRests(voice);
                }
            }
        }

        ScoreFacts.FinishChanges(score);
    }

    public static int GapTicks(SheetGapLimit limit) => limit switch
    {
        SheetGapLimit.ThirtySecond => ThirtySecondTicks,
        SheetGapLimit.Sixteenth => SixteenthTicks,
        _ => 0,
    };

    /// <summary>A second (or later) voice with only rests is not drawn; the first voice always stays.</summary>
    private static void HideRestOnlyVoices(Bar bar)
    {
        foreach (var voice in bar.Voices.Skip(1).Where(voice => !voice.IsEmpty))
        {
            if (voice.Beats.All(beat => beat.IsRest))
            {
                voice.Beats.Clear();
                ScoreFacts.AddEmptyBeat(voice);
            }
        }
    }

    // Asked of the beats: alphaTab's Voice.IsEmpty stays false for a voice that was emptied just now.
    private static bool HasMusic(Voice voice) => voice.Beats.Any(beat => !beat.IsEmpty);

    /// <summary>Only full bars in a normal time signature are rewritten (not pickups, free time or odd lengths).</summary>
    private static bool CanRewrite(Bar bar)
    {
        var master = bar.MasterBar;
        if (master.IsAnacrusis || master.IsFreeTime)
        {
            return false;
        }

        // A grace note before the beat borrows time from the beat before it, so played and written lengths differ there.
        var voices = bar.Voices.Where(HasMusic).ToList();
        bool hasGraceNotes = voices.SelectMany(voice => voice.Beats).Any(beat => beat.GraceType != GraceType.None);
        int barTicks = MeterGrid.BarTicks(master);
        return !hasGraceNotes && voices.All(voice => VoiceTicks(voice) == barTicks);
    }

    // Written lengths: a grace note of the next bar shortens what is played, and tuplets of 7 or 9 lose parts of a tick there.
    private static int VoiceTicks(Voice voice) => (int)Math.Round(voice.Beats.Sum(beat => TupletTime.ExactDuration(beat)));

    private static int WrittenStart(Beat beat) => (int)Math.Round(TupletTime.StartInBar(beat));

    // ----- Tidy rests -----

    /// <summary>Every stretch of plain rests is written again as the fewest rests the beat allows.</summary>
    private static void TidyRests(Voice voice)
    {
        var master = voice.Bar.MasterBar;
        bool isWholeBarRest = voice.Beats.Count == 1 && voice.Beats[0].Duration == Duration.Whole;
        if (CanLeadRests(voice.Beats[0]) && voice.Beats.Skip(1).All(IsPlainRest) && !isWholeBarRest)
        {
            MakeWholeBarRest(voice);
            return;
        }

        var newBeats = new List<Beat>();
        var stretch = new List<Beat>();
        foreach (var beat in voice.Beats)
        {
            if (stretch.Count > 0 && IsPlainRest(beat) && SameDynamics(beat, stretch))
            {
                stretch.Add(beat);
                continue;
            }

            newBeats.AddRange(Rewritten(stretch, master));
            stretch.Clear();
            if (CanLeadRests(beat))
            {
                stretch.Add(beat);
                continue;
            }

            newBeats.Add(beat);
        }

        newBeats.AddRange(Rewritten(stretch, master));
        Replace(voice, newBeats);
    }

    /// <summary>A bar of only rests shows one centred whole-bar rest, whatever the time signature.</summary>
    private static void MakeWholeBarRest(Voice voice)
    {
        var rest = voice.Beats[0];
        rest.Duration = Duration.Whole;
        rest.Dots = 0;
        Replace(voice, [rest]);
    }

    private static List<Beat> Rewritten(List<Beat> stretch, MasterBar master)
    {
        if (stretch.Count == 0)
        {
            return [];
        }

        int start = WrittenStart(stretch[0]);
        int length = stretch.Sum(beat => (int)beat.DisplayDuration);
        var lengths = MeterGrid.RestsFor(start, length, master);
        if (lengths == null || SameLengths(stretch, lengths))
        {
            return [.. stretch];
        }

        var rests = new List<Beat>();
        // Read before the first rest gets its new length.
        var oldEnds = EndsOf(stretch);
        var crescendo = stretch[0].Crescendo;
        int newStart = 0;
        for (int index = 0; index < lengths.Count; index++)
        {
            // The first rest keeps its own settings (dynamics and the like); the others are new rests under the same lines.
            var rest = index == 0 ? stretch[0] : new Beat
            {
                Dynamics = stretch[0].Dynamics,
                Ottava = stretch[oldEnds.FindIndex(end => end > newStart)].Ottava,
                Crescendo = newStart < oldEnds[0] ? crescendo : CrescendoType.None,
            };
            newStart += lengths[index].Ticks;
            rest.Duration = lengths[index].Duration;
            rest.Dots = lengths[index].Dots;
            rests.Add(rest);
        }

        return rests;
    }

    /// <summary>Where each rest of the stretch ends, counted from the start of the stretch.</summary>
    private static List<int> EndsOf(List<Beat> stretch)
    {
        var ends = new List<int>();
        int end = 0;
        foreach (var beat in stretch)
        {
            end += (int)beat.DisplayDuration;
            ends.Add(end);
        }

        return ends;
    }

    private static bool SameLengths(List<Beat> stretch, List<NoteLength> lengths) =>
        stretch.Count == lengths.Count && stretch.Zip(lengths).All(pair => pair.First.Duration == pair.Second.Duration && (int)pair.First.Dots == pair.Second.Dots);

    /// <summary>
    /// A rest that may start a stretch of rests: its markings (tempo, text, chord, lyrics, hairpin) stay on the first
    /// rest, whose start never moves. Fermatas, triplets and grace notes are left exactly as written.
    /// </summary>
    private static bool CanLeadRests(Beat beat) =>
        beat.IsRest && !beat.IsEmpty && !beat.HasTuplet && beat.GraceType == GraceType.None && beat.Fermata == null;

    /// <summary>
    /// A rest that only fills time, so it can join the rest before it: no tempo change, text, chord, lyrics, fermata,
    /// hairpin, triplet or grace note.
    /// </summary>
    private static bool IsPlainRest(Beat beat)
    {
        return beat.IsRest && !beat.IsEmpty && !beat.HasTuplet && beat.GraceType == GraceType.None
            && beat.Automations.Count == 0 && string.IsNullOrEmpty(beat.Text) && !beat.HasChord
            && (beat.Lyrics == null || beat.Lyrics.All(string.IsNullOrEmpty))
            && beat.Fermata == null && beat.Crescendo == CrescendoType.None;
    }

    /// <summary>A rest with a new dynamic marking starts its own stretch.</summary>
    private static bool SameDynamics(Beat beat, List<Beat> stretch) => stretch.Count == 0 || stretch[0].Dynamics == beat.Dynamics;

    // ----- Close small gaps -----

    /// <summary>
    /// A note followed by rests no longer than the limit (up to the next note or the bar end) takes over that time,
    /// when the joined length is a normal written value at the note's place.
    /// </summary>
    private static void CloseGaps(Voice voice, int limitTicks)
    {
        var beats = voice.Beats.ToList();
        var newBeats = new List<Beat>();
        int index = 0;
        while (index < beats.Count)
        {
            var beat = beats[index];
            newBeats.Add(beat);
            index++;
            if (!CanGrow(beat))
            {
                continue;
            }

            int restEnd = index;
            while (restEnd < beats.Count && IsPlainRest(beats[restEnd]))
            {
                restEnd++;
            }

            int gap = beats.Skip(index).Take(restEnd - index).Sum(rest => (int)rest.DisplayDuration);
            var joined = gap > 0 && gap <= limitTicks ? JoinedLength(beat, gap) : null;
            if (joined == null)
            {
                continue;
            }

            beat.Duration = joined.Duration;
            beat.Dots = joined.Dots;
            index = restEnd;
        }

        Replace(voice, newBeats);
    }

    private static bool CanGrow(Beat beat) => !beat.IsRest && !beat.IsEmpty && !beat.HasTuplet && beat.GraceType == GraceType.None;

    /// <summary>The note's new value: plain values start on a multiple of their length, dotted ones on their plain part.</summary>
    private static NoteLength? JoinedLength(Beat note, int gap)
    {
        int start = WrittenStart(note);
        var length = MeterGrid.LengthOf((int)note.DisplayDuration + gap);
        if (length == null)
        {
            return null;
        }

        int plainTicks = length.Dots == 0 ? length.Ticks : length.Ticks * 2 / 3;
        return start % plainTicks == 0 ? length : null;
    }

    private static void Replace(Voice voice, List<Beat> beats)
    {
        voice.Beats.Clear();
        foreach (var beat in beats)
        {
            voice.AddBeat(beat);
        }
    }
}

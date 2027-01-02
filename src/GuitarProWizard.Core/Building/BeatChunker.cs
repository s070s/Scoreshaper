using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Building;

/// <summary>Where one bar of a cut song came from: its original bar and the stretch of it, in ticks. BeatTicks = the length of one beat in that bar.</summary>
public sealed record BeatChunk(int OriginalBar, int StartTick, int EndTick, bool IsWholeBar, int BeatTicks = BeatChunker.TicksPerQuarter)
{
    /// <summary>"beats 3-4" for a piece of a bar, "" for a whole bar.</summary>
    public string Label
    {
        get
        {
            if (IsWholeBar)
            {
                return "";
            }

            // Beats are counted from 1; a piece that ends inside a beat (for example in 7/8) counts that beat too.
            int first = StartTick / BeatTicks + 1;
            int last = (EndTick + BeatTicks - 1) / BeatTicks;
            return first == last ? $"beat {first}" : $"beats {first}-{last}";
        }
    }
}

public sealed class ChunkedSong
{
    /// <summary>Chunks[newBar] = where that bar of the cut song came from.</summary>
    public List<BeatChunk> Chunks { get; } = [];

    public List<string> Warnings { get; } = [];
}

/// <summary>
/// "Every N beats": cuts every bar into pieces of N beats (a quarter note; a dotted quarter in 6/8, 9/8 and 12/8), each piece becoming a short bar of its own (for
/// example 2/4), so the usual bar-based steps (patterns, duplicates, parts) work on them unchanged.
/// A held note is never cut: when a note of an output track sounds across a cut, or is tied, slid or hammered across
/// it, that cut is left out and the piece is longer. Rests across a cut are split into shorter rests, which sound the same.
/// The last piece of a bar is never shorter than N beats: a leftover (the 4th beat of a 4/4 bar cut every 3 beats)
/// joins the piece before it.
/// </summary>
public static class BeatChunker
{
    /// <summary>The end of the held-note warning, after the number of cuts (the run notice finds it again).</summary>
    public const string LeftOutCutsText = "cuts were left out so held notes stay whole; those parts are longer.";

    /// <summary><see cref="LeftOutCutsText"/> after the number 1.</summary>
    public const string LeftOutOneCutText = "cut was left out so held notes stay whole; that part is longer.";

    /// <summary>alphaTab's ticks per quarter note.</summary>
    public const int TicksPerQuarter = 960;
    internal const int TicksPerWhole = TicksPerQuarter * 4;

    /// <summary>The beat of 6/8, 9/8 and 12/8 as a musician counts it: a dotted quarter.</summary>
    public const int TicksPerDottedQuarter = TicksPerQuarter * 3 / 2;
    // The shortest rest that can be written (a 128th note); every rest piece is made of these.
    private const int ShortestRestTicks = TicksPerWhole / 128;
    private static readonly int[] Denominators = [4, 8, 16, 32, 64];

    // Rest lengths, longest first: ticks, written length, dots.
    private static readonly (int Ticks, Duration Duration, int Dots)[] RestLengths =
    [
        (3840, Duration.Whole, 0), (2880, Duration.Half, 1), (1920, Duration.Half, 0), (1440, Duration.Quarter, 1),
        (960, Duration.Quarter, 0), (720, Duration.Eighth, 1), (480, Duration.Eighth, 0), (360, Duration.Sixteenth, 1),
        (240, Duration.Sixteenth, 0), (180, Duration.ThirtySecond, 1), (120, Duration.ThirtySecond, 0),
        (60, Duration.SixtyFourth, 0), (30, Duration.OneHundredTwentyEighth, 0),
    ];

    /// <summary>The length of one beat in a bar of this time signature: a dotted quarter in 6/8, 9/8 and 12/8, else a quarter.</summary>
    public static int BeatTicksFor(int numerator, int denominator)
    {
        bool isCompound = denominator == 8 && numerator is 6 or 9 or 12;
        return isCompound ? TicksPerDottedQuarter : TicksPerQuarter;
    }

    /// <summary>Cuts the score in place. outputTracks = tracks whose notes must never be cut.</summary>
    public static ChunkedSong Cut(Score score, int beatsPerPart, IReadOnlyList<int> outputTracks)
    {
        int beatsInPart = Math.Max(1, beatsPerPart);
        var outputSet = outputTracks.ToHashSet();
        ClearUnwrittenTracks(score, outputSet);
        SimileWriter.WriteOutEveryMark(score);
        Editing.BeamGroups.KeepOwnOnEveryBar(score);
        var staves = score.Tracks.SelectMany(track => track.Staves).ToList();
        var oldMasterBars = score.MasterBars.ToList();
        var oldBars = staves.Select(staff => staff.Bars.ToList()).ToList();
        var song = new ChunkedSong();
        int leftOutCuts = 0;
        // Bar lengths are read before anything moves: a pickup bar's length is measured from its notes.
        var barTicks = oldMasterBars.Select(masterBar => (int)masterBar.CalculateDuration(true)).ToList();
        var cutsPerBar = new List<List<int>>();
        for (int barIndex = 0; barIndex < oldMasterBars.Count; barIndex++)
        {
            var barsOfStaves = oldBars.Select(bars => bars[barIndex]).ToList();
            int chunkTicks = beatsInPart * BeatTicksOf(oldMasterBars[barIndex]);
            cutsPerBar.Add(ChooseCuts(barTicks[barIndex], barsOfStaves, chunkTicks, outputSet, ref leftOutCuts));
        }

        score.MasterBars.Clear();
        staves.ForEach(staff => staff.Bars.Clear());
        for (int barIndex = 0; barIndex < oldMasterBars.Count; barIndex++)
        {
            var barsOfStaves = oldBars.Select(bars => bars[barIndex]).ToList();
            var edges = Edges(cutsPerBar[barIndex], barTicks[barIndex]);
            AddChunks(score, staves, oldMasterBars[barIndex], barsOfStaves, barIndex, edges, song.Chunks, BeatTicksOf(oldMasterBars[barIndex]));
        }

        if (leftOutCuts > 0)
        {
            string cutsText = leftOutCuts == 1 ? LeftOutOneCutText : LeftOutCutsText;
            song.Warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{leftOutCuts:N0} {cutsText}"));
        }

        ScoreFacts.FinishChanges(score);
        return song;
    }

    private static int BeatTicksOf(MasterBar masterBar) =>
        BeatTicksFor((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator);

    /// <summary>
    /// Tracks that are not written lose their notes in this copy, so nothing in them (a triplet, a long note) can
    /// block a cut of the tracks that are written.
    /// </summary>
    private static void ClearUnwrittenTracks(Score score, HashSet<int> outputSet)
    {
        var unwrittenVoices = score.Tracks.Where(track => !outputSet.Contains((int)track.Index))
            .SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices);
        foreach (var voice in unwrittenVoices)
        {
            voice.Beats.Clear();
            ScoreFacts.AddEmptyBeat(voice);
        }
    }

    // ----- Choosing the cuts -----

    private static List<int> ChooseCuts(int barTicks, List<Bar> barsOfStaves, int chunkTicks, HashSet<int> outputSet, ref int leftOutCuts)
    {
        var cuts = new List<int>();
        // A cut is only made where a whole piece of N beats still follows it, so no short leftover piece is made.
        for (int cut = chunkTicks; barTicks - cut >= chunkTicks; cut += chunkTicks)
        {
            bool canCut = barsOfStaves.All(bar => BarAllowsCut(bar, cut, barTicks, MustKeepNotesWhole(bar.Staff, outputSet)));
            if (canCut)
            {
                cuts.Add(cut);
                continue;
            }

            leftOutCuts++;
        }

        // A piece whose length no time signature can show (only odd pickup bars) keeps the bar whole.
        var edges = Edges(cuts, barTicks);
        bool allFit = edges.Zip(edges.Skip(1), (start, end) => end - start).All(length => TimeSignatureFor(length, 4) != null);
        return allFit ? cuts : [];
    }

    /// <summary>
    /// Drum hits may be shortened: a drum sounds the same whatever length it is written with. Notes of written pitched
    /// tracks never are (tracks that are not written were already cleared).
    /// </summary>
    private static bool MustKeepNotesWhole(Staff staff, HashSet<int> outputSet) =>
        outputSet.Contains((int)staff.Track.Index) && !staff.IsPercussion;

    private static bool BarAllowsCut(Bar bar, int cut, int barTicks, bool keepNotesWhole)
    {
        foreach (var voice in bar.Voices.Where(voice => !voice.IsEmpty))
        {
            if (!VoiceAllowsCut(voice, cut, barTicks, keepNotesWhole))
            {
                return false;
            }
        }

        return true;
    }

    private static bool VoiceAllowsCut(Voice voice, int cut, int barTicks, bool keepNotesWhole)
    {
        var spans = BeatSpans(voice, barTicks);
        if (keepNotesWhole && IsLinkedAcross(spans, cut))
        {
            return false;
        }

        foreach (var span in spans)
        {
            bool crossesCut = span.Start < cut && cut < span.End;
            if (crossesCut)
            {
                bool mayShorten = span.Beat.IsRest || !keepNotesWhole;
                return mayShorten && CanSplit(span);
            }

            bool startsAtCut = span.Start == cut && span.Beat.GraceType == GraceType.None;
            if (startsAtCut)
            {
                // The grace notes of the beat go with it into the new piece.
                var group = spans.TakeWhile(other => other != span).Where(other => other.Start == cut).Append(span)
                    .Select(other => other.Beat).ToList();
                return !StartsInsideTuplet(span.Beat) && !(keepNotesWhole && ContinuesEarlierNote(group));
            }
        }

        return true;
    }

    private static bool CanSplit(BeatSpan span) =>
        !span.Beat.HasTuplet && span.Start % ShortestRestTicks == 0 && span.End % ShortestRestTicks == 0;

    private static bool StartsInsideTuplet(Beat beat) =>
        beat.HasTuplet && beat.PreviousBeat is not null && beat.PreviousBeat.TupletGroup == beat.TupletGroup;

    /// <summary>
    /// A note that carries on a note before the cut (tie, hammer-on, slide, slur) would lose its start. <paramref name="group"/> is the
    /// first beat of the new piece with its grace notes: what comes from inside it stays whole.
    /// </summary>
    private static bool ContinuesEarlierNote(List<Beat> group) =>
        group[0].IsLegatoDestination || group.SelectMany(beat => beat.Notes).Any(note => ComesFromOutside(note, group));

    private static bool ComesFromOutside(Note note, List<Beat> group) =>
        (note.IsTieDestination && IsOutside(note.TieOrigin, group))
        || (note.IsHammerPullDestination && IsOutside(note.HammerPullOrigin, group))
        || (note.SlideOrigin is not null && IsOutside(note.SlideOrigin, group))
        || (note.IsSlurDestination && IsOutside(note.SlurOrigin, group));

    private static bool IsOutside(Note? origin, List<Beat> group) => origin is null || !group.Contains(origin.Beat);

    /// <summary>Whether a note before the cut leads to a note at or after it, also over beats in between.</summary>
    private static bool IsLinkedAcross(List<BeatSpan> spans, int cut)
    {
        var after = spans.Where(span => span.Start >= cut).Select(span => span.Beat).ToHashSet();
        return spans.Where(span => span.Start < cut)
            .SelectMany(span => span.Beat.Notes)
            .SelectMany(note => new[] { note.TieDestination, note.HammerPullDestination, note.SlideTarget, note.SlurDestination })
            .Any(destination => destination is not null && after.Contains(destination.Beat));
    }

    private sealed record BeatSpan(Beat Beat, int Start, int End);

    /// <summary>
    /// Each beat's start and end in the bar. Grace notes take no time: they start with the beat they lead into, so
    /// they always stay with it. A rest at the end of a voice fills the rest of the bar.
    /// </summary>
    private static List<BeatSpan> BeatSpans(Voice voice, int barTicks)
    {
        var spans = new List<BeatSpan>();
        // Counted exactly and rounded only for a span: alphaTab cuts each note of a septuplet to whole ticks, and the sum would fall short.
        double cursor = 0;
        foreach (var beat in voice.Beats)
        {
            int start = (int)Math.Round(cursor);
            if (beat.GraceType != GraceType.None)
            {
                spans.Add(new BeatSpan(beat, start, start));
                continue;
            }

            double exactEnd = cursor + TupletTime.ExactDuration(beat);
            bool isLast = beat == voice.Beats[^1];
            if (beat.IsRest && (isLast || Math.Round(exactEnd) > barTicks))
            {
                exactEnd = Math.Max(cursor, barTicks);
            }

            spans.Add(new BeatSpan(beat, start, (int)Math.Round(exactEnd)));
            cursor = exactEnd;
        }

        return spans;
    }

    private static List<int> Edges(List<int> cuts, int barTicks) => [0, .. cuts, barTicks];

    /// <summary>Numerator and denominator for a length in ticks, preferring the bar's own denominator.</summary>
    internal static (int Numerator, int Denominator)? TimeSignatureFor(int lengthTicks, int preferredDenominator)
    {
        foreach (int denominator in Denominators.Prepend(preferredDenominator))
        {
            int ticksPerCount = TicksPerWhole / denominator;
            if (lengthTicks > 0 && lengthTicks % ticksPerCount == 0)
            {
                return (lengthTicks / ticksPerCount, denominator);
            }
        }

        return null;
    }

    // ----- Building the pieces -----

    /// <summary>edges = 0, the cuts, then the bar length.</summary>
    private static void AddChunks(Score score, List<Staff> staves, MasterBar oldMasterBar, List<Bar> oldBars, int barIndex, List<int> edges, List<BeatChunk> chunks, int beatTicks)
    {
        int barTicks = edges[^1];
        if (edges.Count == 2)
        {
            AddWholeBar(score, staves, oldMasterBar, oldBars);
            chunks.Add(new BeatChunk(barIndex, 0, barTicks, IsWholeBar: true, beatTicks));
            return;
        }

        foreach (var masterBar in CreateMasterBars(oldMasterBar, edges))
        {
            ScoreFacts.MoveInto(score, masterBar);
        }

        for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
        {
            foreach (var bar in CreateBars(oldBars[staffIndex], edges, barTicks))
            {
                ScoreFacts.MoveInto(staves[staffIndex], bar);
            }
        }

        for (int piece = 0; piece + 1 < edges.Count; piece++)
        {
            chunks.Add(new BeatChunk(barIndex, edges[piece], edges[piece + 1], IsWholeBar: false, beatTicks));
        }
    }

    private static void AddWholeBar(Score score, List<Staff> staves, MasterBar masterBar, List<Bar> oldBars)
    {
        ScoreFacts.MoveInto(score, masterBar);
        for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
        {
            ScoreFacts.MoveInto(staves[staffIndex], oldBars[staffIndex]);
        }
    }

    /// <summary>The first piece keeps the old bar (section, repeat start); the last piece gets the repeat end and jumps.</summary>
    private static List<MasterBar> CreateMasterBars(MasterBar old, List<int> edges)
    {
        var pieces = new List<MasterBar> { old };
        for (int piece = 1; piece + 1 < edges.Count; piece++)
        {
            // The key signature lives on each bar (copied in CreateBars), not on the master bar.
            pieces.Add(new MasterBar
            {
                TripletFeel = old.TripletFeel,
                IsFreeTime = old.IsFreeTime,
                AlternateEndings = old.AlternateEndings,
            });
        }

        var last = pieces[^1];
        last.RepeatCount = old.RepeatCount;
        old.RepeatCount = 0;
        // A double line stands at the end of the bar, so the last piece gets it.
        if (Editing.SetBarlineCommand.IsDouble(old))
        {
            Editing.SetBarlineCommand.SetDouble(old, false);
            Editing.SetBarlineCommand.SetDouble(last, true);
        }

        old.IsAnacrusis = false;
        old.TimeSignatureCommon = false;
        bool hadBeamGroups = old.BeamingRules != null;
        MoveTempos(old, pieces, edges);
        MoveFermatas(old, pieces, edges);
        MoveJumps(old, last);
        for (int piece = 0; piece < pieces.Count; piece++)
        {
            var signature = TimeSignatureFor(edges[piece + 1] - edges[piece], (int)old.TimeSignatureDenominator)!.Value;
            pieces[piece].TimeSignatureNumerator = signature.Numerator;
            pieces[piece].TimeSignatureDenominator = signature.Denominator;
            // The old groups belong to the old signature: the piece gets the usual ones of its own, and a song without groups none.
            pieces[piece].BeamingRules = hadBeamGroups ? Editing.BeamGroups.Standard(pieces[piece]) : null;
        }

        return pieces;
    }

    private static int PieceAt(List<int> edges, double tick)
    {
        int piece = 0;
        while (piece + 2 < edges.Count && tick >= edges[piece + 1])
        {
            piece++;
        }

        return piece;
    }

    private static double RatioInPiece(List<int> edges, int piece, double tick) =>
        (tick - edges[piece]) / (edges[piece + 1] - edges[piece]);

    private static void MoveTempos(MasterBar old, List<MasterBar> pieces, List<int> edges)
    {
        var tempos = old.TempoAutomations.ToList();
        old.TempoAutomations.Clear();
        foreach (var tempo in tempos)
        {
            double tick = tempo.RatioPosition * edges[^1];
            int piece = PieceAt(edges, tick);
            tempo.RatioPosition = RatioInPiece(edges, piece, tick);
            pieces[piece].TempoAutomations.Add(tempo);
        }
    }

    private static void MoveFermatas(MasterBar old, List<MasterBar> pieces, List<int> edges)
    {
        if (old.Fermata is null)
        {
            return;
        }

        foreach (double offset in old.Fermata.Keys().ToList())
        {
            var fermata = old.Fermata.Get(offset)!;
            int piece = PieceAt(edges, offset);
            old.Fermata.Delete(offset);
            pieces[piece].AddFermata(offset - edges[piece], fermata);
        }
    }

    /// <summary>Segno and coda signs mark where a bar starts; jumps and "Fine" happen at its end.</summary>
    private static void MoveJumps(MasterBar old, MasterBar last)
    {
        if (old.Directions is null || old == last)
        {
            return;
        }

        var atEnd = old.Directions.Where(direction => direction.ToString().StartsWith("Jump", StringComparison.Ordinal) || direction == Direction.TargetFine).ToList();
        foreach (var direction in atEnd)
        {
            old.Directions.Delete(direction);
            last.AddDirection(direction);
        }
    }

    private static List<Bar> CreateBars(Bar old, List<int> edges, int barTicks)
    {
        var pieces = new List<Bar> { old };
        for (int piece = 1; piece + 1 < edges.Count; piece++)
        {
            pieces.Add(new Bar
            {
                Clef = old.Clef,
                ClefOttava = old.ClefOttava,
                KeySignature = old.KeySignature,
                KeySignatureType = old.KeySignatureType,
            });
        }

        pieces[^1].BarLineRight = old.BarLineRight;
        old.BarLineRight = BarLineStyle.Automatic;
        MovePedals(old, pieces, edges);
        var oldVoices = old.Voices.ToList();
        old.Voices.Clear();
        foreach (var voice in oldVoices)
        {
            var voicePieces = SplitVoice(voice, edges, barTicks);
            for (int piece = 0; piece < pieces.Count; piece++)
            {
                pieces[piece].AddVoice(voicePieces[piece]);
            }
        }

        return pieces;
    }

    private static void MovePedals(Bar old, List<Bar> pieces, List<int> edges)
    {
        var pedals = old.SustainPedals.ToList();
        old.SustainPedals.Clear();
        foreach (var pedal in pedals)
        {
            double tick = pedal.RatioPosition * edges[^1];
            int piece = PieceAt(edges, tick);
            pedal.RatioPosition = RatioInPiece(edges, piece, tick);
            pedal.Bar = pieces[piece];
            pieces[piece].SustainPedals.Add(pedal);
        }
    }

    /// <summary>Gives each beat to the piece it starts in; rests (and unwritten notes) across a cut are split.</summary>
    private static List<Voice> SplitVoice(Voice old, List<int> edges, int barTicks)
    {
        var pieces = Enumerable.Range(0, edges.Count - 1).Select(_ => new Voice()).ToList();
        if (old.IsEmpty)
        {
            pieces.ForEach(ScoreFacts.AddEmptyBeat);
            return pieces;
        }

        foreach (var span in BeatSpans(old, barTicks))
        {
            AddSpan(pieces, edges, span);
        }

        // A piece with no beats (a voice used only in part of the bar) gets an empty beat, like an unused voice.
        foreach (var piece in pieces.Where(piece => piece.Beats.Count == 0))
        {
            ScoreFacts.AddEmptyBeat(piece);
        }

        return pieces;
    }

    private static void AddSpan(List<Voice> pieces, List<int> edges, BeatSpan span)
    {
        int piece = PieceAt(edges, span.Start);
        var cutsInside = edges.Skip(1).SkipLast(1).Where(cut => span.Start < cut && cut < span.End).ToList();
        if (cutsInside.Count == 0)
        {
            pieces[piece].AddBeat(span.Beat);
            return;
        }

        // The beat keeps its first written length; the rest of its time becomes rests in the right pieces.
        var stretches = Edges(cutsInside, span.End).Skip(1).Prepend(span.Start).ToList();
        bool beatPlaced = false;
        for (int stretch = 0; stretch + 1 < stretches.Count; stretch++)
        {
            int position = stretches[stretch];
            foreach (var length in RestPieces(stretches[stretch + 1] - position))
            {
                var beat = beatPlaced ? new Beat() : span.Beat;
                beat.Duration = length.Duration;
                beat.Dots = length.Dots;
                pieces[PieceAt(edges, position)].AddBeat(beat);
                beatPlaced = true;
                position += length.Ticks;
            }
        }
    }

    internal static List<(int Ticks, Duration Duration, int Dots)> RestPieces(int ticks)
    {
        var pieces = new List<(int Ticks, Duration Duration, int Dots)>();
        int left = ticks;
        foreach (var length in RestLengths)
        {
            while (left >= length.Ticks)
            {
                pieces.Add(length);
                left -= length.Ticks;
            }
        }

        return pieces;
    }
}

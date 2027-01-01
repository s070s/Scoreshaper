using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a Guitar Pro save does with the per-note MIDI values (<see cref="NotePerformances"/>): Guitar Pro has no place for
/// them, so each is rounded to the nearest notation, on the song itself for the moment of the write; <see cref="Restore"/>
/// then puts every changed field back, so the editor's song (and its exact values) stays as it was.
/// - velocity: the beat's dynamics, the nearest of ppp to fff of its loudest struck note (kept as written when fewer than half have a value); held notes,
///   rests and empty places behind such a beat take the same mark, and a mark of the song that changes is named;
/// - pitch wheel: a bend, or a vibrato when the curve swings up and down; a curve that never rises above the note is dropped;
/// - timing offset: dropped; a keyswitch: dropped;
/// - sound length: a sound longer than the written note becomes let ring; a shorter one is dropped;
/// - swing (<see cref="SwingMarks"/>): the bar gets the nearest triplet-feel mark (straight, triplet or dotted).
/// - trill speed: a Guitar Pro file keeps the trill mark and a speed of an eighth to a sixty-fourth note; a trill of another speed plays in sixteenths when reopened (nothing is changed, only named);
/// <see cref="Warning"/> says which of these happened, in one sentence ("" when no note had values).
/// </summary>
internal sealed class NotePerformanceRounding
{
    // alphaTab's MIDI makes the wheel's full swing 16 semitones; a bend point counts half semitones.
    private const double WheelPerBendValue = 8192.0 / (16 * 2);
    private const int SlightVibratoPeak = 512;

    // alphaTab's dynamics ppp to fff are the velocities 15, 31, ... 127: 16 apart.
    private const int PppVelocity = 15;
    private const int VelocityStep = 16;
    private const int DynamicsCount = 8;

    private readonly List<Action> undo = [];
    private readonly Counts counts = new();

    private sealed class Counts
    {
        public int Velocity;
        public int Wheel;
        public int WheelDropped;
        public int Offset;
        public int Keyswitch;
        public int Swing;
        public int LetRing;
        public int LengthDropped;
        public int TrillSpeed;

        /// <summary>The bar number (from 1) of each loudness mark of the song that the rounding replaced.</summary>
        public List<int> ReplacedMarks = [];
    }

    private NotePerformanceRounding()
    {
    }

    /// <summary>One sentence naming what was rounded (with the number of notes), or "" when nothing was.</summary>
    public string Warning => string.Join(" ", new[] { roundedSentence, recordingSentence }.Where(sentence => sentence.Length > 0));

    private string roundedSentence = "";
    private string recordingSentence = "";

    /// <summary>Rounds every valued note of the song; call <see cref="Restore"/> after the bytes are made.</summary>
    /// <param name="keepsDynamics">False when the run leaves dynamics out: the velocities then give no loudness marks.</param>
    public static NotePerformanceRounding Apply(Score score, bool keepsDynamics = true)
    {
        var rounding = new NotePerformanceRounding();
        if (keepsDynamics)
        {
            rounding.RoundLoudness(score);
        }

        foreach (var note in ScoreFacts.AllNotes(score).Where(NotePerformances.Has))
        {
            rounding.RoundNote(note, NotePerformances.Get(note)!);
        }

        rounding.RoundSwing(score);
        rounding.CountTrillSpeeds(score);
        var limits = GuitarProLimits.Apply(score);
        rounding.undo.Add(limits.Restore);
        rounding.roundedSentence = rounding.Describe(limits.Parts);
        rounding.recordingSentence = SyncPointRule.HasLeftOut(score) ? SyncPointRule.LeftOutSentence : "";
        return rounding;
    }

    /// <summary>A bar that was swung (<see cref="SwingMarks"/>) gets the nearest triplet feel; the notes' offsets that carry the swing are dropped as any offset.</summary>
    private void RoundSwing(Score score)
    {
        foreach (var bar in score.MasterBars)
        {
            var feel = SwingMarks.Get(bar) is { } mark ? SwingMarks.FeelOf(mark) : TripletFeel.NoTripletFeel;
            if (feel == TripletFeel.NoTripletFeel || StartsBetweenPairs(bar, feel))
            {
                continue;
            }

            var before = bar.TripletFeel;
            bar.TripletFeel = feel;
            undo.Add(() => bar.TripletFeel = before);
            counts.Swing++;
        }
    }

    /// <summary>
    /// The sign of a Guitar Pro save counts its pairs from the first note of the bar. In a pickup bar that lacks an odd number of the swing unit
    /// that would swing the wrong notes, so such a bar gets no sign.
    /// </summary>
    private static bool StartsBetweenPairs(MasterBar bar, TripletFeel feel)
    {
        bool isEighth = feel is TripletFeel.Triplet8th or TripletFeel.Dotted8th;
        int unit = isEighth ? SwingMarks.EighthTicks : SwingMarks.SixteenthTicks;
        return TupletTime.MissingBeforeBar(bar) % (unit * 2) == unit;
    }

    /// <summary>A trill whose speed a Guitar Pro file does not keep loses it in the file; it is counted for the warning.</summary>
    private void CountTrillSpeeds(Score score)
    {
        counts.TrillSpeed += ScoreFacts.AllNotes(score).Count(note => note.IsTrill && !Export.GpifPlayingTimes.Keeps(note.TrillSpeed));
    }

    /// <summary>
    /// What a run says once about a song whose Guitar Pro files round its values, or "". Only a MIDI song gets loudness marks from its
    /// velocities; another song keeps its marks and only hears that some notes had a loudness of their own. The song stays as it was.
    /// </summary>
    public static string RunSentence(Score score, bool isFromMidi, bool keepsDynamics)
    {
        if (!isFromMidi)
        {
            return keepsDynamics ? OwnLoudnessSentence(score) : "";
        }

        var rounding = Apply(score, keepsDynamics);
        rounding.Restore();
        return rounding.Warning;
    }

    private static string OwnLoudnessSentence(Score score)
    {
        int notes = ScoreFacts.AllNotes(score).Count(note => NotePerformances.Get(note)?.Velocity != null);
        if (notes == 0)
        {
            return "";
        }

        string rest = notes == 1
            ? "1 note got the loudness of its beat. A MIDI file keeps it."
            : string.Create(CultureInfo.InvariantCulture, $"{notes:N0} notes got the loudness of their beat. A MIDI file keeps them.");
        return InformationNote.OwnLoudnessStart + rest;
    }

    /// <summary>Puts every changed field back.</summary>
    public void Restore()
    {
        foreach (var action in Enumerable.Reverse(undo))
        {
            action();
        }

        undo.Clear();
    }

    private void RoundLoudness(Score score)
    {
        // The marks of the song, read before anything changes.
        var marked = ScoreFacts.AllBeats(score)
            .Where(beat => !BarRebuild.IsUnused(beat.Voice) && DynamicCommand.MarkOf(beat) is not null)
            .Select(beat => (Beat: beat, Before: beat.Dynamics))
            .ToList();
        var voicesInOrder = ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).GroupBy(voice => (voice.Bar.Staff, voice.Index));
        foreach (var voiceOfStaff in voicesInOrder)
        {
            RoundVoice(voiceOfStaff.SelectMany(voice => voice.Beats));
        }

        counts.ReplacedMarks = marked.Where(mark => mark.Beat.Dynamics != mark.Before)
            .Select(mark => (int)mark.Beat.Voice.Bar.Index + 1)
            .ToList();
    }

    /// <summary>
    /// The beats of one voice in order. A beat without a struck note (held notes, a rest, an empty place) takes the mark chosen for the beat with notes
    /// before it, so no other mark shows there; behind a beat whose written mark was kept it stays as it is.
    /// </summary>
    private void RoundVoice(IEnumerable<Beat> beats)
    {
        DynamicValue? chosen = null;
        foreach (var beat in beats)
        {
            if (beat.Notes.Any(note => !note.IsTieDestination))
            {
                chosen = RoundStruckBeat(beat);
            }
            else if (chosen is { } mark)
            {
                SetDynamics(beat, mark);
            }
        }
    }

    /// <summary>
    /// The mark counts for every note of the beat, so every struck note counts: the loudest one decides. When fewer than half have a value of their own,
    /// the written mark stays. Counted are the notes with a value, and any other whose loudness is not that of the saved mark.
    /// </summary>
    /// <returns>The mark chosen here, or null when the written one stays.</returns>
    private DynamicValue? RoundStruckBeat(Beat beat)
    {
        var notes = beat.Notes.Where(note => !note.IsTieDestination).ToList();
        int exactCount = notes.Count(note => ExactVelocity(note) is not null);
        if (exactCount == 0)
        {
            return null;
        }

        // Read before the mark changes: a note without a value sounds as loud as its own mark.
        var own = notes.Select(note => (Note: note, Exact: ExactVelocity(note), Marked: VelocityOf(note.Dynamics, note))).ToList();
        bool isChosen = exactCount * 2 >= notes.Count;
        if (isChosen)
        {
            SetDynamics(beat, NearestDynamics(notes.Max(MarkVelocity)));
        }

        counts.Velocity += own.Count(entry => entry.Exact is not null || entry.Marked != VelocityOf(beat.Dynamics, entry.Note));
        return isChosen ? beat.Dynamics : null;
    }

    private static int? ExactVelocity(Note note) => NotePerformances.Get(note)?.Velocity;

    /// <summary>
    /// The velocity a mark has to give for this note. The file keeps the ghost note or accent and plays its step again, so the step is taken off an
    /// exact value.
    /// </summary>
    private static int MarkVelocity(Note note) =>
        ExactVelocity(note) is { } exact ? exact - (VelocityStep * StepsOf(note)) : VelocityOf(note.Dynamics);

    // The numbers of alphaTab's MidiUtils.DynamicToVelocity, which is not public.
    internal static int VelocityOf(DynamicValue dynamics) => dynamics switch
    {
        <= DynamicValue.FFF => PppVelocity + (VelocityStep * (int)dynamics),
        DynamicValue.PPPP => 10,
        DynamicValue.PPPPP => 5,
        DynamicValue.PPPPPP => 3,
        DynamicValue.FFFF => 143,
        DynamicValue.FFFFF => 159,
        DynamicValue.FFFFFF => 175,
        DynamicValue.SF or DynamicValue.SFP or DynamicValue.SFPP or DynamicValue.SFZ or DynamicValue.FZ or DynamicValue.SFZP => 111,
        DynamicValue.PF => 87,
        DynamicValue.N => 1,
        _ => 95,
    };

    /// <summary>The velocity alphaTab gives this note under the mark: a step softer for a ghost note and a hammer-on, louder for an accent.</summary>
    internal static int VelocityOf(DynamicValue dynamics, Note note) =>
        Math.Clamp(VelocityOf(dynamics) + (VelocityStep * StepsOf(note)), NotePerformance.MinVelocity, NotePerformance.MaxVelocity);

    private static int StepsOf(Note note)
    {
        int steps = note.IsGhost ? -1 : 0;
        // The origin is asked first: a note that was copied out of its song has no beat.
        steps -= note.HammerPullOrigin is not null && !note.Beat.Voice.Bar.Staff.IsPercussion ? 1 : 0;
        return steps + note.Accentuated switch
        {
            AccentuationType.Normal => 1,
            AccentuationType.Heavy => 2,
            _ => 0,
        };
    }

    private void RoundNote(Note note, NotePerformance values)
    {
        counts.Offset += values.OffsetTicks != 0 ? 1 : 0;
        counts.Keyswitch += values.Keyswitch is not null ? 1 : 0;
        if (values.LengthTicks is { } length)
        {
            RoundLength(note, length);
        }

        if (values.Wheel.Count > 0)
        {
            // The curve runs over the whole sound, so a tied note is measured with the notes tied to it.
            RoundWheel(note, values, NoteLength.SoundTicks(note));
        }
    }

    private void RoundLength(Note note, int length)
    {
        // Compared with the whole written tied chain, not the first piece: a sound as long as the chain is already written.
        int written = NoteLength.UnstoredTicks(note);
        if (length == written)
        {
            return;
        }

        if (length < written)
        {
            counts.LengthDropped++;
            return;
        }

        bool wasLetRing = note.IsLetRing;
        note.IsLetRing = true;
        undo.Add(() => note.IsLetRing = wasLetRing);
        counts.LetRing++;
    }

    private void SetDynamics(Beat beat, DynamicValue dynamics)
    {
        var old = beat.Dynamics;
        var oldNotes = beat.Notes.Select(note => (note, note.Dynamics)).ToList();
        beat.Dynamics = dynamics;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = dynamics;
        }

        undo.Add(() =>
        {
            beat.Dynamics = old;
            foreach (var (note, noteDynamics) in oldNotes)
            {
                note.Dynamics = noteDynamics;
            }
        });
    }

    internal static DynamicValue NearestDynamics(double velocity)
    {
        int index = (int)Math.Round((velocity - PppVelocity) / VelocityStep);
        return (DynamicValue)Math.Clamp(index, 0, DynamicsCount - 1);
    }

    private void RoundWheel(Note note, NotePerformance values, double noteTicks)
    {
        var points = values.Wheel;
        if (RollCurves.Swings(points))
        {
            counts.Wheel++;
            var under = RollCurves.BendUnderVibrato(points);
            RoundSwing(note, RollCurves.SwingOver(points, under));
            // A file holds a bend and a vibrato on one note, so the bend under the swing is written too.
            if (BendPointsOf(under, noteTicks) is { Count: > 0 } underBend)
            {
                SetBend(note, underBend);
            }

            return;
        }

        var bend = BendPointsOf(points, noteTicks);
        if (bend.Count == 0)
        {
            counts.WheelDropped++;
            return;
        }

        counts.Wheel++;
        SetBend(note, bend);
    }

    /// <summary>The swing becomes a vibrato mark, slight or wide by how far it swings.</summary>
    private void RoundSwing(Note note, IReadOnlyList<PitchWheelPoint> swing)
    {
        var oldVibrato = note.Vibrato;
        note.Vibrato = swing.Max(point => Math.Abs(point.Value)) <= SlightVibratoPeak ? VibratoType.Slight : VibratoType.Wide;
        undo.Add(() => note.Vibrato = oldVibrato);
    }

    private void SetBend(Note note, List<BendPoint> bend)
    {
        var (oldType, oldStyle, oldPoints) = (note.BendType, note.BendStyle, note.BendPoints);
        note.BendType = BendType.Custom;
        note.BendStyle = BendStyle.Default;
        // A file holds only a few points of a bend; alphaTab's writer leaves a longer one out.
        note.BendPoints = BendSimplifier.Reduced(bend);
        undo.Add(() =>
        {
            note.BendType = oldType;
            note.BendStyle = oldStyle;
            note.BendPoints = oldPoints;
        });
    }

    /// <summary>The wheel curve as bend points: position 0-60 along the note, value in half semitones from 0 up (a bend cannot go below the note); empty when nothing is above 0.</summary>
    internal static List<BendPoint> BendPointsOf(IReadOnlyList<PitchWheelPoint> points, double noteTicks)
    {
        var bend = new List<BendPoint>();
        foreach (var point in points)
        {
            double position = Math.Clamp(Math.Round(point.Tick / noteTicks * BendPoint.MaxPosition), 0, BendPoint.MaxPosition);
            double value = Math.Clamp(Math.Round(point.Value / WheelPerBendValue), 0, BendPoint.MaxValue);
            if (bend.Count == 0 && position > 0)
            {
                bend.Add(new BendPoint(0, 0));
            }

            if (bend.Count > 0 && bend[^1].Offset == position)
            {
                bend[^1].Value = value;
                continue;
            }

            bend.Add(new BendPoint(position, value));
        }

        return bend.Any(point => point.Value > 0) ? bend : [];
    }

    private string Describe(List<string> markParts)
    {
        var parts = new List<string>();
        AddPart(parts, counts.Velocity, "velocity became dynamics");
        AddReplacedMarks(parts, counts.ReplacedMarks);
        AddPart(parts, counts.Wheel, "pitch wheel became bend or vibrato");
        AddPart(parts, counts.WheelDropped, "pitch wheel dropped, it only goes below the note");
        AddPart(parts, counts.LetRing, "longer sound became let ring");
        AddPart(parts, counts.LengthDropped, "sound length dropped");
        AddPart(parts, counts.Offset, "timing offset dropped");
        AddPart(parts, counts.Keyswitch, "keyswitch dropped");
        AddPart(parts, counts.TrillSpeed, "trill speed dropped, it plays as 1/16 notes");
        if (counts.Swing > 0)
        {
            parts.Add($"swing became a triplet-feel mark ({counts.Swing} {(counts.Swing == 1 ? "bar" : "bars")})");
        }

        midiParts = parts.Count;
        // Marks of the song, not MIDI values: they come after the count.
        parts.AddRange(markParts);
        return Compose(parts);
    }

    private int midiParts;

    /// <summary>Adds marks the file rounded (see <see cref="Stage2Marks"/>) as more parts of the same single warning.</summary>
    internal void AddParts(List<string> markParts)
    {
        if (markParts.Count == 0)
        {
            return;
        }

        var all = new List<string>(describedParts);
        all.AddRange(markParts);
        roundedSentence = Compose(all);
    }

    private List<string> describedParts = [];

    private string Compose(List<string> parts)
    {
        describedParts = parts;
        if (parts.Count == 0)
        {
            return "";
        }

        return midiParts > 0
            ? $"Guitar Pro cannot hold the exact MIDI values, so they were rounded: {string.Join(", ", parts)}. A MIDI file keeps them exact."
            : $"Guitar Pro cannot hold every mark exactly, so some were rounded: {string.Join(", ", parts)}.";
    }

    private const int BarsNamed = 3;

    /// <summary>"3 loudness marks of the song were replaced (bars 5, 9 and 17)", with the first three bars.</summary>
    private static void AddReplacedMarks(List<string> parts, List<int> barNumbers)
    {
        if (barNumbers.Count == 0)
        {
            return;
        }

        var named = barNumbers.Distinct().Order().Take(BarsNamed).Select(number => number.ToString(CultureInfo.InvariantCulture)).ToList();
        string bars = named.Count == 1 ? $"bar {named[0]}" : $"bars {string.Join(", ", named.SkipLast(1))} and {named[^1]}";
        string marks = barNumbers.Count == 1 ? "1 loudness mark of the song was" : $"{barNumbers.Count} loudness marks of the song were";
        parts.Add($"{marks} replaced ({bars})");
    }

    private static void AddPart(List<string> parts, int noteCount, string what)
    {
        if (noteCount > 0)
        {
            parts.Add($"{what} ({noteCount} {(noteCount == 1 ? "note" : "notes")})");
        }
    }
}

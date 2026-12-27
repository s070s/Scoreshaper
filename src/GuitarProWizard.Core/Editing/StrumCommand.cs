using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a strum does to the brush of a chord.</summary>
public enum StrumDirection
{
    /// <summary>The brush stays as it is.</summary>
    Keep,

    /// <summary>Downstroke: the lowest string sounds first.</summary>
    Down,

    /// <summary>Upstroke: the highest string sounds first.</summary>
    Up,

    /// <summary>No brush: the notes sound together.</summary>
    None,
}

/// <summary>What a strum does to Let ring.</summary>
public enum LetRingChoice
{
    Leave,
    On,
    Off,
}

/// <summary>
/// What a strum sets on the chord: the direction of the brush, how long the strum takes from its first note to its last (in ticks; a quarter note is 960), Let ring, and a strum
/// rhythm (see <see cref="StrumRhythm"/>; empty = the chord stays one strum). A string order (see <see cref="StrumRhythm.ParseOrder"/>) makes each down or
/// up strum play its strings in that order instead of the brush: the notes get MIDI timing offsets, evenly spread over that time (a Guitar Pro save drops them with its warning).
/// A strum without a string order (a brush, or no brush) takes those offsets off again. The delay the whole chord has (swing, Humanize, a recording) stays:
/// it is the smallest delay of the struck notes, and the string order is added to it. A held note is not struck and gets no delay.
/// </summary>
public sealed record StrumSettings(StrumDirection Direction, int SpeedTicks, LetRingChoice LetRing, string Rhythm = "", string StringOrder = "")
{
    public const int FastTicks = 60;
    public const int MediumTicks = 120;
    public const int SlowTicks = 240;
    public const int VerySlowTicks = 480;

    /// <summary>
    /// Sets the beat's brush (or the notes' order) and Let ring as these settings say. A brush needs a chord; a beat with one note only takes Let ring.
    /// <paramref name="stringCount"/> is the strings of the beat's track (0 for a track without strings, where the string order is not used).
    /// </summary>
    internal void Write(Beat beat, int stringCount)
    {
        var order = StrumRhythm.ParseOrder(StringOrder);
        bool isStrum = Direction is StrumDirection.Down or StrumDirection.Up && beat.Notes.Count > 1;
        if (isStrum && order.Count > 0 && stringCount > 0)
        {
            beat.BrushType = BrushType.None;
            beat.BrushDuration = 0;
            WriteOrder(beat, order, stringCount);
        }
        else if (Direction != StrumDirection.Keep && beat.Notes.Count > 1)
        {
            beat.BrushType = Direction switch
            {
                StrumDirection.Down => BrushType.BrushDown,
                StrumDirection.Up => BrushType.BrushUp,
                _ => BrushType.None,
            };
            beat.BrushDuration = Direction == StrumDirection.None ? 0 : SpeedTicks;
            ClearOrder(beat);
        }

        WriteLetRing(beat);
    }

    /// <summary>The chord's notes play in the listed strings' order (the other strings after them, low to high), reversed for an upstroke: the notes start evenly over the strum's time, as alphaTab plays a brush.</summary>
    private void WriteOrder(Beat beat, IReadOnlyList<int> order, int stringCount)
    {
        var struck = Struck(beat);
        if (struck.Count == 0)
        {
            return;
        }

        // The order is written as on the tab (1 = the highest string); alphaTab's string 1 is the lowest.
        int TabString(Note note) => stringCount - (int)note.String + 1;
        var listed = order.SelectMany(tabString => struck.Where(note => TabString(note) == tabString)).Distinct();
        var played = listed.Concat(struck.Where(note => !order.Contains(TabString(note))).OrderBy(note => note.String)).ToList();
        if (Direction == StrumDirection.Up)
        {
            played.Reverse();
        }

        var shared = SharedTiming(struck);
        int steps = Math.Max(1, played.Count - 1);
        for (int position = 0; position < played.Count; position++)
        {
            SetTiming(played[position], shared, (int)Math.Round((double)position * SpeedTicks / steps));
        }

        QuietHeld(beat);
    }

    /// <summary>A strum without a string order leaves no spread of an earlier one on the chord's notes, so the brush alone decides the strum; their other MIDI values stay.</summary>
    private static void ClearOrder(Beat beat)
    {
        var struck = Struck(beat);
        if (struck.Count == 0)
        {
            return;
        }

        var shared = SharedTiming(struck);
        struck.ForEach(note => SetTiming(note, shared, 0));
        QuietHeld(beat);
    }

    /// <summary>
    /// Called before notes leave a chord: when the chord's delays are the spread of a string order, the notes that stay move earlier by what
    /// the start of the chord moved. Other delays are a human or recorded timing and stay. The delay the whole chord shares (swing) stays too.
    /// </summary>
    internal static void CloseUp(Beat beat, IEnumerable<Note> leaving)
    {
        var gone = leaving.ToHashSet();
        if (gone.Count == 0)
        {
            return;
        }

        var struck = Struck(beat);
        var offsets = struck.Select(OffsetOf).Order().ToList();
        var staying = struck.Where(note => !gone.Contains(note)).ToList();
        if (staying.Count == 0 || !IsStringOrder(offsets))
        {
            return;
        }

        int earlier = staying.Min(OffsetOf) - offsets[0];
        foreach (var note in staying.Where(_ => earlier > 0))
        {
            var values = NotePerformances.Get(note) ?? new NotePerformance();
            NotePerformances.Set(note, values with { OffsetTicks = values.OffsetTicks - earlier });
        }
    }

    private static int OffsetOf(Note note) => NotePerformances.Get(note)?.OffsetTicks ?? 0;

    /// <summary>
    /// Sorted delays that lie evenly apart (within one tick of rounding) and are not all the same; two notes only when their spread is one of
    /// the strum speeds.
    /// </summary>
    private static bool IsStringOrder(List<int> offsets)
    {
        if (offsets.Count < 2)
        {
            return false;
        }

        int spread = offsets[^1] - offsets[0];
        bool isStrumSpeed = spread is FastTicks or MediumTicks or SlowTicks or VerySlowTicks;
        if (spread == 0 || (offsets.Count == 2 && !isStrumSpeed))
        {
            return false;
        }

        double step = (double)spread / (offsets.Count - 1);
        return offsets.Select((offset, index) => Math.Abs(offset - offsets[0] - (index * step))).All(away => away <= 1);
    }

    /// <summary>The notes that are struck: a note held from the one before makes no sound of its own.</summary>
    private static List<Note> Struck(Beat beat) => [.. beat.Notes.Where(note => !note.IsTieDestination)];

    /// <summary>The values of the note that starts first: its delay and swing are what the whole chord shares.</summary>
    private static NotePerformance SharedTiming(IReadOnlyList<Note> struck) =>
        struck.Select(note => NotePerformances.Get(note) ?? new NotePerformance()).MinBy(values => values.OffsetTicks)!;

    /// <summary>Gives the note the shared delay and swing, plus its place in the spread of a string order.</summary>
    private static void SetTiming(Note note, NotePerformance shared, int spreadTicks)
    {
        var now = NotePerformances.Get(note) ?? new NotePerformance();
        var next = now with { OffsetTicks = shared.OffsetTicks + spreadTicks, SwingTicks = shared.SwingTicks };
        if (next != now)
        {
            NotePerformances.Set(note, next);
        }
    }

    /// <summary>A held note gets no delay.</summary>
    internal static void QuietHeld(Beat beat)
    {
        foreach (var note in beat.Notes.Where(note => note.IsTieDestination))
        {
            SetTiming(note, new NotePerformance(), 0);
        }
    }

    /// <summary>A later strum of a rhythm is played straight: the swing of the chord belongs to its first strum, where the chord started.</summary>
    internal static void TakeSwingOff(Beat beat)
    {
        foreach (var note in beat.Notes.Where(note => NotePerformances.Get(note) is { SwingTicks: not 0 }))
        {
            NotePerformances.Set(note, SwingMarks.WithSwing(NotePerformances.Get(note)!, 0));
        }
    }

    /// <summary>Sets Let ring on the beat and its notes when the settings say on or off.</summary>
    internal void WriteLetRing(Beat beat)
    {
        if (LetRing == LetRingChoice.Leave)
        {
            return;
        }

        bool isOn = LetRing == LetRingChoice.On;
        beat.IsLetRing = isOn;
        foreach (var note in beat.Notes)
        {
            note.IsLetRing = isOn;
        }
    }
}

/// <summary>One strum of a rhythm: the slot it starts in, its direction and whether it is accented.</summary>
internal sealed record Strum(int Slot, bool IsDown, bool IsAccented);

/// <summary>
/// A strum rhythm as guitarists write it: D is a downstroke, U an upstroke, - a hold, a slot with no new strum (the strum before rings on and lasts through it, no rest is written), and a &gt; after a stroke
/// accents it. The chord's length is cut into as many equal slots as the rhythm has letters and dashes, so D-DU-UDU is eight eighth notes of a half
/// note: down, down, up, up, down, up. It must start with D or U.
/// </summary>
public static class StrumRhythm
{
    public const int MostSlots = 32;
    public const int MostStrings = Pitch.Tunings.HighestStringNumber;

    /// <summary>"" when the text is a good rhythm (the empty text is: no rhythm), else a plain sentence that says what to type.</summary>
    public static string Problem(string text)
    {
        if (text.Trim().Length == 0)
        {
            return "";
        }

        var rhythm = Parse(text, out int slots);
        if (rhythm.Count == 0 || slots > MostSlots)
        {
            return $"Strum rhythm: type D, U and - for a hold (up to {MostSlots} of them) starting with D or U, such as D-DU-UDU; a > after a letter accents it.";
        }

        return "";
    }

    /// <summary>"" when the text is a good string order (the empty text is: no order), else a plain sentence that says what to type.</summary>
    public static string OrderProblem(string text) =>
        text.Trim().Length == 0 || ParseOrder(text).Count > 0 ? "" : $"String order: type string numbers from 1 to {MostStrings}, such as 6 5 4 3 2 1 (1 is the highest string).";

    /// <summary>The string numbers of an order such as "6 4 5 3 2 1" or "6,5,4"; empty when the text has a part that is not a number from 1 to 12.</summary>
    public static IReadOnlyList<int> ParseOrder(string text)
    {
        var numbers = new List<int>();
        foreach (string part in text.Split([' ', ',', '-'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) || number is < 1 or > MostStrings)
            {
                return [];
            }

            numbers.Add(number);
        }

        return numbers;
    }

    /// <summary>The strums of the text and how many slots it has; no strums when the text is not a rhythm.</summary>
    internal static List<Strum> Parse(string text, out int slots)
    {
        var strums = new List<Strum>();
        slots = 0;
        foreach (char letter in text.Where(letter => !char.IsWhiteSpace(letter)))
        {
            char upper = char.ToUpperInvariant(letter);
            bool isStroke = upper is 'D' or 'U';
            if (isStroke)
            {
                strums.Add(new Strum(slots++, upper == 'D', false));
            }
            else if (upper == '-' && strums.Count > 0)
            {
                slots++;
            }
            else if (upper == '>' && strums.Count > 0)
            {
                strums[^1] = strums[^1] with { IsAccented = true };
            }
            else
            {
                slots = 0;
                return [];
            }
        }

        return strums;
    }
}

/// <summary>
/// Sets the strum of the selected beats: an upstroke or downstroke brush with its speed (Guitar Pro's brush, saved with the song; the MIDI file plays the
/// notes of the chord one after the other), or no brush, and Let ring on or off. A beat with one note takes only Let ring; a rest is left. Nothing is
/// written when no selected beat changes.
/// </summary>
public sealed class StrumCommand(IReadOnlyList<SelectedItem> items, StrumSettings settings) : IEditCommand
{
    private readonly BeatSplitter splitter = new();
    private bool isSplit;
    private KeptSwing? keptSwing;
    private BeatSnapshot? snapshot;

    public string Description => "Chord to strum";

    public EditResult Apply(Score score)
    {
        string rhythmProblem = StrumRhythm.Problem(settings.Rhythm);
        rhythmProblem = rhythmProblem.Length > 0 ? rhythmProblem : StrumRhythm.OrderProblem(settings.StringOrder);
        if (rhythmProblem.Length > 0)
        {
            return EditResult.Refused(rhythmProblem);
        }

        isSplit = settings.Rhythm.Trim().Length > 0;
        if (isSplit)
        {
            var strums = StrumRhythm.Parse(settings.Rhythm, out int slots);
            var chords = new List<Beat>();
            ChordWriting.CollectBeats(score, items, chords);
            var toRing = NotesToStartRinging(chords);
            var bars = chords.Select(chord => chord.Voice.Bar).Distinct().ToList();
            keptSwing = KeptSwing.Take(bars);
            var split = splitter.Apply(score, items, beat => Plan(beat, strums, slots));
            if (split.Success)
            {
                keptSwing.Settle(bars);
            }

            // A chord the rhythm could not cut got no let ring, and keeps its length.
            toRing.Where(note => note.IsLetRing).ToList().ForEach(NoteLength.LetMarkDecide);
            return split;
        }

        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var changed = beats.Where(beat => beat.Notes.Count > 0 && Changes(beat)).ToList();
        if (changed.Count == 0)
        {
            return EditResult.Refused("Nothing changes: the selected beats have this strum already, or have no chord.");
        }

        var newlyRinging = NotesToStartRinging(changed);
        snapshot = BeatSnapshot.Take(changed.Concat(newlyRinging.Select(note => SkipRules.FirstOfTie(note).Beat)).Distinct());
        changed.ForEach(beat => settings.Write(beat, StringCount(beat)));
        newlyRinging.ForEach(NoteLength.LetMarkDecide);
        return BarRules.FinishAndCheck(snapshot);
    }

    /// <summary>The notes of the beats that do not ring on yet and are asked to.</summary>
    private List<Note> NotesToStartRinging(List<Beat> beats) => settings.LetRing == LetRingChoice.On
        ? [.. beats.SelectMany(beat => beat.Notes).Where(note => !note.IsLetRing)]
        : [];

    public void Undo(Score score)
    {
        if (isSplit)
        {
            keptSwing?.Undo();
            keptSwing = null;
            splitter.Undo();
            return;
        }

        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    /// <summary>The strums of the rhythm as beats that fill the chord's length; null when the length does not divide into the rhythm's slots or a strum cannot be written.</summary>
    private List<BeatSlice>? Plan(Beat beat, List<Strum> strums, int slots)
    {
        int beatTicks = (int)Math.Round(beat.DisplayDuration);
        if (beatTicks % slots != 0)
        {
            return null;
        }

        int slotTicks = beatTicks / slots;
        int stringCount = StringCount(beat);
        var allNotes = Enumerable.Range(0, beat.Notes.Count).ToList();
        var slices = new List<BeatSlice>();
        for (int index = 0; index < strums.Count; index++)
        {
            var strum = strums[index];
            int nextSlot = index + 1 < strums.Count ? strums[index + 1].Slot : slots;
            bool isFirst = index == 0;
            var slice = BeatSlice.Plain((nextSlot - strum.Slot) * slotTicks, allNotes, piece => Style(piece, strum, stringCount, isFirst), FinishPiece);
            if (slice is null)
            {
                return null;
            }

            slices.Add(slice);
        }

        return slices;
    }

    /// <summary>What every piece of a rhythm gets, the tied ones too.</summary>
    private void FinishPiece(Beat piece)
    {
        settings.WriteLetRing(piece);
        StrumSettings.QuietHeld(piece);
    }

    /// <summary>One strum of the rhythm: its brush, and an accent on every note.</summary>
    private void Style(Beat piece, Strum strum, int stringCount, bool isFirst)
    {
        (settings with { Direction = strum.IsDown ? StrumDirection.Down : StrumDirection.Up }).Write(piece, stringCount);
        if (!isFirst)
        {
            StrumSettings.TakeSwingOff(piece);
        }

        if (strum.IsAccented)
        {
            piece.Notes.ToList().ForEach(note => note.Accentuated = AccentuationType.Normal);
        }
    }

    /// <summary>Whether writing the settings would change the beat.</summary>
    private bool Changes(Beat beat)
    {
        var copy = BeatSnapshot.Copy(beat);
        settings.Write(copy, StringCount(beat));
        bool brush = copy.BrushType != beat.BrushType || (copy.BrushType != BrushType.None && copy.BrushDuration != beat.BrushDuration);
        bool notes = copy.Notes.Zip(beat.Notes).Any(pair => pair.First.IsLetRing != pair.Second.IsLetRing || Offset(pair.First) != Offset(pair.Second));
        return brush || notes;
    }

    private static int Offset(Note note) => NotePerformances.Get(note)?.OffsetTicks ?? 0;

    /// <summary>The strings of the beat's track; 0 for a track without strings.</summary>
    private static int StringCount(Beat beat) => beat.Voice.Bar.Staff.IsStringed ? beat.Voice.Bar.Staff.Tuning.Count : 0;
}

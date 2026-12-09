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

/// <summary>What a strum does to Let Ring.</summary>
public enum LetRingChoice
{
    Leave,
    On,
    Off,
}

/// <summary>
/// What a strum sets on the chord: the direction of the brush, how far apart its notes sound (in ticks; a quarter note is 960), Let Ring, and a strum
/// rhythm (see <see cref="StrumRhythm"/>; empty = the chord stays one strum).
/// </summary>
public sealed record StrumSettings(StrumDirection Direction, int SpeedTicks, LetRingChoice LetRing, string Rhythm = "")
{
    public const int FastTicks = 60;
    public const int MediumTicks = 120;
    public const int SlowTicks = 240;
    public const int VerySlowTicks = 480;

    /// <summary>Sets the beat's brush and Let Ring as these settings say. A brush needs a chord; a beat with one note only takes Let Ring.</summary>
    internal void Write(Beat beat)
    {
        if (Direction != StrumDirection.Keep && beat.Notes.Count > 1)
        {
            beat.BrushType = Direction switch
            {
                StrumDirection.Down => BrushType.BrushDown,
                StrumDirection.Up => BrushType.BrushUp,
                _ => BrushType.None,
            };
            beat.BrushDuration = Direction == StrumDirection.None ? 0 : SpeedTicks;
        }

        WriteLetRing(beat);
    }

    /// <summary>Sets Let Ring on the beat and its notes when the settings say on or off.</summary>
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
/// A strum rhythm as guitarists write it: D is a downstroke, U an upstroke, - a slot with no new strum (the strum before rings on), and a &gt; after a stroke
/// accents it. The chord's length is cut into as many equal slots as the rhythm has letters and dashes, so D-DU-UDU is eight eighth notes of a half
/// note: down, down, up, up, down, up. It must start with D or U.
/// </summary>
public static class StrumRhythm
{
    public const int MostSlots = 32;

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
            return $"Strum rhythm: type D, U and - (up to {MostSlots} of them) starting with D or U, such as D-DU-UDU; a > after a letter accents it.";
        }

        return "";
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
/// notes of the chord one after the other), or no brush, and Let Ring on or off. A beat with one note takes only Let Ring; a rest is left. Nothing is
/// written when no selected beat changes.
/// </summary>
public sealed class StrumCommand(IReadOnlyList<SelectedItem> items, StrumSettings settings) : IEditCommand
{
    private readonly BeatSplitter splitter = new();
    private bool isSplit;
    private BeatSnapshot? snapshot;

    public string Description => "Strum";

    public EditResult Apply(Score score)
    {
        string rhythmProblem = StrumRhythm.Problem(settings.Rhythm);
        if (rhythmProblem.Length > 0)
        {
            return EditResult.Refused(rhythmProblem);
        }

        isSplit = settings.Rhythm.Trim().Length > 0;
        if (isSplit)
        {
            var strums = StrumRhythm.Parse(settings.Rhythm, out int slots);
            return splitter.Apply(score, items, beat => Plan(beat, strums, slots));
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

        snapshot = BeatSnapshot.Take(changed);
        changed.ForEach(settings.Write);
        return BarRules.FinishAndCheck(snapshot);
    }

    public void Undo(Score score)
    {
        if (isSplit)
        {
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
        var allNotes = Enumerable.Range(0, beat.Notes.Count).ToList();
        var slices = new List<BeatSlice>();
        for (int index = 0; index < strums.Count; index++)
        {
            var strum = strums[index];
            int nextSlot = index + 1 < strums.Count ? strums[index + 1].Slot : slots;
            var slice = BeatSlice.Plain((nextSlot - strum.Slot) * slotTicks, allNotes, piece => Style(piece, strum), settings.WriteLetRing);
            if (slice is null)
            {
                return null;
            }

            slices.Add(slice);
        }

        return slices;
    }

    /// <summary>One strum of the rhythm: its brush, and an accent on every note.</summary>
    private void Style(Beat piece, Strum strum)
    {
        (settings with { Direction = strum.IsDown ? StrumDirection.Down : StrumDirection.Up }).Write(piece);
        if (strum.IsAccented)
        {
            piece.Notes.ToList().ForEach(note => note.Accentuated = AccentuationType.Normal);
        }
    }

    /// <summary>Whether writing the settings would change the beat.</summary>
    private bool Changes(Beat beat)
    {
        var copy = BeatSnapshot.Copy(beat);
        settings.Write(copy);
        bool brush = copy.BrushType != beat.BrushType || (copy.BrushType != BrushType.None && copy.BrushDuration != beat.BrushDuration);
        return brush || copy.Notes.Zip(beat.Notes).Any(pair => pair.First.IsLetRing != pair.Second.IsLetRing);
    }
}

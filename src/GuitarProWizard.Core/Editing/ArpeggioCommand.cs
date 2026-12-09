using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>The order in which an arpeggio plays the notes of the chord (note 1 is the lowest).</summary>
public enum ArpeggioPattern
{
    Up,
    Down,
    UpDown,
    DownUp,
    Random,
    Custom,
}

/// <summary>The length of each note of an arpeggio.</summary>
public enum ArpeggioSubdivision
{
    Eighth,
    Sixteenth,
    ThirtySecond,
    EighthTriplet,
    SixteenthTriplet,
}

/// <summary>
/// Turns the chord on each selected beat into an arpeggio: one note after the other, every note one subdivision long, in a pattern
/// (<see cref="ArpeggioPattern"/>), filling exactly the time the chord had. The chord's notes keep their strings and frets. A custom pattern is a
/// list of note numbers (1 = the lowest note of the chord) repeated as often as needed; a number higher than the chord has counts round from
/// the lowest note again. Random picks a note other than the one before, from a seed (the same seed gives the same arpeggio). A beat that is not a
/// chord is left; a beat that cannot take the arpeggio (its length is not a whole number of notes, at least two, a tied note, a tuplet) is skipped
/// and named. Beat effects other than the notes' own stay on the first note; a brush is taken off.
/// </summary>
public sealed class ArpeggioCommand(IReadOnlyList<SelectedItem> items, ArpeggioPattern pattern, ArpeggioSubdivision subdivision, IReadOnlyList<int> custom, int seed) : IEditCommand
{
    /// <summary>The highest note number of a custom pattern.</summary>
    public const int MostCustomNumber = 12;

    private const int TripletGroup = 3;

    private readonly BeatSplitter splitter = new();

    public string Description => "Chord to arpeggio";

    public EditResult Apply(Score score)
    {
        if (pattern == ArpeggioPattern.Custom && custom.Count == 0)
        {
            return EditResult.Refused("Type the note numbers of the custom pattern, such as 1 3 2 4.");
        }

        var random = new Random(seed);
        return splitter.Apply(score, items, beat => Plan(beat, random));
    }

    public void Undo(Score score) => splitter.Undo();

    /// <summary>The length in ticks of one note, and the written length that has it.</summary>
    internal static (int Ticks, BeatLength Length) NoteLength(ArpeggioSubdivision subdivision) => subdivision switch
    {
        ArpeggioSubdivision.Eighth => (BeatChunker.TicksPerWhole / 8, new BeatLength(Duration.Eighth, 0)),
        ArpeggioSubdivision.Sixteenth => (BeatChunker.TicksPerWhole / 16, new BeatLength(Duration.Sixteenth, 0)),
        ArpeggioSubdivision.ThirtySecond => (BeatChunker.TicksPerWhole / 32, new BeatLength(Duration.ThirtySecond, 0)),
        ArpeggioSubdivision.EighthTriplet => (BeatChunker.TicksPerWhole / 12, new BeatLength(Duration.Eighth, 0, TripletGroup, 2)),
        _ => (BeatChunker.TicksPerWhole / 24, new BeatLength(Duration.Sixteenth, 0, TripletGroup, 2)),
    };

    /// <summary>The note numbers typed for a custom pattern ("1 3 2 4", "1,3,2,4" or "1-3-2-4"); empty when the text has a part that is not a number from 1 to 12.</summary>
    public static IReadOnlyList<int> ParseCustom(string text)
    {
        var parts = text.Split([' ', ',', '-'], StringSplitOptions.RemoveEmptyEntries);
        var numbers = new List<int>();
        foreach (string part in parts)
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) || number is < 1 or > MostCustomNumber)
            {
                return [];
            }

            numbers.Add(number);
        }

        return numbers;
    }

    /// <summary>The chord's notes from the first to the last played, one per slot (indexes into the chord's notes from the lowest up).</summary>
    internal static int[] Order(ArpeggioPattern pattern, int noteCount, int slots, IReadOnlyList<int> custom, Random random)
    {
        var order = new int[slots];
        var up = Enumerable.Range(0, noteCount).ToList();
        var upDown = up.Concat(Enumerable.Range(1, Math.Max(0, noteCount - 2)).Select(step => noteCount - 1 - step)).ToList();
        for (int slot = 0; slot < slots; slot++)
        {
            order[slot] = pattern switch
            {
                ArpeggioPattern.Up => up[slot % noteCount],
                ArpeggioPattern.Down => noteCount - 1 - up[slot % noteCount],
                ArpeggioPattern.UpDown => upDown[slot % upDown.Count],
                ArpeggioPattern.DownUp => noteCount - 1 - upDown[slot % upDown.Count],
                ArpeggioPattern.Random => RandomOther(random, noteCount, slot == 0 ? -1 : order[slot - 1]),
                _ => (custom[slot % custom.Count] - 1) % noteCount,
            };
        }

        return order;
    }

    private static int RandomOther(Random random, int noteCount, int before)
    {
        if (before < 0 || noteCount == 1)
        {
            return random.Next(noteCount);
        }

        int pick = random.Next(noteCount - 1);
        return pick >= before ? pick + 1 : pick;
    }

    private IReadOnlyList<BeatSlice>? Plan(Beat beat, Random random)
    {
        var (noteTicks, length) = NoteLength(subdivision);
        int beatTicks = (int)Math.Round(beat.DisplayDuration);
        int slots = beatTicks / noteTicks;
        bool isTriplet = length.TupletNumerator > 1;
        if (slots < 2 || beatTicks % noteTicks != 0 || (isTriplet && slots % TripletGroup != 0))
        {
            return null;
        }

        // The chord's notes by pitch, each as its index in the beat's own list.
        var lowestFirst = Enumerable.Range(0, beat.Notes.Count).OrderBy(index => beat.Notes[index].RealValue).ToList();
        var order = Order(pattern, lowestFirst.Count, slots, custom, random);
        return [.. order.Select(note => new BeatSlice([length], [lowestFirst[note]], Style: null, EveryPiece: PlainNote))];
    }

    /// <summary>An arpeggio note carries no brush of the chord.</summary>
    private static void PlainNote(Beat piece) => piece.BrushType = BrushType.None;
}

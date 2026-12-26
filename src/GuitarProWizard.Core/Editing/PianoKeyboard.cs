using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>A key of the on-screen keyboard: its pitch (MIDI number), its colour and, for a white key, its place among the white keys (0 = the first).</summary>
public sealed record PianoKey(int Pitch, bool IsBlack, int WhiteIndex);

/// <summary>A key's rectangle in a drawing.</summary>
public readonly record struct KeyRectangle(double X, double Y, double Width, double Height);

/// <summary>
/// The keys of the on-screen piano keyboard for a range of pitches, and where each key is drawn: the white keys side by side, the black keys
/// narrower and over the top part of the gap between two white keys. The range starts and ends on a white key. A click's point and a key's
/// place come from this class, so the control only draws.
/// </summary>
public sealed class PianoKeyboard
{
    /// <summary>The smallest range of a track that has no strings: five octaves from C2.</summary>
    public const int DefaultLowest = 36;
    public const int DefaultHighest = 96;

    private const double BlackKeyWidth = 0.6;
    private const double BlackKeyHeight = 0.62;
    private static readonly int[] BlackClasses = [1, 3, 6, 8, 10];

    private readonly List<PianoKey> keys = [];

    private PianoKeyboard(int lowest, int highest)
    {
        int first = lowest;
        while (IsBlackPitch(first) && first > MusicLimits.LowestMidiNumber)
        {
            first--;
        }

        int last = highest;
        while (IsBlackPitch(last) && last < MusicLimits.HighestMidiNumber)
        {
            last++;
        }

        int whiteIndex = 0;
        for (int pitch = first; pitch <= last; pitch++)
        {
            bool isBlack = IsBlackPitch(pitch);
            keys.Add(new PianoKey(pitch, isBlack, isBlack ? whiteIndex - 1 : whiteIndex));
            whiteIndex += isBlack ? 0 : 1;
        }

        WhiteCount = whiteIndex;
    }

    public IReadOnlyList<PianoKey> Keys => keys;

    public int WhiteCount { get; }

    /// <summary>The keyboard for a range of pitches (widened to white keys, kept inside 0-127).</summary>
    public static PianoKeyboard ForRange(int lowest, int highest) =>
        new(Math.Clamp(lowest, MusicLimits.LowestMidiNumber, MusicLimits.HighestMidiNumber), Math.Clamp(highest, MusicLimits.LowestMidiNumber, MusicLimits.HighestMidiNumber));

    /// <summary>
    /// The keyboard that holds every pitch a stringed track can play (from its lowest open string to the last fret drawn) and every note on it.
    /// A track without strings gets the default range, made wider by the track's range and notes.
    /// </summary>
    public static PianoKeyboard ForStaff(Staff staff)
    {
        var (lowestNote, highestNote) = PaneShape.NotePitches(staff);
        var board = Fretboard.Of(staff);
        if (board is null)
        {
            var range = PaneShape.RangeOf(staff);
            int low = Math.Min(DefaultLowest, Math.Min(range?.Low ?? DefaultLowest, lowestNote));
            int high = Math.Max(DefaultHighest, Math.Max(range?.High ?? DefaultHighest, highestNote));
            return ForRange(low, high);
        }

        int highestString = Enumerable.Range(1, board.StringCount).Max(stringNumber => board.PitchAt(new FretSpot(stringNumber, board.ShownFrets)));
        return ForRange(Math.Min(board.LowestOpenPitch, lowestNote), Math.Max(highestString, highestNote));
    }

    /// <summary>The key of a pitch, or null when it is outside the keyboard.</summary>
    public PianoKey? KeyOf(int pitch) => keys.FirstOrDefault(key => key.Pitch == pitch);

    /// <summary>The rectangle of a key in a drawing <paramref name="width"/> by <paramref name="height"/>.</summary>
    public KeyRectangle RectangleOf(PianoKey key, double width, double height)
    {
        double whiteWidth = width / WhiteCount;
        if (!key.IsBlack)
        {
            return new KeyRectangle(key.WhiteIndex * whiteWidth, 0, whiteWidth, height);
        }

        double blackWidth = whiteWidth * BlackKeyWidth;
        return new KeyRectangle(((key.WhiteIndex + 1) * whiteWidth) - (blackWidth / 2), 0, blackWidth, height * BlackKeyHeight);
    }

    /// <summary>The key under a point; a black key wins where it lies over a white one. Null outside the drawing.</summary>
    public PianoKey? KeyAt(double x, double y, double width, double height)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || width <= 0 || height <= 0)
        {
            return null;
        }

        return keys.Where(key => key.IsBlack).FirstOrDefault(key => Contains(RectangleOf(key, width, height), x, y))
            ?? keys.FirstOrDefault(key => !key.IsBlack && Contains(RectangleOf(key, width, height), x, y));
    }

    private static bool Contains(KeyRectangle area, double x, double y) =>
        x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height;

    /// <summary>True when the pitch is a black key (shared by the keyboard and the piano roll).</summary>
    public static bool IsBlackPitch(int pitch) => BlackClasses.Contains(KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave));
}

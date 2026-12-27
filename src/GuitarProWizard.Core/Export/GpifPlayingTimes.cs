using System.Globalization;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Times of a Guitar Pro 6 to 8 file that alphaTab does not write right: the time of an arpeggio (it writes it as the time of a strum), the
/// speed of a trill and the time mark of a beat, which the file counts in seconds and alphaTab in thousandths. They are put into score.gpif here;
/// <see cref="Loading.GpifPlayingTimesFixer"/> and <see cref="Loading.GpifTimerFixer"/> read them. Only the file is changed: the song is read, never written.
/// </summary>
internal static partial class GpifPlayingTimes
{
    public const string ArpeggioTimeId = "687931393";
    public const string TrillSpeedId = "688062467";
    private const string StrumTimeId = "687935489";

    // Guitar Pro counts the length of one trill note with 480 to a quarter note.
    private const int TicksPerWholeNote = 1920;

    private static readonly Duration[] TrillSpeeds = [Duration.Eighth, Duration.Sixteenth, Duration.ThirtySecond, Duration.SixtyFourth];

    [GeneratedRegex("<Beat id=\"[0-9]+\">.*?</Beat>", RegexOptions.Singleline)]
    private static partial Regex BeatElement();

    [GeneratedRegex("<Timer>(?<time>[^<]*)</Timer>")]
    private static partial Regex TimerElement();

    [GeneratedRegex("<Note id=\"[0-9]+\">.*?</Note>", RegexOptions.Singleline)]
    private static partial Regex NoteElement();

    /// <summary>Whether a Guitar Pro file keeps a trill of this speed.</summary>
    public static bool Keeps(Duration trillSpeed) => TrillSpeeds.Contains(trillSpeed);

    /// <summary>The speed nearest to a length of one trill note, nearest by ratio.</summary>
    public static Duration NearestSpeed(double ticks) => TrillSpeeds.MinBy(speed => Math.Abs(Math.Log(ticks / TicksOf(speed))));

    public static string Write(string xml, Score score)
    {
        string text = BeatElement().Replace(xml, beat => WithSecondTimer(beat.Value.Contains("<Arpeggio>", StringComparison.Ordinal)
            ? beat.Value.Replace($"\"{StrumTimeId}\"", $"\"{ArpeggioTimeId}\"", StringComparison.Ordinal)
            : beat.Value));

        // The file has its notes in the order of the song, and a Trill element for each note with a trill.
        var trills = ScoreFacts.AllNotes(score).Where(note => note.IsTrill).ToList();
        int index = 0;
        return NoteElement().Replace(text, note => note.Value.Contains("<Trill>", StringComparison.Ordinal) && index < trills.Count
            ? WithSpeed(note.Value, trills[index++].TrillSpeed)
            : note.Value);
    }

    private static string WithSecondTimer(string beat) => TimerElement().Replace(beat, timer =>
    {
        if (!double.TryParse(timer.Groups["time"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double thousandths))
        {
            return timer.Value;
        }

        double seconds = Math.Round(thousandths / Loading.GpifTimerFixer.ThousandthsPerSecond, MidpointRounding.AwayFromZero);
        return $"<Timer>{seconds.ToString(CultureInfo.InvariantCulture)}</Timer>";
    });

    private static int TicksOf(Duration speed) => TicksPerWholeNote / (int)speed;

    private static string WithSpeed(string note, Duration speed)
    {
        if (!Keeps(speed))
        {
            return note;
        }

        string ticks = TicksOf(speed).ToString(CultureInfo.InvariantCulture);
        return note.Insert(note.Length - "</Note>".Length, $"<XProperties><XProperty id=\"{TrillSpeedId}\"><Int>{ticks}</Int></XProperty></XProperties>");
    }
}

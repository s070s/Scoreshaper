using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Core.Validation;

/// <summary>What a part's output must contain.</summary>
public sealed record ExpectedContent(int Bars, int Tracks, int Notes);

/// <summary>Checks outputs before they count as done (spec section 10, "Validate outputs"). "" = fine.</summary>
public static class OutputValidator
{
    private const int MidiHeaderLength = 14;

    public static string CheckBuiltScore(Score score, ExpectedContent expected)
    {
        string counts = CompareCounts(score, expected, "built part");
        if (counts.Length > 0)
        {
            return counts;
        }

        return CheckRepeats(score);
    }

    public static string CheckGuitarPro(byte[] bytes, ExpectedContent expected)
    {
        Score reopened;
        try
        {
            reopened = ScoreReader.Load(bytes);
        }
        catch (Exception error)
        {
            return $"The Guitar Pro output could not be reopened: {error.Message}";
        }

        return CompareCounts(reopened, expected, "reopened Guitar Pro file");
    }

    public static string CheckMidi(byte[] bytes)
    {
        if (bytes.Length <= MidiHeaderLength)
        {
            return "The MIDI output is empty.";
        }

        if (Encoding.ASCII.GetString(bytes, 0, 4) != "MThd")
        {
            return "The MIDI output does not start with a MIDI header.";
        }

        MidiFile reopened;
        try
        {
            // Strict reading, like other music programs: a file that breaks MIDI rules is not counted as done.
            using var stream = new MemoryStream(bytes);
            reopened = MidiFile.Read(stream);
        }
        catch (Exception error)
        {
            return $"The MIDI output could not be reopened: {error.Message}";
        }

        return reopened.GetTrackChunks().Any() ? "" : "The MIDI output has no tracks.";
    }

    /// <summary>
    /// Every repeat end has its start. Allowed without a start sign: the first repeat end (repeats from the song
    /// start) and a later repeat end on an alternate ending (repeats the same block again).
    /// </summary>
    public static string CheckRepeats(Score score)
    {
        bool open = false;
        bool seenRepeatEnd = false;
        foreach (var masterBar in score.MasterBars)
        {
            if (masterBar.IsRepeatStart)
            {
                open = true;
            }

            if (!masterBar.IsRepeatEnd)
            {
                continue;
            }

            bool hasStart = open || !seenRepeatEnd || masterBar.AlternateEndings != 0;
            if (!hasStart)
            {
                return $"Repeat end in bar {masterBar.Index + 1} has no start.";
            }

            open = false;
            seenRepeatEnd = true;
        }

        return open ? "A repeat start has no end." : "";
    }

    private static string CompareCounts(Score score, ExpectedContent expected, string what)
    {
        if (score.MasterBars.Count != expected.Bars)
        {
            return $"The {what} has {score.MasterBars.Count} bars instead of {expected.Bars}.";
        }

        if (score.Tracks.Count != expected.Tracks)
        {
            return $"The {what} has {score.Tracks.Count} tracks instead of {expected.Tracks}.";
        }

        int notes = ScoreFacts.CountNotes(score);
        return notes == expected.Notes ? "" : $"The {what} has {notes} notes instead of {expected.Notes}.";
    }
}

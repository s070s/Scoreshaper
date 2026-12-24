using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The last take that could not be written (a note no string can play, a bar with a grace note): it is kept until it is written or the next take starts, so
/// no performance is lost. It can be written into any track of the song it was played in, still whole or not at all.
/// </summary>
public sealed class RollKeptTake
{
    public const string Hint = $"The take is kept until the next one starts: Note, {EditorMenuBar.WriteTakeLine} writes it again.";

    /// <summary>How many bars from the start of a recording are looked at, to say at once that a take may not be written there.</summary>
    private const int FirstBarsChecked = 4;

    private const string NothingKept = "There is no take to write. A take that could not be written is kept until the next one starts.";
    private const string OtherSong = "The kept take was played in another song, so it is not written here.";

    private RollRecordingResult? kept;
    private Score? playedIn;

    public bool HasTake => kept is not null;

    public void Keep(RollRecordingResult result, Score song)
    {
        if (result.Command is null)
        {
            return;
        }

        kept = result;
        playedIn = song;
    }

    public void Clear()
    {
        kept = null;
        playedIn = null;
    }

    /// <summary>The command that writes the kept take into the place, with its bars where they are now; a plain sentence when there is none.</summary>
    public (RollRecordTakeCommand? Command, string Problem) CommandFor(Score score, RollRecordingTarget place)
    {
        if (kept?.Command is not { } command)
        {
            return (null, NothingKept);
        }

        if (!ReferenceEquals(score, playedIn))
        {
            return (null, OtherSong);
        }

        var take = kept.Bars?.Move(command.Take, score) ?? command.Take;
        if (take.Notes.Count == 0)
        {
            return (null, RollRecordingResult.BarsGoneSentence);
        }

        return (command.MovedTo(place, take), "");
    }

    /// <summary>What to say at the start of a recording when one of its first bars cannot be written; "" when they can.</summary>
    public static string StartWarning(Score score, RollRecordingTarget place, long startTick)
    {
        int startBar = RollTimeMap.From(score).BarAt(startTick);
        string problem = VoiceLayout.WriteProblem(score, place.TrackIndex, place.StaffIndex, place.VoiceIndex, startBar, FirstBarsChecked);
        return problem.Length == 0 ? "" : $"Careful, this take may not be written. {problem}";
    }
}

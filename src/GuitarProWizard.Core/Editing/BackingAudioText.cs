namespace GuitarProWizard.Core.Editing;

/// <summary>The plain sentences about the audio file a song plays along with (Play menu, Add audio file…), for the status line, the tooltips and the windows.</summary>
public static class BackingAudioText
{
    /// <summary>The tooltip of the speed list and the sentence of a key that changes the speed while an audio file is on (E4-0229).</summary>
    public const string SpeedOff = "The speed stays at 100% while an audio file is on, so the recording keeps its pitch. Remove the audio file to change the speed.";

    /// <summary>A recording dropped on the Editor while no song is open.</summary>
    public const string NeedsSong = "Open a song first to play this recording with it. To turn a recording into a song, use the Audio area.";

    public const string StillReading = "The audio file is still being read, so the song plays without it this time.";

    public const string SpeakersLost = "The speakers were lost, so the audio file stopped. The song goes on without it.";

    public const string Removed = "The audio file is taken away from this song. The file itself is not deleted.";

    public const string ReplacedMeanwhile = "The audio file was replaced meanwhile. Nothing was changed.";

    /// <summary>The question before the audio file is removed; it names a start that was set, because the song does not keep it once it is closed.</summary>
    public static string RemoveQuestion(double offsetSeconds)
    {
        const string question = "Remove the audio file?\n\nThe song plays alone again. The audio file itself is not deleted.";
        return offsetSeconds == 0 ? question : $"{question} Its Audio start was {BackingAudioStore.OffsetText(offsetSeconds)}.";
    }

    public const string TooLong = "This audio file is too long to be played along with. Use a shorter file.";

    public const string NameTip = "The audio file this song plays along with. Click to change when it starts (the offset in seconds).";

    public const string MuteTip = "Mute: the audio file is silent when playing (until the song is closed).";

    public const string VolumeTip = "Volume of the audio file in percent (100 = as the file is). Mute keeps it.";

    public const string RemoveTip = "Remove the audio file from this song. The file itself is not deleted.";

    public const string BarsDoNotMoveIt = "The recording does not move with the bars: change Audio start when it no longer fits.";

    /// <summary>The message of an edit, with that sentence behind it when bars were inserted or deleted while an audio file is added.</summary>
    public static string AfterEdit(string message, IEditCommand edit, bool hasAddedAudio)
    {
        // Trimming the empty end moves no bar that has music.
        bool movesBars = edit is InsertBarsCommand or DeleteBarsCommand and not TrimEmptyEndCommand;
        if (!movesBars || !hasAddedAudio)
        {
            return message;
        }

        return $"{message} {BarsDoNotMoveIt}".TrimStart();
    }

    public static string NotFound(string fileName) => NoticeNames.WithName(
        $"The audio file {fileName} was not found, so the song plays without it. Choose Play, {EditorMenuBar.AddAudioLine} to pick it again.", fileName);

    /// <summary>The line of the Export as audio window: said only while an audio file is added.</summary>
    public static string ExportNote(bool hasAddedAudio) => hasAddedAudio ? "The added audio file is not in the sound file." : "";

    public static string Reading(string fileName) => NoticeNames.WithName($"Reading {fileName}…", fileName);

    public static string Added(string fileName) =>
        NoticeNames.WithName($"{fileName} plays along with the song, after the count-in. The speed is 100% while it is on.", fileName);
}

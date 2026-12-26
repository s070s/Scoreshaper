using AlphaTab.Model;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Editor's part of recording in the piano roll (FR-N06): it starts the song with its own count-in, metronome and speed, and says where the music begins.</summary>
public sealed partial class EditorViewModel
{
    private const string LoopingBlocksRecording = "Switch looping off to record.";
    private const string TakeRunning = "A recording runs already. Press Stop first.";
    private const string CountInRunning = "Wait for the count-in to end, then press Record.";
    private const string CannotRecordHere = "This place cannot be played, so nothing can be recorded here.";

    /// <summary>The play start of the last <see cref="Play"/>: where the sound began, which a recording needs.</summary>
    private PlayStart? lastPlayStart;

    /// <summary>True while <see cref="PlayForRecording"/> starts the sound, so the roll does not take that start for a restart that ends a take.</summary>
    private bool isStartingRecording;

    /// <summary>The last take that could not be written, for Note, Write last take.</summary>
    public RollKeptTake KeptTake { get; } = new();

    public bool IsPageShown => pageIsShown;

    public bool IsWindowInFront => !Dialogs.IsModalWindowOpen;

    public bool IsScoreTakeRunning => scoreTake.IsRecording;

    /// <summary>
    /// The first sound of a session loads first: true when it does, and <paramref name="record"/> runs when it is done. A take timed before the song plays
    /// would be written at the wrong place.
    /// </summary>
    public bool WaitsForSounds(Action record)
    {
        var loading = SoundDevice.Prepare();
        bool isPlaying = transport?.IsPlaying == true && player.HasSound;
        if (loading is null || SongPlayState.ForRecording(true, isPlaying, player.HasStarted) != RecordStart.Wait)
        {
            return false;
        }

        ShowNotice(SampledSound.LoadingSentence);
        _ = RecordWhenLoaded(loading, screen, player.PlayRequest, record);
        return true;
    }

    /// <summary>Records when the sounds are there, unless another song is open now, something was played or stopped meanwhile, or the Editor is no longer shown.</summary>
    private async Task RecordWhenLoaded(Task loading, EditorScreen? waitingScreen, int playRequest, Action record)
    {
        await loading;
        if (ReferenceEquals(screen, waitingScreen) && player.PlayRequest == playRequest && pageIsShown)
        {
            SoundDevice.RunAfterLoad(record);
        }
    }

    public void KeepRefusedTake(RollRecordingResult result, Score song)
    {
        KeptTake.Keep(result, song);
        ShowMessage($"{Message} {RollKeptTake.Hint}");
    }

    /// <summary>The Note menu's Write last take: the kept take goes where a new take would go now, for example another track.</summary>
    private void WriteLastTake()
    {
        if (screen is null)
        {
            return;
        }

        var place = (ShowsRoll ? PianoRoll.RecordingPlace() : null) ?? MidiKeyEntry.TargetFor(screen);
        var (command, problem) = KeptTake.CommandFor(screen.Score, place);
        if (command is null)
        {
            ShowMessage(problem);
            return;
        }

        // A refusal says why in the message line, and the take stays kept.
        if (!ApplyRollTake(command))
        {
            return;
        }

        KeptTake.Clear();
        int count = command.Take.Notes.Count;
        ShowNotice(string.Join(" ", new[] { $"Recorded {(count == 1 ? "1 note" : $"{count} notes")}.", command.Notice }.Where(text => text.Length > 0)));
    }

    public (RollRecordingPlay? Play, string Problem) PlayForRecording()
    {
        if (transport is null || screen is null)
        {
            return (null, "Open or make a song first.");
        }

        if (IsTakeRunning)
        {
            return (null, TakeRunning);
        }

        if (transport.Loops)
        {
            return (null, LoopingBlocksRecording);
        }

        var step = SongPlayState.ForRecording(false, transport.IsPlaying && player.HasSound, player.HasStarted);
        if (step == RecordStart.Wait)
        {
            return (null, SampledSound.LoadingSentence);
        }

        bool joinsPlaying = step == RecordStart.Join;
        if (!joinsPlaying)
        {
            StartPlayAtCursor();
        }

        if (transport.IsPlaying != true || !player.HasStarted || lastPlayStart is null)
        {
            return (null, Message.Length > 0 ? Message : CannotRecordHere);
        }

        double heard = player.HeardMilliseconds;
        double startMilliseconds = joinsPlaying ? heard : lastPlayStart.Milliseconds;
        bool isInCountIn = joinsPlaying && heard < player.Position.TotalMilliseconds;
        if (isInCountIn)
        {
            return (null, CountInRunning);
        }

        if (transport.WrittenTickAt(startMilliseconds) is not { } startTick)
        {
            EndSound(backToStart: true);
            return (null, CannotRecordHere);
        }

        player.SetRunsUntilStopped(true);
        return (new RollRecordingPlay(startTick, startMilliseconds, heard, PlaySpeedPercent, transport.PlayOrderForTake(), () => SoundDevice.Engine.PlaceBeforeSleep), "");
    }

    private void StartPlayAtCursor()
    {
        isStartingRecording = true;
        try
        {
            Play(atCursor: true);
        }
        finally
        {
            isStartingRecording = false;
        }
    }
}

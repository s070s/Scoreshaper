using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Editor's part of recording in the piano roll (FR-N06): it starts the song with its own count-in, metronome and speed, and says where the music begins.</summary>
public sealed partial class EditorViewModel
{
    private const string LoopingBlocksRecording = "Switch looping off to record.";
    private const string CountInRunning = "Wait for the count-in to end, then press Record.";
    private const string CannotRecordHere = "This place cannot be played, so nothing can be recorded here.";

    /// <summary>The play start of the last <see cref="Play"/>: where the sound began, which a recording needs.</summary>
    private PlayStart? lastPlayStart;

    /// <summary>True while <see cref="PlayForRecording"/> starts the sound, so the roll does not take that start for a restart that ends a take.</summary>
    private bool isStartingRecording;

    public (RollRecordingPlay? Play, string Problem) PlayForRecording()
    {
        if (transport is null || screen is null)
        {
            return (null, "Open or make a song first.");
        }

        if (transport.Loops)
        {
            return (null, LoopingBlocksRecording);
        }

        bool joinsPlaying = transport.IsPlaying && player.HasSound;
        if (!joinsPlaying)
        {
            StartPlayAtCursor();
        }

        if (transport.IsPlaying != true || !player.HasSound || lastPlayStart is null)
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

        var playOrder = new RollPlayOrder(transport.WrittenTickAt, transport.PlayedBars());
        return (new RollRecordingPlay(startTick, startMilliseconds, heard, PlaySpeedPercent, playOrder), "");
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

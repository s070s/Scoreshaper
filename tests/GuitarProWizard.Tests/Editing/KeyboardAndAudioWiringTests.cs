namespace GuitarProWizard.Tests.Editing;

/// <summary>The wiring of the MIDI keyboard, the speed keys, the audio file and the short previews in the App, which the tests cannot reference.</summary>
public sealed class KeyboardAndAudioWiringTests
{
    private const string Hub = "MidiInputHub.cs";
    private const string Score = "EditorViewModel.cs";
    private const string Keyboard = "EditorViewModel.MidiKeyboard.cs";
    private const string Audio = "EditorViewModel.BackingAudio.cs";
    private const string Roll = "PianoRollViewModel.MidiInput.cs";

    [Theory]
    [InlineData("public static void SetDeviceOn(", "ReleaseHeldNotes();")]
    [InlineData("public static void SetDeviceOn(", "ReportLost(MidiInputDeviceList.SwitchedOffSentence(name));")]
    [InlineData("private static void CloseStaleConnections(", "KeysLetGo?.Invoke();")]
    [InlineData("public static void SetVoice(", "if (published == newVoice)")]
    public void TheHub_LetsGoOfTheKeys_AndPublishesOnlyAnotherSound(string method, string expected)
    {
        Assert.Contains(expected, AppSource.Method(AppSource.File("Sound", Hub), method), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Keyboard, "private void StartMidiKeyboard()", "MidiInputHub.KeysLetGo += ForgetHeldScoreKeys;")]
    [InlineData(Roll, "private void StopMidiInput()", "MidiInputHub.KeysLetGo -= ForgetHeldMidiKeys;")]
    [InlineData(Score, "private void OpenPath(string path, Action? whenShown)", "ForgetHeldScoreKeys();")]
    [InlineData(Score, "private void Show(EditorSongResult result)", "ForgetHeldScoreKeys();")]
    [InlineData(Score, "private void CloseWithoutAsking()", "ForgetHeldScoreKeys();")]
    [InlineData(Score, "partial void OnMessageChanged(string value)", "ShowNotice(RecordingStatus);")]
    [InlineData(Score, "private void StepSpeed(int steps)", "PlaybackSpeeds.SteppedFrom(trainer is not null, player.SpeedPercent, PlaySpeedPercent)")]
    [InlineData(Score, "private void OpenSpeedTrainer()", "AskSpeedTrainerTop(editorSettings().SpeedTrainerTopPercent, PlaySpeedPercent)")]
    [InlineData(Score, "private void RebuildOverlay()", "PublishScoreVoice();")]
    [InlineData(Score, "private void RebuildOverlay()", "PianoRoll.PublishLiveVoice();")]
    [InlineData(Keyboard, "private void ShowHeldChord()", "if (Message == heldChordLine)")]
    [InlineData(Keyboard, "private void ShowHeldChord()", "isDrums ? \"\"")]
    [InlineData(Keyboard, "private void PublishScoreVoice()", "SoundInForce.At(")]
    [InlineData(Roll, "private void ShowHeldChord()", "IsDrumTrack ? \"\"")]
    [InlineData(Roll, "public void PublishLiveVoice()", "SoundInForce.At(track, CursorTick())")]
    [InlineData("PianoRollViewModel.Scale.cs", "private string ChordStatusText()", "|| IsDrumTrack")]
    [InlineData("EditorViewModel.PianoRoll.cs", "private void PlayPreview(", "tick: tick")]
    [InlineData(Audio, "private void ChangeBackingOffset()", "BackingAudioStore.IsSameEntry(entry, backingEntry)")]
    [InlineData(Audio, "private void RemoveBackingAudio()", "BackingAudioStore.IsSameEntry(entry, backingEntry)")]
    [InlineData(Audio, "private void RemoveBackingAudio()", "takenOffEntry = entry;")]
    [InlineData(Audio, "private void RestoreBackingAudio(", "takenOffEntry = null;")]
    [InlineData(Audio, "private void UseBackingAudio(", "takenOffEntry = replaced;")]
    [InlineData(Audio, "private Action? PrepareBackingAudio(", "backingRead is { IsNew: true }")]
    [InlineData(Audio, "private void OnWaveformTick()", "transport?.BarTimes()")]
    public void TheViewModels_AskTheseRules(string file, string method, string expected)
    {
        Assert.Contains(expected, AppSource.Method(AppSource.File("ViewModels", file), method), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AudioExportWindow.xaml.cs", "EditorAudioExport.WholeSongTip(playsRepeats)")]
    [InlineData("AudioExportWindow.xaml.cs", "EditorAudioExport.RepeatsNote(playsRepeats)")]
    [InlineData("EditorWaveform.cs", "if (times[bar] is not { } time)")]
    public void TheWindows_ShowTheseRules(string file, string expected)
    {
        Assert.Contains(expected, AppSource.File(file), StringComparison.Ordinal);
    }
}

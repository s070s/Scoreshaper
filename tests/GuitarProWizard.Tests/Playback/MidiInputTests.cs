using System.Text.Json;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Playback;

public sealed class MidiInputTests
{
    private static readonly LiveVoice Piano = new(Channel: 2, Program: 4, IsDrums: false);
    private static readonly LiveVoice Drums = new(Channel: 9, Program: 0, IsDrums: true);

    private static int Pack(int status, int first, int second) => status | (first << 8) | (second << 16);

    private static MidiInputEvent NoteOn(int key, int velocity) => new(MidiInputKind.NoteOn, 0, key, velocity, false, "Keys", 0);

    private static MidiInputEvent NoteOff(int key) => new(MidiInputKind.NoteOff, 0, key, 0, false, "Keys", 0);

    // ----- Reading messages -----

    [Fact]
    public void Decode_NoteOn_KeepsKeyAndVelocityAsPlayed()
    {
        var played = MidiInputMessage.Decode(Pack(0x93, 60, 101), "Keys", 12.5);

        Assert.Equal(new MidiInputEvent(MidiInputKind.NoteOn, 3, 60, 101, false, "Keys", 12.5), played);
    }

    [Theory]
    [InlineData(0x90, 60, 0)]
    [InlineData(0x80, 60, 64)]
    public void Decode_NoteOffOrNoteOnWithVelocityZero_IsANoteOff(int status, int key, int velocity)
    {
        var played = MidiInputMessage.Decode(Pack(status, key, velocity), "Keys", 0);

        Assert.Equal(MidiInputKind.NoteOff, played!.Value.Kind);
        Assert.Equal(key, played.Value.Key);
        Assert.Equal(0, played.Value.Velocity);
    }

    [Theory]
    [InlineData(127, true)]
    [InlineData(64, true)]
    [InlineData(63, false)]
    [InlineData(0, false)]
    public void Decode_SustainPedal_IsDownFromSixtyFour(int value, bool isDown)
    {
        var played = MidiInputMessage.Decode(Pack(0xB0, 64, value), "Keys", 0);

        Assert.Equal(MidiInputKind.Sustain, played!.Value.Kind);
        Assert.Equal(isDown, played.Value.IsSustainDown);
    }

    [Theory]
    [InlineData(0xE0)]
    [InlineData(0xC0)]
    [InlineData(0xB0)]
    public void Decode_MessagesTheAppDoesNotUse_AreNull(int status)
    {
        Assert.Null(MidiInputMessage.Decode(Pack(status, 1, 50), "Keys", 0));
    }

    // ----- Sounding the notes -----

    [Fact]
    public void MessagesFor_NoteOnWhileIdle_SetsTheInstrumentThenStrikesTheNoteAtItsVelocity()
    {
        int[] messages = new MidiLiveSound().MessagesFor(NoteOn(64, 77), Piano, songPlays: false);

        Assert.Equal([Pack(0xC2, 4, 0), Pack(0xB2, 7, 127), Pack(0xB2, 10, 64), Pack(0x92, 64, 77)], messages);
    }

    [Fact]
    public void MessagesFor_NoteOnWhileTheSongPlays_SendsNoInstrumentChange()
    {
        int[] messages = new MidiLiveSound().MessagesFor(NoteOn(64, 77), Piano, songPlays: true);

        Assert.Equal([Pack(0x92, 64, 77)], messages);
    }

    [Fact]
    public void MessagesFor_DrumTrack_PlaysOnChannelTenWithoutAnInstrumentChange()
    {
        int[] messages = new MidiLiveSound().MessagesFor(NoteOn(38, 100), Drums, songPlays: false);

        Assert.Equal([Pack(0xB9, 7, 127), Pack(0xB9, 10, 64), Pack(0x99, 38, 100)], messages);
    }

    [Fact]
    public void MessagesFor_AKeyWithNoSongPlaying_SendsTheInstrumentVolumeAndPanOfTheTrackBeforeTheNote()
    {
        var quiet = new LiveVoice(Channel: 2, Program: 4, IsDrums: false, Volume: 16, Pan: 0);

        int[] messages = new MidiLiveSound().MessagesFor(NoteOn(64, 77), quiet, songPlays: false);

        Assert.Equal([Pack(0xC2, 4, 0), Pack(0xB2, 7, 16), Pack(0xB2, 10, 0), Pack(0x92, 64, 77)], messages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MessagesFor_ADrumTrackAtHalfVolume_StrikesAtHalfTheVelocity(bool songPlays)
    {
        var half = new LiveVoice(Channel: 9, Program: 0, IsDrums: true, Volume: 64);

        int[] messages = new MidiLiveSound().MessagesFor(NoteOn(38, 100), half, songPlays);

        Assert.Equal(Pack(0x99, 38, 50), messages[^1]);
    }

    [Fact]
    public void MessagesFor_ASilentTrack_IsHeardOnlyWhileNoSongPlays()
    {
        var drums = new LiveVoice(Channel: 9, Program: 0, IsDrums: true, Volume: 0);
        var piano = new LiveVoice(Channel: 2, Program: 4, IsDrums: false, Volume: 0);

        Assert.Empty(new MidiLiveSound().MessagesFor(NoteOn(38, 100), drums, songPlays: true));
        Assert.Equal(Pack(0x99, 38, 79), new MidiLiveSound().MessagesFor(NoteOn(38, 100), drums, songPlays: false)[^1]);
        Assert.Contains(Pack(0xB2, 7, 100), new MidiLiveSound().MessagesFor(NoteOn(64, 77), piano, songPlays: false));
        Assert.Equal([Pack(0x92, 64, 77)], new MidiLiveSound().MessagesFor(NoteOn(64, 77), piano, songPlays: true));
    }

    [Fact]
    public void MessagesFor_NoteOff_EndsTheNoteOnTheChannelItStartedOn_EvenAfterTheTrackChanged()
    {
        var sound = new MidiLiveSound();
        sound.MessagesFor(NoteOn(60, 90), Piano, songPlays: false);

        int[] messages = sound.MessagesFor(NoteOff(60), Drums, songPlays: false);

        Assert.Equal([Pack(0x82, 60, 0)], messages);
    }

    [Fact]
    public void MessagesFor_NoteOffOfAKeyNeverStruck_SendsNothing()
    {
        Assert.Empty(new MidiLiveSound().MessagesFor(NoteOff(60), Piano, songPlays: false));
    }

    [Fact]
    public void MessagesFor_SustainPedal_IsSentOnTheVoiceChannel()
    {
        var down = new MidiInputEvent(MidiInputKind.Sustain, 0, 0, 0, true, "Keys", 0);

        Assert.Equal([Pack(0xB2, 64, 127)], new MidiLiveSound().MessagesFor(down, Piano, songPlays: false));
    }

    [Fact]
    public void ReleaseAll_EndsEveryHeldKeyOnce()
    {
        var sound = new MidiLiveSound();
        sound.MessagesFor(NoteOn(60, 90), Piano, songPlays: false);
        sound.MessagesFor(NoteOn(64, 90), Drums, songPlays: false);

        int[] released = sound.ReleaseAll();

        Assert.Equal(new[] { Pack(0x82, 60, 0), Pack(0x89, 64, 0) }.Order(), released.Order());
        Assert.Empty(sound.ReleaseAll());
    }

    // ----- The device list -----

    private static MidiInputDeviceList ListWith(MidiInputSettings settings) => new(() => settings);

    [Fact]
    public void NoDevices_GiveAnEmptyList()
    {
        var list = ListWith(new MidiInputSettings());

        var (hasChanged, newNames) = list.Refresh([]);

        Assert.False(hasChanged);
        Assert.Empty(newNames);
        Assert.Empty(list.Devices);
        Assert.Empty(list.OnNames());
    }

    [Fact]
    public void FirstScan_PutsEveryDeviceOn_AndRemembersThem()
    {
        var settings = new MidiInputSettings();
        var list = ListWith(settings);

        list.Refresh(["Keys", "Pads"]);

        Assert.Equal(["Keys", "Pads"], list.OnNames());
        Assert.Equal(["Keys", "Pads"], settings.OnDevices);
    }

    [Fact]
    public void DeviceTurnedOff_StaysOffNextTime_ByName()
    {
        var settings = new MidiInputSettings();
        var first = ListWith(settings);
        first.Refresh(["Keys", "Pads"]);
        first.SetOn("Pads", false);

        var second = ListWith(settings);
        second.Refresh(["Pads", "Keys"]);

        Assert.Equal(["Keys"], second.OnNames());
        Assert.Equal("Off", second.Devices.Single(device => device.Name == "Pads").StatusText);
    }

    [Fact]
    public void DevicePluggedInLater_IsListedOffUntilClicked_AndIsReportedAsNew()
    {
        var list = ListWith(new MidiInputSettings());
        list.Refresh(["Keys"]);

        var (hasChanged, newNames) = list.Refresh(["Keys", "Pads"]);

        Assert.True(hasChanged);
        Assert.Equal(["Pads"], newNames);
        Assert.Equal(["Keys"], list.OnNames());
        Assert.True(list.SetOn("Pads", true));
        Assert.Equal(["Keys", "Pads"], list.OnNames());
    }

    [Fact]
    public void DevicePluggedInLater_ThatWasOnBefore_IsOnAgain()
    {
        var settings = new MidiInputSettings();
        var list = ListWith(settings);
        list.Refresh(["Keys"]);
        list.Refresh([]);

        list.Refresh(["Keys"]);

        Assert.Equal(["Keys"], list.OnNames());
    }

    [Fact]
    public void DeviceUnplugged_LeavesTheList()
    {
        var list = ListWith(new MidiInputSettings());
        list.Refresh(["Keys", "Pads"]);

        var (hasChanged, _) = list.Refresh(["Pads"]);

        Assert.True(hasChanged);
        Assert.Equal(["Pads"], list.Devices.Select(device => device.Name));
    }

    [Fact]
    public void SameScanAgain_ChangesNothing()
    {
        var list = ListWith(new MidiInputSettings());
        list.Refresh(["Keys"]);

        Assert.False(list.Refresh(["Keys"]).HasChanged);
    }

    [Fact]
    public void Problem_ShowsInTheStatus_AndTurningTheDeviceOnClearsIt()
    {
        var list = ListWith(new MidiInputSettings());
        list.Refresh(["Keys"]);

        Assert.True(list.SetProblem("Keys", MidiInputDeviceList.InUseSentence));
        Assert.False(list.SetProblem("Keys", MidiInputDeviceList.InUseSentence));
        Assert.Equal("In use by another program", list.Devices[0].StatusText);

        list.SetOn("Keys", false);
        list.SetOn("Keys", true);
        Assert.Equal("On, ready to play", list.Devices[0].StatusText);
    }

    [Fact]
    public void UniqueNames_NumberTheSecondAndThirdDeviceOfTheSameName()
    {
        Assert.Equal(["Keys", "Pads", "Keys (2)", "Keys (3)"], MidiInputDeviceList.UniqueNames(["Keys", "Pads", "Keys", "Keys"]));
    }

    [Fact]
    public void Settings_SaveAndLoad_AndOldFilesWithoutTheSectionLoadEmptyLists()
    {
        var settings = new WizardSettings { MidiInput = { OnDevices = ["Keys"], OffDevices = ["Pads"] } };

        var loaded = JsonSerializer.Deserialize<WizardSettings>(JsonSerializer.Serialize(settings))!;
        var old = JsonSerializer.Deserialize<WizardSettings>("{}")!;

        Assert.Equal(["Keys"], loaded.MidiInput.OnDevices);
        Assert.Equal(["Pads"], loaded.MidiInput.OffDevices);
        Assert.Empty(old.MidiInput.OnDevices);
        Assert.True(old.HasAllParts());
    }

    // ----- The sustain pedal never hangs -----

    private static MidiInputEvent PedalDown => new(MidiInputKind.Sustain, 0, 0, 0, true, "Keys", 0);

    private static MidiInputEvent PedalUp => new(MidiInputKind.Sustain, 0, 0, 0, false, "Keys", 0);

    [Fact]
    public void StopEverything_SendsAllNotesOffAndPedalUpOnEveryChannel()
    {
        int[] messages = MidiLiveSound.StopEverything();

        Assert.Equal(32, messages.Length);
        for (int channel = 0; channel < 16; channel++)
        {
            Assert.Contains(Pack(0xB0 + channel, 123, 0), messages);
            Assert.Contains(Pack(0xB0 + channel, 64, 0), messages);
        }
    }

    [Fact]
    public void ReleaseAll_AlsoLiftsAPedalThatIsStillDown()
    {
        var sound = new MidiLiveSound();
        sound.MessagesFor(PedalDown, Piano, songPlays: false);

        Assert.Equal([Pack(0xB2, 64, 0)], sound.ReleaseAll());
        Assert.Empty(sound.ReleaseAll());
    }

    [Fact]
    public void APedalUp_WithNoTrackInTheRoll_StillLiftsThePedalWhereItWentDown()
    {
        var sound = new MidiLiveSound();
        sound.MessagesFor(PedalDown, Piano, songPlays: false);

        Assert.Equal([Pack(0xB2, 64, 0)], sound.MessagesFor(PedalUp, default, songPlays: false));
    }

    [Fact]
    public void APedalUp_AfterTheTrackChanged_GoesToTheChannelOfTheDownAndNotTheNewOne()
    {
        var sound = new MidiLiveSound();
        var other = new LiveVoice(Channel: 5, Program: 0, IsDrums: false);
        sound.MessagesFor(PedalDown, Piano, songPlays: false);

        Assert.Equal([Pack(0xB2, 64, 0)], sound.MessagesFor(PedalUp, other, songPlays: false));
    }

    [Fact]
    public void APedalUp_ForAPedalNeverPressedHere_SendsNothing()
    {
        // Else it would lift the sustain of the song's own track on that channel.
        var sound = new MidiLiveSound();

        Assert.Empty(sound.MessagesFor(PedalUp, default, songPlays: true));
    }

    // ----- A handle that no longer belongs to its device -----

    [Fact]
    public void MustReopen_IsFalse_WhenTheNameStaysAtItsNumber()
    {
        Assert.False(MidiInputDeviceList.MustReopen(1, ["A", "B"], "B"));
    }

    [Fact]
    public void MustReopen_IsTrue_WhenTheNameNowStandsAtAnotherNumber()
    {
        // Two identical keyboards: the first was unplugged, so "A (2)" became "A" at number 0.
        Assert.True(MidiInputDeviceList.MustReopen(1, ["A"], "A (2)"));
        Assert.True(MidiInputDeviceList.MustReopen(0, ["B", "A"], "A"));
    }

    [Fact]
    public void MustReopen_IsFalse_WhenAnotherDeviceIsPluggedInAfterIt()
    {
        // Plugging in a second keyboard must not cut a take played on the first.
        Assert.False(MidiInputDeviceList.MustReopen(0, ["A", "B"], "A"));
    }

    // ----- Why no keyboard can be used -----

    [Fact]
    public void WhyNoKeyboard_SaysNoneIsOn_WithoutADeviceOrWithOneSwitchedOff()
    {
        var list = new MidiInputDeviceList(() => new MidiInputSettings());
        Assert.Equal(MidiInputDeviceList.NoKeyboardSentence, MidiInputDeviceList.WhyNoKeyboard(list.Devices));

        list.Refresh(["Keys"]);
        list.SetOn("Keys", false);

        Assert.Equal("No MIDI keyboard is on. Plug one in and switch it on in All settings, MIDI input.", MidiInputDeviceList.WhyNoKeyboard(list.Devices));
    }

    [Theory]
    [InlineData(MidiInputDeviceList.InUseSentence, "The MIDI keyboard Keys is in use by another program. Close that program, then try again.")]
    [InlineData(MidiInputDeviceList.NotOpenedSentence, "Windows could not open the MIDI keyboard Keys. Unplug it, plug it in again, then try again.")]
    public void WhyNoKeyboard_NamesTheKeyboardThatCannotBeUsed_UntilItsProblemIsCleared(string problem, string sentence)
    {
        var list = new MidiInputDeviceList(() => new MidiInputSettings());
        list.Refresh(["Keys"]);
        list.SetProblem("Keys", problem);
        Assert.Equal(sentence, MidiInputDeviceList.WhyNoKeyboard(list.Devices));

        list.SetProblem("Keys", "");

        Assert.Equal("", MidiInputDeviceList.WhyNoKeyboard(list.Devices));
    }

    [Theory]
    [InlineData("PianoRollViewModel.Recording.cs", "private EditResult StartRecording(")]
    [InlineData("EditorViewModel.MidiKeyboard.cs", "private void StartScoreTake(")]
    [InlineData("EditorViewModel.MidiKeyboard.cs", "public bool MidiKeyboardEntry")]
    public void RecordAndTheEntrySwitch_LookAgainAndSayWhy(string file, string method)
    {
        Assert.Contains("MidiInputHub.WhyNoKeyboard()", AppSource.Method(AppSource.File("ViewModels", file), method));
        Assert.Contains("Rescan();", AppSource.Method(AppSource.File("Sound", "MidiInputHub.cs"), "public static string WhyNoKeyboard("));
    }

    [Fact]
    public void KeyboardPiano_DoesNotSayThatNothingSounds()
    {
        Assert.DoesNotContain("nothing sounds", AppSource.File("ViewModels", "PianoRollViewModel.Input.cs"));
    }


    [Fact]
    public void AKeyboardSwitchedOffInSettings_HasASentenceOfItsOwn()
    {
        Assert.Equal("MIDI keyboard Keys was switched off in All settings.", MidiInputDeviceList.SwitchedOffSentence("Keys"));
    }

    // ----- Two keyboards with one name, told apart by Windows' name of the connection -----

    private static readonly (string Name, string InterfaceName)[] Twins = [("Keys", "usb-a"), ("Keys", "usb-b")];

    [Fact]
    public void TwoEqualKeyboards_TheSecondKeepsItsNameAndStaysOpen_WhenTheFirstGoesAndComesBack()
    {
        var settings = new MidiInputSettings();
        var list = new MidiInputDeviceList(() => settings);
        var deviceNames = new MidiDeviceNames();
        list.Refresh(deviceNames.Shown(Twins));
        list.SetOn("Keys", false);

        var alone = deviceNames.Shown([Twins[1]]);
        list.Refresh(alone);

        Assert.Equal(["Keys (2)"], alone);
        Assert.Equal(["Keys (2)"], list.OnNames());
        Assert.False(MidiInputDeviceList.MustReopen(1, "usb-b", "usb-b", alone, "Keys (2)"));

        var back = deviceNames.Shown(Twins);
        list.Refresh(back);

        Assert.Equal(["Keys", "Keys (2)"], back);
        Assert.Equal(["Keys (2)"], list.OnNames());
    }

    [Fact]
    public void ANewKeyboard_TakesTheFirstFreeName_AndAnotherOneUnderAShownNameIsOpenedAnew()
    {
        var deviceNames = new MidiDeviceNames();
        deviceNames.Shown(Twins);
        deviceNames.Shown([Twins[1]]);

        var names = deviceNames.Shown([("Keys", "usb-c"), Twins[1]]);

        Assert.Equal(["Keys", "Keys (2)"], names);
        Assert.True(MidiInputDeviceList.MustReopen(0, "usb-a", "usb-c", names, "Keys"));
    }

    [Fact]
    public void WithoutNamesOfTheConnections_KeyboardsAreNumberedAndReopenedByTheirPlace()
    {
        var deviceNames = new MidiDeviceNames();

        Assert.Equal(["Keys", "Keys (2)"], deviceNames.Shown([("Keys", ""), ("Keys", "")]));
        Assert.Equal(["Keys"], deviceNames.Shown([("Keys", "")]));
        Assert.False(MidiInputDeviceList.MustReopen(0, "", "", ["Keys"], "Keys"));
        Assert.True(MidiInputDeviceList.MustReopen(1, "", "", ["Keys"], "Keys (2)"));
    }

    [Fact]
    public void TheApp_ComparesTheNamesOfTheConnectionsBeforeItReopens()
    {
        string stale = AppSource.Method(AppSource.File("Sound", "MidiInputHub.cs"), "private static void CloseStaleConnections(");

        Assert.Contains("input.InterfaceOf(device.Name)", stale);
    }
}

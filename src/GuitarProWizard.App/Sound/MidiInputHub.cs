using System.Diagnostics;
using System.Windows.Threading;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// The app's one MIDI keyboard input: the list of devices (on or off, remembered by name), the open devices, the notes sounding through the app's sound
/// (SoundDevice) with the active track's instrument, and the news for the window (a light, a sentence). Everything but <see cref="EventReceived"/> is used on the window's thread.
/// New and removed devices are found by looking again every <see cref="RescanSeconds"/> seconds (and when the MIDI input page opens): a timer is simpler and
/// more reliable than Windows' device-change message, which does not name MIDI devices.
/// </summary>
internal static class MidiInputHub
{
    private const int RescanSeconds = 2;
    private const string NoDevicesSentence = "No MIDI keyboard found. Plug one in and it appears here.";

    private static readonly LiveKeyPlayer Keys = new(new LiveOutput(), () => SoundDevice.IsPlaying);
    private static readonly HiHatEdgeKeyTranslator EdgeKeys = new();
    private static readonly MidiLossReports LossReports = new();
    private static readonly DispatcherTimer RescanTimer = new() { Interval = TimeSpan.FromSeconds(RescanSeconds) };
    private static WindowsMidiInput? input;
    private static MidiInputDeviceList? list;
    private static Dispatcher? dispatcher;

    // A boxed LiveVoice (or null): one reference is read and written in one step, so the Windows thread never sees half of a new voice.
    private static volatile object? voice;
    private static int isActivityPosted;
    private static int isOpeningSynth;
    private static string lastDevice = "";
    private static Func<MidiInputSettings>? settingsOf;

    /// <summary>The device list changed (found, unplugged, turned on or off, a problem).</summary>
    public static event Action? DevicesChanged;

    /// <summary>A plain sentence for the person (a device was unplugged, a new one was found), and whether it is a problem.</summary>
    public static event Action<MidiNotice>? Notice;

    /// <summary>MIDI arrived from the named device; raised for the first event after the last one was handled, so a fast run does not flood the window.</summary>
    public static event Action<string>? Activity;

    /// <summary>
    /// Every note and pedal event, on a Windows thread, with one clock for all devices: for recording and step entry. Handlers must be quick and
    /// must not touch the window.
    /// </summary>
    public static event Action<MidiInputEvent>? EventReceived;

    /// <summary>A keyboard that was on is gone (unplugged or switched off by Windows); raised on the window's thread with the sentence that says why (BR-GH4), so a take can stop cleanly.</summary>
    public static event Action<string>? DeviceLost;

    /// <summary>The held keys were let go although the keyboard stays (it is opened again): whoever counts held keys forgets them.</summary>
    public static event Action? KeysLetGo;

    /// <summary>The clock of <see cref="MidiInputEvent.Milliseconds"/> now, in milliseconds (0 before the input started): a take reads it to place its start and stop.</summary>
    public static double NowMilliseconds => input?.NowMilliseconds ?? 0;

    /// <summary>The MIDI input settings now (the recording offset and tidying); the defaults before the input started.</summary>
    public static MidiInputSettings Settings => settingsOf?.Invoke() ?? new MidiInputSettings();

    public static IReadOnlyList<MidiInputDevice> Devices => list?.Devices ?? [];

    /// <summary>The line for the Settings page when there is no device ("" otherwise).</summary>
    public static string EmptyText => Devices.Count == 0 ? NoDevicesSentence : "";

    /// <summary>The longest time from Windows handing over a key to the note sent to the synth, since the app started (milliseconds); for the debug line.</summary>
    public static double WorstMilliseconds { get; private set; }

    /// <summary>Starts looking for keyboards. Call once, on the window's thread, after the settings are loaded.</summary>
    public static void Start(Func<MidiInputSettings> settingsOf)
    {
        if (list is not null)
        {
            return;
        }

        dispatcher = Dispatcher.CurrentDispatcher;
        SoundDevice.HeldKeys = Keys;
        MidiInputHub.settingsOf = settingsOf;
        list = new MidiInputDeviceList(settingsOf);
        input = new WindowsMidiInput();
        input.Received += OnReceived;
        input.DeviceClosed += OnDeviceClosed;
        RescanTimer.Tick += (_, _) => Rescan();
        RescanTimer.Start();
        LookFirstTimeBesideTheWindow(input, dispatcher);
    }

    // The first list of devices takes Windows about 100 ms (it starts its MIDI service), so it is asked on a pool thread; the window's thread then
    // looks at the devices with that list, and the calls after it are quick.
    private static void LookFirstTimeBesideTheWindow(WindowsMidiInput windowsInput, Dispatcher windowDispatcher) =>
        _ = Task.Run(() =>
        {
            IReadOnlyList<string> names = windowsInput.ListDevices();
            windowDispatcher.BeginInvoke(() => Rescan(names));
        });

    /// <summary>The active track's sound changed (null: no roll shows a track). Notes already held end on the channel they began on.</summary>
    public static void SetVoice(LiveVoice? newVoice)
    {
        // The window asks at every move of the cursor; only another sound is published.
        LiveVoice? published = voice is LiveVoice current ? current : null;
        if (published == newVoice)
        {
            return;
        }

        voice = newVoice is { } value ? value : null;
        if (newVoice is not null && Interlocked.Exchange(ref isOpeningSynth, 1) == 0)
        {
            // Opens the synth now, so the first key is not slowed by opening it; opening takes about 400 ms, so it is done beside the window. A key
            // played before it is open waits for it in SendLive (the output is locked), as it would have without this.
            _ = Task.Run(() => SoundDevice.IsAvailable);
        }
    }

    /// <summary>
    /// Sounds a note of the computer keyboard through the same live voice as the MIDI keyboard, also while a song plays. Used on the window's thread.
    /// </summary>
    public static void PlayLive(MidiInputEvent played) => Keys.Play(played, voice is LiveVoice current ? current : null);

    /// <summary>The person turned a device on or off in Settings: it is opened or closed now and remembered.</summary>
    public static void SetDeviceOn(string name, bool isOn)
    {
        if (list is null || !list.SetOn(name, isOn))
        {
            return;
        }

        Reconcile();
        if (!isOn)
        {
            // No key-up arrives from a closed device.
            ReleaseHeldNotes();
            ReportLost(MidiNotice.SwitchedOff(name));
        }

        DevicesChanged?.Invoke();
    }

    /// <summary>Reset all settings: every listed keyboard is on again and remembered, as at a first start.</summary>
    public static void StartAgain()
    {
        if (list is null)
        {
            return;
        }

        MidiKeyboardsReset.AllOnAgain(list);
        Reconcile();
        DevicesChanged?.Invoke();
    }

    /// <summary>Looks at the connected devices again: new ones are listed, gone ones leave (with a sentence), wanted ones are opened and unwanted ones closed.</summary>
    public static void Rescan()
    {
        if (list is null || input is null)
        {
            return;
        }

        Rescan(input.ListDevices());
    }

    /// <summary>
    /// Why no keyboard can be used, "" when one can (<see cref="MidiInputDeviceList.WhyNoKeyboard"/>). It looks again first: a keyboard another program
    /// held is opened only by that, so that "then try again" is true.
    /// </summary>
    public static string WhyNoKeyboard()
    {
        if (MidiInputDeviceList.WhyNoKeyboard(Devices).Length > 0)
        {
            Rescan();
        }

        return MidiInputDeviceList.WhyNoKeyboard(Devices);
    }

    private static void Rescan(IReadOnlyList<string> names)
    {
        if (list is null || input is null)
        {
            return;
        }

        foreach (string gone in list.Devices.Select(device => device.Name).Where(name => !names.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList())
        {
            Lose(gone, list.Devices.First(device => device.Name == gone).IsOn);
        }

        var (hasChanged, newNames) = list.Refresh(names);
        LossReports.Listed(names);
        CloseStaleConnections(names);
        if (newNames.Count > 0)
        {
            var off = newNames.Where(name => !list.Devices.Any(device => device.IsOn && device.Name == name)).ToList();
            Notice?.Invoke(MidiNotice.Found(newNames, off));
        }

        bool hasProblemChanged = Reconcile();
        if (hasChanged || hasProblemChanged)
        {
            DevicesChanged?.Invoke();
        }
    }

    // A device whose number in Windows' list changed since it was opened (renamed twin, quick replug) has a handle that may be dead or another device's: it is
    // closed here, and Reconcile opens it again under its new number.
    private static void CloseStaleConnections(IReadOnlyList<string> names)
    {
        foreach (var device in list!.Devices)
        {
            if (input!.OpenedWith(device.Name) is not { } openedIndex
                || !MidiInputDeviceList.MustReopen(openedIndex, input.OpenedInterface(device.Name), input.InterfaceOf(device.Name), names, device.Name))
            {
                continue;
            }

            input.Close(device.Name);
            ReleaseHeldNotes();
            KeysLetGo?.Invoke();
        }
    }

    // Opens every device that is on and not open, closes every device that is off. True when a device's problem sentence changed.
    private static bool Reconcile()
    {
        bool hasProblemChanged = false;
        foreach (var device in list!.Devices.ToList())
        {
            if (!device.IsOn)
            {
                input!.Close(device.Name);
                continue;
            }

            hasProblemChanged |= list.SetProblem(device.Name, OpenProblem(device.Name));
        }

        return hasProblemChanged;
    }

    // "" when the device is open (or opens now), else the sentence that says why not (BR-GH35: busy in another program says so and the app carries on).
    private static string OpenProblem(string name) => input!.Open(name) switch
    {
        MidiOpenResult.Opened => "",
        MidiOpenResult.InUse => MidiInputDeviceList.InUseSentence,
        _ => MidiInputDeviceList.NotOpenedSentence,
    };

    // The device is gone: it stops cleanly (held notes end) and a sentence says why (BR-GH4).
    private static void Lose(string name, bool wasOn)
    {
        input!.Close(name);
        ReleaseHeldNotes();
        if (wasOn && LossReports.IsNews(name))
        {
            ReportLost(MidiNotice.Unplugged(name));
        }
    }

    private static void ReportLost(MidiNotice notice)
    {
        Notice?.Invoke(notice);
        DeviceLost?.Invoke(notice.Text);
    }

    /// <summary>Lets go of every key and the sustain pedal the live sound holds (Stop all sound).</summary>
    public static void ReleaseAll() => ReleaseHeldNotes();

    private static void ReleaseHeldNotes()
    {
        Keys.ReleaseAll();
    }

    // Runs on a Windows thread: sound first (nothing else may delay it), then the news for the window.
    private static void OnReceived(MidiInputEvent played)
    {
        long started = Stopwatch.GetTimestamp();
        // Without a track in the roll nothing new sounds, but a key or the pedal let go still ends what it started.
        LiveVoice? activeVoice = voice is LiveVoice current ? current : null;
        // Before anything hears it, so the sound, the take, step entry and the running picture get the same drum.
        played = EdgeKeys.Translate(played, activeVoice?.EdgeKeys ?? default);
        if (Keys.Play(played, activeVoice))
        {
            RecordLatency(played, started);
        }

        EventReceived?.Invoke(played);
        PostActivity(played.DeviceName);
    }

    /// <summary>The sound output of the keyboard's messages: the app's one Windows output, shared with the song.</summary>
    private sealed class LiveOutput : ISoundOutput
    {
        public void Send(int message) => SoundDevice.SendLive(message);
    }

    [Conditional("DEBUG")]
    private static void WriteLatency(double milliseconds) =>
        Debug.WriteLine($"MIDI input to synth: {milliseconds:0.000} ms (worst {WorstMilliseconds:0.000} ms)");

    private static void RecordLatency(MidiInputEvent played, long started)
    {
        if (played.Kind != MidiInputKind.NoteOn)
        {
            return;
        }

        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        WorstMilliseconds = Math.Max(WorstMilliseconds, milliseconds);
        WriteLatency(milliseconds);
    }

    private static void PostActivity(string deviceName)
    {
        lastDevice = deviceName;
        if (Interlocked.Exchange(ref isActivityPosted, 1) == 1)
        {
            return;
        }

        dispatcher?.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref isActivityPosted, 0);
            Activity?.Invoke(lastDevice);
        });
    }

    // Windows closed an open device by itself (it was unplugged): handled on the window's thread, which says why and looks again (BR-GH4).
    private static void OnDeviceClosed(string name)
    {
        dispatcher?.BeginInvoke(() =>
        {
            ReleaseHeldNotes();
            ReportLost(MidiNotice.Unplugged(name));
            LossReports.ToldByClosing(name);
            Rescan();
        });
    }

    /// <summary>The app closes: devices are closed and held notes end.</summary>
    public static void Close()
    {
        RescanTimer.Stop();
        input?.Dispose();
        ReleaseHeldNotes();
    }
}

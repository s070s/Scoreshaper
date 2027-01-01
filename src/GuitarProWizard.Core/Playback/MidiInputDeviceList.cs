using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Playback;

/// <summary>One MIDI input device of the list in Settings: its name, whether it is on, and a plain sentence when it cannot be used.</summary>
public sealed class MidiInputDevice(string name)
{
    public string Name { get; } = name;

    public bool IsOn { get; internal set; }

    /// <summary>Why the device cannot be used ("" when nothing is wrong), for example <see cref="MidiInputDeviceList.InUseSentence"/>.</summary>
    public string Problem { get; internal set; } = "";

    /// <summary>The line under the name in Settings: the problem, else whether the keyboard is on.</summary>
    public string StatusText => Problem.Length > 0 ? Problem : IsOn ? "On, ready to play" : "Off";
}

/// <summary>
/// The names the keyboards are shown by, kept as long as the app runs by the name Windows has for each device's connection, which differs for two equal
/// keyboards. So "Keys (2)" stays "Keys (2)" when "Keys" goes. Windows' own name is not kept in the settings: it changes with the USB socket.
/// </summary>
public sealed class MidiDeviceNames
{
    private readonly object gate = new();
    private readonly Dictionary<string, string> shownByInterface = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The unique names of the devices in Windows' order; a device without an interface name is numbered by its place, as before.</summary>
    public IReadOnlyList<string> Shown(IReadOnlyList<(string Name, string InterfaceName)> found)
    {
        lock (gate)
        {
            var shown = new string[found.Count];
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // The known devices first, so a new one never takes the name of one that is still there.
            for (int index = 0; index < found.Count; index++)
            {
                if (shownByInterface.TryGetValue(found[index].InterfaceName, out string? known) && taken.Add(known))
                {
                    shown[index] = known;
                }
            }

            for (int index = 0; index < found.Count; index++)
            {
                if (shown[index] is not null)
                {
                    continue;
                }

                shown[index] = FirstFree(found[index].Name, taken);
                if (found[index].InterfaceName.Length > 0)
                {
                    shownByInterface[found[index].InterfaceName] = shown[index];
                }
            }

            return shown;
        }
    }

    private static string FirstFree(string name, HashSet<string> taken)
    {
        string candidate = name;
        for (int number = 2; !taken.Add(candidate); number++)
        {
            candidate = $"{name} ({number})";
        }

        return candidate;
    }
}

/// <summary>
/// The MIDI keyboards Windows lists now, each on or off, remembered by name (BR-GH29). Keyboards found when the app starts are on unless the person turned
/// them off (BR-GH3); a keyboard plugged in later that was never seen before is listed off, and one click turns it on (BR-GH5). Windows names two
/// identical devices alike, so the second is called "Name (2)".
/// </summary>
public sealed class MidiInputDeviceList(Func<MidiInputSettings> settingsOf)
{
    public const string InUseSentence = "In use by another program";
    public const string NotOpenedSentence = "Windows could not open this device";

    /// <summary>The status line sentence when no keyboard is switched on.</summary>
    public const string NoKeyboardSentence = "No MIDI keyboard is on. Plug one in and switch it on in All settings, MIDI input.";

    /// <summary>Why no keyboard can be used, as a sentence that says what to do; "" when one can.</summary>
    public static string WhyNoKeyboard(IEnumerable<MidiInputDevice> devices)
    {
        var on = devices.Where(device => device.IsOn).ToList();
        if (on.Any(device => device.Problem.Length == 0))
        {
            return "";
        }

        if (on.FirstOrDefault(device => device.Problem == InUseSentence) is { } held)
        {
            return $"The MIDI keyboard {held.Name} is in use by another program. Close that program, then try again.";
        }

        return on.Count == 0 ? NoKeyboardSentence : $"Windows could not open the MIDI keyboard {on[0].Name}. Unplug it, plug it in again, then try again.";
    }

    /// <summary>The status line sentence when a keyboard that was on is gone (unplugged or switched off by Windows): its held notes have been let go.</summary>
    public static string LostSentence(string name) => $"MIDI keyboard {name} was unplugged or switched off, so MIDI input from it stopped.";

    /// <summary>The sentence when the person switched a keyboard off in All settings: its held notes have been let go.</summary>
    public static string SwitchedOffSentence(string name) => $"MIDI keyboard {name} was switched off in All settings.";

    private readonly List<MidiInputDevice> devices = [];
    private bool hasScanned;

    public IReadOnlyList<MidiInputDevice> Devices => devices;

    /// <summary>Names of the devices that are on, in list order.</summary>
    public IEnumerable<string> OnNames => devices.Where(device => device.IsOn).Select(device => device.Name);

    /// <summary>Gives repeated names a number so each device has its own name: A, A (2), A (3).</summary>
    public static IReadOnlyList<string> UniqueNames(IEnumerable<string> names)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (string name in names)
        {
            seen[name] = seen.GetValueOrDefault(name) + 1;
            result.Add(seen[name] == 1 ? name : $"{name} ({seen[name]})");
        }

        return result;
    }

    /// <summary>
    /// Whether a device that is open must be closed and opened again: Windows numbers the devices, and the handle belongs to that number. When the name now
    /// stands at another number (two identical keyboards, one renamed "A (2)" to "A"), the handle may belong to another device, so it is not trusted.
    /// A change in the number of devices alone does not count: another keyboard plugged in must not cut a take played on this one, and a device's own unplug
    /// arrives from Windows as its close message. <paramref name="openIndex"/> is the number the device had when it was opened; <paramref name="names"/> are
    /// the unique names now.
    /// </summary>
    public static bool MustReopen(int openIndex, IReadOnlyList<string> names, string name)
    {
        int indexNow = names.ToList().FindIndex(listed => listed.Equals(name, StringComparison.OrdinalIgnoreCase));
        return indexNow != openIndex;
    }

    /// <summary>
    /// <see cref="MustReopen(int, IReadOnlyList{string}, string)"/> with Windows' own name of the connection: where both are known, only another one under the
    /// shown name counts, not another number in the list.
    /// </summary>
    public static bool MustReopen(int openIndex, string openedInterface, string interfaceNow, IReadOnlyList<string> names, string name)
    {
        if (openedInterface.Length == 0 || interfaceNow.Length == 0)
        {
            return MustReopen(openIndex, names, name);
        }

        return !openedInterface.Equals(interfaceNow, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Makes the list match the device names Windows lists now (unique names). A device still there keeps its problem; one that went is dropped; a new one
    /// takes its remembered state. Returns the names that are new since the last scan (not the first scan), and whether anything changed.
    /// </summary>
    public (bool HasChanged, IReadOnlyList<string> NewNames) Refresh(IReadOnlyList<string> names)
    {
        var settings = settingsOf();
        bool isFirstScan = !hasScanned;
        hasScanned = true;
        bool hasChanged = devices.RemoveAll(device => !names.Contains(device.Name, StringComparer.OrdinalIgnoreCase)) > 0;
        var newNames = new List<string>();
        foreach (string name in names)
        {
            if (devices.Any(device => device.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            devices.Add(new MidiInputDevice(name) { IsOn = StartsOn(settings, name, isFirstScan) });
            hasChanged = true;
            if (!isFirstScan)
            {
                newNames.Add(name);
            }
        }

        if (hasChanged)
        {
            // List order follows Windows' order, so the Settings page does not shuffle.
            var order = names.ToList();
            devices.Sort((left, right) => order.IndexOf(left.Name).CompareTo(order.IndexOf(right.Name)));
        }

        return (hasChanged, newNames);
    }

    /// <summary>The person turned a device on or off: it is remembered by name. False when the device is not in the list or nothing changed.</summary>
    public bool SetOn(string name, bool isOn)
    {
        var device = Find(name);
        if (device is null || device.IsOn == isOn)
        {
            return false;
        }

        device.IsOn = isOn;
        device.Problem = "";
        Remember(settingsOf(), name, isOn);
        return true;
    }

    /// <summary>Sets or clears (with "") the sentence of a device that cannot be used. True when it changed.</summary>
    public bool SetProblem(string name, string problem)
    {
        var device = Find(name);
        if (device is null || device.Problem == problem)
        {
            return false;
        }

        device.Problem = problem;
        return true;
    }

    private MidiInputDevice? Find(string name) =>
        devices.FirstOrDefault(device => device.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static bool StartsOn(MidiInputSettings settings, string name, bool isFirstScan)
    {
        if (Contains(settings.OffDevices, name))
        {
            return false;
        }

        if (Contains(settings.OnDevices, name))
        {
            return true;
        }

        if (!isFirstScan)
        {
            return false;
        }

        // Found when the app starts and never seen before: on by default, and remembered as on.
        Remember(settings, name, true);
        return true;
    }

    private static void Remember(MidiInputSettings settings, string name, bool isOn)
    {
        settings.OnDevices.RemoveAll(known => known.Equals(name, StringComparison.OrdinalIgnoreCase));
        settings.OffDevices.RemoveAll(known => known.Equals(name, StringComparison.OrdinalIgnoreCase));
        (isOn ? settings.OnDevices : settings.OffDevices).Add(name);
    }

    private static bool Contains(List<string> names, string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);
}

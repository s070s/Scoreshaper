using System.Diagnostics;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.Sound;

/// <summary>What happened when a MIDI input device was opened.</summary>
internal enum MidiOpenResult { Opened, InUse, Failed }

/// <summary>
/// Windows' MIDI input (winmm, no package): lists the connected MIDI keyboards, opens the ones asked for and raises <see cref="Received"/> for every
/// note and pedal message. Windows calls back on a thread of its own, so <see cref="Received"/> and <see cref="DeviceClosed"/> run there: no window work in
/// them. The callback delegate is kept in a field so it is never collected while Windows may still call it. Never throws.
/// </summary>
internal sealed class WindowsMidiInput : IMidiInputSource, IDisposable
{
    private const int NoError = 0;
    private const int AlreadyAllocated = 4;
    private const int CallbackFunction = 0x30000;
    private const int MessageClose = 0x3C2;
    private const int MessageData = 0x3C3;

    private readonly MidiInProc callback;
    private readonly object gate = new();
    private readonly Dictionary<int, Connection> connections = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private int lastConnectionId;

    private delegate void MidiInProc(IntPtr handle, int message, IntPtr instance, IntPtr parameter1, IntPtr parameter2);

    /// <summary>An open device: its handle, its unique name, and the device number and device count it was opened with (see <see cref="MidiInputDeviceList.MustReopen"/>).</summary>
    private sealed record Connection(IntPtr Handle, string Name, int Index, int DeviceCount);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiInCaps
    {
        public ushort ManufacturerId;
        public ushort ProductId;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        public uint Support;
    }

    public WindowsMidiInput()
    {
        callback = OnCallback;
    }

    /// <summary>Raised on a Windows thread for each note-on, note-off and sustain message of an open device.</summary>
    public event Action<MidiInputEvent>? Received;

    /// <summary>Raised on a Windows thread when Windows closes an open device by itself (it was unplugged); the name is the one it was opened by.</summary>
    public event Action<string>? DeviceClosed;

    /// <summary>The milliseconds since this object was made: the one clock of every event.</summary>
    public double NowMilliseconds => clock.Elapsed.TotalMilliseconds;

    /// <summary>The unique names of the connected input devices, in Windows' order (empty with none).</summary>
    public IReadOnlyList<string> ListDevices()
    {
        var names = new List<string>();
        uint count = midiInGetNumDevs();
        for (uint device = 0; device < count; device++)
        {
            var caps = new MidiInCaps();
            bool isRead = midiInGetDevCapsW((UIntPtr)device, ref caps, (uint)Marshal.SizeOf<MidiInCaps>()) == NoError;
            names.Add(isRead ? caps.Name : $"MIDI input {device + 1}");
        }

        return MidiInputDeviceList.UniqueNames(names);
    }

    public bool IsOpen(string name)
    {
        lock (gate)
        {
            return connections.Values.Any(connection => connection.Name == name);
        }
    }

    /// <summary>The device number and the device count an open device was opened with; null when it is not open.</summary>
    public (int Index, int DeviceCount)? OpenedWith(string name)
    {
        lock (gate)
        {
            var found = connections.Values.FirstOrDefault(connection => connection.Name == name);
            return found is null ? null : (found.Index, found.DeviceCount);
        }
    }

    /// <summary>Opens the device with this unique name and starts it. A device already open stays open.</summary>
    public MidiOpenResult Open(string name)
    {
        if (IsOpen(name))
        {
            return MidiOpenResult.Opened;
        }

        var names = ListDevices().ToList();
        int index = names.IndexOf(name);
        if (index < 0)
        {
            return MidiOpenResult.Failed;
        }

        int id = Interlocked.Increment(ref lastConnectionId);
        int result = midiInOpen(out IntPtr handle, (uint)index, callback, (IntPtr)id, CallbackFunction);
        if (result != NoError)
        {
            return result == AlreadyAllocated ? MidiOpenResult.InUse : MidiOpenResult.Failed;
        }

        lock (gate)
        {
            connections[id] = new Connection(handle, name, index, names.Count);
        }

        if (midiInStart(handle) == NoError)
        {
            return MidiOpenResult.Opened;
        }

        Close(name);
        return MidiOpenResult.Failed;
    }

    /// <summary>Stops and closes the device with this name (nothing when it is not open).</summary>
    public void Close(string name)
    {
        Connection? found;
        lock (gate)
        {
            var pair = connections.FirstOrDefault(entry => entry.Value.Name == name);
            found = pair.Value;
            if (found is not null)
            {
                // Removed first, so the "closed" message that Windows sends for our own close is not taken for an unplug.
                connections.Remove(pair.Key);
            }
        }

        if (found is null)
        {
            return;
        }

        _ = midiInStop(found.Handle);
        _ = midiInClose(found.Handle);
    }

    public void Dispose()
    {
        string[] names;
        lock (gate)
        {
            names = [.. connections.Values.Select(connection => connection.Name)];
        }

        foreach (string name in names)
        {
            Close(name);
        }
    }

    // Runs on a Windows thread: only reads, raises events and returns. Closing a device here would deadlock.
    private void OnCallback(IntPtr handle, int message, IntPtr instance, IntPtr parameter1, IntPtr parameter2)
    {
        if (message != MessageData && message != MessageClose)
        {
            return;
        }

        string? name = NameOf(IntOf(instance));
        if (name is null)
        {
            return;
        }

        try
        {
            if (message == MessageClose)
            {
                ForgetConnection(IntOf(instance));
                DeviceClosed?.Invoke(name);
                return;
            }

            var played = MidiInputMessage.Decode(IntOf(parameter1), name, NowMilliseconds);
            if (played is { } note)
            {
                Received?.Invoke(note);
            }
        }
        catch (Exception error)
        {
            // An exception must never leave a native callback: it would end the app. The event is lost, the keyboard goes on.
            Trace.TraceWarning($"MIDI input event dropped: {error.Message}");
        }
    }

    // The low 32 bits of a callback parameter: the packed message and the connection number never need more (no overflow check, as 64-bit values are not meant).
    private static int IntOf(IntPtr value) => unchecked((int)value.ToInt64());

    // The connection is gone (Windows closed it): later Open calls make a new one. No winmm call here, as this runs in the callback.
    private void ForgetConnection(int connectionId)
    {
        lock (gate)
        {
            connections.Remove(connectionId);
        }
    }

    private string? NameOf(int connectionId)
    {
        lock (gate)
        {
            return connections.TryGetValue(connectionId, out var connection) ? connection.Name : null;
        }
    }

    [DllImport("winmm.dll")]
    private static extern int midiInOpen(out IntPtr handle, uint deviceId, MidiInProc callback, IntPtr instance, int flags);

    [DllImport("winmm.dll")]
    private static extern int midiInStart(IntPtr handle);

    [DllImport("winmm.dll")]
    private static extern int midiInStop(IntPtr handle);

    [DllImport("winmm.dll")]
    private static extern int midiInClose(IntPtr handle);

    [DllImport("winmm.dll")]
    private static extern uint midiInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int midiInGetDevCapsW(UIntPtr deviceId, ref MidiInCaps caps, uint size);
}

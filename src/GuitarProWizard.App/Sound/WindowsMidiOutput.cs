using System.Diagnostics;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Windows' own MIDI sound output (winmm): the MIDI mapper, or else the built-in "Microsoft GS Wavetable" synthesizer, so
/// no sound bank or package is needed. Opened on first use; a failed message closes it, and it is opened again a second
/// later, so a sound device that came back (headphones plugged in again) is used again. Never throws.
/// </summary>
internal sealed class WindowsMidiOutput : ISoundOutput, IDisposable
{
    private const int NoError = 0;
    private const int MidiMapper = -1;
    private const string WavetableName = "Microsoft GS Wavetable";
    private const long RetryMilliseconds = 1000;

    private readonly object gate = new();
    private readonly Stopwatch sinceFailure = new();
    private IntPtr handle;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiOutCaps
    {
        public ushort ManufacturerId;
        public ushort ProductId;
        public uint DriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        public ushort Technology;
        public ushort Voices;
        public ushort Notes;
        public ushort ChannelMask;
        public uint Support;
    }

    /// <summary>True when the output could be opened (or is open): false means Windows has no MIDI sound output now.</summary>
    public bool IsAvailable
    {
        get
        {
            lock (gate)
            {
                return TryOpen();
            }
        }
    }

    /// <summary>True while the Windows output is open: before the first message (or after a failed one) there is nothing to silence.</summary>
    public bool IsOpen
    {
        get
        {
            lock (gate)
            {
                return handle != IntPtr.Zero;
            }
        }
    }

    public void Send(int message)
    {
        lock (gate)
        {
            if (!TryOpen())
            {
                return;
            }

            if (midiOutShortMsg(handle, message) != NoError)
            {
                Close();
                sinceFailure.Restart();
            }
        }
    }

    /// <summary>Ends every sound of the output at once, also notes the engine does not know of.</summary>
    public void Reset()
    {
        lock (gate)
        {
            if (handle != IntPtr.Zero)
            {
                _ = midiOutReset(handle);
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            Close();
        }
    }

    private bool TryOpen()
    {
        if (handle != IntPtr.Zero)
        {
            return true;
        }

        if (sinceFailure.IsRunning && sinceFailure.ElapsedMilliseconds < RetryMilliseconds)
        {
            return false;
        }

        if (midiOutOpen(out handle, MidiMapper, IntPtr.Zero, IntPtr.Zero, 0) == NoError
            || (WavetableDevice() is { } device && midiOutOpen(out handle, device, IntPtr.Zero, IntPtr.Zero, 0) == NoError))
        {
            sinceFailure.Reset();
            return true;
        }

        handle = IntPtr.Zero;
        sinceFailure.Restart();
        return false;
    }

    private static int? WavetableDevice()
    {
        uint count = midiOutGetNumDevs();
        for (int device = 0; device < count; device++)
        {
            var caps = new MidiOutCaps();
            if (midiOutGetDevCapsW((UIntPtr)device, ref caps, (uint)Marshal.SizeOf<MidiOutCaps>()) == NoError
                && caps.Name.StartsWith(WavetableName, StringComparison.OrdinalIgnoreCase))
            {
                return device;
            }
        }

        return null;
    }

    private void Close()
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        _ = midiOutReset(handle);
        _ = midiOutClose(handle);
        handle = IntPtr.Zero;
    }

    [DllImport("winmm.dll")]
    private static extern int midiOutOpen(out IntPtr handle, int deviceId, IntPtr callback, IntPtr instance, int flags);

    [DllImport("winmm.dll")]
    private static extern int midiOutShortMsg(IntPtr handle, int message);

    [DllImport("winmm.dll")]
    private static extern int midiOutReset(IntPtr handle);

    [DllImport("winmm.dll")]
    private static extern int midiOutClose(IntPtr handle);

    [DllImport("winmm.dll")]
    private static extern uint midiOutGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int midiOutGetDevCapsW(UIntPtr deviceId, ref MidiOutCaps caps, uint size);
}

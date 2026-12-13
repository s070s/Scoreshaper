using System.Diagnostics;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The "setup-probe" command: what the setup messages of a Play (silence, controller reset, the chase of the place) cost on the real Windows synth.
/// The engine plays to an output that sends everything to the device except note-ons (which are refused and counted), and Play is stopped at once with no pump
/// running, so no note-on is ever created and nothing can sound.
/// </summary>
public static class SetupProbe
{
    public const string CommandName = "setup-probe";
    private const int Runs = 30;
    private const int WarmUps = 3;
    private const int MidiMapper = -1;
    private const int OpenAttempts = 3;
    private const int OpenRetryMilliseconds = 1000;
    private const double P50 = 0.5;
    private const double P95 = 0.95;

    public static int Run(string path)
    {
        using var session = ProbeSession.Open(Path.GetFullPath(path));
        if (session is null)
        {
            return 1;
        }

        // The Windows synth has one client at a time; another program may hold it for a moment.
        nint handle = 0;
        int error = -1;
        for (int attempt = 0; attempt < OpenAttempts && error != 0; attempt++)
        {
            error = midiOutOpen(out handle, MidiMapper, 0, 0, 0);
            if (error != 0)
            {
                Thread.Sleep(OpenRetryMilliseconds);
            }
        }

        for (int device = 0; device < midiOutGetNumDevs() && error != 0; device++)
        {
            var caps = new MidiOutCaps();
            _ = midiOutGetDevCapsW(device, ref caps, (uint)Marshal.SizeOf<MidiOutCaps>());
            error = caps.Name.StartsWith("Microsoft GS", StringComparison.OrdinalIgnoreCase) ? midiOutOpen(out handle, device, 0, 0, 0) : -2;
            Console.WriteLine($"device {device} ({caps.Name}): {(error == -2 ? "not the GS synth, skipped" : $"open error {error}")}");
        }

        if (error != 0)
        {
            Console.WriteLine($"no MIDI output could be opened (winmm error {error}): counting the messages only, nothing is timed");
            handle = 0;
        }

        try
        {
            Console.WriteLine($"device: {DeviceName(handle)}; {midiOutGetNumDevs()} MIDI output device(s)");
            var output = new SilentDeviceOutput(handle);
            var engine = new PlaybackEngine(output, new ProbeClock());
            double middle = session.Sound.LengthMilliseconds / 2;
            foreach (var (label, from) in new[] { ("start", 0.0), ("middle", middle) })
            {
                var playOnly = new List<double>();
                var stopAndPlay = new List<double>();
                for (int run = -WarmUps; run < Runs; run++)
                {
                    output.Count = 0;
                    output.Kinds.Clear();
                    long started = Stopwatch.GetTimestamp();
                    engine.Play(session.Sound, from);
                    double play = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    int messages = output.Count;
                    started = Stopwatch.GetTimestamp();
                    engine.Stop();
                    engine.Play(session.Sound, from);
                    double both = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    engine.Stop();
                    if (run >= 0)
                    {
                        playOnly.Add(play);
                        stopAndPlay.Add(both);
                    }

                    if (run == 0)
                    {
                        Console.WriteLine($"{session.Name}, {label}: {messages} messages in Play, note-ons refused: {output.RefusedNoteOns}");
                        Console.WriteLine("  kinds: " + string.Join(", ", output.Kinds.OrderByDescending(kind => kind.Value).Select(kind => $"{kind.Key} x{kind.Value}")));
                    }
                }

                Console.WriteLine("  " + Line("Play (setup messages to the device)", playOnly));
                Console.WriteLine("  " + Line("Stop then Play (what a Play request does)", stopAndPlay));
                Console.WriteLine($"  first note-on is due {PlaybackEngine.LeadMilliseconds:0} ms after Play returns: request to first note-on = Stop then Play + {PlaybackEngine.LeadMilliseconds:0} ms, p95 {Measure.Percentile(stopAndPlay, P95) + PlaybackEngine.LeadMilliseconds:0.0} ms");
            }
        }
        finally
        {
            if (handle != 0)
            {
                _ = midiOutReset(handle);
                _ = midiOutClose(handle);
            }
        }

        return 0;
    }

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

    private static string DeviceName(nint handle)
    {
        var caps = new MidiOutCaps();
        return handle != 0 && midiOutGetDevCapsW(handle, ref caps, (uint)Marshal.SizeOf<MidiOutCaps>()) == 0 ? caps.Name : "none (counting only)";
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int midiOutGetDevCapsW(nint deviceId, ref MidiOutCaps caps, uint size);

    private static string Line(string label, List<double> samples) =>
        $"{label}: n={samples.Count} p50 {Measure.Percentile(samples, P50):0.00} p95 {Measure.Percentile(samples, P95):0.00} max {samples.Max():0.00} ms";

    private sealed class SilentDeviceOutput(nint handle) : ISoundOutput
    {
        // The same rule as the app's Windows output: instrument, bank, volume and pan, as last sent, are held through a reset of the controllers.
        private readonly Dictionary<(int Channel, int Slot), int> held = [];
        private readonly bool keepsSettings = !Environment.GetCommandLineArgs().Contains("--send-all");

        public int Count { get; set; }

        public int RefusedNoteOns { get; private set; }

        public Dictionary<string, int> Kinds { get; } = [];

        public bool HasSetting(int message) => keepsSettings && SlotOf(message) is { } slot && held.TryGetValue((message & 0x0F, slot.Slot), out int value) && value == slot.Value;

        private static (int Slot, int Value)? SlotOf(int message)
        {
            int first = (message >> 8) & 0x7F;
            if ((message & 0xF0) == SoundEvent.ProgramKind)
            {
                return (128, first);
            }

            return (message & 0xF0) == SoundEvent.ControllerKind && first is 0 or 7 or 10 or 32 ? (first, (message >> 16) & 0x7F) : null;
        }

        public void Send(int message)
        {
            if ((message & 0xF0) == SoundEvent.NoteOnKind && ((message >> 16) & 0x7F) > 0)
            {
                RefusedNoteOns++;
                return;
            }

            Count++;
            if (SlotOf(message) is { } held1)
            {
                held[(message & 0x0F, held1.Slot)] = held1.Value;
            }

            string kind = (message & 0xF0) == SoundEvent.ControllerKind ? $"CC{(message >> 8) & 0x7F}" : $"0x{message & 0xF0:X2}";
            Kinds[kind] = Kinds.GetValueOrDefault(kind) + 1;
            if (handle != 0)
            {
                _ = midiOutShortMsg(handle, message);
            }
        }
    }

    [DllImport("winmm.dll")]
    private static extern int midiOutOpen(out nint handle, int deviceId, nint callback, nint instance, int flags);

    [DllImport("winmm.dll")]
    private static extern uint midiOutGetNumDevs();

    [DllImport("winmm.dll")]
    private static extern int midiOutShortMsg(nint handle, int message);

    [DllImport("winmm.dll")]
    private static extern int midiOutReset(nint handle);

    [DllImport("winmm.dll")]
    private static extern int midiOutClose(nint handle);
}

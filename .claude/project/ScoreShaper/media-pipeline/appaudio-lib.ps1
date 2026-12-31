#Requires -Version 7
# Keeps the ScoreShaper process silent while a capture plays music (N1 of ../archive/SCRIPT-2026-12.md): the Windows audio session of the process is
# muted through the Core Audio API, which is the "volume mixer, per program" of Windows. A thread polls every few milliseconds, so a session
# is muted as soon as it appears; Windows remembers a program's mute, so a later start of the same exe begins muted (the log says whether
# the first sight of a session was muted already). Nothing here touches other programs' sessions or the device volume.
# Dot-source; Start-AppMute -ProcessId <pid> after the app started, Stop-AppMute before it closes (-Unmute puts the program's mute back to off).
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorClass { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionManager2
{
    int GetAudioSessionControl(IntPtr groupId, int flags, out IntPtr control);
    int GetSimpleAudioVolume(IntPtr groupId, int flags, out IntPtr volume);
    int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionEnumerator
{
    int GetCount(out int count);
    int GetSession(int index, out IAudioSessionControl2 session);
}

[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionControl2
{
    int GetState(out int state);
    int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
    int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
    int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
    int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
    int GetGroupingParam(out Guid grouping);
    int SetGroupingParam(ref Guid grouping, ref Guid context);
    int RegisterAudioSessionNotification(IntPtr client);
    int UnregisterAudioSessionNotification(IntPtr client);
    int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    int GetProcessId(out uint processId);
    int IsSystemSoundsSession();
    int SetDuckingPreference(bool optOut);
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISimpleAudioVolume
{
    int SetMasterVolume(float level, ref Guid context);
    int GetMasterVolume(out float level);
    int SetMute(bool mute, ref Guid context);
    int GetMute(out bool mute);
}

public static class AppAudio
{
    static Thread worker;
    static volatile bool stopping;
    static readonly object gate = new object();
    static readonly List<string> events = new List<string>();
    public static volatile int SessionsSeen;
    public static volatile int FirstSeenMuted = -1;   // -1 no session yet, 0 not muted at first sight, 1 muted at first sight
    public static volatile int Unmuted;               // sessions found muted by this thread's last pass that are not (0 once all are muted)

    public static string[] Events() { lock (gate) { return events.ToArray(); } }
    static void Note(string text) { lock (gate) { events.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + text); } }

    public static void Start(int processId)
    {
        Stop(false);
        stopping = false; SessionsSeen = 0; FirstSeenMuted = -1;
        lock (gate) { events.Clear(); }
        worker = new Thread(() => Poll(processId, true)) { IsBackground = true, Name = "AppAudio" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    /// <summary>Stops the thread; with unmute the program's sessions are set to not muted first (while the program still runs).</summary>
    public static void Stop(bool unmute)
    {
        Thread running = worker;
        if (running == null) return;
        stopping = true;
        running.Join(3000);
        worker = null;
    }

    public static int SetMuteOnce(int processId, bool mute)
    {
        int touched = 0;
        var done = new Thread(() => { touched = Pass(processId, mute, true, false); });
        done.SetApartmentState(ApartmentState.MTA);
        done.Start(); done.Join(5000);
        return touched;
    }

    static void Poll(int processId, bool mute)
    {
        while (!stopping)
        {
            try { Pass(processId, mute, true, true); }
            catch (Exception exception) { Note("pass failed: " + exception.GetType().Name + " " + exception.Message); Thread.Sleep(200); }
            Thread.Sleep(3);
        }
    }

    // One look at the sessions of the default speaker; returns how many sessions of the process it found. withNote logs first sights.
    static int Pass(int processId, bool wanted, bool changeIfDifferent, bool withNote)
    {
        int found = 0;
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        IMMDevice device;
        if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return 0;
        Guid managerId = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        object managerObject;
        device.Activate(ref managerId, 23, IntPtr.Zero, out managerObject);
        var manager = (IAudioSessionManager2)managerObject;
        IAudioSessionEnumerator sessions;
        manager.GetSessionEnumerator(out sessions);
        int count; sessions.GetCount(out count);
        for (int index = 0; index < count; index++)
        {
            IAudioSessionControl2 control;
            sessions.GetSession(index, out control);
            uint owner; control.GetProcessId(out owner);
            if (owner == (uint)processId)
            {
                found++;
                var volume = (ISimpleAudioVolume)control;
                bool muted; volume.GetMute(out muted);
                float level; volume.GetMasterVolume(out level);
                if (withNote && SessionsSeen == 0)
                {
                    SessionsSeen = 1; FirstSeenMuted = muted ? 1 : 0;
                    Note("first sight of the app's audio session: muted=" + muted + " volume=" + level);
                }
                if (muted != wanted && changeIfDifferent)
                {
                    Guid none = Guid.Empty; volume.SetMute(wanted, ref none);
                    if (withNote) Note("set mute=" + wanted);
                }
            }
            Marshal.ReleaseComObject(control);
        }
        Marshal.ReleaseComObject(sessions); Marshal.ReleaseComObject(manager); Marshal.ReleaseComObject(device); Marshal.ReleaseComObject(enumerator);
        return found;
    }
}
'@

function Start-AppMute {
    # Starts the muting thread for the app process (call right after the app started).
    [CmdletBinding()]
    param([Parameter(Mandatory)][int]$ProcessId)
    [AppAudio]::Start($ProcessId)
}

function Stop-AppMute {
    # Stops the thread. With -Unmute the program's audio session (when it has one) is set to "not muted" first, so Windows does not keep a mute for the exe.
    [CmdletBinding()]
    param([int]$ProcessId, [switch]$Unmute)
    [AppAudio]::Stop($false)
    if ($Unmute -and $ProcessId) { [void][AppAudio]::SetMuteOnce($ProcessId, $false) }
}

function Get-AppMuteLog {
    return @([AppAudio]::Events())
}

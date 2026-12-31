const R = "C:/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper-fix-d/";
const app = R + "src/GuitarProWizard.App/";
const core = R + "src/GuitarProWizard.Core/";
const list = core + "Playback/MidiInputDeviceList.cs";
const win = app + "Sound/WindowsMidiInput.cs";
const hub = app + "Sound/MidiInputHub.cs";
module.exports = [
  // C12-C01
  [list, `/// <summary>
/// The MIDI keyboards Windows lists now, each on or off`, `/// <summary>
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
/// The MIDI keyboards Windows lists now, each on or off`],
  [list, `    /// <summary>
    /// Makes the list match the device names Windows lists now`, `    /// <summary>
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
    /// Makes the list match the device names Windows lists now`],
  [win, `    private const int MessageData = 0x3C3;
`, `    private const int MessageData = 0x3C3;
    private const int QueryInterfaceName = 0x080C;
    private const int QueryInterfaceNameSize = 0x080D;
`],
  [win, `    private int lastConnectionId;
`, `    private int lastConnectionId;
    private readonly MidiDeviceNames deviceNames = new();
    private Dictionary<string, string> interfaces = [];
`],
  [win, `    private sealed record Connection(IntPtr Handle, string Name, int Index);`, `    private sealed record Connection(IntPtr Handle, string Name, int Index, string Interface);`],
  [win, `        var names = new List<string>();
        uint count`, `        var found = new List<(string Name, string InterfaceName)>();
        uint count`],
  [win, `            names.Add(isRead ? caps.Name : $"MIDI input {device + 1}");
        }

        return MidiInputDeviceList.UniqueNames(names);
    }
`, `            found.Add((isRead ? caps.Name : $"MIDI input {device + 1}", InterfaceNameOfNumber(device)));
        }

        var names = deviceNames.Shown(found);
        var byName = new Dictionary<string, string>();
        for (int index = 0; index < names.Count; index++)
        {
            byName[names[index]] = found[index].InterfaceName;
        }

        lock (gate)
        {
            interfaces = byName;
        }

        return names;
    }

    /// <summary>Windows' own name of the connection the shown name stood for at the last listing; "" when it gave none.</summary>
    public string InterfaceOf(string name)
    {
        lock (gate)
        {
            return interfaces.GetValueOrDefault(name, "");
        }
    }

    /// <summary>Windows' own name of the connection an open device was opened with; "" when it is not open or has none.</summary>
    public string OpenedInterface(string name)
    {
        lock (gate)
        {
            return connections.Values.FirstOrDefault(connection => connection.Name == name)?.Interface ?? "";
        }
    }

    // The interface name is asked with the device's number in the place of a handle.
    private static string InterfaceNameOfNumber(uint device)
    {
        uint bytes = 0;
        if (midiInMessage((IntPtr)device, QueryInterfaceNameSize, ref bytes, IntPtr.Zero) != NoError || bytes == 0)
        {
            return "";
        }

        IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            bool isRead = midiInMessage((IntPtr)device, QueryInterfaceName, buffer, (IntPtr)bytes) == NoError;
            return isRead ? Marshal.PtrToStringUni(buffer) ?? "" : "";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
`],
  [win, `            connections[id] = new Connection(handle, name, index);`, `            connections[id] = new Connection(handle, name, index, InterfaceOf(name));`],
  [win, `    [DllImport("winmm.dll")]
    private static extern uint midiInGetNumDevs();`, `    [DllImport("winmm.dll")]
    private static extern uint midiInGetNumDevs();

    [DllImport("winmm.dll")]
    private static extern int midiInMessage(IntPtr device, int message, ref uint size, IntPtr unused);

    [DllImport("winmm.dll")]
    private static extern int midiInMessage(IntPtr device, int message, IntPtr buffer, IntPtr size);`],
  [hub, `            if (input!.OpenedWith(device.Name) is not { } openedIndex || !MidiInputDeviceList.MustReopen(openedIndex, names, device.Name))
            {`, `            if (input!.OpenedWith(device.Name) is not { } openedIndex
                || !MidiInputDeviceList.MustReopen(openedIndex, input.OpenedInterface(device.Name), input.InterfaceOf(device.Name), names, device.Name))
            {`],

  // C14-C09
  [app + "Sound/SampledSynth.cs", `Choose another bank in Settings, Sound."`, `Choose another bank in All settings, Sound."`],
  [core + "Audio/AudioContract.cs", `from Microsoft (Settings > System > Optional features)`, `from Microsoft (Windows Settings > System > Optional features)`],
  [R + "docs/manual/guide.md", `The front page holds everything`, `The Start page holds everything`],
  [R + "release/QUICK-START.txt", `The front page on the left`, `The Start page on the left`],
  [R + "release/QUICK-START-Demo.txt", `The front page on the left`, `The Start page on the left`],
  [R + "release/itch-install.txt", `the three steps on the front page`, `the three steps on the Start page`],
  [R + "release/STORE-LISTING.md", `explains the three steps of the front page.`, `explains the three steps of the Start page.`],
  [R + "release/STORE-LISTING.md", `explains the three steps on the front page; F1`, `explains the three steps on the Start page; F1`],

  // C12-C06
  [core + "Playback/BackingWaveform.cs", `    /// <summary>The loudest bin between two times`, `    /// <summary>
    /// The heights the strip draws: the bins against the file's own loud places, so a quiet recording shows its shape too. A file that is loud enough stays as
    /// it is; a silent one gives only zeros. The loudest bin alone is not the measure: one click would make the strip flat again.
    /// </summary>
    public static float[] Heights(IReadOnlyList<float> peaks)
    {
        var sounding = peaks.Where(peak => peak >= SilentLevel).Order().ToList();
        if (sounding.Count == 0)
        {
            return new float[peaks.Count];
        }

        float loud = sounding[(int)Math.Ceiling(sounding.Count * LoudShare) - 1];
        if (loud >= LoudEnough)
        {
            return [.. peaks];
        }

        return [.. peaks.Select(peak => Math.Min(1, peak / loud))];
    }

    /// <summary>The loudest bin between two times`],
  [core + "Playback/BackingWaveform.cs", `    private const double FullScale = 32768;
`, `    private const double FullScale = 32768;
    private const float SilentLevel = 0.0001f;
    private const float LoudEnough = 0.5f;
    private const double LoudShare = 0.99;
`],
  [app + "EditorWaveform.cs", `        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(EditorWaveform), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));`, `        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(EditorWaveform),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPeaksChanged));`],
  [app + "EditorWaveform.cs", `    private const double QuietLevel = 0.01;
`, `    private const double QuietLevel = 0.01;

    // Worked out once for a file, not at every drawing.
    private float[] heights = [];
`],
  [app + "EditorWaveform.cs", `    protected override Size MeasureOverride`, `    private static void OnPeaksChanged(DependencyObject element, DependencyPropertyChangedEventArgs change) =>
        ((EditorWaveform)element).heights = BackingWaveform.Heights(change.NewValue as IReadOnlyList<float> ?? []);

    protected override Size MeasureOverride`],
  [app + "EditorWaveform.cs", `        if (Peaks is not { Count: > 0 } peaks || BarTimes`, `        if (heights.Length == 0 || BarTimes`],
  [app + "EditorWaveform.cs", `            float level = LevelAt(peaks, times, x, unit);`, `            float level = LevelAt(heights, times, x, unit);`],

  // C13-C04
  [app + "ViewModels/EditorFilesViewModel.cs", `    public async Task RefreshAsync()
    {
        int ticket`, `    public async Task RefreshAsync()
    {
        rereading.Began(DateTime.UtcNow);
        try
        {
            await ReadAndShowAsync();
        }
        finally
        {
            rereading.Ended();
        }
    }

    /// <summary>ScoreShaper's window is active again: songs may have been copied in or taken away meanwhile.</summary>
    public void ReadAgainOnReturn()
    {
        if (rereading.MayReadOnReturn(DateTime.UtcNow))
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>ScoreShaper wrote into this folder: the list is read again when it shows it.</summary>
    public void ReadAgainAfterWriting(string folder)
    {
        var (songsFolder, saveFolder) = folders();
        if (FilesRereading.LiesIn(folder, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder)))
        {
            _ = RefreshAsync();
        }
    }

    private readonly FilesRereading rereading = new();

    private async Task ReadAndShowAsync()
    {
        int ticket`],
  [app + "ViewModels/EditorViewModel.cs", `    /// <summary>What <see cref="EditorSaveFlow"/> asks of this window.</summary>`, `    // Every save and export names its folder here, also one that wrote a copy or a new file beside the songs.
    partial void OnSaveNoticeFolderChanged(string value) => Files.ReadAgainAfterWriting(value);

    /// <summary>What <see cref="EditorSaveFlow"/> asks of this window.</summary>`],
  [app + "ViewModels/MainViewModel.FrontPage.cs", `    public void WindowActivated() => LookAtFoldersAgain();`, `    public void WindowActivated()
    {
        LookAtFoldersAgain();
        if (SelectedArea == AppArea.Editor)
        {
            Editor.Files.ReadAgainOnReturn();
        }
    }`],
  [app + "ViewModels/MainViewModel.Run.cs", `        StayAwake.Wishes.EndWork();
    }`, `        StayAwake.Wishes.EndWork();
        // The run may have written songs into the folders the Editor's list shows.
        if (SelectedArea == AppArea.Editor)
        {
            _ = Editor.Files.RefreshAsync();
        }
    }`],
  [R + "docs/manual/guide.md", `- The **files panel** at the left lists`, `- The songs list is read again when you come back to ScoreShaper.
- The **files panel** at the left lists`],

  // C15-C14-C04
  [core + "Editing/EditorKeys.cs", `    public static readonly IReadOnlyList<EditorKey> All`, `    /// <summary>
    /// The keys that are not taken while a song is being read and the old one is covered: close the window, its menu, and the keys that work everywhere in
    /// ScoreShaper. Alt alone, F10 and the menu letters would put the keyboard into the menu bar under the cover.
    /// </summary>
    public static bool PassesWhileOpening(string keyName, bool ctrl, bool shift, bool alt)
    {
        if (alt)
        {
            return !ctrl && !shift && keyName is "F4" or "Space";
        }

        return !shift && AppKeys.All.Append(AppKeys.ShortcutsSecondKey)
            .Any(key => key.Group == AppKeys.EverywhereGroup && key.KeyName == keyName && key.Ctrl == ctrl);
    }

    public static readonly IReadOnlyList<EditorKey> All`],
  [app + "EditorView.xaml.cs", `        if (Model?.IsOpening == true && !FilesPanel.IsKeyboardFocusWithin)
        {
            eventArgs.Handled = true;
            return;
        }
`, `        if (Model?.IsOpening == true && !FilesPanel.IsKeyboardFocusWithin)
        {
            TakeKeyWhileOpening(eventArgs);
            return;
        }
`],
  [app + "EditorView.xaml.cs", `    /// <summary>
    /// F6 and Shift+F6 move between the files panel, the toolbar`, `    // Under the cover only F6 (to the song search box) and the keys of the whole program do something.
    private void TakeKeyWhileOpening(KeyEventArgs eventArgs)
    {
        var modifiers = Keyboard.Modifiers;
        var key = PressedKey.Of(eventArgs);
        if (key == Key.F6 && (modifiers & ~ModifierKeys.Shift) == ModifierKeys.None && FilesPanel.IsVisible)
        {
            SongSearchBox.Focus();
            eventArgs.Handled = true;
            return;
        }

        eventArgs.Handled = !EditorKeys.PassesWhileOpening(key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt));
    }

    /// <summary>
    /// F6 and Shift+F6 move between the files panel, the toolbar`],

  // C5-C08-C05
  [core + "Editing/EditorScreen.cs", `    /// <summary>Raised after a track was given a colour or lost it`, `    /// <summary>The change a window shows in the music now, not yet accepted; null when none is shown.</summary>
    public ShownChange? ShownChange { get; set; }

    /// <summary>Raised after a track was given a colour or lost it`],
  [core + "Editing/EditorScreen.cs", `/// <summary>A drawn line and where its top left corner is`, `/// <summary>A change that a window only shows: how it is taken back, and whether the song had unsaved changes before it.</summary>
public sealed record ShownChange(Action TakeBack, bool HadUnsavedChanges);

/// <summary>A drawn line and where its top left corner is`],
  [core + "Editing/ToolTrial.cs", `        int stepsBefore = screen.History.UndoSteps;
        // The roll`, `        int stepsBefore = screen.History.UndoSteps;
        bool hadUnsavedChanges = screen.History.IsModified;
        // The roll`],
  [core + "Editing/ToolTrial.cs", `        screen.TrialOriginal = result.Success && shownSteps > 0 ? notesBefore : null;
        return result;`, `        screen.TrialOriginal = result.Success && shownSteps > 0 ? notesBefore : null;
        screen.ShownChange = shownSteps > 0 ? new ShownChange(TakeBack, hadUnsavedChanges) : null;
        return result;`],
  [core + "Editing/ToolTrial.cs", `        KeptResult = shownResult;
        shownSteps = 0;`, `        KeptResult = shownResult;
        screen.ShownChange = null;
        shownSteps = 0;`],
  [core + "Editing/ToolTrial.cs", `        shownSteps = 0;

        Shown = null;
        screen.TrialOriginal = null;`, `        shownSteps = 0;

        Shown = null;
        screen.ShownChange = null;
        screen.TrialOriginal = null;`],
  [core + "Editing/KitMapWindowState.cs", `        int stepsBefore = screen.History.UndoSteps;
        var result = screen.Apply(new SetKitMapCommand(trackIndex, Pieces));
        shownSteps = screen.History.UndoSteps - stepsBefore;
        shownCommand = screen.History.LastCommand;
`, `        int stepsBefore = screen.History.UndoSteps;
        bool hadUnsavedChanges = screen.History.IsModified;
        var result = screen.Apply(new SetKitMapCommand(trackIndex, Pieces));
        shownSteps = screen.History.UndoSteps - stepsBefore;
        shownCommand = screen.History.LastCommand;
        screen.ShownChange = shownSteps > 0 ? new ShownChange(TakeBack, hadUnsavedChanges) : null;
`],
  [core + "Editing/KitMapWindowState.cs", `            screen.Cursor.Restore(cursorPlace);
        }

        shownSteps = 0;
    }`, `            screen.Cursor.Restore(cursorPlace);
        }

        shownSteps = 0;
        screen.ShownChange = null;
    }`],
  [core + "Editing/EditorBackups.cs", `    public static bool IsDue(bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup) => !demoEdition && hasUnsavedChanges && changedSinceBackup;
`, `    public static bool IsDue(bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup) => !demoEdition && hasUnsavedChanges && changedSinceBackup;

    /// <summary>
    /// What a tick of the backup timer does. A change that a window only shows over a saved song is not kept. A song that is clean again after a change (saved,
    /// or undone by hand) needs no copy of this session any more.
    /// </summary>
    public static BackupTick TickFor(bool demoEdition, bool hasUnsavedChanges, bool changedSinceBackup, bool isShownOverSavedSong)
    {
        if (isShownOverSavedSong)
        {
            return BackupTick.Nothing;
        }

        if (IsDue(demoEdition, hasUnsavedChanges, changedSinceBackup))
        {
            return BackupTick.Copy;
        }

        return changedSinceBackup && !hasUnsavedChanges ? BackupTick.RemoveCopies : BackupTick.Nothing;
    }
`],
  [app + "ViewModels/EditorViewModel.Backups.cs", `        if (isMakingBackup || isMakingFiles || screen is null || openSong is null || !EditorBackups.IsDue(ProductInfo.IsDemo, screen.History.IsModified, changedSinceBackup))
        {
            return;
        }
`, `        if (isMakingBackup || isMakingFiles || screen is null || openSong is null)
        {
            return;
        }

        bool isShownOverSavedSong = screen.ShownChange is { HadUnsavedChanges: false };
        var tick = EditorBackups.TickFor(ProductInfo.IsDemo, screen.History.IsModified, changedSinceBackup, isShownOverSavedSong);
        if (tick == BackupTick.RemoveCopies)
        {
            RemoveBackups();
        }

        if (tick != BackupTick.Copy)
        {
            return;
        }
`],
  [app + "ViewModels/EditorViewModel.cs", `    public bool ConfirmLeave(EditorLeaving leaving)
    {
`, `    public bool ConfirmLeave(EditorLeaving leaving)
    {
        // A change that a window only shows is not accepted; taken back first, as it is taken back by its number of steps.
        screen?.ShownChange?.TakeBack();
`],
  [app + "ViewModels/EditorViewModel.cs", `    private void RefreshSaveState()
    {`, `    /// <summary>Windows ends the session and every question about leaving was answered with yes: this session's backup copies go, as at a close.</summary>
    public void RemoveCopiesOnLeaving() => ForgetBackups();

    private void RefreshSaveState()
    {`],
  [core + "Editing/EditorSaveFlow.cs", `    private long? answeredStamp;
`, `    private long? answeredStamp;

    /// <summary>True when every question about leaving was answered with yes and the app closes whatever follows (Windows ends the session).</summary>
    public bool IsLeavingAgreed { get; private set; }

    public void AgreeLeaving() => IsLeavingAgreed = true;
`],
  [core + "Editing/EditorSaveFlow.cs", `        takeTypedValue();
        bool isAnswered`, `        takeTypedValue();
        if (IsLeavingAgreed)
        {
            return true;
        }

        bool isAnswered`],
  [app + "MainWindow.xaml.cs", `            eventArgs.Cancel = true;
            return;
        }

        if (viewModel.IsWatching)
        {
            viewModel.ToggleWatchCommand.Execute(null);
        }
`, `            eventArgs.Cancel = true;
            return;
        }

        closeGuard.AgreeLeaving();
        viewModel.Editor.RemoveCopiesOnLeaving();
        if (viewModel.IsWatching)
        {
            viewModel.ToggleWatchCommand.Execute(null);
        }
`],
  [app + "MainWindow.xaml.cs", `        if (!ConfirmLeaveAudio())
        {
            // The window stays`, `        if (!closeGuard.IsLeavingAgreed && !ConfirmLeaveAudio())
        {
            // The window stays`],

  // C16-C14-C05
  [app + "ViewModels/EditorViewModel.cs", `    private void GoToBar()
    {`, `    private void GoToBar()
    {`],
];

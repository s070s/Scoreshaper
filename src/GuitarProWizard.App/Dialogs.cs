using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Printing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using Microsoft.Win32;

namespace GuitarProWizard.App;

/// <summary>What the buyer chose when asked whether a preset may replace their own settings.</summary>
public enum ReplaceChoice { Cancel, SaveFirst, Replace }

/// <summary>Small windows and Explorer calls used by the view model. Every question and message uses the one DialogWindow.</summary>
public static class Dialogs
{
    private const string AppTitle = ProductInfo.Name;

    /// <summary>True while a window of the app or of Windows is modal over the main window: Windows disables the main window then.</summary>
    public static bool IsModalWindowOpen => Application.Current.MainWindow is { } main && !IsWindowEnabled(new WindowInteropHelper(main).Handle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr window);

    /// <summary>Returns the chosen folder, or null when the musician cancels.</summary>
    public static string? PickFolder(string title, string currentFolder)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (Directory.Exists(currentFolder))
        {
            dialog.InitialDirectory = currentFolder;
        }

        bool? chosen = ShowOverOwner(dialog);
        return chosen == true ? dialog.FolderName : null;
    }

    /// <summary>Returns the chosen song file (any ending the app reads), or null when the musician cancels.</summary>
    public static string? PickSongFile(string title, string currentFolder)
    {
        string endings = string.Join(";", InputFileTypes.All.Concat(TextTabReader.Endings).Select(ending => "*" + ending));
        var dialog = new OpenFileDialog { Title = title, Filter = $"Songs ({endings})|{endings}|All files (*.*)|*.*" };
        if (Directory.Exists(currentFolder))
        {
            dialog.InitialDirectory = currentFolder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>The save window for MusicXML: .musicxml (plain) or .mxl (compressed; the choice of the list decides). Returns the path, or null when the musician cancels.</summary>
    public static string? PickMusicXmlSavePath(string suggestedName, string folder)
    {
        string plain = MusicXmlWriter.Extension;
        string compressed = MusicXmlWriter.CompressedExtension;
        var dialog = new SaveFileDialog
        {
            Title = "Export as MusicXML",
            FileName = suggestedName,
            Filter = $"MusicXML (*{plain})|*{plain}|Compressed MusicXML (*{compressed})|*{compressed}",
            DefaultExt = plain,
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>The save window for a text tab: only .txt files; the window itself asks before it replaces a file. Returns the path, or null when the musician cancels.</summary>
    public static string? PickTextTabSavePath(string suggestedName, string folder)
    {
        string ending = TextTabWriter.Extension;
        var dialog = new SaveFileDialog
        {
            Title = "Export as text tab",
            FileName = suggestedName,
            Filter = $"Text tab (*{ending})|*{ending}",
            DefaultExt = ending,
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>Puts the text on the clipboard; false when another program holds the clipboard.</summary>
    public static bool PutOnClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>Returns the chosen MIDI file, or null when the musician cancels.</summary>
    public static string? PickMidiFile(string title)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = "MIDI files (*.mid;*.midi;*.rmi;*.kar)|*.mid;*.midi;*.rmi;*.kar|All files (*.*)|*.*" };
        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>Returns the chosen sound bank file (SF2), or null when the musician cancels.</summary>
    public static string? PickSoundBank()
    {
        var dialog = new OpenFileDialog { Title = "Choose a sound bank", Filter = "Sound banks (*.sf2)|*.sf2|All files (*.*)|*.*" };
        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>Returns the chosen sound file (WAV, MP3, FLAC or M4A), or null when the musician cancels.</summary>
    public static string? PickSoundFile(string currentFolder)
    {
        var dialog = new OpenFileDialog { Title = "Choose a sound file", Filter = AudioChoice.FileFilter };
        if (Directory.Exists(currentFolder))
        {
            dialog.InitialDirectory = currentFolder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>Returns the chosen audio file for a song to play along with (WAV, MP3, FLAC or M4A), or null when the musician cancels.</summary>
    public static string? PickBackingAudioFile(string currentFolder)
    {
        string endings = string.Join(";", BackingAudioFile.Endings.Select(ending => "*" + ending));
        var dialog = new OpenFileDialog { Title = "Add audio file", Filter = $"Audio files ({endings})|{endings}|All files (*.*)|*.*" };
        if (Directory.Exists(currentFolder))
        {
            dialog.InitialDirectory = currentFolder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>
    /// The small window of the audio's offset: how many seconds after the start of bar 1 the file begins (a number, "0" at first). The window stays open, with the sentence of the check under
    /// the field, until the text is a number it accepts. Returns the seconds, or null when the musician cancels.
    /// </summary>
    public static double? AskAudioOffset(string fileName, double current, string buttonText)
    {
        var accept = new DialogButton(buttonText, DialogButtonKind.Main);
        string question = $"Seconds after the start of bar 1 at which {fileName} begins. Type 0 when the recording starts together with the song. " +
            "A minus number leaves out the first seconds of the recording, for example -2 when it has two seconds of talk before the music.";
        var input = new DialogInput(BackingAudioStore.OffsetText(current), BackingAudioStore.CheckOffset, "Audio start in seconds");
        var window = new DialogWindow("Audio start", question, [accept, new DialogButton("Cancel", IsCancel: true)], input) { Owner = CurrentOwner() };
        window.ShowDialog();
        return window.Clicked == accept && BackingAudioStore.TryParseOffset(window.InputText, out double seconds) ? seconds : null;
    }

    /// <summary>
    /// Returns the typed preset name (trimmed), or null when the musician cancels. The window also lists the saved presets
    /// with Rename and Delete; "checkName" is run when Save is pressed and "rename" and "delete" do the change; each returns "" or the problem in plain words.
    /// </summary>
    public static string? AskPresetName(
        Func<List<string>> savedNames, Func<string, string> checkName, Func<string, string, string> rename, Func<string, string> delete, Func<string, bool> mayReplace)
    {
        var window = new PresetNameWindow(savedNames, checkName, rename, delete, mayReplace) { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true ? window.PresetName : null;
    }

    /// <summary>The New song window: returns the new song, or null when the musician cancels.</summary>
    public static EditorSongResult? AskNewSong(string defaultTitle, string transcriber, string copyright, TemplateStore templates, ref string lastTemplate)
    {
        var window = new NewSongWindow(defaultTitle, transcriber, copyright, templates, lastTemplate) { Owner = CurrentOwner() };
        bool isCreated = window.ShowDialog() == true;
        lastTemplate = isCreated ? window.TemplateName : window.LastTemplate;
        return isCreated ? window.Result : null;
    }

    /// <summary>The Add track window: the track to add, or null after Cancel. A click on a sound gives a short MIDI to <paramref name="hear"/>.</summary>
    public static AddTrackCommand? AskNewTrack(AlphaTab.Model.Score score, Action<byte[]> hear)
    {
        var window = new AddTrackWindow(score, hear) { Owner = CurrentOwner() };
        return window.ShowDialog() == true ? window.Command : null;
    }

    /// <summary>The Sound window of one track (its menu's Sound line): the General MIDI program chosen, or null after Cancel.</summary>
    public static int? AskSound(AlphaTab.Model.Score score, AlphaTab.Model.Track track, Action<byte[]> hear)
    {
        var window = new AddTrackWindow(score, hear, track) { Owner = CurrentOwner() };
        return window.ShowDialog() == true ? window.SoundProgram : null;
    }

    /// <summary>The Ending window (Bar menu): the ticks, one bit per pass, or null after Cancel.</summary>
    public static int? AskEnding(EndingWindowState state)
    {
        var window = new EndingWindow(state) { Owner = CurrentOwner() };
        return window.ShowDialog() == true ? window.Ticks : null;
    }

    /// <summary>The Parts window of the song (File menu): it changes the song's parts as the musician works, and returns when it is closed.</summary>
    public static void ShowParts(AlphaTab.Model.Score score) => new PartsWindow(score) { Owner = CurrentOwner() }.ShowDialog();

    /// <summary>The Export window (File menu): <paramref name="run"/> makes the files when Export is pressed. Returns what the export did and the folder it went to, or null after Cancel.</summary>
    public static (ExportResult Result, string Folder)? AskExport(AlphaTab.Model.Score score, string songName, string folder, bool hasSelection, SongPart? onScreen, string hiddenTracksLine,
        Func<ExportRequest, Action<string>, CancellationToken, ExportResult> run, Func<ExportFormat, string, string> songsFolderLine)
    {
        var window = new ExportWindow(score, songName, folder, hasSelection, onScreen, hiddenTracksLine, run, songsFolderLine) { Owner = CurrentOwner() };
        return window.ShowDialog() == true ? (window.Result, window.Folder) : null;
    }

    /// <summary>
    /// Runs <paramref name="work"/> on a pool thread behind a small modal window that shows the lines it gives and has Cancel. Returns what it made;
    /// an error of the work is thrown here.
    /// </summary>
    public static T RunWithProgress<T>(string title, Func<Action<string>, CancellationToken, T> work)
    {
        T result = default!;
        var window = new MakingWindow(title, (show, cancel) => result = work(show, cancel)) { Owner = CurrentOwner() };
        window.ShowDialog();
        window.Failure?.Throw();
        return result;
    }

    /// <summary>
    /// The Export as audio window (File menu): <paramref name="prepare"/> asks where to save and builds the files when Export… is pressed (null items: stay in the window, with the problem
    /// shown when it is not empty). Returns what the export did, or null after Cancel.
    /// </summary>
    public static AudioExportResult? AskAudioExport(
        bool hasSelection, bool hasAddedAudio, bool playsRepeats, string bankPath, Func<AudioChoices, (IReadOnlyList<AudioExportItem>? Items, string Problem)> prepare)
    {
        var window = new AudioExportWindow(hasSelection, hasAddedAudio, playsRepeats, bankPath, prepare) { Owner = CurrentOwner() };
        return window.ShowDialog() == true ? window.Result : null;
    }

    /// <summary>
    /// The save window for audio: only .wav files. It does not ask before it replaces a file: Export as audio asks Replace or Keep both itself.
    /// Returns the path, or null when the musician cancels.
    /// </summary>
    public static string? PickAudioSavePath(string suggestedName, string folder)
    {
        string ending = EditorAudioExport.Extension;
        var dialog = new SaveFileDialog
        {
            Title = "Export as audio",
            FileName = suggestedName,
            Filter = $"WAV audio (*{ending})|*{ending}",
            DefaultExt = ending,
            AddExtension = true,
            OverwritePrompt = false,
        };
        if (Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    /// <summary>The Print window (File menu): what the musician chose to print, or null after Cancel.</summary>
    public static PrintRequest? AskPrint(AlphaTab.Model.Score score, bool hasSelection, ToolValues? remembered, SongPart? onScreen, string hiddenTracksLine, Func<PrintRequest, string> check)
    {
        var window = new PrintWindow(score, hasSelection, remembered, onScreen, hiddenTracksLine, check) { Owner = CurrentOwner() };
        return window.ShowDialog() == true ? window.Request : null;
    }

    /// <summary>
    /// Shows the Windows print dialog and sends the chosen pages to the printer the musician picks. False after Cancel (nothing is
    /// sent) and when the printer did not take the pages; <paramref name="problem"/> then holds the sentence for that.
    /// </summary>
    public static bool SendToPrinter(PrintJob job, out string problem)
    {
        problem = "";
        try
        {
            var dialog = new PrintDialog { UserPageRangeEnabled = true, MinPage = 1, MaxPage = (uint)job.Pages.Count };
            if (dialog.ShowDialog() != true)
            {
                return false;
            }

            var chosen = dialog.PageRangeSelection == PageRangeSelection.UserPages
                ? job.WithPages(dialog.PageRange.PageFrom, dialog.PageRange.PageTo)
                : job;
            // The printable area is the whole chosen paper, already turned for Landscape.
            var pages = new PrintedPages(chosen, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            dialog.PrintDocument(pages.DocumentPaginator, chosen.Title);
            return true;
        }
        catch (PrintingCanceledException)
        {
            // For example Cancel in the file name window of Microsoft Print to PDF: nothing to say.
            return false;
        }
        catch (Exception error) when (error is PrintSystemException or IOException or InvalidOperationException)
        {
            problem = PrintPageRange.NotTakenLine;
            return false;
        }
    }

    /// <summary>The tuning window: true when the musician pressed Apply (the state then holds the chosen strings and the keep choice).</summary>
    public static bool AskTuning(TuningWindowState state, Action<byte[]> hear)
    {
        var window = new TuningWindow(state, hear) { Owner = CurrentOwner() };
        return window.ShowDialog() == true;
    }

    /// <summary>The Chord box window: true when the musician pressed OK (the state then holds the box to write).</summary>
    public static bool AskChordBox(ChordBoxWindowState state, Action<byte[]> hear)
    {
        var window = new ChordBoxWindow(state, hear) { Owner = CurrentOwner() };
        return window.ShowDialog() == true;
    }

    /// <summary>The Kit map window: true when OK was pressed. <paramref name="changed"/> draws the music again after the window changed the kit it shows.</summary>
    public static bool AskKitMap(KitMapWindowState state, Action changed)
    {
        var window = new KitMapWindow(state, changed) { Owner = CurrentOwner() };
        return window.ShowDialog() == true;
    }

    /// <summary>The Tempo changes window: it changes the song itself (one undo step each); <paramref name="changed"/> draws the music again after each change.</summary>
    public static void ShowTempoChanges(TempoChangesWindowState state, Action changed) =>
        new TempoChangesWindow(state, changed) { Owner = CurrentOwner() }.ShowDialog();

    /// <summary>The Find scale of selection window: a click on a scale calls <paramref name="chosen"/> with it and closes the window.</summary>
    public static void ShowScaleFinder(ScaleFinderState state, Action<ScaleChoice> chosen) =>
        new ScaleFinderWindow(state, chosen) { Owner = CurrentOwner() }.ShowDialog();

    /// <summary>The Chord library window: a click on a fingering writes it through the state; Hear gives its short MIDI to <paramref name="hear"/>.</summary>
    public static void ShowChordLibrary(ChordLibraryState state, Action<byte[]> hear) =>
        new ChordLibraryWindow(state, hear) { Owner = CurrentOwner() }.ShowDialog();

    /// <summary>The Tuner window: the microphone's note and cents, and a button for each string's reference note, which <paramref name="hear"/> plays.</summary>
    public static void ShowTuner(TunerState state, Action<byte[]> hear) =>
        new TunerWindow(state, hear) { Owner = CurrentOwner() }.ShowDialog();

    /// <summary>The Song check window: a click on a line calls <paramref name="goTo"/> after the cursor moved; Fix all changes the song and calls <paramref name="fixedAll"/> with its result.</summary>
    public static void ShowSongCheck(SongCheckWindowState state, Action goTo, Action<EditResult> fixedAll) =>
        new SongCheckWindow(state, goTo, fixedAll) { Owner = CurrentOwner() }.ShowDialog();

    /// <summary>The tool dialog of a score tool: the settings the musician chose with OK, or null for Cancel (ToolRunner asks through here).</summary>
    public static ToolValues? AskTool(ToolRequest request)
    {
        var window = new ToolDialog(request) { Owner = CurrentOwner() };
        var chosen = window.ShowDialog() == true ? window.Chosen : null;
        if (chosen is null && request.Trial?.Shown is not null)
        {
            request.Trial.Cancel();
            request.TrialChanged?.Invoke();
        }

        return chosen;
    }

    /// <summary>"Replace your settings with ...?" with the buttons "Save mine first", "Replace" and "Cancel" ("Cancel" is the default).</summary>
    public static ReplaceChoice AskReplaceSettings(string presetName)
    {
        var saveFirst = new DialogButton("Save mine first…");
        var replace = new DialogButton("Replace", DialogButtonKind.Main);
        var cancel = new DialogButton("Cancel", IsCancel: true);
        DialogButton? clicked = Show(
            $"Replace your settings with \"{presetName}\"?",
            "You changed the settings, and they are not saved as a preset yet. Choosing this preset replaces all of them.",
            saveFirst, replace, cancel);
        if (clicked == saveFirst)
        {
            return ReplaceChoice.SaveFirst;
        }

        return clicked == replace ? ReplaceChoice.Replace : ReplaceChoice.Cancel;
    }

    /// <summary>The question of a new capo: keep the sound, keep the frets, or null for Cancel.</summary>
    public static TuningKeep? AskCapo(string message)
    {
        (string title, string body) = DialogText.Split(message);
        var sound = new DialogButton("Keep the sound", DialogButtonKind.Main);
        var frets = new DialogButton("Keep the frets");
        DialogButton? clicked = Show(title, body, sound, frets, new DialogButton("Cancel", IsCancel: true));
        if (clicked == sound)
        {
            return TuningKeep.Sound;
        }

        return clicked == frets ? TuningKeep.Frets : null;
    }

    /// <summary>
    /// A question whose main button names what it does ("Move 20 files", "Stop and close"), next to "Cancel", which is the
    /// default so Enter never does it by accident. The message's first paragraph is the title. removesFiles makes the button red.
    /// </summary>
    public static bool Ask(string message, string actionText, bool removesFiles = false, bool isAskedByJob = false)
    {
        (string title, string body) = DialogText.Split(message);
        var action = new DialogButton(actionText, removesFiles ? DialogButtonKind.Danger : DialogButtonKind.Main);
        var window = new DialogWindow(title, body, [action, new DialogButton("Cancel", IsCancel: true)]) { Owner = CurrentOwner(), IsAskedByJob = isAskedByJob };
        window.ShowDialog();
        return window.Clicked == action;
    }

    /// <summary>
    /// A question with a name field and the buttons "Rename" (or <paramref name="buttonText"/>) and "Cancel". Returns the typed name (trimmed), or null for Cancel.
    /// The window stays open, with the sentence of the check under the field, until the name does.
    /// </summary>
    public static string? AskName(string message, string currentName, Func<string, string> check, string buttonText = "Rename")
    {
        (string title, string body) = DialogText.Split(message);
        var rename = new DialogButton(buttonText, DialogButtonKind.Main);
        var window = new DialogWindow(title, body, [rename, new DialogButton("Cancel", IsCancel: true)], new DialogInput(currentName, check)) { Owner = CurrentOwner() };
        window.ShowDialog();
        return window.Clicked == rename ? window.InputText : null;
    }

    /// <summary>
    /// The Insert bar after box: how many bars, with 1 filled in. Enter presses Insert; Esc and Cancel close it. Returns the number of bars, or null when it was closed.
    /// The window stays open, with the sentence of the check under the field, until the text is a number it accepts.
    /// </summary>
    public static int? AskBarCount()
    {
        var insert = new DialogButton("Insert", DialogButtonKind.Main);
        var window = new DialogWindow("Insert bars after this bar", "How many bars?", [insert, new DialogButton("Cancel", IsCancel: true)], new DialogInput("1", EditorMenu.CheckBarCount, "Number of bars")) { Owner = CurrentOwner() };
        window.ShowDialog();
        return window.Clicked == insert ? int.Parse(window.InputText, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// The speed trainer's window: the top speed the loop goes up to (50 to 150, "100" at first). The window stays open, with the sentence of the check under the field,
    /// until the text is a number it accepts; null when the musician cancels.
    /// </summary>
    public static int? AskSpeedTrainerTop(int current, int startPercent)
    {
        var start = new DialogButton("Start", DialogButtonKind.Main);
        string question = string.Create(CultureInfo.InvariantCulture,
            $"Top speed in percent. The loop starts at {startPercent}%, the speed in the speed list, then gets 5% faster each time round, up to this speed, and goes on there.");
        var input = new DialogInput(current.ToString(CultureInfo.InvariantCulture), text => SpeedTrainer.CheckTop(text, startPercent), "Top speed in percent");
        var window = new DialogWindow("Speed trainer", question, [start, new DialogButton("Cancel", IsCancel: true)], input) { Owner = CurrentOwner() };
        window.ShowDialog();
        return window.Clicked == start ? int.Parse(window.InputText.Trim(), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// A question with two answers and "Cancel" (the default): the first button is the main one ("Save over it", "Save"), the second a plain one
    /// ("Save as a new song", "Don't save"). The message's first paragraph is the title.
    /// </summary>
    public static ThreeWayChoice AskThreeWay(string message, string firstText, string secondText)
    {
        (string title, string body) = DialogText.Split(message);
        var first = new DialogButton(firstText, DialogButtonKind.Main);
        var second = new DialogButton(secondText);
        DialogButton? clicked = Show(title, body, first, second, new DialogButton("Cancel", IsCancel: true));
        if (clicked == first)
        {
            return ThreeWayChoice.First;
        }

        return clicked == second ? ThreeWayChoice.Second : ThreeWayChoice.Cancel;
    }

    /// <summary>
    /// The Save as window of the file dialog: returns the path with the ending of the chosen file type (Guitar Pro or MIDI), or null when the musician
    /// cancels. Replacing a file is asked by the Editor's own question, so the dialog's one is off.
    /// </summary>
    public static string? PickSavePath(string title, string suggestedName, string folder)
    {
        string guitarPro = EditorSaving.SaveEndings[0];
        string midi = EditorSaving.SaveEndings[1];
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedName,
            Filter = $"Guitar Pro (*{guitarPro})|*{guitarPro}|MIDI (*{midi})|*{midi}",
            FilterIndex = suggestedName.EndsWith(midi, StringComparison.OrdinalIgnoreCase) ? 2 : 1,
            // With a default ending Windows changes the ending in the name box when another type is chosen.
            DefaultExt = Path.GetExtension(suggestedName),
            OverwritePrompt = false,
        };
        if (Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return ShowOverOwner(dialog) == true ? EditorSaving.TargetPath(dialog.FileName, dialog.FilterIndex) : null;
    }

    /// <summary>The save window for a MIDI export: only .mid files; the window itself asks before it replaces a file. Returns the path, or null when the musician cancels.</summary>
    public static string? PickMidiSavePath(string title, string suggestedName, string folder)
    {
        string midi = EditorSaving.SaveEndings[1];
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedName,
            Filter = $"MIDI (*{midi})|*{midi}",
            DefaultExt = midi,
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return ShowOverOwner(dialog) == true ? dialog.FileName : null;
    }

    public static void ShowText(string title, string text, PageExtras? extras = null)
    {
        var window = new TextWindow(title, HelpPage.Parse(text), extras ?? new PageExtras()) { Owner = CurrentOwner() };
        window.ShowDialog();
    }

    /// <summary>A page that stays open beside the Editor, not a dialog (the Compare window): its links open songs in the Editor behind it.</summary>
    public static void ShowTextBeside(string title, IReadOnlyList<HelpBlock> blocks, PageExtras extras)
    {
        var window = new TextWindow(title, blocks, extras) { Owner = Application.Current.MainWindow, IsBeside = true };
        window.Show();
    }

    /// <param name="search">Text to type in the search box at once, such as "Piano roll".</param>
    public static void ShowShortcuts(string search = "")
    {
        var window = new ShortcutsWindow(search) { Owner = CurrentOwner() };
        window.ShowDialog();
    }

    public static void ShowAbout()
    {
        var window = new AboutWindow { Owner = CurrentOwner() };
        window.ShowDialog();
    }

    public static void ShowMessage(string message) => Show("", message, new DialogButton("OK", DialogButtonKind.Main, IsCancel: true));

    public static void ShowProblem(string message) => ShowMessage(message);

    /// <summary>
    /// The "ScoreShaper hit a problem" dialog: a fixed plain text (the system's own words go only into the log), Copy details,
    /// Open problem logs and Close. logPath is the saved log, or "" when it could not be saved.
    /// </summary>
    public static void ShowUnexpectedProblem(string logPath)
    {
        string supportDetails = HelpTexts.SupportDetails() + Environment.NewLine + Environment.NewLine + CrashLog.ReadForSupport(logPath);
        Show(
            $"{AppTitle} hit a problem",
            StillRunningText() + " If it happens again, write to scoreshaper@gmail.com or leave a comment on the ScoreShaper page on itch.io, and say what you did. Do not paste the details into a public comment; I reply with how to send them.",
            new DialogButton("Copy details", OnClick: button => CopyText(supportDetails, button)),
            new DialogButton("Open problem logs", IsEnabled: logPath.Length > 0, OnClick: _ => ShowIfProblem(OpenFolder(CrashLog.Folder, "the problem logs folder"))),
            new DialogButton("Close", DialogButtonKind.Main, IsCancel: true));
    }

    /// <summary>Shown at start when the last run ended because of a problem on a background thread (no window could be shown then).</summary>
    public static void ShowClosedLastTime()
    {
        Show(
            $"{AppTitle} closed because of a problem",
            $"ScoreShaper closed because of a problem last time. {ProblemTexts.FilesUnchanged}",
            new DialogButton("Support", OnClick: _ => SupportPage.Show()),
            new DialogButton("Open problem logs", OnClick: _ => ShowIfProblem(OpenFolder(CrashLog.Folder, "the problem logs folder"))),
            new DialogButton("Close", DialogButtonKind.Main, IsCancel: true));
    }

    /// <summary>Puts the text on the clipboard and shows "Copied" on the button; tells the musician when another program holds the clipboard.</summary>
    public static void CopyText(string text, Button button) => CopyToClipboard(() => Clipboard.SetText(text), button);

    /// <summary><see cref="CopyText"/> for a picture.</summary>
    public static void CopyPicture(BitmapSource picture, Button button) => CopyToClipboard(() => Clipboard.SetImage(picture), button);

    private static void CopyToClipboard(Action copy, Button button)
    {
        try
        {
            copy();
        }
        catch (COMException)
        {
            ShowProblem("Could not copy because another program is using the clipboard. Try again.");
            return;
        }

        button.Content = "Copied";
    }

    private static DetailsWindow? detailsWindow;

    /// <summary>Opens the Log page; when it is open already, brings it to the front.</summary>
    public static void ShowDetails(ViewModels.MainViewModel viewModel)
    {
        if (detailsWindow != null)
        {
            detailsWindow.Activate();
            return;
        }

        detailsWindow = new DetailsWindow(viewModel) { Owner = Application.Current.MainWindow };
        detailsWindow.Closed += (_, _) => detailsWindow = null;
        detailsWindow.Show();
    }

    /// <summary>Opens the folder in Explorer. Returns "" on success, otherwise the problem (naming the folder as "folderName").</summary>
    public static string OpenFolder(string folder, string folderName) => StartExplorer($"\"{folder}\"", folderName);

    /// <summary>Opens the song's folder in Explorer with the song selected. Returns "" on success, otherwise the problem.</summary>
    public static string ShowFileInFolder(string path) => StartExplorer(SongFiles.ShowInFolder(path), "the folder");

    private static string StartExplorer(string arguments, string whatIsOpened)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
            return "";
        }
        catch (Win32Exception)
        {
            return $"Could not open {whatIsOpened}. Check that it is still there, then try again.";
        }
    }

    private static void ShowIfProblem(string problem)
    {
        if (problem.Length > 0)
        {
            ShowProblem(problem);
        }
    }

    /// <summary>Shows the dialog and returns the button that closed it, or null when Esc did.</summary>
    private static DialogButton? Show(string heading, string body, params DialogButton[] buttons)
    {
        var window = new DialogWindow(heading, body, buttons) { Owner = CurrentOwner() };
        window.ShowDialog();
        return window.Clicked;
    }

    /// <summary>What a box about a problem that came while the app runs says of the songs.</summary>
    public static string StillRunningText() =>
        ProblemTexts.WhileRunning(Application.Current.MainWindow?.DataContext is ViewModels.MainViewModel { Editor.HasSong: true });

    /// <summary>A file or folder window locks only its owner, so it is tied to the window in front, not to the main window behind it.</summary>
    private static bool? ShowOverOwner(CommonDialog dialog) => CurrentOwner() is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();

    /// <summary>The window in front (so a question asked from the Save as preset window opens above it), or the main window.</summary>
    private static Window? CurrentOwner() =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive && window.IsVisible)
        ?? (Application.Current.MainWindow is { IsVisible: true } mainWindow ? mainWindow : null);
}

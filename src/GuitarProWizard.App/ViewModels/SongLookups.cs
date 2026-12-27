using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AlphaTab.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// What the settings pages learn from the songs: the tracks of the first song (tick boxes of the Tracks page) and the tunings
/// and keys of all songs (drop-downs of the Library page). Both are read in the background, when their page is open and the
/// songs folder, subfolders or file types changed, and kept for the session. The ticks and the typed text stay in step.
/// </summary>
public sealed partial class SongLookups : ObservableObject
{
    private const int MostSongsRead = 5_000;
    private const string SongsNotReadText = "The songs could not be read.";
    private const string NoFolderText = "Choose a songs folder to see its tracks.";
    private static readonly TimeSpan ProgressStep = TimeSpan.FromMilliseconds(300);

    private readonly SettingsViewModel settings;
    private readonly Dictionary<string, (FoundValues Found, string Text)> finishedReadings = [];

    private int shownPage = -1;
    private string foldersKey = "";

    // ----- The tracks of the first song -----

    private readonly ReadingMark tracksMark = new();
    private CancellationTokenSource? tracksReading;
    private Score? firstSong;
    private bool isSyncingTracks;
    private bool isWritingRule;

    public ObservableCollection<SongTrackTick> SongTracks { get; } = [];

    [ObservableProperty]
    private string songTracksText = NoFolderText;

    public bool HasSongTracks => SongTracks.Count > 0;

    // ----- The tunings and keys of all songs -----

    private readonly ReadingMark foundMark = new();
    private string stoppedKey = "";
    private CancellationTokenSource? foundReading;
    private bool isSyncingFilters;

    public ObservableCollection<FilterChoice> FoundTunings { get; } = [];

    public ObservableCollection<FilterChoice> FoundKeys { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotReadingSongs))]
    private bool isReadingSongs;

    public bool IsNotReadingSongs => !IsReadingSongs;

    /// <summary>"Reading songs... 120 of 1,000", "Found in 1,000 songs", or what stopped the reading; "" when there is nothing to say.</summary>
    [ObservableProperty]
    private string readingSongsText = "";

    public SongLookups(SettingsViewModel settings)
    {
        this.settings = settings;
        SongTracks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSongTracks));
        foldersKey = SongsKey();
        settings.PropertyChanged += OnSettingsChanged;
    }

    /// <summary>Called when a page of All settings is shown or hidden (page = -1).</summary>
    public void ShowPage(int page)
    {
        shownPage = page;
        if (page == SettingsPages.Library)
        {
            // Opening the page again reads the rest after a Stop.
            stoppedKey = "";
        }

        if (page < 0)
        {
            StopReading();
            return;
        }

        ReadWhatThePageNeeds();
    }

    /// <summary>Ends the background reading (All settings closed, or a run starts, which needs the processor); what was found stays.</summary>
    public void StopReading()
    {
        tracksReading?.Cancel();
        foundReading?.Cancel();
        tracksMark.Stop();
        foundMark.Stop();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        string? name = eventArgs.PropertyName;
        if (name == nameof(SettingsViewModel.KeepTracks) && !isWritingRule)
        {
            TickTracksOfTheRule();
        }

        if (name is nameof(SettingsViewModel.FilterTunings) or nameof(SettingsViewModel.FilterKeys) && !isSyncingFilters)
        {
            TickFoundValues();
        }

        string key = SongsKey();
        if (name is null or "" || key != foldersKey)
        {
            if (key != foldersKey)
            {
                foldersKey = key;
                ForgetSongs();
            }

            TickTracksOfTheRule();
            TickFoundValues();
            ReadWhatThePageNeeds();
        }
    }

    private string SongsKey()
    {
        WizardSettings current = settings.CurrentSettings;
        return $"{FolderPaths.Clean(current.Input.InputFolder)}|{current.Input.IncludeSubfolders}|{string.Join(',', current.Input.FileTypes)}";
    }

    private void ForgetSongs()
    {
        tracksReading?.Cancel();
        tracksReading = null;
        foundReading?.Cancel();
        foundReading = null;
        tracksMark.Forget();
        foundMark.Forget();
        stoppedKey = "";
        firstSong = null;
        SongTracks.Clear();
        SongTracksText = Directory.Exists(FolderPaths.Clean(settings.CurrentSettings.Input.InputFolder)) ? "" : NoFolderText;
        ReadingSongsText = "";
        IsReadingSongs = false;
    }

    private void ReadWhatThePageNeeds()
    {
        if (shownPage == SettingsPages.Tracks && tracksMark.IsNeeded(SongsKey()))
        {
            _ = ReadSafelyAsync(ReadFirstSongAsync, () => SongTracksText = SongsNotReadText);
        }

        if (shownPage == SettingsPages.Library && foundMark.IsNeeded(SongsKey()) && stoppedKey != SongsKey())
        {
            _ = ReadSafelyAsync(ReadFoundValuesAsync, () =>
            {
                ReadingSongsText = SongsNotReadText;
                IsReadingSongs = false;
            });
        }
    }

    /// <summary>A reading that fails for any other reason than being stopped is written to the problem log and says so, never left as an unobserved task.</summary>
    private static async Task ReadSafelyAsync(Func<Task> reading, Action showFailure)
    {
        try
        {
            await reading();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            CrashLog.Write(error, "All settings page");
            showFailure();
        }
    }

    // ----- Tracks of the first song -----

    private async Task ReadFirstSongAsync()
    {
        string key = SongsKey();
        tracksMark.Start(key);
        tracksReading?.Cancel();
        var stop = new CancellationTokenSource();
        tracksReading = stop;
        WizardSettings current = settings.ToSettings();
        if (!Directory.Exists(current.Input.InputFolder))
        {
            SongTracksText = NoFolderText;
            return;
        }

        SongTracksText = "Reading the tracks…";
        try
        {
            (string? file, Score? score) = await Task.Run(() => LoadFirstSong(current, stop.Token), stop.Token);
            if (stop.IsCancellationRequested)
            {
                return;
            }

            tracksMark.Finish();
            firstSong = score;
            SongTracks.Clear();
            if (file is null || score is null)
            {
                SongTracksText = file is null ? "There is no song in the songs folder yet." : $"{Path.GetFileName(file)} could not be read, so its tracks are not shown.";
                return;
            }

            foreach (Track track in score.Tracks)
            {
                var tick = new SongTrackTick(SongTrackNumbers.Of(track), track.Name ?? "", InstrumentFamilies.Of(track).ToString());
                tick.PropertyChanged += OnTickChanged;
                SongTracks.Add(tick);
            }

            SongTracksText = $"Tracks of {Path.GetFileName(file)}";
            TickTracksOfTheRule();
        }
        catch (OperationCanceledException)
        {
            // A newer look took over.
        }
    }

    private static (string? File, Score? Score) LoadFirstSong(WizardSettings current, CancellationToken stop)
    {
        List<string> files = SourceScanner.Scan(current.Input, current.Output.OutputFolder, null, null, 1, stop);
        if (files.Count == 0)
        {
            return (null, null);
        }

        try
        {
            return (files[0], FoundValuesReader.OpenSong(files[0]));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The library's own errors are of many kinds; a song that cannot be read just shows no tracks (the run says why).
            return (files[0], null);
        }
    }

    /// <summary>The boxes follow the typed Keep tracks rule; a rule that is not valid yet leaves them as they are.</summary>
    private void TickTracksOfTheRule()
    {
        if (firstSong is null || SongTracks.Count == 0)
        {
            return;
        }

        IReadOnlyList<bool>? ticked = TrackRuleBuilder.TickedBy(settings.KeepTracks, firstSong);
        if (ticked is null)
        {
            return;
        }

        isSyncingTracks = true;
        for (int index = 0; index < SongTracks.Count; index++)
        {
            SongTracks[index].IsTicked = ticked[index];
        }

        isSyncingTracks = false;
    }

    private void OnTickChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (isSyncingTracks || sender is not SongTrackTick changed)
        {
            return;
        }

        List<bool> ticked = SongTracks.Select(tick => tick.IsTicked).ToList();
        if (!ticked.Contains(true))
        {
            // An empty rule would mean every track, so the last box cannot be unticked.
            isSyncingTracks = true;
            changed.IsTicked = true;
            isSyncingTracks = false;
            return;
        }

        isWritingRule = true;
        settings.KeepTracks = TrackRuleBuilder.FromTicked(ticked, SongTracks.Select(tick => tick.Name).ToList()) ?? settings.KeepTracks;
        isWritingRule = false;
    }

    // ----- Tunings and keys of all songs -----

    [RelayCommand]
    private void StopReadingSongs() => foundReading?.Cancel();

    private async Task ReadFoundValuesAsync()
    {
        string key = SongsKey();
        if (finishedReadings.TryGetValue(key, out var kept))
        {
            foundMark.Start(key);
            foundMark.Finish();
            ShowFoundValues(kept.Found);
            ReadingSongsText = kept.Text;
            return;
        }

        foundMark.Start(key);
        foundReading?.Cancel();
        var stop = new CancellationTokenSource();
        foundReading = stop;
        WizardSettings current = settings.ToSettings();
        if (!Directory.Exists(current.Input.InputFolder))
        {
            ReadingSongsText = "Choose a songs folder to see its tunings and keys.";
            return;
        }

        IsReadingSongs = true;
        ReadingSongsText = "Reading songs…";
        Dispatcher dispatcher = Application.Current.Dispatcher;
        try
        {
            List<string> files = await Task.Run(() => SourceScanner.Scan(current.Input, current.Output.OutputFolder, null, null, MostSongsRead, stop.Token), stop.Token);
            string cloudNote = "";
            // Reading a song that is only in the cloud would download it, so the whole folder could end up on the disk.
            List<string> onThisPc = await Task.Run(() => SourceScanner.LeaveOutCloudOnly(files, out cloudNote), stop.Token);
            var found = await Task.Run(() => ReadSongs(onThisPc, dispatcher, stop.Token), stop.Token);
            // A stop that comes just after the reading ended counts as a stop too.
            stop.Token.ThrowIfCancellationRequested();

            string doneText = files.Count == MostSongsRead ? $"Tunings and keys of the first {MostSongsRead:N0} songs." : $"Tunings and keys found in {(onThisPc.Count == 1 ? "1 song" : $"{onThisPc.Count:N0} songs")}.";
            doneText = cloudNote.Length == 0 ? doneText : $"{doneText} {cloudNote}";
            finishedReadings[key] = (found, doneText);
            foundMark.Finish();
            ShowFoundValues(found);
            ReadingSongsText = doneText;
            IsReadingSongs = false;
        }
        catch (OperationCanceledException)
        {
            if (foundReading == stop)
            {
                // Stopped by the buyer (a newer reading would have replaced this token): what was found stays in the lists.
                ShowReadingStopped(key);
            }
        }
    }

    private void ShowReadingStopped(string key)
    {
        foundMark.Stop();
        stoppedKey = key;
        ReadingSongsText = "Stopped. The lists hold what was found so far.";
        IsReadingSongs = false;
    }

    private FoundValues ReadSongs(List<string> files, Dispatcher dispatcher, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        var lastShown = TimeSpan.Zero;
        object gate = new();
        return FoundValuesReader.Read(files, (found, done, all) =>
        {
            lock (gate)
            {
                if (done != all && clock.Elapsed - lastShown < ProgressStep)
                {
                    return;
                }

                lastShown = clock.Elapsed;
            }

            dispatcher.BeginInvoke(() =>
            {
                // A progress line that arrives after the reading ended must not replace the final sentence.
                if (stop.IsCancellationRequested || !IsReadingSongs)
                {
                    return;
                }

                ReadingSongsText = $"Reading songs… {done:N0} of {all:N0}";
                ShowFoundValues(found);
            });
        }, stop);
    }

    private void ShowFoundValues(FoundValues found)
    {
        Refill(FoundTunings, found.Tunings);
        Refill(FoundKeys, found.Keys);
        TickFoundValues();
    }

    private void Refill(ObservableCollection<FilterChoice> choices, IReadOnlyList<string> texts)
    {
        if (choices.Select(choice => choice.Text).SequenceEqual(texts))
        {
            return;
        }

        choices.Clear();
        foreach (string text in texts)
        {
            var choice = new FilterChoice(text);
            choice.PropertyChanged += OnFilterChoiceChanged;
            choices.Add(choice);
        }
    }

    /// <summary>The ticks follow the typed filter text.</summary>
    private void TickFoundValues()
    {
        isSyncingFilters = true;
        List<string> tuningNames = SongFilter.SplitList(settings.FilterTunings).Select(Tunings.MainName).ToList();
        foreach (FilterChoice choice in FoundTunings)
        {
            choice.IsTicked = tuningNames.Contains(choice.Text, StringComparer.OrdinalIgnoreCase);
        }

        List<int> keyClasses = KeyClassesOf(settings.FilterKeys);
        foreach (FilterChoice choice in FoundKeys)
        {
            choice.IsTicked = KeyClassesOf(choice.Text).Any(keyClasses.Contains);
        }

        isSyncingFilters = false;
    }

    private static List<int> KeyClassesOf(string text) =>
        KeyNames.TryParseList(text, out List<MusicalKey> keys, out _) ? keys.Select(key => key.Class).ToList() : [];

    private void OnFilterChoiceChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (isSyncingFilters || sender is not FilterChoice choice)
        {
            return;
        }

        isSyncingFilters = true;
        if (FoundTunings.Contains(choice))
        {
            settings.FilterTunings = ChangedList(settings.FilterTunings, choice, name => Tunings.MainName(name).Equals(choice.Text, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            int keyClass = KeyClassesOf(choice.Text).FirstOrDefault();
            settings.FilterKeys = ChangedList(settings.FilterKeys, choice, entry => KeyClassesOf(entry).Contains(keyClass));
        }

        isSyncingFilters = false;
    }

    /// <summary>The filter text with the choice added (when ticked) or every entry that means it taken out (when unticked).</summary>
    private static string ChangedList(string text, FilterChoice choice, Func<string, bool> isTheChoice)
    {
        List<string> entries = SongFilter.SplitList(text);
        if (choice.IsTicked)
        {
            if (!entries.Any(isTheChoice))
            {
                entries.Add(choice.Text);
            }
        }
        else
        {
            entries.RemoveAll(entry => isTheChoice(entry));
        }

        return string.Join(", ", entries);
    }
}

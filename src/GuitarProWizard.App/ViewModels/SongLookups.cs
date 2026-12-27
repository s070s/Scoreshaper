using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AlphaTab.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// What the settings pages learn from the songs: the tracks of the first song (tick boxes of the Tracks page) and the tunings
/// and keys of all songs (drop-downs of the Library page). Both are read in the background when their page is opened or the
/// songs folder, subfolders or file types changed, and kept for the session: only new, changed and unread songs are opened
/// again. The ticks and the typed text stay in step.
/// </summary>
public sealed partial class SongLookups : ObservableObject
{
    private const int MostSongsRead = 5_000;
    private const string SongsNotReadText = "The songs could not be read.";
    private const string NoFolderText = "Choose a songs folder to see its tracks.";
    private static readonly TimeSpan ProgressStep = TimeSpan.FromMilliseconds(300);

    private readonly SettingsViewModel settings;
    private readonly Dictionary<string, SongFolderReading> readings = [];

    private int shownPage = -1;
    private string foldersKey = "";

    // ----- The tracks of the first song -----

    private readonly ReadingMark tracksMark = new();
    private CancellationTokenSource? tracksReading;
    private Score? firstSong;
    private SongStamp? firstSongStamp;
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
        // Opening a page looks at the folder again, for songs added or changed meanwhile (and reads the rest after a Stop).
        if (page == SettingsPages.Tracks)
        {
            tracksMark.Forget();
        }

        if (page == SettingsPages.Library)
        {
            stoppedKey = "";
            if (!IsReadingSongs)
            {
                foundMark.Forget();
            }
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
        firstSongStamp = null;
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
            firstSong = null;
            firstSongStamp = null;
            SongTracks.Clear();
            SongTracksText = NoFolderText;
            return;
        }

        try
        {
            (string? file, SongStamp? stamp) = await Task.Run(() => FindFirstSong(current, stop.Token), stop.Token);
            if (stop.IsCancellationRequested)
            {
                return;
            }

            // The same file as before, unchanged: its tracks are on the page already.
            if (stamp is not null && stamp == firstSongStamp)
            {
                tracksMark.Finish();
                return;
            }

            SongTracksText = "Reading the tracks…";
            Score? score = file is null ? null : await Task.Run(() => OpenFirstSong(file), stop.Token);
            if (stop.IsCancellationRequested)
            {
                return;
            }

            tracksMark.Finish();
            firstSong = score;
            firstSongStamp = score is null ? null : stamp;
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

            tracksTitle = $"Tracks of {Path.GetFileName(file)}";
            SongTracksText = tracksTitle;
            TickTracksOfTheRule();
        }
        catch (OperationCanceledException)
        {
            // A newer look took over.
        }
    }

    private static (string? File, SongStamp? Stamp) FindFirstSong(WizardSettings current, CancellationToken stop)
    {
        List<string> files = SourceScanner.Scan(current.Input, current.Output.OutputFolder, null, null, 1, stop);
        return files.Count == 0 ? (null, null) : (files[0], SongStamp.Of(files[0]));
    }

    private static Score? OpenFirstSong(string file)
    {
        try
        {
            return FoundValuesReader.OpenSong(file);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The library's own errors are of many kinds; a song that cannot be read just shows no tracks (the run says why).
            return null;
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

    /// <summary>The line above the track boxes while there is nothing to say about them.</summary>
    private string tracksTitle = "";

    private void OnTickChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (isSyncingTracks || sender is not SongTrackTick changed)
        {
            return;
        }

        List<bool> ticked = SongTracks.Select(tick => tick.IsTicked).ToList();
        string lastTrackText = TrackTickNotice.For(ticked);
        if (lastTrackText.Length > 0)
        {
            // An empty rule would mean every track, so the last box cannot be unticked.
            isSyncingTracks = true;
            changed.IsTicked = true;
            isSyncingTracks = false;
            SongTracksText = lastTrackText;
            return;
        }

        SongTracksText = tracksTitle;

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

        if (!readings.TryGetValue(key, out SongFolderReading? reading))
        {
            reading = new SongFolderReading();
            readings[key] = reading;
            ShowReadingStarted();
        }

        ShowFoundValues(reading);
        Dispatcher dispatcher = Application.Current.Dispatcher;
        try
        {
            List<string> files = await Task.Run(() => SourceScanner.Scan(current.Input, current.Output.OutputFolder, null, null, MostSongsRead, stop.Token), stop.Token);
            // Reading a song that is only in the cloud would download it, so the whole folder could end up on the disk.
            List<string> onThisPc = await Task.Run(() => SourceScanner.LeaveOutCloudOnly(files, out _), stop.Token);
            List<SongStamp> songs = await Task.Run(() => onThisPc.Select(SongStamp.Of).ToList(), stop.Token);
            if (reading.ToRead(songs).Count > 0)
            {
                ShowReadingStarted();
            }

            int notRead = await Task.Run(() => ReadSongs(reading, songs, dispatcher, stop.Token), stop.Token);
            // A stop that comes just after the reading ended counts as a stop too.
            stop.Token.ThrowIfCancellationRequested();

            foundMark.Finish();
            ShowFoundValues(reading);
            ReadingSongsText = SongFolderReading.Sentence(files.Count, files.Count - onThisPc.Count, notRead, files.Count == MostSongsRead);
            IsReadingSongs = false;
        }
        catch (OperationCanceledException)
        {
            if (foundReading == stop && IsReadingSongs)
            {
                // Stopped by the buyer (a newer reading would have replaced this token): what was found stays in the lists.
                ShowReadingStopped(key);
            }
        }
    }

    private void ShowReadingStarted()
    {
        IsReadingSongs = true;
        ReadingSongsText = "Reading songs…";
    }

    private void ShowReadingStopped(string key)
    {
        foundMark.Stop();
        stoppedKey = key;
        ReadingSongsText = "Stopped. The lists hold what was found so far.";
        IsReadingSongs = false;
    }

    private int ReadSongs(SongFolderReading reading, List<SongStamp> songs, Dispatcher dispatcher, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        var lastShown = TimeSpan.Zero;
        object gate = new();
        return reading.Read(songs, SongFolderReading.ReadSong, (done, all) =>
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

                ReadingSongsText = string.Create(CultureInfo.InvariantCulture, $"Reading songs… {done:N0} of {all:N0}");
                ShowFoundValues(reading);
            });
        }, stop);
    }

    private void ShowFoundValues(SongFolderReading reading)
    {
        Refill(FoundTunings, reading.Tunings);
        Refill(FoundKeys, reading.Keys);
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

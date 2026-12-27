using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Wraps one WizardSettings object for the window. Every property reads and writes the settings object
/// directly, so the settings object is always up to date. Any change raises PropertyChanged.
/// This file: loading, input, split and track operations. The other settings are in SettingsViewModel.More.cs, .Library.cs and .Sheets.cs.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private WizardSettings settings;

    public SettingsViewModel(WizardSettings startSettings)
    {
        settings = startSettings;
        Operations.CollectionChanged += OnOperationsChanged;
        LoadOperations();
        Texts = new SettingsTexts(this);
        Songs = new SongLookups(this);
    }

    public ObservableCollection<TrackOperationViewModel> Operations { get; } = [];

    /// <summary>The Result sentences and the reasons of greyed settings that the settings pages show.</summary>
    public SettingsTexts Texts { get; }

    /// <summary>The tracks of the first song and the tunings and keys of the songs, for the Tracks and Library pages.</summary>
    public SongLookups Songs { get; }

    /// <summary>The settings object itself, for reading only (the pages' sentences); ToSettings gives a copy.</summary>
    internal WizardSettings CurrentSettings => settings;

    /// <summary>Replaces all settings at once (used for presets) and refreshes the whole window.</summary>
    public void Load(WizardSettings newSettings)
    {
        settings = newSettings;
        methodSwitchNote = "";
        LoadOperations();
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Returns a copy, so a running batch is not affected by later edits. The folders are cleaned (quotes, spaces, %VARIABLES%).</summary>
    public WizardSettings ToSettings()
    {
        WizardSettings copy = settings.Clone();
        FolderPaths.CleanFolders(copy);
        return copy;
    }

    /// <summary>Shows each track operation problem next to its row.</summary>
    public void ShowOperationErrors(List<SettingsProblem> problems)
    {
        for (int index = 0; index < Operations.Count; index++)
        {
            string field = SettingsProblem.OperationField(index);
            SettingsProblem? problem = problems.FirstOrDefault(item => item.Field == field);
            Operations[index].ErrorText = problem?.Message ?? "";
        }
    }

    public string PresetName
    {
        get => settings.PresetName;
        set => SetProperty(settings.PresetName, value, settings, (all, newValue) => all.PresetName = newValue);
    }

    // ----- Input -----

    public string InputFolder
    {
        get => settings.Input.InputFolder;
        set
        {
            if (SetProperty(settings.Input.InputFolder, value, settings.Input, (input, newValue) => input.InputFolder = newValue))
            {
                OnPropertyChanged(nameof(FileNameExample));
            }
        }
    }

    public bool IncludeSubfolders
    {
        get => settings.Input.IncludeSubfolders;
        set
        {
            if (SetProperty(settings.Input.IncludeSubfolders, value, settings.Input, (input, newValue) => input.IncludeSubfolders = newValue))
            {
                OnPropertyChanged(nameof(FileNameExample));
            }
        }
    }

    public bool IncludeGuitarPro7 { get => HasFileType(InputFileTypes.GuitarPro7); set => SetFileType(InputFileTypes.GuitarPro7, value); }
    public bool IncludeGuitarPro6 { get => HasFileType(InputFileTypes.GuitarPro6); set => SetFileType(InputFileTypes.GuitarPro6, value); }
    public bool IncludeGuitarPro5 { get => HasFileType(InputFileTypes.GuitarPro5); set => SetFileType(InputFileTypes.GuitarPro5, value); }
    public bool IncludeGuitarPro4 { get => HasFileType(InputFileTypes.GuitarPro4); set => SetFileType(InputFileTypes.GuitarPro4, value); }
    public bool IncludeGuitarPro3 { get => HasFileType(InputFileTypes.GuitarPro3); set => SetFileType(InputFileTypes.GuitarPro3, value); }

    /// <summary>One tick box for both MIDI file name endings (.mid and .midi); either one ticks it.</summary>
    public bool IncludeMidi
    {
        get => HasFileType(InputFileTypes.Midi) || HasFileType(InputFileTypes.MidiLong);
        set
        {
            SetFileType(InputFileTypes.Midi, value);
            SetFileType(InputFileTypes.MidiLong, value);
        }
    }

    /// <summary>MusicXML (.musicxml and the compressed .mxl); plain .xml has its own tick box.</summary>
    public bool IncludeMusicXml
    {
        get => HasFileType(InputFileTypes.MusicXml) || HasFileType(InputFileTypes.MusicXmlCompressed);
        set
        {
            SetFileType(InputFileTypes.MusicXml, value);
            SetFileType(InputFileTypes.MusicXmlCompressed, value);
        }
    }

    public bool IncludePlainXml { get => HasFileType(InputFileTypes.MusicXmlPlain); set => SetFileType(InputFileTypes.MusicXmlPlain, value); }

    public bool IncludeAlphaTex
    {
        get => HasFileType(InputFileTypes.AlphaTex) || HasFileType(InputFileTypes.AlphaTexLong);
        set
        {
            SetFileType(InputFileTypes.AlphaTex, value);
            SetFileType(InputFileTypes.AlphaTexLong, value);
        }
    }

    // ----- Split method -----

    public SplitMethod Method
    {
        get => settings.Split.Method;
        set
        {
            if (SetProperty(settings.Split.Method, value, settings.Split, (split, newValue) => split.Method = newValue))
            {
                methodSwitchNote = "";
                // The radio buttons and the visible method settings all follow the method.
                OnPropertyChanged(string.Empty);
            }
        }
    }

    public bool IsWholeSong { get => Method == SplitMethod.WholeSong; set => ChooseMethod(SplitMethod.WholeSong, value); }
    public bool IsEveryNBars { get => Method == SplitMethod.EveryNBars; set => ChooseMethod(SplitMethod.EveryNBars, value); }
    public bool IsBySections { get => Method == SplitMethod.BySections; set => ChooseMethod(SplitMethod.BySections, value); }
    public bool IsByRepeats { get => Method == SplitMethod.ByRepeats; set => ChooseMethod(SplitMethod.ByRepeats, value); }
    public bool IsEqualParts { get => Method == SplitMethod.EqualParts; set => ChooseMethod(SplitMethod.EqualParts, value); }
    public bool IsByEmptyBars { get => Method == SplitMethod.ByEmptyBars; set => ChooseMethod(SplitMethod.ByEmptyBars, value); }
    public bool IsEveryNBeats { get => Method == SplitMethod.EveryNBeats; set => ChooseMethod(SplitMethod.EveryNBeats, value); }

    /// <summary>False for Whole song and Every N beats, which name no parts: the two section settings then do nothing.</summary>
    public bool UsesSections => SectionRules.MethodUsesSections(Method);

    /// <summary>Whether a track change has a "When" box.</summary>
    public bool ShowsWhen => SettingRules.ShowsWhen(Method, settings.Tracks.Operations);

    /// <summary>In which order the track changes are done.</summary>
    public string ChangeOrderText => SettingRules.ChangeOrderText(settings.Tracks.Operations);

    /// <summary>False also once repeats are written out: no repeat signs are left to keep whole.</summary>
    public bool UsesKeepRepeats => PartRulesAreUsed && !WriteOutRepeats;

    /// <summary>
    /// One line for "Every N bars" asking for parts shorter than "Shortest part": the shortest part then follows the
    /// bars per part, so the parts stay as long as asked. "" when there is nothing to say.
    /// </summary>
    public string ShortestPartNote =>
        Method == SplitMethod.EveryNBars && BarsPerPart >= 1 && BarsPerPart < MinimumBarsPerPart
            ? $"{ResultSentences.PartsShorterThanShortest(BarsPerPart, MinimumBarsPerPart)} For Every N bars the shortest part is lowered to {BarsPerPart}."
            : "";

    public bool HasShortestPartNote => ShortestPartNote.Length > 0;

    /// <summary>"Whole song" still takes out repeated bars while the Repeats page removes duplicates before or after splitting.</summary>
    public bool WholeSongLeavesOutRepeats =>
        IsWholeSong && DuplicateMode is DuplicateRemovalMode.InWholeSong or DuplicateRemovalMode.AfterSplitting or DuplicateRemovalMode.Both;

    [RelayCommand]
    private void KeepEveryBar() => DuplicateMode = DuplicateRemovalMode.Off;

    public bool CanUseByRepeats => SettingRules.AllowsByRepeats(WriteOutRepeats);

    /// <summary>"Whole song" does not cut and "Every N beats" makes parts as short as asked, so the part rules (shortest, longest, keep repeats whole, short last part) are not used.</summary>
    public bool PartRulesAreUsed => SettingRules.UsesPartRules(Method);

    /// <summary>"Equal parts" makes the number of parts asked for, so "Longest part" is not used either.</summary>
    public bool LongestPartIsUsed => SettingRules.UsesLongestPart(Method);

    private string methodSwitchNote = "";

    /// <summary>Says why the method changed by itself (ticking "Write out repeats" with "By repeats" chosen); "" when it did not.</summary>
    public string MethodSwitchNote => methodSwitchNote;

    public bool HasMethodSwitchNote => methodSwitchNote.Length > 0;

    public int BarsPerPart
    {
        get => settings.Split.BarsPerPart;
        set
        {
            if (SetProperty(settings.Split.BarsPerPart, value, settings.Split, (split, newValue) => split.BarsPerPart = newValue))
            {
                OnShortestPartNoteChanged();
            }
        }
    }

    public int BeatsPerPart
    {
        get => settings.Split.BeatsPerPart;
        set => SetProperty(settings.Split.BeatsPerPart, value, settings.Split, (split, newValue) => split.BeatsPerPart = newValue);
    }

    public bool UseSectionMarkers
    {
        get => settings.Split.UseSectionMarkers;
        set => SetProperty(settings.Split.UseSectionMarkers, value, settings.Split, (split, newValue) => split.UseSectionMarkers = newValue);
    }

    public bool FindSectionsFromMusic
    {
        get => settings.Split.FindSectionsFromMusic;
        set => SetProperty(settings.Split.FindSectionsFromMusic, value, settings.Split, (split, newValue) => split.FindSectionsFromMusic = newValue);
    }

    public int NumberOfParts
    {
        get => settings.Split.NumberOfParts;
        set => SetProperty(settings.Split.NumberOfParts, value, settings.Split, (split, newValue) => split.NumberOfParts = newValue);
    }

    public int EmptyBarsInRow
    {
        get => settings.Split.EmptyBarsInRow;
        set => SetProperty(settings.Split.EmptyBarsInRow, value, settings.Split, (split, newValue) => split.EmptyBarsInRow = newValue);
    }

    // ----- Split rules -----

    public int MinimumBarsPerPart
    {
        get => settings.Split.MinimumBarsPerPart;
        set
        {
            if (SetProperty(settings.Split.MinimumBarsPerPart, value, settings.Split, (split, newValue) => split.MinimumBarsPerPart = newValue))
            {
                OnShortestPartNoteChanged();
            }
        }
    }

    public int MaximumBarsPerPart
    {
        get => settings.Split.MaximumBarsPerPart;
        set => SetProperty(settings.Split.MaximumBarsPerPart, value, settings.Split, (split, newValue) => split.MaximumBarsPerPart = newValue);
    }

    public bool KeepRepeatBlocksWhole
    {
        get => settings.Split.KeepRepeatBlocksWhole;
        set => SetProperty(settings.Split.KeepRepeatBlocksWhole, value, settings.Split, (split, newValue) => split.KeepRepeatBlocksWhole = newValue);
    }

    public bool AllowShorterLastPart
    {
        get => settings.Split.AllowShorterLastPart;
        set => SetProperty(settings.Split.AllowShorterLastPart, value, settings.Split, (split, newValue) => split.AllowShorterLastPart = newValue);
    }

    public bool LeaveOutEmptyBars
    {
        get => settings.Split.LeaveOutEmptyBars;
        set => SetProperty(settings.Split.LeaveOutEmptyBars, value, settings.Split, (split, newValue) => split.LeaveOutEmptyBars = newValue);
    }

    public bool LeaveOutSilentParts
    {
        get => settings.Split.LeaveOutSilentParts;
        set => SetProperty(settings.Split.LeaveOutSilentParts, value, settings.Split, (split, newValue) => split.LeaveOutSilentParts = newValue);
    }

    public bool WriteOutRepeats
    {
        get => settings.Split.WriteOutRepeats;
        set
        {
            if (SetProperty(settings.Split.WriteOutRepeats, value, settings.Split, (split, newValue) => split.WriteOutRepeats = newValue))
            {
                OnPropertyChanged(nameof(CanUseByRepeats));
                OnPropertyChanged(nameof(UsesKeepRepeats));
                SwitchAwayFromByRepeats();
            }
        }
    }

    // ----- Track operations -----

    [RelayCommand]
    private void AddOperation()
    {
        // Starts with an empty Tracks box: the musician must choose tracks, so a new row can never remove everything by itself.
        Operations.Add(CreateRow(new TrackOperationSettings { Rule = "" }, isTouched: false));
    }

    [RelayCommand]
    private void RemoveOperation(TrackOperationViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        row.PropertyChanged -= OnOperationRowChanged;
        Operations.Remove(row);
    }

    private int IndexOfOperation(TrackOperationViewModel? row) => row is null ? -1 : Operations.IndexOf(row);

    private bool CanMoveOperationUp(TrackOperationViewModel? row) => OperationOrder.CanMoveUp(IndexOfOperation(row));

    private bool CanMoveOperationDown(TrackOperationViewModel? row) => OperationOrder.CanMoveDown(IndexOfOperation(row), Operations.Count);

    [RelayCommand(CanExecute = nameof(CanMoveOperationUp))]
    private void MoveOperationUp(TrackOperationViewModel? row)
    {
        int index = IndexOfOperation(row);
        if (!OperationOrder.CanMoveUp(index))
        {
            return;
        }

        Operations.Move(index, index - 1);
    }

    [RelayCommand(CanExecute = nameof(CanMoveOperationDown))]
    private void MoveOperationDown(TrackOperationViewModel? row)
    {
        int index = IndexOfOperation(row);
        if (!OperationOrder.CanMoveDown(index, Operations.Count))
        {
            return;
        }

        Operations.Move(index, index + 1);
    }

    private void LoadOperations()
    {
        // Copy first: clearing the rows below writes a new list back into the settings.
        List<TrackOperationSettings> models = [.. settings.Tracks.Operations];
        foreach (TrackOperationViewModel row in Operations)
        {
            row.PropertyChanged -= OnOperationRowChanged;
        }

        Operations.Clear();
        foreach (TrackOperationSettings model in models)
        {
            Operations.Add(CreateRow(model, isTouched: true));
        }
    }

    private TrackOperationViewModel CreateRow(TrackOperationSettings model, bool isTouched)
    {
        var row = new TrackOperationViewModel(model, isTouched);
        row.PropertyChanged += OnOperationRowChanged;
        return row;
    }

    private void OnOperationsChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        // Keep the settings list in the same order as the rows on screen.
        settings.Tracks.Operations = [.. Operations.Select(row => row.Model)];
        for (int index = 0; index < Operations.Count; index++)
        {
            Operations[index].Number = index + 1;
        }

        OnOperationListChanged();
        MoveOperationUpCommand.NotifyCanExecuteChanged();
        MoveOperationDownCommand.NotifyCanExecuteChanged();
    }

    private void OnOperationRowChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        // The error text and the row number are not settings; passing them on would check the settings again forever.
        if (eventArgs.PropertyName is nameof(TrackOperationViewModel.ErrorText) or nameof(TrackOperationViewModel.Number))
        {
            return;
        }

        OnOperationListChanged();
    }

    private void OnOperationListChanged()
    {
        OnPropertyChanged(nameof(Operations));
        OnPropertyChanged(nameof(ShowsWhen));
        OnPropertyChanged(nameof(ChangeOrderText));
    }

    // ----- Helpers -----

    /// <summary>"By repeats" cannot be used while repeats are written out: the method changes to "Every N bars" and says so, so a choice is always shown.</summary>
    private void SwitchAwayFromByRepeats()
    {
        if (CanUseByRepeats || Method != SplitMethod.ByRepeats)
        {
            methodSwitchNote = "";
            OnMethodSwitchNoteChanged();
            return;
        }

        Method = SplitMethod.EveryNBars;
        methodSwitchNote = "\"Between repeat signs\" cannot be used while \"Write out repeats\" is on, so \"Every N bars\" is chosen.";
        OnMethodSwitchNoteChanged();
    }

    private void OnMethodSwitchNoteChanged()
    {
        OnPropertyChanged(nameof(MethodSwitchNote));
        OnPropertyChanged(nameof(HasMethodSwitchNote));
    }

    private void OnShortestPartNoteChanged()
    {
        OnPropertyChanged(nameof(ShortestPartNote));
        OnPropertyChanged(nameof(HasShortestPartNote));
    }

    private void ChooseMethod(SplitMethod method, bool isChosen)
    {
        // A radio button reports "false" when another one is picked; only the picked one counts.
        if (isChosen)
        {
            Method = method;
        }
    }

    // File endings are matched without regard to letter case, like the scanner does (".GP" is ".gp").
    private bool HasFileType(string fileType) => settings.Input.FileTypes.Contains(fileType, StringComparer.OrdinalIgnoreCase);

    private void SetFileType(string fileType, bool include, [CallerMemberName] string? propertyName = null)
    {
        List<string> fileTypes = settings.Input.FileTypes;
        if (HasFileType(fileType) == include)
        {
            return;
        }

        if (include)
        {
            fileTypes.Add(fileType);
        }
        else
        {
            fileTypes.RemoveAll(existing => existing.Equals(fileType, StringComparison.OrdinalIgnoreCase));
        }

        OnPropertyChanged(propertyName);
        OnPropertyChanged(nameof(FileNameExample));
    }
}

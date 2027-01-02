using System.IO;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Pitch, practice speed and library settings, and the key choices for songs with an unclear key.</summary>
public sealed partial class SettingsViewModel
{
    // ----- Pitch -----

    public TransposeMode TransposeMode
    {
        get => settings.Pitch.Mode;
        set
        {
            if (SetProperty(settings.Pitch.Mode, value, settings.Pitch, (pitch, newValue) => pitch.Mode = newValue))
            {
                OnPropertyChanged(nameof(UsesSemitones));
                OnPropertyChanged(nameof(UsesTargetKey));
            }
        }
    }

    public bool UsesSemitones => TransposeMode == TransposeMode.BySemitones;
    public bool UsesTargetKey => TransposeMode == TransposeMode.ToKey;

    public int Semitones
    {
        get => settings.Pitch.Semitones;
        set => SetProperty(settings.Pitch.Semitones, value, settings.Pitch, (pitch, newValue) => pitch.Semitones = newValue);
    }

    public string TargetKey
    {
        get => settings.Pitch.TargetKey;
        set => SetProperty(settings.Pitch.TargetKey, value, settings.Pitch, (pitch, newValue) => pitch.TargetKey = newValue);
    }

    public TransposeDirection Direction
    {
        get => settings.Pitch.Direction;
        set => SetProperty(settings.Pitch.Direction, value, settings.Pitch, (pitch, newValue) => pitch.Direction = newValue);
    }

    public RetuneTarget Retune
    {
        get => settings.Pitch.Retune;
        set
        {
            if (SetProperty(settings.Pitch.Retune, value, settings.Pitch, (pitch, newValue) => pitch.Retune = newValue))
            {
                OnPropertyChanged(nameof(Retunes));
                OnPropertyChanged(nameof(UsesCustomTuning));
            }
        }
    }

    /// <summary>The track rule is used by every retune target except Same frets, which moves every tab track.</summary>
    public bool Retunes => Retune != RetuneTarget.Off && Retune != RetuneTarget.SameFrets;
    public bool UsesCustomTuning => Retune == RetuneTarget.Custom;

    public string CustomTuning
    {
        get => settings.Pitch.CustomTuning;
        set => SetProperty(settings.Pitch.CustomTuning, value, settings.Pitch, (pitch, newValue) => pitch.CustomTuning = newValue);
    }

    public string RetuneTracks
    {
        get => settings.Pitch.RetuneTracks;
        set => SetProperty(settings.Pitch.RetuneTracks, value, settings.Pitch, (pitch, newValue) => pitch.RetuneTracks = newValue);
    }

    // ----- Practice speeds -----

    public string PracticeSpeeds
    {
        get => settings.Practice.Speeds;
        set
        {
            if (SetProperty(settings.Practice.Speeds, value, settings.Practice, (practice, newValue) => practice.Speeds = newValue))
            {
                OnPropertyChanged(nameof(UsesSpeedUp));
            }
        }
    }

    /// <summary>The speed-up file plays a part at each speed, so the row needs at least two speeds.</summary>
    public bool UsesSpeedUp => GuitarProWizard.Core.Settings.PracticeSpeeds.HasSeveral(PracticeSpeeds);

    public bool SpeedUpFile
    {
        get => settings.Practice.SpeedUpFile;
        set => SetProperty(settings.Practice.SpeedUpFile, value, settings.Practice, (practice, newValue) => practice.SpeedUpFile = newValue);
    }

    // ----- Library -----

    public CopyMode ExactCopies
    {
        get => settings.Library.ExactCopies;
        set => SetProperty(settings.Library.ExactCopies, value, settings.Library, (library, newValue) => library.ExactCopies = newValue);
    }

    public bool SkipSameMusic
    {
        get => settings.Library.SkipSameMusic;
        set => SetProperty(settings.Library.SkipSameMusic, value, settings.Library, (library, newValue) => library.SkipSameMusic = newValue);
    }

    public bool WriteCatalog
    {
        get => settings.Library.WriteCatalog;
        set => SetProperty(settings.Library.WriteCatalog, value, settings.Library, (library, newValue) => library.WriteCatalog = newValue);
    }

    /// <summary>What the "Write catalogue" switch shows: on and greyed while Save as is Catalogue only, else the saved choice.</summary>
    public bool WritesCatalog
    {
        get => HasFullVersionSettings && SettingRules.WantsCatalog(WriteCatalog, Format);
        set => WriteCatalog = value;
    }

    public bool CanChooseCatalogue => HasFullVersionSettings && WritesSongFiles;

    public string FilterTunings
    {
        get => settings.Library.Tunings;
        set => SetProperty(settings.Library.Tunings, value, settings.Library, (library, newValue) => library.Tunings = newValue);
    }

    public string FilterKeys
    {
        get => settings.Library.Keys;
        set => SetProperty(settings.Library.Keys, value, settings.Library, (library, newValue) => library.Keys = newValue);
    }

    public int MinimumTempo
    {
        get => settings.Library.MinimumTempo;
        set => SetProperty(settings.Library.MinimumTempo, value, settings.Library, (library, newValue) => library.MinimumTempo = newValue);
    }

    public int MaximumTempo
    {
        get => settings.Library.MaximumTempo;
        set => SetProperty(settings.Library.MaximumTempo, value, settings.Library, (library, newValue) => library.MaximumTempo = newValue);
    }

    public int MinimumLevel
    {
        get => settings.Library.MinimumLevel;
        set => SetProperty(settings.Library.MinimumLevel, value, settings.Library, (library, newValue) => library.MinimumLevel = newValue);
    }

    public int MaximumLevel
    {
        get => settings.Library.MaximumLevel;
        set => SetProperty(settings.Library.MaximumLevel, value, settings.Library, (library, newValue) => library.MaximumLevel = newValue);
    }

    // ----- Keys picked for songs with an unclear key -----

    /// <summary>
    /// Remembers the key picked for one song (path inside the input folder) together with the version of the song file
    /// it was picked for, so the pick is forgotten when the file changes; "" removes the choice.
    /// </summary>
    public void SetKeyChoice(string file, string key)
    {
        var choices = settings.Input.KeyChoices;
        choices.RemoveAll(choice => choice.File.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (key.Length > 0)
        {
            string stamp = KeyChoice.StampOf(Path.Combine(FolderPaths.Clean(settings.Input.InputFolder), file));
            if (stamp.Length == 0)
            {
                // The song file cannot be read, so there is no version to tie the choice to: it is not saved.
                OnPropertyChanged(nameof(KeyChoices));
                return;
            }

            choices.Add(new KeyChoice { File = file, Key = key, Stamp = stamp });
        }

        OnPropertyChanged(nameof(KeyChoices));
    }

    public IReadOnlyList<KeyChoice> KeyChoices => settings.Input.KeyChoices;
}

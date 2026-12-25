using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Audio;

/// <summary>What the Audio area shows: the add-on is not installed (screen 07), it is damaged (the same screen with its sentence), or it is ready (the stage list).</summary>
public enum AudioScreen
{
    AddonMissing,
    AddonProblem,
    Stages,
}

/// <summary>One stage of the list: its name and the grey line under it. ToString is the name (a screen reader reads it).</summary>
public sealed record AudioStage(string Name, string Hint)
{
    public override string ToString() => Name;
}

/// <summary>
/// Decides which screen the Audio area shows and holds its fixed texts. "Check again" looks for the add-on once more
/// (no restart). The window only shows what this class says.
/// </summary>
public sealed class AudioAddonScreen
{
    public const string MissingTitle = "Audio input needs the free Audio Add-on";
    public const string ProblemTitle = "The Audio Add-on cannot be used";
    /// <summary>The size of the add-on's zip, rounded to 5 MB: the one place for it. release/make-addon.ps1 reads it and stops when the real zip rounds to another size; a test checks the store texts.</summary>
    public const string AddonSizeText = "about 15 MB";
    public const string MissingText = "A separate download of " + AddonSizeText + " from the ScoreShaper page on itch.io, free for the full version and the Demo. Unzip it into the ScoreShaper folder, then press Check again.";
    public const string DownloadButton = "Open the download page";
    public const string CheckAgainButton = "Check again";
    public const string WindowsWarning = "Windows may say it protected your PC the first time. Click More info, then Run anyway.";
    public const string Privacy = "Works offline and sends nothing anywhere. Full band recordings are not supported yet.";
    /// <summary>The one About line that names the add-on's models (AU-0083): honest credit, no window of its own. Their licences are in the add-on's THIRD-PARTY-NOTICES.txt.</summary>
    public const string About = "About: the add-on finds notes with Basic Pitch (Spotify) and beats with beat_this (CPJKU).";
    public const string AreaTitle = "Audio";

    /// <summary>The four stages of bringing in a sound file, in order, each with its grey line.</summary>
    public static IReadOnlyList<AudioStage> Stages { get; } =
    [
        new("Sound file", "WAV, MP3, FLAC or M4A"),
        new("What is in it", "One instrument, chords or drums"),
        new("Find the notes", "About 30 seconds a minute"),
        new("Check the notes", "In the Editor"),
    ];

    public static IReadOnlyList<string> StageNames { get; } = Stages.Select(stage => stage.Name).ToList();

    /// <summary>The add-on is on the same itch.io page as the app (channel windows-audio-addon), so the page has no address of its own.</summary>
    public static string DownloadUrl => ProductInfo.StoreLink;

    private readonly Func<WizardSettings, AddonLookup> find;
    private readonly Func<WizardSettings> currentSettings;
    private readonly Action saveSettings;

    /// <param name="find">Looks for the add-on (AddonLocator.Find).</param>
    /// <param name="currentSettings">The settings that hold CheckedAddonVersion.</param>
    /// <param name="saveSettings">Saves the settings after a check stored a new add-on version.</param>
    public AudioAddonScreen(Func<WizardSettings, AddonLookup> find, Func<WizardSettings> currentSettings, Action saveSettings)
    {
        this.find = find;
        this.currentSettings = currentSettings;
        this.saveSettings = saveSettings;
    }

    /// <summary>False until the first <see cref="Check"/>.</summary>
    public bool HasChecked { get; private set; }

    public AudioScreen Screen { get; private set; } = AudioScreen.AddonMissing;

    /// <summary>The sentence on screen 07 when the add-on is damaged; "" otherwise.</summary>
    public string ProblemText { get; private set; } = "";

    /// <summary>The heading of screen 07: the first-install title, or the problem title when the add-on is damaged, too old or too new.</summary>
    public string Title => Screen == AudioScreen.AddonProblem ? ProblemTitle : MissingTitle;

    /// <summary>The first-install text ("Unzip it...") is shown only while the add-on is missing, not when its sentence explains a problem.</summary>
    public bool ShowMissingText => Screen != AudioScreen.AddonProblem;

    /// <summary>The loaded add-on when the screen is Stages.</summary>
    public IAudioAddon? Addon { get; private set; }

    /// <summary>Looks for the add-on once, the first time the area is shown.</summary>
    public void CheckOnce()
    {
        if (!HasChecked)
        {
            Check();
        }
    }

    /// <summary>
    /// A job found the add-on unusable (a file blocked by Windows, a missing runtime): the screen is the problem screen with the job's sentence,
    /// until Check again looks at the add-on once more. Any other sentence is not an add-on problem and changes nothing; returns whether it was one.
    /// </summary>
    public bool ShowJobProblem(string sentence)
    {
        if (!AudioFailures.IsAddonProblem(sentence))
        {
            return false;
        }

        Screen = AudioScreen.AddonProblem;
        ProblemText = sentence;
        return true;
    }

    /// <summary>Looks for the add-on and sets the screen. Files that passed once are only looked for, not read.</summary>
    public void Check() => Look(readsEveryFile: false);

    /// <summary>Check again: looks for the add-on once more and reads every file against the list, whatever passed before.</summary>
    public void CheckAllAgain() => Look(readsEveryFile: true);

    /// <summary>Settings are saved when the look changed what they remember of the last full check.</summary>
    private void Look(bool readsEveryFile)
    {
        WizardSettings settings = currentSettings();
        string versionBefore = settings.CheckedAddonVersion;
        if (readsEveryFile)
        {
            settings.CheckedAddonVersion = "";
        }

        AddonLookup lookup = find(settings);

        HasChecked = true;
        Addon = lookup.Addon;
        ProblemText = lookup.State == AddonState.Problem ? lookup.Message : "";
        Screen = lookup.State switch
        {
            AddonState.Ready => AudioScreen.Stages,
            AddonState.Problem => AudioScreen.AddonProblem,
            _ => AudioScreen.AddonMissing,
        };

        if (settings.CheckedAddonVersion != versionBefore)
        {
            saveSettings();
        }
    }
}

using System.IO;
using GuitarProWizard.Core.Settings;
using MeltySynth;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Loads the sampled sound when it is first needed (the first Play, or the first key on a MIDI keyboard) on a pool thread, so the window never waits for the
/// bank, and keeps it for the next plays. When the bank or the speakers cannot be used, Windows' sound stays in use and a plain sentence says so once.
/// </summary>
internal sealed class SampledSound(SwitchedOutput output) : IDisposable
{
    public const string LoadingSentence = "Loading sounds…";

    public const string BuiltInMissingSentence = "ScoreShaper's own sound bank is missing, so Windows' sound plays. Put the Sounds folder back next to ScoreShaper.exe, or install ScoreShaper again.";

    public const string ChosenUnreadableSentence = "The sound bank you chose could not be read, so Windows' sound plays. Choose another bank in Settings, Sound.";

    public const string SpeakersSentence = "ScoreShaper's sound could not reach your speakers, so Windows' sound plays.";

    /// <summary>The bank that comes with the app: next to the program, in the Sounds folder (not inside the program, so it takes no memory until used).</summary>
    public static readonly string BuiltInBankPath = Path.Combine(AppContext.BaseDirectory, "Sounds", "GeneralUser-GS.sf2");

    private readonly object gate = new();
    private SampledOutput? sampled;
    private string? loadedKey;
    private string? failedKey;
    private Task? loading;

    /// <summary>Raised on any thread with a sentence for the person ("Loading sounds…", or why Windows' sound plays); "" when the loading note is done.</summary>
    public event Action<string>? Notice;

    /// <summary>How long the sampled sound takes to reach the speakers while it is in use, else 0 (Windows' sound has no delay of its own to add).</summary>
    public double DelayMilliseconds
    {
        get
        {
            lock (gate)
            {
                return output.IsSampled && sampled is not null ? sampled.DelayMilliseconds : 0;
            }
        }
    }

    /// <summary>
    /// Makes the output ready for <paramref name="choice"/>. Null when it is ready now (Windows' sound, the loaded sampled sound, or Windows' sound after a
    /// failure that was said already); else the running load, which never fails: when it is done the output is the sampled sound or Windows'.
    /// </summary>
    public Task? Prepare(SoundSettings choice)
    {
        string key = choice.BankPath;
        lock (gate)
        {
            if (choice.Engine == SoundEngine.Windows)
            {
                UseWindows();
                failedKey = null;
                return null;
            }

            if (sampled is not null && loadedKey == key)
            {
                output.UseSampled(sampled.Synth);
                return null;
            }

            if (loading is not null)
            {
                return loading;
            }

            if (failedKey == key)
            {
                return null;
            }

            Notice?.Invoke(LoadingSentence);
            loading = Task.Run(() => Load(key));
            return loading;
        }
    }

    /// <summary>The person chose Windows' sound: it is used at once and the sampled sound's memory is given back.</summary>
    public void UseWindows()
    {
        lock (gate)
        {
            output.UseWindows();
            DisposeSampled();
        }
    }

    public void Dispose() => UseWindows();

    private void Load(string key)
    {
        string path = key.Length == 0 ? BuiltInBankPath : key;
        SampledOutput? opened = null;
        string sentence = key.Length == 0 ? BuiltInMissingSentence : ChosenUnreadableSentence;
        if (SoundBankFile.Problem(path).Length == 0 && TryLoadBank(path) is { } bank)
        {
            sentence = SpeakersSentence;
            opened = TryOpen(bank);
        }

        lock (gate)
        {
            loading = null;
            if (opened is null)
            {
                failedKey = key;
            }
            else
            {
                SampledOutput? replaced = sampled;
                sampled = opened;
                loadedKey = key;
                failedKey = null;
                opened.Failed += OnFailed;
                output.UseSampled(opened.Synth);
                replaced?.Dispose();
            }
        }

        // The sentence replaces "Loading sounds…"; an empty one takes that note away.
        Notice?.Invoke(opened is null ? sentence : "");
    }

    private static SoundFont? TryLoadBank(string path)
    {
        try
        {
            return SampledSynth.LoadBank(path);
        }
        catch (Exception)
        {
            // The loader throws a different exception for each kind of damage; all mean "this bank cannot be used".
            return null;
        }
    }

    private static SampledOutput? TryOpen(SoundFont bank)
    {
        try
        {
            return SampledOutput.Open(bank);
        }
        catch (Exception)
        {
            // WASAPI reports a missing or busy device in several ways (COM errors, invalid operations); all mean "no sound from the speakers".
            return null;
        }
    }

    /// <summary>The speakers' stream ended by an error while the sampled sound was in use: Windows' sound takes over.</summary>
    private void OnFailed(SampledOutput failed)
    {
        lock (gate)
        {
            if (!ReferenceEquals(sampled, failed))
            {
                return;
            }

            failedKey = loadedKey;
            output.UseWindows();
            DisposeSampled();
        }

        Notice?.Invoke(SpeakersSentence);
    }

    private void DisposeSampled()
    {
        sampled?.Dispose();
        sampled = null;
        loadedKey = null;
    }
}

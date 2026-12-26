using System.IO;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using MeltySynth;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Loads the sampled sound when it is first needed (the first Play, or the first key on a MIDI keyboard) on a pool thread, so the window never waits for the
/// bank, and keeps it for the next plays. When the bank or the speakers cannot be used, Windows' sound stays in use and a plain sentence says so once.
/// </summary>
internal sealed class SampledSound : IDisposable
{
    public const string LoadingSentence = "Loading sounds…";

    public const string BuiltInMissingSentence = "ScoreShaper's own sound bank is missing, so Windows' sound plays. Put the Sounds folder back next to ScoreShaper.exe, or unzip ScoreShaper again (right-click the zip, Extract All).";

    /// <summary>The bank that comes with the app: next to the program, in the Sounds folder (not inside the program, so it takes no memory until used).</summary>
    public static readonly string BuiltInBankPath = Path.Combine(AppContext.BaseDirectory, "Sounds", "GeneralUser-GS.sf2");

    private readonly object gate = new();
    private readonly SwitchedOutput output;
    private readonly BankLoads loads;
    private SampledOutput? sampled;
    private string? loadedKey;
    private readonly SampledSoundFailures failures = new();

    public SampledSound(SwitchedOutput output)
    {
        this.output = output;
        loads = new BankLoads(gate, Open, sentence => Notice?.Invoke(sentence), LoadingSentence);
    }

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

    /// <summary>True while the sampled sound's stream is stopped for lack of anything to play.</summary>
    public bool IsAsleep
    {
        get
        {
            lock (gate)
            {
                return sampled?.IsAsleep == true;
            }
        }
    }

    /// <summary>
    /// Makes the output ready for <paramref name="choice"/>. Null when it is ready now (Windows' sound, the loaded sampled sound, or Windows' sound after a
    /// failure that was said already); else the running load, which never fails: when it is done the output is the sampled sound or Windows'.
    /// </summary>
    public Task? Prepare(SoundSettings choice, SoundAsker asker)
    {
        string key = choice.BankPath;
        lock (gate)
        {
            if (choice.Engine == SoundEngine.Windows)
            {
                UseWindows();
                return null;
            }

            loads.Want(key);

            // Other speakers were chosen in Windows: the output is opened again, between two plays or after a pause, so nothing is cut off.
            if (sampled is not null && (asker == SoundAsker.Play || sampled.IsAsleep) && !SoundDevice.IsPlaying && SampledSoundFailures.IsOtherDevice(sampled.DeviceId, SampledOutput.DefaultDeviceId()))
            {
                output.UseWindows();
                DisposeSampled();
            }

            if (sampled is not null && loadedKey == key)
            {
                output.UseSampled(sampled.Synth);
                return null;
            }

            // A load that runs goes on to this bank when it is done; with none running, failed speakers may not be tried again.
            if (!loads.IsLoading && !failures.MayLoad(key, asker))
            {
                return null;
            }

            return loads.Load(key);
        }
    }

    /// <summary>The choice in Settings changed: a load that runs for another choice is not put in use.</summary>
    public void Want(SoundSettings choice) => loads.Want(choice.Engine == SoundEngine.Windows ? null : choice.BankPath);

    /// <summary>The person chose Windows' sound: it is used at once and the sampled sound's memory is given back.</summary>
    public void UseWindows()
    {
        lock (gate)
        {
            loads.Want(null);
            output.UseWindows();
            DisposeSampled();
            failures.Clear();
        }
    }

    public void Dispose() => UseWindows();

    // The slow part, on a pool thread; what it gives back is used only when this bank is still wanted.
    private OpenedBank Open(string key)
    {
        string path = key.Length == 0 ? BuiltInBankPath : key;
        SampledOutput? opened = null;
        string sentence = key.Length == 0 ? BuiltInMissingSentence : SampledSynth.ChosenUnreadableSentence;
        bool isBankRead = false;
        if (SoundBankFile.Problem(path).Length == 0 && TryLoadBank(path) is { } bank)
        {
            isBankRead = true;
            sentence = SampledSynth.SpeakersSentence;
            opened = TryOpen(bank);
        }

        return new OpenedBank(() => PutInUse(key, opened, isBankRead, sentence), () => opened?.Dispose());
    }

    // Returns the sentence that replaces "Loading sounds…"; an empty one takes that note away.
    private string PutInUse(string key, SampledOutput? opened, bool isBankRead, string problem)
    {
        if (opened is null)
        {
            if (isBankRead)
            {
                failures.SpeakersFailed(key);
            }
            else
            {
                failures.BankUnreadable(key);
            }

            return problem;
        }

        SampledOutput? replaced = sampled;
        sampled = opened;
        loadedKey = key;
        failures.Clear();
        opened.Failed += OnFailed;
        output.UseSampled(opened.Synth);
        replaced?.Dispose();
        return "";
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
    private void OnFailed(SampledOutput failed, Exception error)
    {
        bool usesChosenBank;
        lock (gate)
        {
            if (!ReferenceEquals(sampled, failed))
            {
                return;
            }

            // An empty key is the bank that comes with the app.
            usesChosenBank = loadedKey?.Length > 0;
            failures.SpeakersFailed(loadedKey!);
            output.UseWindows();
            DisposeSampled();
        }

        Notice?.Invoke(SampledSynth.StreamFailureSentence(error, usesChosenBank));
    }

    private void DisposeSampled()
    {
        sampled?.Dispose();
        sampled = null;
        loadedKey = null;
    }
}

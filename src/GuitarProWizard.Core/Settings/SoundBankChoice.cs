using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Choosing the sound bank on the Sound page. A bank is checked before it is taken, which needs seconds for a big file; a choice made meanwhile is the
/// newer one, so the checked bank is then left.
/// </summary>
/// <param name="settingsOf">The sound settings in use; asked anew each time, because a reset puts other settings in their place.</param>
/// <param name="problemOf">Checks a bank file: "" when it can be used, else the sentence that says why not.</param>
public sealed class SoundBankChoice(Func<SoundSettings> settingsOf, Action saveSettings, Func<string, Task<string>> problemOf)
{
    private const string BuiltInName = "ScoreShaper's own sound bank";

    private readonly LatestOpen choices = new();

    /// <summary>Checks the bank and takes it. Returns the sentence for the page; null when another choice was made during the check.</summary>
    public async Task<string?> Choose(string path)
    {
        int ticket = choices.Begin();
        string problem = await problemOf(path);
        if (!choices.IsLatest(ticket))
        {
            return null;
        }

        return problem.Length > 0 ? problem : Take(path, Path.GetFileName(path));
    }

    /// <summary>Takes the bank that comes with the app, also when another one is still being checked. Returns the sentence for the page.</summary>
    public string UseBuiltIn()
    {
        DropCheck();
        return Take("", BuiltInName);
    }

    /// <summary>The bank that is being checked is no longer wanted (the settings were reset).</summary>
    public void DropCheck() => choices.DropAll();

    private string Take(string path, string name)
    {
        settingsOf().BankPath = path;
        saveSettings();
        return SoundBankFile.ChosenSentence(name, settingsOf().Engine);
    }
}

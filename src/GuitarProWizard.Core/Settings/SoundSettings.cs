namespace GuitarProWizard.Core.Settings;

/// <summary>Windows is the built-in Windows MIDI sound (simple); ScoreShaper is the app's own sampled sound (fuller).</summary>
public enum SoundEngine { Windows, ScoreShaper }

/// <summary>
/// Which sound plays (page Sound of All settings). It belongs to the person, not to a preset, so choosing a preset keeps it. Settings files saved
/// before this page existed have no such section and load the defaults: ScoreShaper's sound with the built-in bank.
/// </summary>
public sealed class SoundSettings
{
    /// <summary>The sound that plays when the app can use it; if the bank cannot be loaded, Windows' sound plays instead and a sentence says so.</summary>
    public SoundEngine Engine { get; set; } = SoundEngine.ScoreShaper;

    /// <summary>The sound bank file (SF2) the person chose; "" means the bank that comes with the app.</summary>
    public string BankPath { get; set; } = "";

    /// <summary>True when the bank that comes with the app is the one in use.</summary>
    public bool UsesBuiltInBank => BankPath.Length == 0;
}

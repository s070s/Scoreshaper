namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The settings that only the full version has: the catalogue and each riff once in all songs. The Demo opens them in a settings file and runs as if
/// they were off; the saved values stay, so the full version finds them again. What cannot run without them is refused.
/// </summary>
public static class DemoFeatures
{
    /// <summary>The mark of a preset in the list of the Demo.</summary>
    public const string PresetMark = "Full version";

    /// <summary>What these settings ask for and the Demo does not have; null when it can do all of it. Every preset writes a catalogue beside its files: that alone is no reason.</summary>
    public static FullVersionFeature? NeededBy(WizardSettings settings)
    {
        if (settings.Output.Format == OutputFormat.CatalogOnly)
        {
            return FullVersionFeature.Catalogue;
        }

        return settings.Duplicates.AcrossSongs ? FullVersionFeature.RiffLibrary : null;
    }

    /// <summary>The same for a ready preset; null for every other name.</summary>
    public static FullVersionFeature? NeededByPreset(string presetName) =>
        BuiltInPresets.Exists(presetName) ? NeededBy(BuiltInPresets.Create(presetName)) : null;

    /// <summary>Why the Demo does not run these settings; "" when it does. Own settings with each riff once in all songs run without it.</summary>
    public static string RunProblem(WizardSettings settings)
    {
        FullVersionFeature? feature = settings.Output.Format == OutputFormat.CatalogOnly ? FullVersionFeature.Catalogue : NeededByPreset(settings.PresetName);
        return feature is { } needed ? DemoLimits.FeatureSentence(needed) : "";
    }

    /// <summary>The settings as this edition uses them: in the Demo a copy with the catalogue and the riff library off.</summary>
    public static WizardSettings AsUsed(WizardSettings settings, bool? isDemo = null)
    {
        if (!(isDemo ?? ProductInfo.IsDemo))
        {
            return settings;
        }

        WizardSettings used = settings.Clone();
        used.Library.WriteCatalog = false;
        used.Duplicates.AcrossSongs = false;
        return used;
    }
}

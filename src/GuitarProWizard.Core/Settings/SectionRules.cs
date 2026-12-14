namespace GuitarProWizard.Core.Settings;

/// <summary>Which split methods read the two section settings (Use section markers, Detect sections), so the window greys them only where they do nothing.</summary>
public static class SectionRules
{
    /// <summary>
    /// Every method that cuts a song into parts names them from the sections and cuts at section starts first; Whole song and
    /// Every N beats name nothing.
    /// </summary>
    public static bool MethodUsesSections(SplitMethod method) => method is not (SplitMethod.WholeSong or SplitMethod.EveryNBeats);
}

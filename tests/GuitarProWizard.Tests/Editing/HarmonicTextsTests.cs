using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A harmonic keeps the pitch only where another fret rings it, so no text may promise it always.</summary>
public sealed class HarmonicTextsTests
{
    private static readonly string[] OldPromises = ["keeping their pitch", "keeping the pitch", "the note keeps its pitch."];

    [Fact]
    public void TheHarmonicTools_DoNotPromiseToKeepThePitch()
    {
        EditorAction[] actions = [EditorAction.NaturalHarmonic, EditorAction.OtherHarmonics, EditorAction.Harmonic];
        var texts = EditorKeys.Defaults.Where(row => actions.Contains(row.Action)).Select(row => row.Words)
            .Concat(HarmonicTool.Fields.Select(field => field.Explanation ?? ""))
            .ToList();

        Assert.All(OldPromises, promise => Assert.DoesNotContain(texts, text => text.Contains(promise, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void TheGuide_SaysWhenTheNoteSoundsHigher_AndHowToTakeAHarmonicOff()
    {
        string guide = File.ReadAllText(RepositoryFile.Path("docs", "manual", "guide.md")).ReplaceLineEndings(" ");

        Assert.Contains("Otherwise the harmonic is set on the fret where the note is", guide);
        Assert.Contains("To take a harmonic off", guide);
    }
}

using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Two sample tools in two groups, for the tests of the registration (the real registry holds the real tools). They borrow the actions of
/// Rest and Dot because no tool has an action of its own yet; they are only ever in a registry made for one test.
/// </summary>
public static class ToolTestSamples
{
    public static readonly EditorTool Insert = new("sample-insert", "Insert bar", "Bars",
        EditorTools.Key(EditorAction.Rest, "F5", false, false, "Insert bars before the first bar"),
        (screen, values) => screen.Apply(new InsertBarsCommand(0, values.Int("count"))))
    {
        Fields = [ToolField.Number("count", "Bars", 1, 1, 4)],
    };

    public static readonly EditorTool Mark = new("sample-mark", "Mark", "Marks",
        EditorTools.Key(EditorAction.Dot, "F6", false, false, "Mark the song"),
        (screen, _) => EditResult.Done([]))
    {
        Needs = ToolNeeds.Song,
    };

    public static ToolRegistry Registry() => new ToolRegistry().Register(Insert).Register(Mark);
}

using System.Xml.Linq;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A button of the piano roll that the Tab key skips has a menu line or a key, so nobody needs the mouse for it (SS-QB-C14-C06, SS-QB6-C13-C02).</summary>
public class RollButtonCommandTests
{
    private static readonly EditorMenuState OpenSong = new(true, true, true, true, true, true, true, true, true);

    // The one-click tools of the side bar are lines of Tools; the eye and the name of a track are in the track strip, which the keyboard reaches.
    private static readonly string[] LeftOut = ["RunSideButtonCommand", "IsShown", "ActivateTrackCommand"];

    private static readonly Dictionary<string, EditorAction> Keys = new()
    {
        ["IsPencilTool"] = EditorAction.RollPencil,
        ["IsSelectTool"] = EditorAction.RollSelect,
        ["IsEraseTool"] = EditorAction.RollErase,
        ["IsPointTool"] = EditorAction.RollPoint,
        ["IsStampTool"] = EditorAction.RollStamp,
        ["IsCutTool"] = EditorAction.RollCut,
        ["IsBrushTool"] = EditorAction.RollBrush,
    };

    private static readonly Dictionary<string, string> Lines = new()
    {
        ["SnapsToGrid"] = EditorMenuBar.SnapToGridLine,
        ["IsScaleLocked"] = EditorMenuBar.ScaleLockLine,
        ["IsKeyListOpen"] = "Likeliest keys",
        ["ShowsDegrees"] = "Scale degrees",
        ["IsFolded"] = "Fold to scale",
        ["IsOutOfScaleListOpen"] = "Off scale notes",
        ["IsLaneShown"] = "Velocity lane",
        ["ChangeTempoCommand"] = "Tempo",
        ["TapTheTempoCommand"] = "Tap tempo",
        ["ToggleRecordingCommand"] = EditorMenuBar.RecordLine,
        ["IsStampPreviewOn"] = "Stamp chord preview",
    };

    [Fact]
    public void EveryButtonTheTabKeySkips_HasACommand()
    {
        var buttons = XDocument.Parse(AppSource.File("PianoRollView.xaml")).Descendants()
            .Where(element => element.Name.LocalName is "Button" or "ToggleButton" && (string?)element.Attribute("Focusable") == "False").ToList();

        Assert.True(buttons.Count > 15);
        foreach (string binding in buttons.Select(button => (string?)button.Attribute("IsChecked") ?? (string?)button.Attribute("Command") ?? ""))
        {
            string name = binding.Replace("{Binding ", "").Replace("DataContext.", "").Split(',', '}')[0];
            if (LeftOut.Contains(name))
            {
                continue;
            }

            if (Keys.TryGetValue(name, out var action))
            {
                Assert.Contains(EditorKeys.All, row => row.Action == action);
                continue;
            }

            Assert.True(Lines.TryGetValue(name, out string? label), $"The button {binding} has no command.");
            Assert.Contains(ToolSearch.FindItems(EditorTools.Registry, label, OpenSong, []), found => found.Label.TrimEnd('…') == label);
        }
    }

    [Fact]
    public void ScaleLockAndDegrees_NeedAScale_AndSayWhy()
    {
        var line = ToolSearch.FindItems(EditorTools.Registry, "Scale lock", OpenSong, [])[0];

        Assert.False(line.IsEnabled);
        Assert.Equal("Choose a scale in the piano roll first.", line.OffReason);
        Assert.True(EditorMenuBar.IsEnabled(line.Line, OpenSong with { HasRollScale = true }));
        Assert.Equal(EditorMenuBar.NotOnDrumTrackReason, EditorMenuBar.OffReason(line.Line, OpenSong with { IsDrumTrack = true }));
    }

    [Fact]
    public void TheMenuOfAnEmptyPlace_HasBothSwitchesWithTheirTicks()
    {
        string menu = AppSource.Method(AppSource.File("ViewModels/PianoRollViewModel.Mouse.cs"), "private void ShowEmptyMenu(");

        Assert.Contains("EditorMenuBar.SnapToGridLine, IsChecked: SnapsToGrid", menu);
        Assert.Contains("EditorMenuBar.ScaleLockLine, IsChecked: IsScaleLocked", menu);
        Assert.Contains("IsEnabled: CanLockScale", menu);
    }

    [Fact]
    public void TheLinesOfTheViewMenu_ShowAndSwitchTheRollsOwnSettings()
    {
        string actions = AppSource.File("ViewModels/EditorViewModel.Actions.cs");
        foreach (string property in new[] { "SnapsToGrid", "IsScaleLocked", "ShowsDegrees", "IsStampPreviewOn" })
        {
            Assert.Contains($"=> PianoRoll.{property},", actions);
            Assert.Contains($"PianoRoll.{property} = !PianoRoll.{property};", actions);
        }
    }
}

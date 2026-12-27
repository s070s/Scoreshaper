using System.Windows.Controls;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>The tick boxes of the Print and the Export window: All tracks, then the song's parts; each box's Tag is its part (null is All tracks).</summary>
internal static class PartBoxes
{
    public static void Fill(Panel list, Score score, PartTicks ticks)
    {
        var allTracks = Box(SongParts.AllTracksName, null, ticks);
        allTracks.ToolTip = PartTicks.AllTracksHint;
        list.Children.Add(allTracks);
        foreach (var part in SongParts.Of(score))
        {
            var box = Box(part.Name, part, ticks);
            list.Children.Add(box);
            // The first part ticked may take the tick of All tracks away.
            box.Checked += (sender, eventArgs) => allTracks.IsChecked = ticks.IsTicked(SongParts.AllTracksName);
        }
    }

    private static CheckBox Box(string name, SongPart? part, PartTicks ticks)
    {
        var box = new CheckBox { Content = NameText.Of(name), Tag = part, IsChecked = ticks.IsTicked(name) };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.Checked += (sender, eventArgs) => ticks.Set(name, true);
        box.Unchecked += (sender, eventArgs) => ticks.Set(name, false);
        return box;
    }
}

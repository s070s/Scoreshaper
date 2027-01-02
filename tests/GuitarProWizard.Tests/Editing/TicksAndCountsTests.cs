using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Ticks a screen reader can read, small window repairs pinned in the App's sources, and counts of one in the Editor's tools.</summary>
[Collection(AlphaTabCollection.Name)]
public class TicksAndCountsTests
{
    [Theory]
    [InlineData(1, "1 song")]
    [InlineData(999, "999 songs")]
    [InlineData(1162, "1,162 songs")]
    public void ACountAboveAThousand_HasAComma(int count, string expected) => Assert.Equal(expected, Counts.Of(count, "song"));

    [Fact]
    public void OnlyALineThatCanBeOnOrOff_SaysSo()
    {
        Assert.True(MenuTicks.IsOnOff(MenuSetting.Metronome));
        Assert.True(MenuTicks.IsOnOff(MenuSetting.Fretboard));
        Assert.False(MenuTicks.IsOnOff(MenuSetting.None));
        Assert.False(MenuTicks.IsOnOff(MenuSetting.AudioExport));
        Assert.False(MenuTicks.IsOnOff(MenuSetting.PartChoice));
        Assert.Equal("On", MenuTicks.StatusOf(true));
        Assert.Equal("Off", MenuTicks.StatusOf(false));
    }

    [Theory]
    [InlineData("EditorView.xaml.cs", "ShowOnOff(line, model.IsLineOn(item));")]
    [InlineData("EditorView.xaml.cs", "ShowOnOff(line, model.IsActiveVoice(item.Voice));")]
    [InlineData("EditorView.xaml.cs", "ShowOnOff(line, choices[index].IsCurrent);")]
    [InlineData("EditorView.xaml.cs", "ShowOnOff(line, isShown);")]
    [InlineData("EditorView.xaml.cs", "eventArgs.PropertyName == nameof(EditorViewModel.Overview) && Model is { Overview: not null } model")]
    [InlineData("EditorView.xaml", "TextTrimming=\"CharacterEllipsis\" ToolTip=\"{Binding SongTitle}\"")]
    [InlineData("EditorOverview.cs", "drawingContext.PushOpacity(ownColour is null ? FilledCellOpacity : 1);")]
    [InlineData("PianoRollView.xaml.cs", "SetItemStatus(item, MenuTicks.StatusOf(isOn));")]
    [InlineData("PianoRollView.xaml", "IsChecked=\"{Binding IsShown, Mode=OneWay}\" Checked=\"OnTrackEyeToggled\" Unchecked=\"OnTrackEyeToggled\"")]
    [InlineData("ToolDialog.Pairs.cs", "Ticks.WhenTicked(row.Box, OnChanged);")]
    [InlineData("ToolDialog.Slots.cs", "buttons.ForEach(button => Ticks.WhenTicked(button, OnChanged));")]
    [InlineData("AddTrackWindow.xaml", "<EventSetter Event=\"PreviewKeyDown\" Handler=\"OnLineKeyDown\" />")]
    [InlineData("AddTrackWindow.xaml", "Click a sound, or press Space on it, to hear a short chord with it.")]
    public void TheAppIsWiredSo(string file, string text) => Assert.Contains(text, AppSource.File(file), StringComparison.Ordinal);

    [Fact]
    public void ThePlayMenuHasTheFourListsOfTheMoreMenu_AndFindAToolNamesTheirChoices()
    {
        var play = EditorMenuBar.Menus.Single(menu => menu.Title == "Play");
        string[] lists = [EditorMenuBar.LineDelayMenuLine, EditorMenuBar.MetronomeVolumeMenuLine, EditorMenuBar.MetronomeSoundMenuLine, EditorMenuBar.CountInLengthMenuLine];

        Assert.All(lists, list => Assert.Contains(play.Items, item => item.Label == list && item.IsGroup));
        Assert.Equal(["1 bar", "2 bars"], play.Items.Single(item => item.Label == EditorMenuBar.CountInLengthMenuLine).Children!.Select(line => line.Label));
        Assert.Contains("Play line later: 25 ms later", Found("play line later"));
        Assert.Contains("Play line later: 25 ms later", Found("delay"));
        Assert.Contains("Metronome sound: Claves", Found("metronome sound"));
        Assert.Contains("Count-in length: 2 bars", Found("count-in length"));
        Assert.Single(Found("metronome volume"));
    }

    private static List<string> Found(string text) =>
        [.. ToolSearch.FindItems(EditorTools.Registry, text, new EditorMenuState(true, true, true, true, true, true, false, false, true), []).Select(item => item.Label)];

    [Fact]
    public void ASongOfOneBar_SaysThatItHasOnlyBar1()
    {
        Assert.Equal("The song has only bar 1.", new InsertBarsCommand(5, 1).Apply(TestSongs.FromAlphaTex(":4 1.6 1.6 1.6 1.6 |")).Message);
        Assert.Equal("The song has bars 1 to 2.", new InsertBarsCommand(5, 1).Apply(TestSongs.FromAlphaTex(":4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 |")).Message);
    }

    [Theory]
    [InlineData(SkipReason.NotDrum, "not on a drum track")]
    [InlineData(SkipReason.NoWhammyBefore, "with no whammy bar just before that ends away from the pitch to continue")]
    [InlineData(SkipReason.NoBendToContinue, "with no bent note tied just before to release or hold")]
    public void TheWordsAfterSkippedBeats_FitOneBeatAndMany(SkipReason reason, string words) => Assert.Equal(words, SkipRules.WhatOf(reason));

    [Fact]
    public void OnePointAndOneCent_AreSaidInTheSingular()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 1.6 2.6 3.6 4.6 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var velocity = EditorTools.Registry.ForAction(EditorAction.ChangeVelocity)!;
        var bend = EditorTools.Registry.ForAction(EditorAction.Bend)!;
        var ramp = EditorTools.Registry.ForAction(EditorAction.BendRamp)!;

        Assert.Equal("4 notes get 1 point louder.", velocity.Preview!(screen, ToolValues.Defaults(velocity.Fields).With("points", "1")));
        Assert.Equal("4 notes get 1 point softer.", velocity.Preview!(screen, ToolValues.Defaults(velocity.Fields).With("points", "-1")));
        Assert.Equal("4 notes get a triangle bend up of 1 cent.", bend.Preview!(screen, ToolValues.Defaults(bend.Fields).With("shape", "Triangle").With("depth", "1")));
        Assert.Equal("4 notes go up from 0 to 1 cent of bend, 100% ramp.", ramp.Preview!(screen, ToolValues.Defaults(ramp.Fields).With("end", "1")));
        Assert.Equal("4 notes go down from 0 to -1 cent of bend, 100% ramp.", ramp.Preview!(screen, ToolValues.Defaults(ramp.Fields).With("end", "-1")));
    }
}

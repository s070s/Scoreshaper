using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests;

/// <summary>The "Get started" list and the first-run notice: what ticks, what is saved, and that old settings files still load.</summary>
public class GetStartedListTests
{
    /// <summary>A settings.json as version 1.2.4 saved it (shortened): it has tips seen, and nothing about the list or the notice.</summary>
    private const string SavedByVersion124 = """
        {
          "FormatVersion": 1,
          "PresetName": "Whole songs as MIDI files",
          "Input": { "InputFolder": "C:\\Songs", "IncludeSubfolders": true, "FileTypes": [ ".gp" ], "KeyChoices": [] },
          "Output": { "OutputFolder": "C:\\Songs out" },
          "SeenTips": [ "editor-rail", "audio-rail" ]
        }
        """;

    [Fact]
    public void FirstRunNotice_SaysTheFilesAreReady_WhateverTheRunMade()
    {
        Assert.Equal("Your first files are ready.", GetStartedList.FirstRunNoticeText);
    }

    [Fact]
    public void SettingsSavedByVersion124_LoadWithTheListOpenAndNothingDone()
    {
        using var temp = new TempFolder("getstarted");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), SavedByVersion124);

        WizardSettings settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(@"C:\Songs", settings.Input.InputFolder);
        Assert.True(settings.HasSeenTip("editor-rail"));
        Assert.Equal(0, GetStartedList.DoneCount(settings));
        Assert.False(GetStartedList.IsClosed(settings));
        Assert.True(GetStartedList.ShouldShowFirstRunNotice(settings, isPreview: false, wasStopped: false, partsMade: 3));
        Assert.Empty(Directory.GetFiles(temp.Path, "*damaged*"));
    }

    [Fact]
    public void ListState_SaveAndLoad_KeepsStepsClosedAndNotice()
    {
        using var temp = new TempFolder("getstarted");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        GetStartedList.MarkDone(settings, GetStartedStep.ChooseFolder);
        GetStartedList.MarkDone(settings, GetStartedStep.PlayPart);
        GetStartedList.Close(settings);
        GetStartedList.MarkFirstRunNoticeSeen(settings);
        store.SaveLast(settings);

        WizardSettings loaded = store.LoadLast();

        Assert.True(GetStartedList.IsDone(loaded, GetStartedStep.ChooseFolder));
        Assert.True(GetStartedList.IsDone(loaded, GetStartedStep.PlayPart));
        Assert.False(GetStartedList.IsDone(loaded, GetStartedStep.Preview));
        Assert.True(GetStartedList.IsClosed(loaded));
        Assert.False(GetStartedList.ShouldShowFirstRunNotice(loaded, isPreview: false, wasStopped: false, partsMade: 3));
    }

    [Theory]
    [InlineData(GetStartedStep.ChooseFolder)]
    [InlineData(GetStartedStep.Preview)]
    [InlineData(GetStartedStep.Process)]
    [InlineData(GetStartedStep.PlayPart)]
    [InlineData(GetStartedStep.DragPart)]
    [InlineData(GetStartedStep.OpenInEditor)]
    public void MarkDone_TicksOnlyThatStep_AndOnlyOnce(GetStartedStep step)
    {
        var settings = new WizardSettings();

        bool first = GetStartedList.MarkDone(settings, step);
        bool second = GetStartedList.MarkDone(settings, step);

        Assert.True(first);
        Assert.False(second);
        Assert.Equal(1, GetStartedList.DoneCount(settings));
        Assert.True(GetStartedList.IsDone(settings, step));
    }

    [Fact]
    public void Steps_AreTheSixListItemsInOrder_WithPlainLabels()
    {
        string[] labels = [.. GetStartedList.Steps.Select(GetStartedList.LabelOf)];

        Assert.Equal(
            ["Choose your songs folder", "Preview", "Process", "Play a part", "Drag a part into your music program", "Open a part in the Editor"],
            labels);
        Assert.DoesNotContain(labels, label => label.Contains('_'));
    }

    [Fact]
    public void CountText_SaysHowManyAreDone()
    {
        var settings = new WizardSettings();
        Assert.Equal("0 of 6 done", GetStartedList.CountText(settings));

        GetStartedList.MarkDone(settings, GetStartedStep.Preview);
        GetStartedList.MarkDone(settings, GetStartedStep.Process);

        Assert.Equal("2 of 6 done", GetStartedList.CountText(settings));
    }

    [Fact]
    public void CloseAndReopen_HideAndShowTheListAndKeepTheTicks()
    {
        var settings = new WizardSettings();
        GetStartedList.MarkDone(settings, GetStartedStep.Preview);

        GetStartedList.Close(settings);
        Assert.True(GetStartedList.IsClosed(settings));

        GetStartedList.Reopen(settings);
        Assert.False(GetStartedList.IsClosed(settings));
        Assert.True(GetStartedList.IsDone(settings, GetStartedStep.Preview));
    }

    [Theory]
    [InlineData(false, false, 5, true)]
    [InlineData(true, false, 5, false)]
    [InlineData(false, true, 5, false)]
    [InlineData(false, false, 0, false)]
    public void FirstRunNotice_ShowsOnlyAfterAFinishedProcessRunThatMadeParts(bool isPreview, bool wasStopped, int partsMade, bool expected)
    {
        var settings = new WizardSettings();

        Assert.Equal(expected, GetStartedList.ShouldShowFirstRunNotice(settings, isPreview, wasStopped, partsMade));
    }

    [Fact]
    public void FirstRunNotice_ShowsOnce()
    {
        var settings = new WizardSettings();
        Assert.True(GetStartedList.ShouldShowFirstRunNotice(settings, isPreview: false, wasStopped: false, partsMade: 4));

        GetStartedList.MarkFirstRunNoticeSeen(settings);

        Assert.False(GetStartedList.ShouldShowFirstRunNotice(settings, isPreview: false, wasStopped: false, partsMade: 4));
    }
}

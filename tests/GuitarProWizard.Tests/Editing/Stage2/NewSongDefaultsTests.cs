using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The New song settings: Transcriber and Copyright are written into a new song only, kept in the settings file, and never change by choosing a preset.</summary>
[Collection(AlphaTabCollection.Name)]
public class NewSongDefaultsTests
{
    [Fact]
    public void ANewSong_CarriesTheDefaults_AndAGuitarProSaveKeepsThem()
    {
        var song = EditorSongs.CreateEmpty("Idea", transcriber: "Me", copyright: "(c) 2026 Me").Song!;

        Assert.Equal(("Me", "(c) 2026 Me"), (song.Score.Tab, song.Score.Copyright));
        var reopened = TestSongs.RoundTrip(song.Score);
        Assert.Equal(("Me", "(c) 2026 Me"), (reopened.Tab, reopened.Copyright));
    }

    [Fact]
    public void ANewSong_WithNoDefaults_HasNoTranscriberAndNoCopyright()
    {
        var score = EditorSongs.CreateEmpty("Idea").Song!.Score;

        Assert.Equal("", score.Tab ?? "");
        Assert.Equal("", score.Copyright ?? "");
    }

    [Fact]
    public void ADefaultOverTheLimit_IsCutToTwoHundredCharacters_SoTheSongInformationWindowAcceptsIt()
    {
        var score = EditorSongs.CreateEmpty("Idea", transcriber: new string('t', 250), copyright: new string('c', 201)).Song!.Score;

        Assert.Equal(200, score.Tab.Length);
        Assert.Equal(200, score.Copyright.Length);
    }

    [Fact]
    public void AnOpenedSong_KeepsItsOwnText_WhateverTheDefaultsAre()
    {
        using var folder = new TempFolder("newsong-defaults");
        string path = Path.Combine(folder.Path, "own.gp");
        var own = TestSongs.FromAlphaTex("\\title \"Own\" \\copyright \"Their copyright\" \\tab \"Their transcriber\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |");
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(own));
        var settings = new EditorSettings { NewSongTranscriber = "Me", NewSongCopyright = "(c) Me" };

        var opened = EditorSongs.Open(path, folder.Path, folder.Path).Song!;

        Assert.Equal(("Their transcriber", "Their copyright"), (opened.Score.Tab, opened.Score.Copyright));
        Assert.Equal(("Me", "(c) Me"), (settings.NewSongTranscriber, settings.NewSongCopyright));
    }

    [Fact]
    public void TheDefaults_AreKeptInTheSettingsFile_AndAnOldFileLoadsThemEmpty()
    {
        using var temp = new TempFolder("newsong-settings");
        var settings = new WizardSettings();
        settings.Editor.NewSongTranscriber = "Me";
        settings.Editor.NewSongCopyright = "(c) 2026 Me";

        new SettingsStore(temp.Path).SaveLast(settings);

        var loaded = new SettingsStore(temp.Path).LoadLast();
        Assert.Equal(("Me", "(c) 2026 Me"), (loaded.Editor.NewSongTranscriber, loaded.Editor.NewSongCopyright));
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Editor\": { \"PlayLoops\": true } }");
        var old = new SettingsStore(temp.Path).LoadLast();
        Assert.Equal(("", ""), (old.Editor.NewSongTranscriber, old.Editor.NewSongCopyright));
    }

    [Theory]
    [InlineData("NewSongTranscriber")]
    [InlineData("NewSongCopyright")]
    public void TheDefaults_AreThePersonsOwn_SoTheyNeverMakeResultsStale(string propertyName)
    {
        Assert.True(PersonalSettings.DoesNotChangeRunOutput(propertyName));
    }
}

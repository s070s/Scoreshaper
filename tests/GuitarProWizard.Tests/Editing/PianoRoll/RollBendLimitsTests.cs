using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public sealed class RollBendLimitsTests
{
    [Fact]
    public void ATrackWithoutARememberedLimit_HasTheGuitarsLimit()
    {
        Assert.Equal(new RollCurveLimit(2, 1), RollBendLimits.For(new EditorSettings(), "Synth"));
    }

    [Fact]
    public void EachTrackNameKeepsItsOwnLimit_WhateverItsCaseOrSpaces()
    {
        var editor = new EditorSettings();
        RollBendLimits.Remember(editor, "Synth", new RollCurveLimit(12, 12));
        RollBendLimits.Remember(editor, "Bass", new RollCurveLimit(1, 0));

        Assert.Equal(new RollCurveLimit(12, 12), RollBendLimits.For(editor, " synth "));
        Assert.Equal(new RollCurveLimit(1, 0), RollBendLimits.For(editor, "Bass"));
        Assert.Equal(RollCurveLimit.Guitar, RollBendLimits.For(editor, "Lead"));

        RollBendLimits.Remember(editor, "SYNTH", new RollCurveLimit(7, 2));
        Assert.Equal(new RollCurveLimit(7, 2), RollBendLimits.For(editor, "Synth"));
        Assert.Equal(2, editor.RollBendLimits.Count);
    }

    [Fact]
    public void TheGuitarsLimit_IsNotWrittenDown_AndValuesStayFromZeroToTwelve()
    {
        var editor = new EditorSettings();
        RollBendLimits.Remember(editor, "Synth", new RollCurveLimit(20, -3));
        Assert.Equal(new RollCurveLimit(12, 0), RollBendLimits.For(editor, "Synth"));

        RollBendLimits.Remember(editor, "Synth", RollCurveLimit.Guitar);
        Assert.Empty(editor.RollBendLimits);

        // A settings file edited by hand.
        editor.RollBendLimits.Add(new TrackBendLimitEntry { TrackName = "Pad", UpSemitones = 99, DownSemitones = -1 });
        Assert.Equal(new RollCurveLimit(12, 0), RollBendLimits.For(editor, "Pad"));
    }

    [Fact]
    public void AtMostTwoHundredTracksAreRemembered_TheOldestGoesFirst()
    {
        var editor = new EditorSettings();
        for (int track = 0; track <= RollBendLimits.MostTracks; track++)
        {
            RollBendLimits.Remember(editor, $"Track {track}", new RollCurveLimit(5, 5));
        }

        Assert.Equal(RollBendLimits.MostTracks, editor.RollBendLimits.Count);
        Assert.Equal(RollCurveLimit.Guitar, RollBendLimits.For(editor, "Track 0"));
        Assert.Equal(new RollCurveLimit(5, 5), RollBendLimits.For(editor, $"Track {RollBendLimits.MostTracks}"));
    }

    [Fact]
    public void TheLimitsSurviveASettingsSaveAndLoad()
    {
        using var temp = new TempFolder("bendlimits");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        RollBendLimits.Remember(settings.Editor, "Synth", new RollCurveLimit(12, 3));

        store.SaveLast(settings);

        Assert.Equal(new RollCurveLimit(12, 3), RollBendLimits.For(store.LoadLast().Editor, "Synth"));
    }
}

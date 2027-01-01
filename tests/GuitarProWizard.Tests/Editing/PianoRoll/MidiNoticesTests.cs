using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class MidiNoticesTests
{
    private const string Keys = "Keystation";
    private const string Pads = "Pads";

    // Keyboards there at the start are on; the ones plugged in later are off.
    private static MidiInputDeviceList Listed(params string[] names)
    {
        var settings = new MidiInputSettings();
        var list = new MidiInputDeviceList(() => settings);
        list.Refresh([]);
        list.Refresh(names);
        return list;
    }

    [Fact]
    public void AFoundKeyboardIsGoodNews_AndALostOneAProblem()
    {
        Assert.False(MidiNotice.Found([Keys], [Keys]).IsProblem);
        Assert.True(MidiNotice.Unplugged(Keys).IsProblem);
        Assert.True(MidiNotice.SwitchedOff(Keys).IsProblem);
        Assert.Equal("MIDI keyboard found: Keystation. Turn it on in All settings, MIDI input.", MidiNotice.Found([Keys], [Keys]).Text);
        Assert.Equal("MIDI keyboard found: Keystation.", MidiNotice.Found([Keys], []).Text);
    }

    [Fact]
    public void KeyboardsFoundByOneLookShareOneSentence_AndOnlyTheOffOnesAreToBeTurnedOn()
    {
        Assert.Equal("MIDI keyboards found: Keystation and Pads. Turn them on in All settings, MIDI input.", MidiNotice.Found([Keys, Pads], [Keys, Pads]).Text);
        Assert.Equal("MIDI keyboards found: Keystation and Pads. Turn on Pads in All settings, MIDI input.", MidiNotice.Found([Keys, Pads], [Pads]).Text);
    }

    [Fact]
    public void GoodNewsWritesOverNothingButItsOwnUnpluggedLine()
    {
        var found = MidiNotice.Found([Keys], []);

        Assert.True(found.IsWrittenOver(""));
        Assert.True(found.IsWrittenOver(MidiInputDeviceList.LostSentence(Keys)));
        Assert.False(found.IsWrittenOver(MidiInputDeviceList.LostSentence(Pads)));
        Assert.False(found.IsWrittenOver("Saved."));
        Assert.True(MidiNotice.Unplugged(Keys).IsWrittenOver("Saved."));
    }

    [Fact]
    public void ALossToldByWindowsIsNotToldAgainByTheNextLooks()
    {
        var reports = new MidiLossReports();
        reports.ToldByClosing(Keys);

        Assert.False(reports.IsNews(Keys));
        Assert.True(reports.IsNews(Keys));

        reports.ToldByClosing(Keys);
        reports.Listed([Keys]);
        reports.Listed([Keys]);
        Assert.True(reports.IsNews(Keys));
    }

    [Fact]
    public void ThePageLineGoesWhenTheNewKeyboardIsSwitchedOn()
    {
        var list = Listed(Keys);
        var line = new MidiPageLine();
        line.Tell(MidiNotice.Found([Keys], [Keys]));

        Assert.Equal("MIDI keyboard found: Keystation. Switch it on above.", line.For(list.Devices));
        list.SetOn(Keys, true);
        Assert.Equal("", line.For(list.Devices));
    }

    [Fact]
    public void ThePageLineNamesOnlyTheKeyboardsStillOff()
    {
        var list = Listed(Keys, Pads);
        var line = new MidiPageLine();
        line.Tell(MidiNotice.Found([Keys, Pads], [Keys, Pads]));
        Assert.Equal("MIDI keyboards found: Keystation and Pads. Switch them on above.", line.For(list.Devices));

        list.SetOn(Keys, true);

        Assert.Equal("MIDI keyboards found: Keystation and Pads. Switch on Pads above.", line.For(list.Devices));
    }

    [Fact]
    public void ThePageLineOfAnUnpluggedKeyboardGoesWhenItIsBack()
    {
        var list = Listed(Keys);
        var line = new MidiPageLine();
        line.Tell(MidiNotice.Unplugged(Keys));
        Assert.Equal(MidiInputDeviceList.LostSentence(Keys), line.For(list.Devices));

        list.Refresh([]);
        Assert.Equal(MidiInputDeviceList.LostSentence(Keys), line.For(list.Devices));
        list.Refresh([Keys]);

        Assert.Equal("", line.For(list.Devices));
    }

    [Fact]
    public void TheRollShowsGoodNewsAsANoticeAndAProblemAsOne()
    {
        string roll = AppSource.File("ViewModels", "PianoRollViewModel.MidiInput.cs");

        Assert.Contains("host.ShowMessage(notice.Text);", roll);
        Assert.Contains("else if (notice.IsWrittenOver(host.ShownMessage))", roll);
        Assert.Contains("host.ShowNotice(notice.Text);", roll);
    }
}

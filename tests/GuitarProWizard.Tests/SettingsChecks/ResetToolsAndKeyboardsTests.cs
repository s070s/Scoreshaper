using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Reset all settings and what it keeps beside settings.json: the tool windows' last values and the MIDI keyboards.</summary>
public sealed class ResetToolsAndKeyboardsTests
{
    [Fact]
    public void Clear_ForgetsEveryToolsValues_AlsoInTheFile_AndLeavesTheOtherFiles()
    {
        using var temp = new TempFolder("tool-clear");
        string patterns = Path.Combine(temp.Path, "patterns.json");
        File.WriteAllText(patterns, "kept");
        var store = new ToolSettingsStore(temp.Path);
        var typed = new ToolValues(new Dictionary<string, string> { ["amount"] = "7" });
        store.Save("quantize", typed);
        store.Save("print", typed);

        store.Clear();

        var next = new ToolSettingsStore(temp.Path);
        Assert.Null(store.Load("quantize"));
        Assert.Null(next.Load("quantize"));
        Assert.Null(next.Load("print"));
        Assert.Equal("kept", File.ReadAllText(patterns));
    }

    [Fact]
    public void AfterTheReset_EveryKeyboardIsOnAndRememberedAgain()
    {
        var settings = new MidiInputSettings();
        var list = new MidiInputDeviceList(() => settings);
        list.Refresh(["Keys", "Pads"]);
        list.SetOn("Pads", false);

        settings = new MidiInputSettings();
        MidiKeyboardsReset.AllOnAgain(list);

        Assert.Equal(["Keys", "Pads"], list.OnNames());
        Assert.Equal(["Keys", "Pads"], settings.OnDevices);
        Assert.Empty(settings.OffDevices);
        list.Refresh(["Pads"]);
        list.Refresh(["Keys", "Pads"]);
        Assert.Equal(["Keys", "Pads"], list.OnNames());
    }

    [Theory]
    [InlineData("Editor.ForgetToolValues();")]
    [InlineData("Editor.PianoRoll.ForgetKeyboardVelocity();")]
    [InlineData("MidiInputHub.StartAgain();")]
    public void TheReset_TellsTheToolWindowsAndTheKeyboards(string call)
    {
        string source = AppSource.File("ViewModels", "MainViewModel.SettingsFile.cs");

        Assert.Contains(call, AppSource.Method(source, "private void ResetAllSettings()"), StringComparison.Ordinal);
    }

    [Fact]
    public void ConcertPitch_MakesResultsWithSheetsOutOfDate_AndOnlyThose()
    {
        var settings = new WizardSettings();
        settings.Sheets.MakeSheets = true;
        string before = PersonalSettings.ResultsKey(settings);
        settings.Editor.ConcertPitch = true;

        Assert.NotEqual(before, PersonalSettings.ResultsKey(settings));

        settings.Sheets.MakeSheets = false;
        string withoutSheets = PersonalSettings.ResultsKey(settings);
        settings.Editor.ConcertPitch = false;
        Assert.Equal(withoutSheets, PersonalSettings.ResultsKey(settings));
        Assert.Contains("Editor.PropertyChanged += OnEditorPropertyChanged;", AppSource.File("ViewModels", "MainViewModel.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("αγαπη")]
    [InlineData("cafe")]
    public void ThePresetSearch_FindsNamesWithoutTheirAccents(string typed) =>
        Assert.True(PresetSearch.Matches(new PresetInfo("Αγάπη", "Group", "Café songs."), typed));

    [Fact]
    public void TheResultsTable_IsInTheOrderOfShownNames() =>
        Assert.Contains("files.OrderBy(file => file.RelativePath, Core.Library.ShownText.Order)", AppSource.File("ViewModels", "MainViewModel.Run.cs"), StringComparison.Ordinal);

    [Theory]
    [InlineData("My band", "Old", null, true, "My band")]
    [InlineData("My band", "my band", null, true, "")]
    [InlineData("My band", "Old", "Older", true, "My band")]
    [InlineData("My band", "My band", "Trio", true, "Trio")]
    [InlineData("My band", "My band", null, false, "My band")]
    [InlineData("My band", "Old", "Older", false, "My band")]
    public void AfterATemplateChange_TheChoiceStays_UnlessItWasTheChangedOne(string chosen, string changed, string? newName, bool hasWorked, string expected) =>
        Assert.Equal(expected, SongTemplates.ChosenAfter(chosen, changed, newName, hasWorked));

    [Theory]
    [InlineData("NewSongWindow.xaml.cs", "private void OnDeleteTemplateClick(", "SongTemplates.ChosenAfter(chosen, template.Name, null,")]
    [InlineData("KitMapWindow.xaml.cs", "private void OnSaveClick(", "SavedBox.SelectedItem = result.Success ? name : chosenBefore;")]
    public void TheWindows_KeepTheChoiceInTheirLists(string file, string method, string wiring) =>
        Assert.Contains(wiring, AppSource.Method(AppSource.File(file), method), StringComparison.Ordinal);
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The person's own keys for score actions: applied over the defaults, refused when taken, reset, saved with the settings. These tests never touch the live keys (the live ones are in EditorKeyOverridesLiveTests).</summary>
public class EditorKeyBindingsTests
{
    private const string OneGuitar = "\\title \"Keys\" . \\track \"Guitar\" :4 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    private static readonly KeyChord FreeKey = new("X", false, false, true);

    private static IReadOnlyList<EditorKey> RowsOf(Dictionary<string, string> overrides) => EditorKeyOverrides.Apply(EditorKeys.Defaults, overrides);

    private static EditorKey FirstRow(IReadOnlyList<EditorKey> rows, EditorAction action) => rows.First(row => row.Action == action);

    [Fact]
    public void AnOwnKey_AppliesOverTheDefault_RunsTheAction_AndTheOldKeyNoLongerDoes()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);

        Assert.Null(bindings.TrySet(EditorAction.Rest, FreeKey));

        var rows = RowsOf(overrides);
        var row = EditorKeys.Find(rows, "X", false, false, alt: true);
        Assert.Equal(EditorAction.Rest, row?.Action);
        Assert.Null(EditorKeys.Find(rows, "R", false, false));
        Assert.Equal("Alt+X", EditorKeys.ShortcutOf(FirstRow(rows, EditorAction.Rest)));
        Assert.Equal(EditorAction.Rest, EditorKeys.Find(EditorKeys.Defaults, "R", false, false)?.Action);

        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var actions = new EditorKeyActions(screen, new EditorToolbar(screen));
        Assert.True(actions.Do(row!, "X").Success);
        Assert.Empty(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
    }

    [Fact]
    public void AKeyOfAnotherAction_IsRefusedWithThatActionsName_AndNothingIsStored()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);

        string? refusal = bindings.TrySet(EditorAction.Rest, new KeyChord("Z", true, false, false));

        Assert.Contains("\"Undo\"", refusal);
        Assert.Equal(refusal, bindings.Message);
        Assert.Empty(overrides);
        Assert.Equal(EditorAction.Rest, EditorKeys.Find(RowsOf(overrides), "R", false, false)?.Action);
    }

    [Fact]
    public void AKeyInsideARange_IsRefused_WithTheNameOfTheRangesAction()
    {
        string? refusal = new EditorKeyBindings([]).TrySet(EditorAction.Rest, new KeyChord("5", false, false, false));

        Assert.Contains("\"Fret\"", refusal);
    }

    [Fact]
    public void TheEditorAndThePianoRollKeepTheirOwnKeys_ButAClashInTheRollSaysSo()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);

        Assert.Null(bindings.TrySet(EditorAction.RollPencil, new KeyChord("W", false, false, false)));
        Assert.Equal(EditorAction.RollPencil, EditorKeys.Find(RowsOf(overrides), "W", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.Rest, EditorKeys.Find(RowsOf(overrides), "R", false, false)?.Action);

        string? refusal = bindings.TrySet(EditorAction.RollPencil, new KeyChord("E", false, false, false));
        Assert.Contains("\"Roll select\" in the piano roll", refusal);
    }

    [Theory]
    [InlineData("A", false, "A to G")]
    [InlineData("D1", true, "whole window")]
    public void TheNoteLettersAndTheWindowsOwnKeys_AreRefused(string key, bool ctrl, string words)
    {
        var overrides = new Dictionary<string, string>();

        string? refusal = new EditorKeyBindings(overrides).TrySet(EditorAction.Rest, KeyChord.Of(key, ctrl, false, false));

        Assert.Contains(words, refusal);
        Assert.Empty(overrides);
    }

    [Fact]
    public void AKeyThatIsFreeAfterAnotherActionLeftIt_CanBeTaken_AndTheSavedPairLoadsInAnyOrder()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);

        Assert.Null(bindings.TrySet(EditorAction.Rest, FreeKey));
        Assert.Null(bindings.TrySet(EditorAction.Dot, new KeyChord("R", false, false, false)));

        var rows = RowsOf(overrides);
        Assert.Equal(EditorAction.Dot, EditorKeys.Find(rows, "R", false, false)?.Action);
        Assert.Equal(EditorAction.Rest, EditorKeys.Find(rows, "X", false, false, alt: true)?.Action);
    }

    [Fact]
    public void ResetOne_AndResetAll_GiveTheDefaultsBack()
    {
        int changes = 0;
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides, () => changes++);
        bindings.TrySet(EditorAction.Rest, FreeKey);
        bindings.TrySet(EditorAction.Tie, new KeyChord("Y", false, false, true));

        bindings.Reset(EditorAction.Rest);

        Assert.Single(overrides);
        Assert.Equal(EditorAction.Rest, EditorKeys.Find(RowsOf(overrides), "R", false, false)?.Action);
        Assert.Equal(EditorAction.Tie, EditorKeys.Find(RowsOf(overrides), "Y", false, false, alt: true)?.Action);

        bindings.ResetAll();

        Assert.Empty(overrides);
        Assert.Equal(EditorKeys.Defaults, RowsOf(overrides));
        Assert.Equal(4, changes);
    }

    [Fact]
    public void ChoosingTheDefaultKeyAgain_StoresNothing()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);
        bindings.TrySet(EditorAction.Rest, FreeKey);

        Assert.Null(bindings.TrySet(EditorAction.Rest, new KeyChord("R", false, false, false)));

        Assert.Empty(overrides);
    }

    [Fact]
    public void UnknownActionNames_BadKeyWords_RangeActions_AndClashingKeys_AreIgnored()
    {
        var overrides = new Dictionary<string, string>
        {
            ["NoSuchAction"] = "Ctrl+Q",
            ["5"] = "Ctrl+Q",
            ["Rest"] = "Ctrl+",
            ["Dot"] = "Ctrl+Z",
            ["Fret"] = "Alt+X",
            ["Tie"] = "",
        };

        Assert.Equal(EditorKeys.Defaults, RowsOf(overrides));
    }

    [Fact]
    public void ChangingAKey_FollowsPressByPress_EscCancels_AndAModifierWaitsForItsKey()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);

        bindings.BeginChange(EditorAction.Rest);
        bindings.Press("LeftAlt", false, false, true);
        Assert.Equal(EditorAction.Rest, bindings.Changing);
        bindings.Press("Escape", false, false, false);
        Assert.Null(bindings.Changing);
        Assert.Empty(overrides);

        bindings.BeginChange(EditorAction.Rest);
        bindings.Press("Z", true, false, false);
        Assert.Equal(EditorAction.Rest, bindings.Changing);
        Assert.Contains("\"Undo\"", bindings.Message);

        bindings.Press("X", false, false, true);
        Assert.Null(bindings.Changing);
        Assert.Equal("Alt+X", overrides["Rest"]);

        bindings.BeginChange(EditorAction.Fret);
        Assert.Null(bindings.Changing);
    }

    [Fact]
    public void TheList_HasEveryActionOnce_ShowsTheCurrentKey_AndSearchesNameGroupWordsAndKey()
    {
        var overrides = new Dictionary<string, string>();
        var bindings = new EditorKeyBindings(overrides);
        bindings.TrySet(EditorAction.Rest, FreeKey);

        var all = bindings.Rows();

        Assert.Equal(Enum.GetValues<EditorAction>().Count(action => action != EditorAction.Letter), all.Count);
        Assert.Equal("Alt+X", all.Single(row => row.Action == EditorAction.Rest).Key);
        Assert.True(all.Single(row => row.Action == EditorAction.Rest).IsChanged);
        Assert.False(all.Single(row => row.Action == EditorAction.Undo).IsChanged);
        Assert.False(all.Single(row => row.Action == EditorAction.Fret).CanChange);
        Assert.Contains(bindings.Rows("undo"), row => row.Action == EditorAction.Undo);
        Assert.Equal(EditorAction.Rest, bindings.Rows("alt+x").Single().Action);
        Assert.Contains(bindings.Rows("piano roll pencil"), row => row.Action == EditorAction.RollPencil);
        Assert.Empty(bindings.Rows("zzzzqq"));
    }

    [Fact]
    public void KeyWords_RoundTrip_IncludingThePlusKey()
    {
        Assert.Equal(new KeyChord("+", true, false, false), KeyChord.Parse("Ctrl++"));
        Assert.Equal(new KeyChord("PageUp", true, true, true), KeyChord.Parse(KeyChord.Of("Prior", true, true, true).Text));
        Assert.Equal("Ctrl+Alt+Shift+PageUp", KeyChord.Of("Prior", true, true, true).Text);
        Assert.Null(KeyChord.Parse("Ctrl"));
        Assert.Null(KeyChord.Parse(null));
    }

    [Fact]
    public void OwnKeys_SaveAndLoadWithTheSettings_AndOldFilesLoadWithNone()
    {
        using var temp = new TempFolder("keyoverrides");
        var store = new SettingsStore(temp.Path);
        var settings = new WizardSettings();
        new EditorKeyBindings(settings.Editor.KeyOverrides).TrySet(EditorAction.Rest, FreeKey);
        store.SaveLast(settings);

        var loaded = store.LoadLast();

        Assert.Equal(new Dictionary<string, string> { ["Rest"] = "Alt+X" }, loaded.Editor.KeyOverrides);
        Assert.Equal(EditorAction.Rest, EditorKeys.Find(RowsOf(loaded.Editor.KeyOverrides), "X", false, false, alt: true)?.Action);

        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"PresetName\": \"Old\" }");
        Assert.Empty(store.LoadLast().Editor.KeyOverrides);
    }
}

/// <summary>The live keys are one static list, so the tests that change it run one at a time and always put the defaults back.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveKeysCollection
{
    public const string Name = "live editor keys";
}

[Collection(LiveKeysCollection.Name)]
public class EditorKeyOverridesLiveTests
{
    [Fact]
    public void LiveKeys_FollowTheOwnKeys_ForLookup_MenuText_Tooltip_AndTheShortcutList_AndGoBackWithNone()
    {
        try
        {
            EditorKeys.UseOverrides(new Dictionary<string, string> { ["Print"] = "Alt+X", ["Transpose"] = "Alt+Y", ["Undo"] = "Alt+U" });

            Assert.Equal(EditorAction.Print, EditorKeys.Find("X", false, false, alt: true)?.Action);
            Assert.Null(EditorKeys.Find("P", true, false));
            Assert.Equal(EditorAction.Transpose, EditorKeys.Find("Y", false, false, alt: true)?.Action);
            Assert.Equal("Alt+Y", EditorKeys.ShortcutOf(EditorKeys.Live(EditorTools.Registry.ForAction(EditorAction.Transpose)!.Key)));
            Assert.Equal("Alt+X", EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Label == EditorMenuBar.PrintLine).KeyText);
            Assert.Equal("Undo (Alt+U)", EditorKeys.WithKey("Undo", EditorAction.Undo));
            Assert.Contains("Alt+X  Print the song", EditorKeys.HelpText());
            Assert.DoesNotContain("Ctrl+P  Print the song", EditorKeys.HelpText());
        }
        finally
        {
            EditorKeys.UseOverrides(new Dictionary<string, string>());
        }

        Assert.Same(EditorKeys.Defaults, EditorKeys.All);
        Assert.Equal("Ctrl+P", EditorKeys.ShortcutOf(EditorAction.Print));
    }
}

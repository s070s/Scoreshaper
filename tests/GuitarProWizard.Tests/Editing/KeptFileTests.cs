using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// The one rule of the small files beside settings.json: a second window keeps what the first one saved, a file that cannot be read is not written
/// over, and a damaged or newer file is kept as a copy before it is replaced. All folders are temporary ones.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class KeptFileTests : IDisposable
{
    private const string Damaged = "{ not json";
    private const string Newer = "{\"version\":2}";

    private readonly TempFolder folder = new("keptfile");

    public void Dispose() => folder.Dispose();

    /// <summary>One named list as the tests see it.</summary>
    private sealed record NamedList(string FileName, Func<string, string> Save, Func<IReadOnlyList<string>> Names, Func<string, string> Delete);

    public static TheoryData<string> Lists => ["tunings", "patterns", "presets", "keyswitches", "kits", "tables", "scales"];

    private NamedList Open(string kind)
    {
        switch (kind)
        {
            case "tunings":
                var tunings = new TuningStore(folder.Path);
                return new("tunings.json", name => tunings.Save(name, [36, 43, 48, 53, 57, 62]), () => tunings.Names, tunings.Delete);
            case "patterns":
                var patterns = new PatternLibraryStore(folder.Path, false);
                return new(
                    "pattern-library.json",
                    name => patterns.Save(new LibraryPattern(name, "", PatternKinds.Strum, new Dictionary<string, string> { ["a"] = "b" })),
                    () => patterns.Names(PatternKinds.Strum),
                    name => patterns.Delete(PatternKinds.Strum, name));
            case "presets":
                var presets = new BendPresetStore(folder.Path);
                var vibrato = new BendSettings(BendDirection.Both, 2, 50, BendShape.Sine, 480, 0, 20);
                return new("bend-presets.json", name => presets.Save(name, vibrato), () => presets.Names, presets.Delete);
            case "keyswitches":
                var maps = new KeyswitchMapStore(folder.Path);
                Assert.True(KeyswitchMap.TryParse("Palm mute=C1", 11, out var map, out _));
                return new("keyswitch-maps.json", name => maps.Save(name, map), () => maps.Names, maps.Delete);
            case "kits":
                var kits = new KitStore(folder.Path);
                return new("kits.json", name => kits.Save(name, [new KitPiece("Kick", 36, 9, KitHead.Normal)]), () => kits.Names, kits.Delete);
            case "tables":
                var tables = new RemapTableStore(folder.Path);
                return new("remap-tables.json", name => tables.Save(name, "E>D"), () => tables.Names, tables.Delete);
            default:
                var scales = new CustomScaleStore(folder.Path);
                return new("custom-scales.json", name => scales.Save(name, CustomScaleStore.MaskOf([0, 3, 7])), () => scales.Names, scales.Delete);
        }
    }

    /// <summary>Another program holds the file so that nobody can read it, but it could still be replaced.</summary>
    private static FileStream LockAgainstReading(string path) => new(path, FileMode.Open, FileAccess.Write, FileShare.Write | FileShare.Delete);

    /// <summary>Another program holds the file so that it can be read but not replaced.</summary>
    private static FileStream LockAgainstWriting(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    private string PathOf(string fileName) => Path.Combine(folder.Path, fileName);

    private List<string> CopiesOf(string fileName) =>
        [.. Directory.EnumerateFiles(folder.Path, Path.GetFileNameWithoutExtension(fileName) + ".*.json").Where(path => Path.GetFileName(path) != fileName)];

    [Theory]
    [MemberData(nameof(Lists))]
    public void TwoWindows_KeepBothItems(string kind)
    {
        var first = Open(kind);
        var second = Open(kind);

        Assert.Equal("", first.Save("One"));
        Assert.Equal("", second.Save("Two"));

        Assert.Equal(["One", "Two"], Open(kind).Names());
        Assert.Equal(["One", "Two"], second.Names());

        Assert.Equal("", first.Delete("Two"));
        Assert.Equal(["One"], Open(kind).Names());
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void ALockedFile_RefusesTheChangeWithASentence_AndKeepsItsContent(string kind)
    {
        Assert.Equal("", Open(kind).Save("One"));
        var store = Open(kind);
        string path = PathOf(store.FileName);
        string before = File.ReadAllText(path);

        using (LockAgainstReading(path))
        {
            Assert.NotEqual("", store.Save("Two"));
        }

        using (LockAgainstWriting(path))
        {
            Assert.NotEqual("", store.Save("Two"));
            Assert.NotEqual("", store.Delete("One"));
        }

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal(["One"], store.Names());
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void AFileLockedAtTheStart_KeepsItsItemsOnTheNextSave(string kind)
    {
        var first = Open(kind);
        Assert.Equal("", first.Save("One"));
        NamedList store;
        using (LockAgainstReading(PathOf(first.FileName)))
        {
            store = Open(kind);
        }

        Assert.Equal("", store.Save("Two"));

        Assert.Equal(["One", "Two"], Open(kind).Names());
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void ADamagedOrNewerFile_IsKeptAsACopyBeforeItIsReplaced(string kind)
    {
        foreach (string content in new[] { Damaged, Newer })
        {
            var store = Open(kind);
            File.WriteAllText(PathOf(store.FileName), content);

            Assert.Equal("", store.Save("One"));

            Assert.Contains(CopiesOf(store.FileName), copy => File.ReadAllText(copy) == content);
            Assert.Equal(["One"], Open(kind).Names());
        }
    }

    [Fact]
    public void ToolSettings_OfTwoWindows_KeepBothTools()
    {
        var first = new ToolSettingsStore(folder.Path);
        var second = new ToolSettingsStore(folder.Path);

        first.Save("one", new ToolValues().With("a", "1"));
        second.Save("two", new ToolValues().With("b", "2"));

        var reopened = new ToolSettingsStore(folder.Path);
        Assert.Equal("1", reopened.Load("one")!.Text("a"));
        Assert.Equal("2", reopened.Load("two")!.Text("b"));
    }

    [Fact]
    public void ToolSettings_ALockedFileIsNotWrittenOver_AndADamagedOneIsKept()
    {
        new ToolSettingsStore(folder.Path).Save("one", new ToolValues().With("a", "1"));
        string path = PathOf("tool-settings.json");
        string before = File.ReadAllText(path);
        var store = new ToolSettingsStore(folder.Path);

        using (LockAgainstReading(path))
        {
            store.Save("two", new ToolValues().With("b", "2"));
        }

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal("2", store.Load("two")!.Text("b"));

        File.WriteAllText(path, Damaged);
        store.Save("two", new ToolValues().With("b", "2"));
        Assert.Contains(CopiesOf("tool-settings.json"), copy => File.ReadAllText(copy) == Damaged);
    }

    /// <summary>The four lists that hold an entry per song file: how to save one for a song, and whether a song has one.</summary>
    private sealed record SongList(string FileName, Action<string> Save, Func<string, bool> Has);

    public static TheoryData<string> SongLists => ["parts", "ranges", "colours", "audio"];

    private static Score Song() => TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" :4 3.6 5.6 7.6 8.6 |");

    private SongList OpenSongList(string kind)
    {
        var score = Song();
        switch (kind)
        {
            case "parts":
                Assert.Equal("", SongParts.Add(score, "Lead part", out var part));
                part!.Tracks.Add(score.Tracks[0]);
                var parts = new PartStore(folder.Path);
                return new("song-parts.json", path => parts.Save(path, score), path => Reload(reopened => parts.Load(path, reopened), reopened => SongParts.Of(reopened).Count > 0));
            case "ranges":
                TrackRanges.Set(score.Tracks[0], new PitchRange(40, 80));
                var ranges = new TrackRangeStore(folder.Path);
                return new("track-ranges.json", path => ranges.Save(path, score), path => Reload(reopened => ranges.Load(path, reopened), reopened => TrackRanges.Custom(reopened.Tracks[0]) is not null));
            case "colours":
                TrackColours.Set(score.Tracks[0], 3);
                var colours = new TrackColourStore(folder.Path);
                return new("track-colours.json", path => colours.Save(path, score), path => Reload(reopened => colours.Load(path, reopened), reopened => TrackColours.Of(reopened.Tracks[0]) is not null));
            default:
                var audio = new BackingAudioStore(folder.Path);
                return new("backing-audio.json", path => audio.Save(path, @"C:\Music\a.mp3", 1.5), path => audio.Load(path) is not null);
        }
    }

    private static bool Reload(Action<Score> load, Func<Score, bool> has)
    {
        var reopened = Song();
        load(reopened);
        return has(reopened);
    }

    [Theory]
    [MemberData(nameof(SongLists))]
    public void ASongList_KeepsTheOtherSongs_WhenItsFileIsLockedOrDamaged(string kind)
    {
        var list = OpenSongList(kind);
        string firstSong = PathOf("first.gp");
        string secondSong = PathOf("second.gp");
        list.Save(firstSong);
        string path = PathOf(list.FileName);
        string before = File.ReadAllText(path);

        using (LockAgainstReading(path))
        {
            list.Save(secondSong);
        }

        Assert.Equal(before, File.ReadAllText(path));
        Assert.True(list.Has(firstSong));

        string damaged = before + "x";
        File.WriteAllText(path, damaged);
        list.Save(secondSong);

        Assert.Contains(CopiesOf(list.FileName), copy => File.ReadAllText(copy) == damaged);
        Assert.True(list.Has(secondSong));
    }
}

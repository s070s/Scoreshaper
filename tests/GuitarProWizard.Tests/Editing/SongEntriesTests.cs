using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What the four files kept beside settings.json hold for a song goes with a rename and a delete of the song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SongEntriesTests : IDisposable
{
    private readonly TempFolder folder = new("songentries");

    public void Dispose() => folder.Dispose();

    public static TheoryData<string> Stores => new() { "parts", "ranges", "colours", "audio" };

    private string SongPath(string name) => Path.Combine(folder.Path, name);

    private static Score Song() => TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 |");

    // Keeps a value (1 to 7) for the song in the named store.
    private void Keep(string store, string path, int value)
    {
        var score = Song();
        switch (store)
        {
            case "parts":
                Assert.Equal("", SongParts.Add(score, $"Part {value}", out var part));
                part!.Tracks.Clear();
                part.Tracks.Add(score.Tracks[0]);
                new PartStore(folder.Path).Save(path, score);
                break;
            case "ranges":
                TrackRanges.Set(score.Tracks[0], new PitchRange(40 + value, 80));
                new TrackRangeStore(folder.Path).Save(path, score);
                break;
            case "colours":
                TrackColours.Set(score.Tracks[0], value);
                new TrackColourStore(folder.Path).Save(path, score);
                break;
            default:
                new BackingAudioStore(folder.Path).Save(path, @"C:\Music\band.mp3", value);
                break;
        }
    }

    // The value kept for the song in the named store, or "" when it has none.
    private string Kept(string store, string path)
    {
        var score = Song();
        switch (store)
        {
            case "parts":
                new PartStore(folder.Path).Load(path, score);
                return SongParts.Of(score).Select(part => part.Name.Replace("Part ", "")).FirstOrDefault() ?? "";
            case "ranges":
                new TrackRangeStore(folder.Path).Load(path, score);
                return TrackRanges.Custom(score.Tracks[0]) is { } range ? $"{range.Low - 40}" : "";
            case "colours":
                new TrackColourStore(folder.Path).Load(path, score);
                return $"{TrackColours.Of(score.Tracks[0])}";
            default:
                return $"{new BackingAudioStore(folder.Path).Load(path)?.OffsetSeconds}";
        }
    }

    private void Rename(string store, string oldPath, string newPath)
    {
        Action<string, string> rename = store switch
        {
            "parts" => new PartStore(folder.Path).Rename,
            "ranges" => new TrackRangeStore(folder.Path).Rename,
            "colours" => new TrackColourStore(folder.Path).Rename,
            _ => new BackingAudioStore(folder.Path).Rename,
        };
        rename(oldPath, newPath);
    }

    private void Remove(string store, string path)
    {
        Action<string> remove = store switch
        {
            "parts" => new PartStore(folder.Path).Remove,
            "ranges" => new TrackRangeStore(folder.Path).Remove,
            "colours" => new TrackColourStore(folder.Path).Remove,
            _ => new BackingAudioStore(folder.Path).Remove,
        };
        remove(path);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void Rename_LeavesTheEntryUnderTheNewPathOnly(string store)
    {
        Keep(store, SongPath("a.gp"), 3);

        Rename(store, SongPath("a.gp"), SongPath("b.gp"));

        Assert.Equal(("", "3"), (Kept(store, SongPath("a.gp")), Kept(store, SongPath("b.gp"))));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void Rename_OverASongThatHadAnEntry_NeverGivesTheRenamedSongThatEntry(string store)
    {
        Keep(store, SongPath("a.gp"), 3);
        Keep(store, SongPath("b.gp"), 5);
        Keep(store, SongPath("c.gp"), 6);

        Rename(store, SongPath("a.gp"), SongPath("b.gp"));
        // A song with nothing kept takes over the name of one that had something.
        Rename(store, SongPath("d.gp"), SongPath("c.gp"));

        Assert.Equal(("3", ""), (Kept(store, SongPath("b.gp")), Kept(store, SongPath("c.gp"))));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void Rename_ThatOnlyChangesTheCase_KeepsTheEntry(string store)
    {
        Keep(store, SongPath("a.gp"), 3);

        Rename(store, SongPath("a.gp"), SongPath("A.GP"));

        Assert.Equal("3", Kept(store, SongPath("A.GP")));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public void Remove_ForgetsTheEntryOfThatSongOnly(string store)
    {
        Keep(store, SongPath("a.gp"), 3);
        Keep(store, SongPath("b.gp"), 5);

        Remove(store, SongPath("a.gp"));

        Assert.Equal(("", "5"), (Kept(store, SongPath("a.gp")), Kept(store, SongPath("b.gp"))));
    }

    [Fact]
    public void Rename_WhileTheFileIsOpenElsewhere_LeavesTheEntryWhereItWas()
    {
        Keep("audio", SongPath("a.gp"), 3);
        using (new FileStream(SongPath("backing-audio.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Rename("audio", SongPath("a.gp"), SongPath("b.gp"));
        }

        Assert.Equal("3", Kept("audio", SongPath("a.gp")));
    }
}

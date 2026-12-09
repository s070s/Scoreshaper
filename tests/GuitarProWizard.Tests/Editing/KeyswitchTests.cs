using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public sealed class KeyswitchTests : IDisposable
{
    // Four notes with a technique each (palm mute, staccato, ghost) and a plain one.
    internal const string Techniques = "\\title \"K\" . \\track \"Guitar\" \\instrument 25 :4 3.6 {pm} 5.6 {st} 7.6 {g} 8.6 |";

    private readonly TempFolder folder = new("keyswitch");

    public void Dispose() => folder.Dispose();

    internal static KeyswitchMap Map(string text, int lead = KeyswitchMap.DefaultLeadTicks) =>
        KeyswitchMap.TryParse(text, lead, out var map, out string error) ? map : throw new ArgumentException(error);

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Fact]
    public void Map_TextRoundTrips_InTheOrderOfTheTechniques_AndEachNoteTakesTheFirstTechniqueItHas()
    {
        var map = Map("staccato=D1, Palm Mute=c1", 20);

        Assert.Equal("Palm Mute=C1, Staccato=D1", map.Text);
        Assert.Equal(20, map.LeadTicks);
        Assert.Equal([(NoteTechnique.PalmMute, 24), (NoteTechnique.Staccato, 26)], map.Entries);
        var notes = Open(Techniques).Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Notes[0]).ToList();
        Assert.Equal([24, 26, null, null], notes.Select(map.PitchFor));
    }

    [Theory]
    [InlineData("Palm Mute", 11, "\"Palm Mute\": write a technique and a note")]
    [InlineData("Banjo=C1", 11, "\"Banjo=C1\": write a technique and a note")]
    [InlineData("Slide=H9", 11, "\"Slide=H9\": write a technique and a note")]
    [InlineData("Slide=C1, slide=D1", 11, "Slide is in the map twice.")]
    [InlineData("Slide=C1", 1, "The lead time is 2 to 960 ticks.")]
    public void Map_ABadTextOrLeadSaysWhy(string text, int lead, string start)
    {
        Assert.False(KeyswitchMap.TryParse(text, lead, out _, out string error));
        Assert.StartsWith(start, error);
    }

    [Fact]
    public void SetCommand_GivesTheTrackTheMap_UndoAndRedoGoBack_ARepeatOrADrumTrackIsRefused()
    {
        var screen = Open(Techniques);
        var before = EditTestHelper.SavedContent(screen.Score);
        var map = Map("Palm Mute=C1");

        Assert.True(screen.Apply(new SetKeyswitchMapCommand(0, map)).Success);
        Assert.Same(map, KeyswitchMaps.Of(screen.Score.Tracks[0]));
        Assert.Equal("The track already has this keyswitch map.", screen.Apply(new SetKeyswitchMapCommand(0, Map("Palm Mute=C1"))).Message);

        Assert.True(screen.Undo().Success);
        Assert.Null(KeyswitchMaps.Of(screen.Score.Tracks[0]));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Same(map, KeyswitchMaps.Of(screen.Score.Tracks[0]));

        var drums = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 |");
        Assert.Equal("A drum track has no keyswitches.", drums.Apply(new SetKeyswitchMapCommand(0, map)).Message);
    }

    [Fact]
    public void Store_SavedMapsRoundTripThroughTheFile_RenameAndDeleteKeepTheOthers()
    {
        var store = new KeyswitchMapStore(folder.Path);
        Assert.Equal("", store.Save("Guitar library", Map("Palm Mute=C1, Staccato=D1", 20)));
        Assert.Equal("", store.Save("Other", Map("Slide=E1")));
        Assert.Equal("", store.Save("Third", Map("Bend=F1")));

        var reopened = new KeyswitchMapStore(folder.Path);
        Assert.Equal(["Guitar library", "Other", "Third"], reopened.Names);
        Assert.Equal(("Palm Mute=C1, Staccato=D1", 20), (reopened.Find("GUITAR LIBRARY")!.Text, reopened.Find("Guitar library")!.LeadTicks));

        Assert.Equal("", reopened.Rename("Other", "Slides"));
        Assert.Equal("A map called third is already saved.", reopened.Rename("Slides", "third"));
        Assert.Equal("", reopened.Delete("Third"));
        Assert.Equal("There is no saved map called Third.", reopened.Delete("Third"));
        Assert.Equal(["Guitar library", "Slides"], new KeyswitchMapStore(folder.Path).Names);
        Assert.Equal("Give the map a name of 1 to 40 letters.", reopened.Save(" ", Map("Bend=F1")));
    }
}

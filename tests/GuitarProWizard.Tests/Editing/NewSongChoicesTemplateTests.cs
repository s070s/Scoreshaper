using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-TEMPLATES: the four ready templates of New song's Start from list: each one's tracks, sounds, tunings and written file; key, time and tempo from the boxes; the last one used is the default.</summary>
[Collection(AlphaTabCollection.Name)]
public class NewSongChoicesTemplateTests
{
    private static readonly int[] StandardGuitar = [40, 45, 50, 55, 59, 64];
    private static readonly int[] StandardBass = [28, 33, 38, 43];

    private static SongTemplate Template(string name) => SongTemplates.BuiltIn.Single(template => template.Name == name);

    private static Score Create(string name, string title = "Idea") => EditorSongs.CreateEmpty(title, template: Template(name)).Song!.Score;

    [Fact]
    public void TheListHasFourTemplates_InTheOrderOfTheStartFromList()
    {
        Assert.Equal(["Guitar and bass", "Band", "Piano", "Drums"], SongTemplates.BuiltIn.Select(template => template.Name));
        Assert.All(SongTemplates.BuiltIn, template => Assert.False(template.IsOwn));
    }

    [Theory]
    [InlineData("Guitar and bass", new[] { "Guitar", "Bass" }, new[] { 25, 33 })]
    [InlineData("Band", new[] { "Guitar", "Bass", "Piano", "Drums" }, new[] { 27, 33, 0, 0 })]
    [InlineData("Piano", new[] { "Piano" }, new[] { 0 })]
    [InlineData("Drums", new[] { "Drums" }, new[] { 0 })]
    public void ATemplate_MakesItsTracksInOrder_WithTheirSounds_AndOnlyThoseTracks(string name, string[] trackNames, int[] programs)
    {
        var score = Create(name);

        Assert.Equal(trackNames, score.Tracks.Select(track => track.Name));
        Assert.Equal(programs, score.Tracks.Select(track => (int)track.PlaybackInfo.Program));
        Assert.Equal(trackNames.Length, Template(name).Tracks.Count);
    }

    [Fact]
    public void EverySoundOfATemplate_IsOneOfTheAddTrackSoundList_AndFitsItsFamily()
    {
        var sounds = AddTrackChoices.Lines(withDrums: true).Select(line => line.Choice).ToList();

        foreach (var track in SongTemplates.BuiltIn.SelectMany(template => template.Tracks))
        {
            Assert.Contains(sounds, sound => sound.Family == track.Family && sound.Program == track.Program);
            Assert.True(track.Family == InstrumentFamily.Drums || InstrumentFamilies.OfProgram(track.Program) == track.Family);
        }
    }

    [Fact]
    public void TheGuitarAndBassTracks_AreTunedStandard_OnEveryTemplate_AndOnlyTheyHaveStrings()
    {
        foreach (string name in new[] { "Guitar and bass", "Band" })
        {
            var score = Create(name);

            Assert.Equal(StandardGuitar, Tunings.LowToHigh(score.Tracks[0].Staves[0]));
            Assert.Equal(StandardBass, Tunings.LowToHigh(score.Tracks[1].Staves[0]));
            Assert.All(score.Tracks.Take(2), track => Assert.True(track.Staves[0].ShowTablature));
        }

        Assert.All(Create("Piano").Tracks.Concat(Create("Drums").Tracks), track => Assert.False(track.Staves[0].IsStringed));
    }

    [Fact]
    public void TheDrumTrackOfABand_PlaysOnTheDrumChannel_AndTheOtherTracksOnTheirOwnPairsOfChannels()
    {
        var score = Create("Band");

        Assert.Equal([(0, 1), (2, 3), (4, 5), (9, 9)], score.Tracks.Select(track => ((int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel)));
        Assert.True(score.Tracks[3].IsPercussion);
        Assert.Equal((0, 1), ((int)Create("Guitar and bass").Tracks[0].PlaybackInfo.PrimaryChannel, (int)Create("Guitar and bass").Tracks[0].PlaybackInfo.SecondaryChannel));
    }

    [Theory]
    [InlineData("Guitar and bass")]
    [InlineData("Band")]
    [InlineData("Piano")]
    [InlineData("Drums")]
    public void TheWrittenFile_ReadsBackWithTheSameTracksSoundsAndTunings_AndTheKeyTimeAndTempoOfTheBoxes(string name)
    {
        var template = Template(name);
        var made = EditorSongs.CreateEmpty("Idea", key: new MusicalKey(KeyNames.ClassOfSignature(-3), -3), isMinor: true, beats: 6, unit: 8, tempo: 93, transcriber: "Me", copyright: "(c) Me", pickup: 0, template: template);
        Assert.NotNull(made.Song);

        var reopened = TestSongs.RoundTrip(made.Song.Score);

        Assert.Equal(template.Tracks.Select(track => track.Name), reopened.Tracks.Select(track => track.Name));
        Assert.Equal(template.Tracks.Select(track => track.Family == InstrumentFamily.Drums ? 0 : track.Program), reopened.Tracks.Select(track => (int)track.PlaybackInfo.Program));
        Assert.Equal(template.Tracks.Select(track => track.Family == InstrumentFamily.Drums), reopened.Tracks.Select(track => track.IsPercussion));
        Assert.Equal(template.Tracks.Select(track => track.Tuning), reopened.Tracks.Select(track => track.Staves[0].IsStringed ? (IReadOnlyList<int>)Tunings.LowToHigh(track.Staves[0]) : null), new TuningComparer());
        Assert.Equal((6, 8), ((int)reopened.MasterBars[0].TimeSignatureNumerator, (int)reopened.MasterBars[0].TimeSignatureDenominator));
        Assert.Equal(93.0, reopened.Tempo);
        Assert.Equal((-3, true), ((int)reopened.MasterBars[0].KeySignature, reopened.MasterBars[0].KeySignatureType == KeySignatureType.Minor));
        Assert.Equal(("Me", "(c) Me"), (reopened.Tab, reopened.Copyright));
        Assert.Single(reopened.MasterBars);
    }

    private sealed class TuningComparer : IEqualityComparer<IReadOnlyList<int>?>
    {
        public bool Equals(IReadOnlyList<int>? first, IReadOnlyList<int>? second) => first is null ? second is null : second is not null && first.SequenceEqual(second);

        public int GetHashCode(IReadOnlyList<int>? tuning) => tuning?.Count ?? 0;
    }

    [Fact]
    public void NoTemplate_GivesTheOldOneTrackGuitarSong()
    {
        var score = EditorSongs.CreateEmpty("Idea").Song!.Score;

        Assert.Equal(["Guitar"], score.Tracks.Select(track => track.Name));
        Assert.Equal(25, (int)score.Tracks[0].PlaybackInfo.Program);
        Assert.Equal((0, 1), ((int)score.Tracks[0].PlaybackInfo.PrimaryChannel, (int)score.Tracks[0].PlaybackInfo.SecondaryChannel));
    }

    [Fact]
    public void ATemplateWithoutATrack_IsRefusedInAPlainSentence()
    {
        var result = EditorSongs.CreateEmpty("Idea", template: new SongTemplate("Empty", []));

        Assert.Null(result.Song);
        Assert.Equal("The template has no track.", result.Message);
    }

    [Theory]
    [InlineData("Band live", "band LIVE", "Band 2027")]
    [InlineData("Band live", "Other", "Band live")]
    [InlineData("", "Other", "")]
    public void ARenameMovesTheRememberedName_OnlyForTheRememberedTemplate(string remembered, string renamed, string expected) =>
        Assert.Equal(expected, SongTemplates.RememberedName(remembered, renamed, "Band 2027"));

    [Fact]
    public void TheLastTemplateUsed_IsTheDefault_AndAnUnknownOrEmptyNameStartsOnTheFirst()
    {
        var all = SongTemplates.BuiltIn;

        Assert.Equal("Piano", SongTemplates.Choose(all, "Piano").Name);
        Assert.Equal("Band", SongTemplates.Choose(all, "band").Name);
        Assert.Equal("Guitar and bass", SongTemplates.Choose(all, "").Name);
        Assert.Equal("Guitar and bass", SongTemplates.Choose(all, "Gone").Name);
    }

    [Fact]
    public void TheLastTemplateUsed_IsKeptInTheSettingsFile_AndAnOldFileLoadsItEmpty()
    {
        using var temp = new TempFolder("newsong-template");
        var settings = new WizardSettings();
        settings.Editor.NewSongTemplate = "Drums";

        new SettingsStore(temp.Path).SaveLast(settings);

        Assert.Equal("Drums", new SettingsStore(temp.Path).LoadLast().Editor.NewSongTemplate);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Editor\": { \"PlayLoops\": true } }");
        Assert.Equal("", new SettingsStore(temp.Path).LoadLast().Editor.NewSongTemplate);
    }

    [Fact]
    public void ATemplateDescribesItsTracksAndSounds_ForTheLineUnderTheList()
    {
        Assert.Equal("Guitar: Acoustic guitar (steel). Bass: Electric bass (finger).", Template("Guitar and bass").Description);
        Assert.Equal("Drums: drums.", Template("Drums").Description);
    }
}

using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ED4-TEMPLATES-OWN: File, Save as template… keeps the tracks only as .gp files in a folder next to the settings file; they are listed after the four ready ones, and Rename and Delete (Recycle Bin) change the file.</summary>
[Collection(AlphaTabCollection.Name)]
public class EditorFilesTemplateTests
{
    private const string BandSong = "\\title \"Song\" . \\track \"Lead\" \\instrument 27 \\tuning D4 A3 F3 C3 G2 D2 :4 3.6 5.6 7.6 8.6 | 0.6 r r r | " +
        "\\track \"Low\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 5.4 r | r r r r | \\track \"Keys\" \\instrument 0 :4 c4 d4 e4 f4 | r r r r |";

    private static TemplateStore StoreIn(TempFolder folder, bool isDemo = false) =>
        new(folder.Path, new SongFiles(moveToRecycleBin: RecycleFake, hasRecycleBin: _ => true, isDemo: false), isDemo);

    private static string RecycleFake(string path)
    {
        File.Delete(path);
        return "";
    }

    private static Score Song(string alphaTex = BandSong) => TestSongs.FromAlphaTex(alphaTex);

    [Fact]
    public void ASavedTemplate_IsAGpFile_InATemplatesFolderNextToTheSettingsFile()
    {
        using var folder = new TempFolder("templates-folder");
        var store = StoreIn(folder);

        Assert.Equal("", store.Save("My band", Song()));

        Assert.Equal(Path.Combine(folder.Path, "templates"), store.Folder);
        Assert.Equal([Path.Combine(folder.Path, "templates", "My band.gp")], Directory.GetFiles(store.Folder));
    }

    [Fact]
    public void ASavedTemplate_IsListedAfterTheFourReadyOnes_WithTheTracksSoundsAndTuningsOfTheSong()
    {
        using var folder = new TempFolder("templates-list");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("My band", Song()));

        var all = store.All();

        Assert.Equal(["Guitar and bass", "Band", "Piano", "Drums", "My band"], all.Select(template => template.Name));
        var own = all[4];
        Assert.True(own.IsOwn);
        Assert.Equal(["Lead", "Low", "Keys"], own.Tracks.Select(track => track.Name));
        Assert.Equal([27, 33, 0], own.Tracks.Select(track => track.Program));
        Assert.Equal([InstrumentFamily.Guitars, InstrumentFamily.Bass, InstrumentFamily.Keys], own.Tracks.Select(track => track.Family));
        Assert.Equal([38, 43, 48, 53, 57, 62], own.Tracks[0].Tuning!);
        Assert.Equal([28, 33, 38, 43], own.Tracks[1].Tuning!);
        Assert.Null(own.Tracks[2].Tuning);
    }

    [Fact]
    public void ASongMadeFromASavedTemplate_HasTheSameTracks_AndNoMusic_AndTheNewSongBoxesKeyTimeAndTempo()
    {
        using var folder = new TempFolder("templates-song");
        var store = StoreIn(folder);
        var source = Song();
        Assert.Equal("", store.Save("My band", source));
        var template = store.Own().Single();

        var made = EditorSongs.CreateEmpty("New", key: new MusicalKey(KeyNames.ClassOfSignature(2), 2), beats: 3, unit: 4, tempo: 88, template: template).Song!.Score;

        Assert.Equal(source.Tracks.Select(track => track.Name), made.Tracks.Select(track => track.Name));
        Assert.Equal(source.Tracks.Select(track => (int)track.PlaybackInfo.Program), made.Tracks.Select(track => (int)track.PlaybackInfo.Program));
        Assert.Equal(source.Tracks.Select(track => Tunings.LowToHigh(track.Staves[0])).Take(2), made.Tracks.Select(track => Tunings.LowToHigh(track.Staves[0])).Take(2));
        Assert.Empty(made.Tracks.SelectMany(track => track.Staves[0].Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes));
        Assert.Single(made.MasterBars);
        Assert.Equal((3, 4, 88.0), ((int)made.MasterBars[0].TimeSignatureNumerator, (int)made.MasterBars[0].TimeSignatureDenominator, made.Tempo));
        Assert.Equal(2, (int)made.MasterBars[0].KeySignature);
    }

    [Fact]
    public void TheFileOfATemplate_HoldsTheTracksOnly_NoNotesOfTheSong()
    {
        using var folder = new TempFolder("templates-empty");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("My band", Song()));

        var file = TestSongs.RoundTrip(Song()); // the song itself has notes
        var kept = GuitarProWizard.Core.Loading.ScoreReader.Load(File.ReadAllBytes(store.Own().Single().FilePath));

        Assert.NotEmpty(file.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes));
        Assert.Empty(kept.Tracks.SelectMany(track => track.Staves[0].Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes));
        Assert.Equal(3, kept.Tracks.Count);
    }

    [Fact]
    public void TheSavedTemplates_AreListedByName_AndAFileThatIsNotASongIsLeftOut()
    {
        using var folder = new TempFolder("templates-order");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("Zebra", Song()));
        Assert.Equal("", store.Save("alpha", Song()));
        File.WriteAllText(Path.Combine(store.Folder, "broken.gp"), "not a song");

        Assert.Equal(["alpha", "Zebra"], store.Own().Select(template => template.Name));
    }

    [Fact]
    public void NoTemplatesFolderYet_MeansNoSavedTemplates_AndTheFourReadyOnesStay()
    {
        using var folder = new TempFolder("templates-none");
        var store = StoreIn(folder);

        Assert.Empty(store.Own());
        Assert.Equal(4, store.All().Count);
        Assert.False(Directory.Exists(store.Folder));
    }

    [Theory]
    [InlineData("", "Type a name for the template.")]
    [InlineData("   ", "Type a name for the template.")]
    [InlineData("Band", "\"Band\" is the name of a ready template. Type another name.")]
    [InlineData(" piano ", "\"piano\" is the name of a ready template. Type another name.")]
    public void ANameThatDoesNot_Do_IsRefusedInAPlainSentence_AndNothingIsWritten(string name, string sentence)
    {
        using var folder = new TempFolder("templates-names");
        var store = StoreIn(folder);

        Assert.Equal(sentence, store.Save(name, Song()));

        Assert.False(Directory.Exists(store.Folder));
    }

    [Fact]
    public void ANameWithACharacterAFileNameCannotHave_OrAWindowsName_IsRefused()
    {
        using var folder = new TempFolder("templates-chars");
        var store = StoreIn(folder);

        Assert.StartsWith("A name cannot have these characters", store.Save("a/b", Song()));
        Assert.Contains("is a name Windows keeps for itself", store.Save("CON", Song()));
        Assert.False(Directory.Exists(store.Folder));
    }

    [Fact]
    public void ANameThatIsSavedAlready_IsRefused_AndTheOldFileStaysAsItWas()
    {
        using var folder = new TempFolder("templates-twice");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("My band", Song()));
        byte[] before = File.ReadAllBytes(store.Own().Single().FilePath);

        string problem = store.Save("my BAND", Song("\\title \"S\" . \\track \"One\" :4 r r r r |"));

        Assert.Equal("A template named \"my BAND\" is saved already. Type another name, or rename or delete that one.", problem);
        Assert.Equal(before, File.ReadAllBytes(store.Own().Single().FilePath));
    }

    [Fact]
    public void TheDemo_SavesNoTemplate()
    {
        using var folder = new TempFolder("templates-demo");
        var store = StoreIn(folder, isDemo: true);

        Assert.Equal(TemplateStore.DemoMessage, store.Save("My band", Song()));

        Assert.False(Directory.Exists(store.Folder));
    }

    [Fact]
    public void AStringsTrackWithSixStrings_IsKeptAsAStringsTrackWithoutStrings()
    {
        using var folder = new TempFolder("templates-strings");
        var store = StoreIn(folder);

        Assert.Equal("", store.Save("Odd", Song("\\title \"S\" . \\track \"Odd\" \\instrument 48 \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r |")));
        var made = EditorSongs.CreateEmpty("New", template: store.Own().Single()).Song!.Score.Tracks.Single();

        Assert.Equal(("Odd", 48, false), (made.Name, (int)made.PlaybackInfo.Program, made.Staves[0].IsStringed));
    }

    [Fact]
    public void ASongWithAKeyboardOnStringsAndABanjo_IsSaved_AndOnlyTheStringInstrumentsKeepTheirTunings()
    {
        using var folder = new TempFolder("templates-lineup");
        var store = StoreIn(folder);
        var source = Song("\\title \"S\" . \\track \"Lead\" \\instrument 27 \\tuning D#4 A#3 F#3 C#3 G#2 D#2 :4 3.6 r r r | " +
            "\\track \"Keys\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :4 0.1 r r r | \\track \"Banjo\" \\instrument 105 \\tuning D4 B3 G3 D3 G4 :4 0.1 r r r | " +
            "\\track \"Low\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 r r r | \\track \"Drums\" \\instrument percussion :4 36 38 r r |");

        Assert.Equal("", store.Save("Line-up", source));
        var made = EditorSongs.CreateEmpty("New", template: store.Own().Single()).Song!.Score;

        Assert.Equal(["Lead", "Keys", "Banjo", "Low", "Drums"], made.Tracks.Select(track => track.Name));
        Assert.Equal([27, 0, 105, 33], made.Tracks.Take(4).Select(track => (int)track.PlaybackInfo.Program));
        Assert.True(made.Tracks[4].IsPercussion);
        Assert.False(made.Tracks[1].Staves[0].IsStringed);
        foreach (int index in new[] { 0, 2, 3 })
        {
            Assert.Equal(Tunings.LowToHigh(source.Tracks[index].Staves[0]), Tunings.LowToHigh(made.Tracks[index].Staves[0]));
        }

        Assert.Equal(5, made.Tracks[2].Staves[0].Tuning.Count);
        Assert.All(made.Tracks, track => Assert.Single(track.Staves));
    }

    [Fact]
    public void ACapoAndASecondStaff_ComeBackInTheNewSong()
    {
        using var folder = new TempFolder("templates-capo");
        var store = StoreIn(folder);
        var source = Song("\\title \"S\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 r r | \\track \"Guitar\" \\instrument 25 \\tuning E4 B3 G3 D3 A2 E2 :4 3.6 r r r | " +
            "\\track \"Grand\" \\instrument 0 \\staff{score} \\tuning E4 B3 G3 D3 A2 E2 :4 0.1 r r r | \\staff{score} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r |");
        Assert.True(new SetStavesCommand(0, true).Apply(source).Success);
        source.Tracks[1].Staves[0].Capo = 2;

        Assert.Equal("", store.Save("Duo", source));
        var key = new MusicalKey(KeyNames.ClassOfSignature(2), 2);
        var made = EditorSongs.CreateEmpty("New", key: key, beats: 3, unit: 4, template: store.Own().Single()).Song!.Score;

        Assert.Equal([2, 1, 2], made.Tracks.Select(track => track.Staves.Count));
        Assert.Equal(2, (int)made.Tracks[1].Staves[0].Capo);
        Assert.Equal(Tunings.LowToHigh(source.Tracks[1].Staves[0]), Tunings.LowToHigh(made.Tracks[1].Staves[0]));
        AssertEmptyBassStaff(made.Tracks[0]);
        AssertEmptyBassStaff(made.Tracks[2]);
    }

    [Fact]
    public void ATwoStaffTrackThatIsNoKeyboard_KeepsBothStaves()
    {
        using var folder = new TempFolder("templates-two-staves");
        var store = StoreIn(folder);
        var source = Song("\\title \"S\" . \\track \"Brass\" \\instrument 0 :4 c5 c3 r r | \\track \"Lead\" \\instrument 0 :4 c5 c3 r r |");
        Assert.True(new SetStavesCommand(0, true).Apply(source).Success);
        Assert.True(new SetStavesCommand(1, true).Apply(source).Success);
        source.Tracks[0].PlaybackInfo.Program = 62;
        source.Tracks[1].PlaybackInfo.Program = 86;

        Assert.Equal("", store.Save("Synths", source));
        var made = EditorSongs.CreateEmpty("New", template: store.Own().Single()).Song!.Score;

        Assert.Equal([62, 86], made.Tracks.Select(track => (int)track.PlaybackInfo.Program));
        Assert.All(made.Tracks, AssertEmptyBassStaff);
    }

    private static void AssertEmptyBassStaff(Track track)
    {
        Assert.Equal(2, track.Staves.Count);
        var bars = track.Staves[1].Bars;
        Assert.All(bars, bar => Assert.Equal(Clef.F4, bar.Clef));
        Assert.All(bars, bar => Assert.NotEmpty(bar.Voices[0].Beats));
        Assert.DoesNotContain(bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats), beat => beat.Notes.Count > 0);
    }

    [Fact]
    public void ATemplateFileSavedByAnOlderVersion_StillOpens_WithoutCapoOrSecondStaff()
    {
        using var folder = new TempFolder("templates-older");
        var store = StoreIn(folder);
        var older = Song("\\title \"Old\" . \\track \"Guitar\" \\instrument 25 \\tuning E4 B3 G3 D3 A2 E2 :1 r | \\track \"Piano\" \\instrument 0 :1 r |");
        Directory.CreateDirectory(store.Folder);
        File.WriteAllBytes(Path.Combine(store.Folder, "Old.gp"), GuitarProWriter.ToBytes(older));

        var made = EditorSongs.CreateEmpty("New", template: store.Own().Single()).Song!.Score;

        Assert.Equal(["Guitar", "Piano"], made.Tracks.Select(track => track.Name));
        Assert.All(made.Tracks, track => Assert.Single(track.Staves));
        Assert.Equal(0, (int)made.Tracks[0].Staves[0].Capo);
    }

    [Fact]
    public void TheFourReadyTemplates_GiveOneStaffPerTrack_AndNoCapo()
    {
        foreach (var template in SongTemplates.BuiltIn)
        {
            var made = EditorSongs.CreateEmpty("New", template: template).Song!.Score;

            Assert.All(made.Tracks, track => Assert.Single(track.Staves));
            Assert.All(made.Tracks, track => Assert.Equal(0, (int)track.Staves[0].Capo));
        }
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(15)]
    public void ATemplateWithManyPitchedTracksAndDrums_IsSaved_AndItsNewSongSharesNoChannel(int pitched)
    {
        using var folder = new TempFolder("templates-many");
        var store = StoreIn(folder);
        var tracks = Enumerable.Range(1, pitched).Select(number => $"\\track \"P{number}\" \\instrument 0 :4 c4 r r r |")
            .Append("\\track \"Drums\" \\instrument percussion :4 36 r r r |");

        Assert.Equal("", store.Save("Big", Song("\\title \"S\" . " + string.Join(" ", tracks))));
        var made = EditorSongs.CreateEmpty("New", template: store.Own().Single()).Song!.Score;

        Assert.Equal(pitched + 1, made.Tracks.Count);
        var used = made.Tracks.SelectMany(track => new[] { (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel }.Distinct()).ToList();
        Assert.Equal(used.Distinct(), used);
    }

    [Fact]
    public void ATemplateWithSixteenPitchedTracks_GivesTheSentence_AndWritesNoFile()
    {
        using var folder = new TempFolder("templates-too-many");
        var store = StoreIn(folder);
        var tracks = Enumerable.Range(1, 16).Select(number => $"\\track \"P{number}\" \\instrument 0 :4 c4 r r r |");

        string problem = store.Save("Huge", Song("\\title \"S\" . " + string.Join(" ", tracks)));

        Assert.Equal("There is no free sound channel left for another track with notes; drum tracks can still be added.", problem);
        Assert.False(Directory.Exists(store.Folder));
    }

    [Fact]
    public void ADrumTrack_IsKeptAsADrumTrack()
    {
        using var folder = new TempFolder("templates-drums");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("Kit", Song("\\title \"S\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |")));

        var made = EditorSongs.CreateEmpty("New", template: store.Own().Single()).Song!.Score;

        Assert.True(made.Tracks.Single().IsPercussion);
        Assert.Equal("Drums", made.Tracks.Single().Name);
    }

    [Fact]
    public void Rename_GivesTheFileTheNewName_AndTheListFollows()
    {
        using var folder = new TempFolder("templates-rename");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("Old", Song()));

        string problem = store.Rename(store.Own().Single(), "New name");

        Assert.Equal("", problem);
        Assert.Equal(["New name"], store.Own().Select(template => template.Name));
        Assert.Equal(["New name.gp"], Directory.GetFiles(store.Folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Rename_RefusesAReadyName_ABlankName_AndAnotherTemplatesName_AndChangesNothing()
    {
        using var folder = new TempFolder("templates-rename-refused");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("One", Song()));
        Assert.Equal("", store.Save("Two", Song()));
        var one = store.Own().Single(template => template.Name == "One");

        Assert.Equal("\"Drums\" is the name of a ready template. Type another name.", store.Rename(one, "Drums"));
        Assert.Equal("Type a name for the template.", store.Rename(one, " "));
        Assert.Equal("A template named \"Two\" is saved already. Type another name, or rename or delete that one.", store.Rename(one, "Two"));
        Assert.Equal("A template named \"Two\" is saved already. Type another name, or rename or delete that one.", store.Rename(one, "Two.gp"));
        Assert.Equal("", store.Rename(one, "One"));

        Assert.Equal(["One", "Two"], store.Own().Select(template => template.Name));
    }

    [Fact]
    public void Delete_MovesTheFileToTheRecycleBin_AndTheListLosesIt()
    {
        using var folder = new TempFolder("templates-delete");
        var moved = new List<string>();
        var songFiles = new SongFiles(moveToRecycleBin: path => { moved.Add(path); File.Delete(path); return ""; }, hasRecycleBin: _ => true, isDemo: false);
        var store = new TemplateStore(folder.Path, songFiles, isDemo: false);
        Assert.Equal("", store.Save("Gone", Song()));
        var template = store.Own().Single();

        string problem = store.Delete(template);

        Assert.Equal("", problem);
        Assert.Equal([template.FilePath], moved);
        Assert.Empty(store.Own());
        Assert.Equal(4, store.All().Count);
    }

    [Fact]
    public void Delete_OnADriveWithoutARecycleBin_ChangesNothing_AndSaysSo()
    {
        using var folder = new TempFolder("templates-delete-nobin");
        var store = new TemplateStore(folder.Path, new SongFiles(moveToRecycleBin: RecycleFake, hasRecycleBin: _ => false, isDemo: false), isDemo: false);
        Assert.Equal("", store.Save("Stay", Song()));

        string problem = store.Delete(store.Own().Single());

        Assert.Contains("no Recycle Bin", problem);
        Assert.Single(store.Own());
    }

    [Fact]
    public void TheFileMenu_HasTheSaveAsTemplateLine_WithoutAKey_OnlyWhenASongCanBeSaved()
    {
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Setting == MenuSetting.SaveTemplate);

        var ready = new EditorMenuState(true, true, true, true, true, true, true, true, true);

        Assert.Equal("Save as template…", line.Label);
        Assert.Equal(EditorMenuBar.SaveTemplateLine, line.Label);
        Assert.Equal("", line.KeyText);
        Assert.True(EditorMenuBar.IsEnabled(line, ready));
        Assert.False(EditorMenuBar.IsEnabled(line, ready with { CanSave = false }));
        Assert.Equal(EditorMenuBar.DemoDoesNotSaveReason, EditorMenuBar.OffReason(line, ready with { CanSave = false }));
        Assert.False(EditorMenuBar.IsEnabled(line, ready with { HasSong = false }));
        Assert.Equal(EditorMenuBar.NeedsSongReason, EditorMenuBar.OffReason(line, ready with { HasSong = false }));
    }

    [Fact]
    public void ATemplateFileThatHoldsOnlyZeros_IsNotListed()
    {
        using var folder = new TempFolder("templates-zeros");
        var store = StoreIn(folder);
        Directory.CreateDirectory(store.Folder);
        File.WriteAllBytes(Path.Combine(store.Folder, "Broken.gp"), new byte[20_000]);

        Assert.Empty(store.Own());
    }

    [Fact]
    public void ATemplateThatCannotBeWritten_LeavesNoFile_AndTheSentenceIsOurOwn()
    {
        using var folder = new TempFolder("templates-unwritable");
        var store = StoreIn(folder);
        // A folder in the place of the temporary file of a safe write makes the write fail.
        Directory.CreateDirectory(Path.Combine(store.Folder, "My band.gp.saving"));

        string problem = store.Save("My band", Song());

        Assert.StartsWith("The template could not be saved", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("denied", problem, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(store.Folder, "My band.gp")));
    }

    [Fact]
    public void AFileOfThatNameThatCannotBeRead_IsNamedSo_AndKeepsItsContent()
    {
        using var folder = new TempFolder("templates-unreadable");
        var store = StoreIn(folder);
        Directory.CreateDirectory(store.Folder);
        string path = Path.Combine(store.Folder, "Test.gp");
        File.WriteAllText(path, "not a song");

        string problem = store.Save("Test", Song());

        Assert.Equal("The templates folder has a file named Test.gp that cannot be read. Delete it or type another name.", problem);
        Assert.Equal("not a song", File.ReadAllText(path));
    }


    [Fact]
    public void ATemplateThatIsNestedTooDeeply_IsNotListed_AndTheGoodOnesStay()
    {
        using var folder = new TempFolder("templates-deep");
        var store = StoreIn(folder);
        Assert.Equal("", store.Save("Good", Song()));
        string templates = Path.GetDirectoryName(store.Own().Single().FilePath)!;
        const int Depth = 200_000;
        using (var archive = System.IO.Compression.ZipFile.Open(Path.Combine(templates, "Deep.gp"), System.IO.Compression.ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("Content/score.gpif").Open());
            writer.Write("<?xml version=\"1.0\"?>" + string.Concat(Enumerable.Repeat("<a>", Depth)) + string.Concat(Enumerable.Repeat("</a>", Depth)));
        }

        Assert.Equal(["Good"], store.Own().Select(template => template.Name));
    }
}

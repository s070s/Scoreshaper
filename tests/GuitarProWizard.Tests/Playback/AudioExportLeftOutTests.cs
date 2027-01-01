using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>Export as audio with a file for each track: a track without notes in what is exported gets no file, moves no other name, and older files are named.</summary>
public sealed class AudioExportLeftOutTests
{
    // Bar 1: the first "Guitar" rests, the other two play.
    private const string ThreeTracks = "\\title \"Three\" . \\track \"Guitar\" r.1 | :4 1.6 1.6 1.6 1.6 | " +
        "\\track \"Guitar\" :4 2.6 2.6 2.6 2.6 | r.1 | \\track \"Lead\" :4 3.6 3.6 3.6 3.6 | r.1 |";

    private static readonly string[] Rest = ["Guitar"];
    private static readonly string[] OneFile = ["a.wav"];
    private static readonly string[] SilentTracks = ["8 string", "8", "support"];
    private static readonly string[] SevenOlder = ["1.wav", "2.wav", "3.wav", "4.wav", "5.wav", "6.wav", "7.wav"];

    [Fact]
    public void ATrackWithoutNotesInTheSelectedBars_HasNoFileAndMovesNoName_AndItsOldFileIsNamedAndKept()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(ThreeTracks), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-left-out");
        var (start, problem) = transport.ExportStart(true);
        Assert.True(start is not null, problem);

        var tracks = EditorAudioExport.AllTracks(screen.Score);
        var written = EditorAudioExport.TracksWithNotes(tracks, AudioRender.ChunksWithNotes(start!));
        var plan = EditorAudioExport.Plan(folder.Path, "Song", eachTrack: true, tracks, written);

        Assert.Equal([1, 2], written);
        Assert.Equal(["Song - Guitar 2.wav", "Song - Lead.wav"], plan.Select(file => Path.GetFileName(file.Path)));

        string old = Path.Combine(folder.Path, "Song - Guitar.wav");
        File.WriteAllText(old, "old file");
        File.WriteAllText(plan[0].Path, "old file");
        File.WriteAllText(plan[1].Path, "old file");
        Assert.StartsWith("Replace 2 files?", EditorAudioExport.TakenQuestion(EditorAudioExport.Taken(plan)), StringComparison.Ordinal);
        string[] made = [.. plan.Select(file => file.Path)];
        var older = EditorAudioExport.OlderFiles(folder.Path, "Song", made);

        Assert.Equal([old], older);
        Assert.Equal("old file", File.ReadAllText(old));
        Assert.Equal("Exported 2 files. Guitar has no notes there, so it has no file. Older files of this name are still in the folder: Song - Guitar.wav.",
            EditorAudioExport.DoneSentence(made, Rest, older));

        var kept = EditorAudioExport.KeepBoth(folder.Path, "Song", eachTrack: true, tracks, written);
        Assert.Equal(["Song 2 - Guitar 2.wav", "Song 2 - Lead.wav"], kept.Select(file => Path.GetFileName(file.Path)));
    }

    [Fact]
    public void TheLineAfterAnExport_NamesSeveralTracks_AndThreeOlderFiles_AndNothingForOneFile()
    {
        Assert.Equal("Exported a.wav.", EditorAudioExport.DoneSentence(OneFile, [], []));
        Assert.Equal("Exported a.wav. 8 string, 8 and support have no notes there, so they have no file. " +
            "Older files of this name are still in the folder: 1.wav, 2.wav, 3.wav and 4 more.", EditorAudioExport.DoneSentence(OneFile, SilentTracks, SevenOlder));
    }

    [Fact]
    public void TheEditorAsksForTheTracksWithNotesBeforeTheFileWindow()
    {
        string code = Editing.AppSource.File("ViewModels", "EditorViewModel.Export.cs");

        int asked = code.IndexOf("AudioRender.ChunksWithNotes(start)", StringComparison.Ordinal);
        Assert.InRange(asked, 0, code.LastIndexOf("Dialogs.PickAudioSavePath(", StringComparison.Ordinal));
        Assert.Contains("keepsBoth ? null : (folder, baseName)", code, StringComparison.Ordinal);
        Assert.Contains("EditorAudioExport.DoneSentence(result.Files,", code, StringComparison.Ordinal);
    }
}

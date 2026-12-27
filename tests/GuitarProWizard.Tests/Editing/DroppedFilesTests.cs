using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Of several dropped files the first is taken and said (R1-U08-013, R3-U07-005).</summary>
public class DroppedFilesTests
{
    [Fact]
    public void ThreeFiles_GiveTheFirstAndTheSentence()
    {
        string[] paths = [@"C:\Songs\bass.mid", @"C:\Songs\drums.mid", @"C:\Songs\keys.mid"];

        Assert.Equal((paths[0], "One file at a time: bass.mid was taken."), DroppedFiles.Take(paths));
    }

    [Fact]
    public void OneFile_GivesNoSentence()
    {
        Assert.Equal((@"C:\Songs\bass.mid", ""), DroppedFiles.Take([@"C:\Songs\bass.mid"]));
    }

    [Theory]
    [InlineData("AudioView.xaml.cs", "private void OnSoundDrop(")]
    [InlineData("EditorView.xaml.cs", "private void OnSongDrop(")]
    [InlineData("PianoRollView.xaml.cs", "private void OnSurfaceDrop(")]
    public void EveryDrop_TakesItsFileThroughTheOneHelper(string file, string method)
    {
        Assert.Contains("DroppedFiles.Take(", AppSource.Method(AppSource.File(file), method));
    }
}

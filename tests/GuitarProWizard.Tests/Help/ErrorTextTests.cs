using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

public sealed class ErrorTextTests
{
    private const string InUseSentence = "The song could not be written: it is read-only or open in another program. Close it in the other program, then try again.";

    [Fact]
    public void Describe_NoRightToWrite_SaysReadOnlyOrOpenAndWhatToDo()
    {
        Assert.Equal(InUseSentence, ErrorText.Describe(new UnauthorizedAccessException("Access to the path 'C:\\x' is denied."), "The song could not be written", ErrorText.TryAgainOrChooseFolder));
    }

    [Fact]
    public void Describe_SharingViolation_SaysTheSameAsNoRight()
    {
        var error = new IOException("The process cannot access the file because it is being used by another process.", unchecked((int)0x80070020));

        Assert.Equal(InUseSentence, ErrorText.Describe(error, "The song could not be written", ErrorText.TryAgainOrChooseFolder));
    }

    [Fact]
    public void Describe_DiskFull_SaysFreeUpSpace()
    {
        var error = new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));

        Assert.Equal("The song could not be written: the disk is full. Free up some space, then try again.", ErrorText.Describe(error, "The song could not be written", ErrorText.TryAgainOrChooseFolder));
    }

    [Fact]
    public void Describe_FolderDriveOrFileMissing_SaysItIsNotThereAnyMore()
    {
        const string FolderSentence = "the folder or drive is not there any more. Check that it is connected, or choose another folder.";

        Assert.Equal("Saving failed: " + FolderSentence, ErrorText.Describe(new DirectoryNotFoundException("Could not find a part of the path."), "Saving failed", ErrorText.TryAgainOrChooseFolder));
        Assert.Equal("Saving failed: " + FolderSentence, ErrorText.Describe(new DriveNotFoundException("The drive Z was not found."), "Saving failed", ErrorText.TryAgainOrChooseFolder));
        Assert.Equal("Saving failed: the file is not there any more. Check that it was not moved or deleted, then try again.", ErrorText.Describe(new FileNotFoundException("Could not find file."), "Saving failed", ErrorText.TryAgainOrChooseFolder));
    }

    [Fact]
    public void Describe_AWriterThatLeavesThePath_NamesTheFileWithoutTheSystemText()
    {
        var error = SafeFile.Denied(@"C:\songs\a - 01.gp", new UnauthorizedAccessException("Access to the path is denied."));

        Assert.Equal("This part could not be saved (a - 01.gp): it is read-only or open in another program. Close it in the other program, then try again.", ErrorText.Describe(error, "This part could not be saved", ErrorText.TryAgainOrChooseFolder));
    }

    [Fact]
    public void Describe_PathTooLong_SaysChooseAShorterPath()
    {
        Assert.Equal("Saving failed: the path is too long. Choose a folder with a shorter path.", ErrorText.Describe(new PathTooLongException("The path is too long."), "Saving failed", ErrorText.TryAgainOrChooseFolder));
    }

    [Fact]
    public void Describe_AnythingElse_SaysUnexpectedWithoutTheSystemText()
    {
        var error = new InvalidOperationException("Sequence contains no elements");

        string sentence = ErrorText.Describe(error, "Saving failed", ErrorText.TryAgainOrChooseFolder);

        Assert.Equal("Saving failed: an unexpected problem. Try again or choose another folder.", sentence);
        Assert.DoesNotContain("Sequence", sentence, StringComparison.Ordinal);
        Assert.Equal("Sequence contains no elements", ErrorText.Details(error));
    }

    [Fact]
    public void Describe_UnknownProblem_EndsWithTheNextStepOfTheCaller()
    {
        string sentence = ErrorText.Describe(new InvalidOperationException("x"), "This part cannot be shown", ErrorText.TryAgainOrSupport);

        Assert.Equal("This part cannot be shown: an unexpected problem. Try again; if it happens again, write to me through Help > Support and say what you did.", sentence);
    }

    [Fact]
    public void ProgramAndGuide_NeverAskToSendALogOrAFileThroughSupport()
    {
        IEnumerable<string> files = Directory.GetFiles(RepositoryFile.Path("src"), "*.cs", SearchOption.AllDirectories)
            // The Support page explains itself when a log is asked for.
            .Where(path => Path.GetFileName(path) != "SupportPage.cs")
            .Append(RepositoryFile.Path("docs", "manual", "guide.md"));
        string[] askings = ["log.txt through", "log.txt` through", "Send that file", "send the song and the log", "send log.txt", "send `log.txt`"];

        var found = files.SelectMany(path => askings
            .Where(asking => File.ReadAllText(path).Contains(asking, StringComparison.OrdinalIgnoreCase))
            .Select(asking => $"{Path.GetFileName(path)}: {asking}"));

        Assert.Empty(found);
    }

    [Fact]
    public void Unexpected_WithAProblemLog_NamesItAndAsksForTheSongsName()
    {
        Assert.Equal("ScoreShaper ran into an unexpected problem with this song. Details were saved in x.log. " +
            "If it happens again, write to me through Help > Support and say which song it was.", ReadFailures.Unexpected("x.log"));
    }

    [Fact]
    public void Describe_OurOwnPlainSentence_IsKept()
    {
        // A MIDI file cut short is refused by ScoreShaper's own reader with a plain sentence.
        var error = Assert.Throws<InvalidDataException>(() => MidiFileReader.Read("MThd"u8.ToArray()));

        Assert.True(ReadFailures.IsFromScoreShaper(error));
        Assert.Equal($"The song could not be written: {error.Message}", ErrorText.Describe(error, "The song could not be written", ErrorText.TryAgainOrChooseFolder));
    }
}

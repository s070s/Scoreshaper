using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The sentences about a sound file that cannot be read, a microphone that cannot be opened, and the loading of the sounds.</summary>
public sealed class SoundSentenceTests : IDisposable
{
    private const int UnknownContent = unchecked((int)0xC00D36C4);
    private const int UnknownFormat = unchecked((int)0xC00D36B4);
    private const int NoDecoder = unchecked((int)0xC00D5212);
    private const int NotFound = unchecked((int)0x80070490);
    private const int DeviceInUse = unchecked((int)0x8889000A);

    private readonly TempFolder folder = new("soundsentence");

    public void Dispose() => folder.Dispose();

    private string Readable(string name)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    [Theory]
    [InlineData("a.wav")]
    [InlineData("a.MP3")]
    [InlineData("a.Flac")]
    [InlineData("a.M4A")]
    public void UnknownContentUnderASoundEnding_SaysAnotherKindOfSound(string name)
    {
        Assert.Equal(SoundFileFailures.WrongKind, SoundFileFailures.AfterFailedRead(Readable(name), UnknownContent));
        Assert.Equal(SoundFileFailures.WrongKind, SoundFileFailures.AfterFailedRead(Readable(name), UnknownFormat));
    }

    [Theory]
    [InlineData("a.ogg")]
    [InlineData("noending")]
    public void UnknownContentUnderAnotherEnding_KeepsTheUnknownKindSentence(string name)
    {
        Assert.Equal(AudioFailures.UnknownFormat, SoundFileFailures.AfterFailedRead(Readable(name), UnknownContent));
    }

    [Fact]
    public void NoDecoderAndAnyOtherCode_HaveTheirOwnSentences()
    {
        Assert.Equal(SoundFileFailures.NoDecoder, SoundFileFailures.AfterFailedRead(Readable("a.m4a"), NoDecoder));
        Assert.Equal(AudioFailures.Damaged, SoundFileFailures.AfterFailedRead(Readable("a.wav"), 1));
    }

    [Fact]
    public void OnlyNotFoundMeansThatThereIsNoMicrophone()
    {
        Assert.Equal(MicrophoneProblems.NoMicrophone, MicrophoneProblems.ForFailure(NotFound));
        Assert.Equal(MicrophoneProblems.CouldNotOpen, MicrophoneProblems.ForFailure(DeviceInUse));
        Assert.True(MicrophoneProblems.IsAccessDenied(new UnauthorizedAccessException()));
        Assert.Equal("No microphone", MicrophoneProblems.BigText(MicrophoneProblems.NoMicrophone));
        Assert.Equal("Not listening", MicrophoneProblems.BigText(MicrophoneProblems.CouldNotOpen));
    }

    [Theory]
    [InlineData("Loading sounds…", "", "")]
    [InlineData("Another line", "", "Another line")]
    [InlineData("Loading sounds…", "A new sentence", "A new sentence")]
    public void AnEmptySentenceTakesOnlyTheLoadingLineAway(string message, string sentence, string expected) =>
        Assert.Equal(expected, BankLoads.MessageAfter(message, sentence, "Loading sounds…"));
}

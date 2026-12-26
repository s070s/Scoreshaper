using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>How much of a backing audio file is kept in memory (R12-VN16-001), and the sentence of the export about it (R1-C12-013).</summary>
public sealed class BackingAudioRoomTests
{
    private const int Rate = 48000;
    private const long EightGigabytes = 8_000_000_000;

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(7, false)]
    public void WithEightGigabytes_ARecordingFitsUpToAQuarterOfTheMemory(int hours, bool fits)
    {
        long needed = BackingAudioRoom.SamplesOf(TimeSpan.FromHours(hours), Rate);

        Assert.Equal(fits, needed <= BackingAudioRoom.MostSamples(EightGigabytes));
    }

    [Fact]
    public void SamplesOf_IsTheLengthInStereoPlusOneSecond_AndNothingWhenTheLengthIsUnknown()
    {
        Assert.Equal(11 * Rate * 2, BackingAudioRoom.SamplesOf(TimeSpan.FromSeconds(10), Rate));
        Assert.Equal(0, BackingAudioRoom.SamplesOf(TimeSpan.Zero, Rate));
    }

    [Fact]
    public void AFileThatClaimsTooMuchAndCountsShort_IsRead()
    {
        Assert.Equal(400, BackingAudioRoom.SamplesToKeep(claimed: 5000, most: 1000, () => 400));
    }

    [Fact]
    public void AFileThatClaimsTooMuchAndCountsTooMuch_IsRefused()
    {
        var error = Assert.Throws<InvalidDataException>(() => BackingAudioRoom.SamplesToKeep(claimed: 5000, most: 1000, () => 1002));

        Assert.Equal(BackingAudioText.TooLong, error.Message);
    }

    [Fact]
    public void AFileThatClaimsWhatFits_IsNotCounted()
    {
        Assert.Equal(900, BackingAudioRoom.SamplesToKeep(claimed: 900, most: 1000, () => throw new InvalidOperationException("counted")));
    }

    [Fact]
    public void AFileLongerThanItSaid_IsStillReadToItsEnd()
    {
        var samples = new BackingAudioSamples(room: 4, Rate, most: 1000);

        for (short frame = 0; frame < 10; frame++)
        {
            samples.Add(frame, (short)-frame);
        }

        Assert.Equal(20, samples.Count);
        Assert.Equal([(short)9, (short)-9], samples.Array.Skip(18).Take(2));
    }

    [Fact]
    public void SamplesOfAFileWithoutALength_StartWithOneMinute()
    {
        Assert.Equal(60 * Rate * 2, new BackingAudioSamples(room: 0, Rate, most: int.MaxValue).Array.Length);
    }

    [Fact]
    public void SamplesPastTheLimit_AreRefused()
    {
        var samples = new BackingAudioSamples(room: 4, Rate, most: 6);
        samples.Add(1, 1);
        samples.Add(2, 2);
        samples.Add(3, 3);

        Assert.Throws<InvalidDataException>(() => samples.Add(4, 4));
    }

    [Fact]
    public void TheExportSaysThatTheAddedAudioIsNotInTheSoundFile_OnlyWhenThereIsOne()
    {
        Assert.Equal("The added audio file is not in the sound file.", BackingAudioText.ExportNote(hasAddedAudio: true));
        Assert.Equal("", BackingAudioText.ExportNote(hasAddedAudio: false));
    }
}

using FrogPlayer.Core.Results;

namespace FrogPlayer.Core.Abstractions;

public interface IMediaStreamMuxer
{
    Task<Result<string, MediaError>> MuxVideoAndAudioAsync(
        string videoInputPath,
        string audioInputPath,
        string outputFilePath,
        CancellationToken cancellationToken = default);

    Task<Result<string, MediaError>> ConvertAudioToMp3Async(
        string audioInputPath,
        string outputFilePath,
        CancellationToken cancellationToken = default);
}

using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Abstractions;

public interface IBufferedAudioSttRetry
{
    Task<SttResult?> TranscribeWithWiderSearchAsync(TurnContext turn, CancellationToken cancellationToken, bool applyAudioPreprocessing = true);
}

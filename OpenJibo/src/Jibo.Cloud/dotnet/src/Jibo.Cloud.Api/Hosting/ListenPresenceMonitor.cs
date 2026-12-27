using System.Net.WebSockets;
using Jibo.Cloud.Application.Services;
using Microsoft.Extensions.Logging;

namespace Jibo.Cloud.Api.Hosting;

internal sealed class ListenPresenceMonitor(TimeSpan? interval = null, ILogger? logger = null)
{
    internal async Task RunAsync(WebSocket socket, IListenPresenceClient client, RuntimePairingCredentialEvidence credential,
        byte[] binding, Func<bool> peerIsCurrent, Func<CancellationToken, Task<bool>> authorityIsCurrent,
        Func<bool> grantIsCurrent, CancellationToken cancellation)
    {
        try
        {
            if (!client.ListenPresenceEnabled) return;
            using var timer = new PeriodicTimer(interval ?? TimeSpan.FromSeconds(2));
            long ordinal = 0;
            do
            {
                cancellation.ThrowIfCancellationRequested();
                if (socket.State != WebSocketState.Open) return;
                if (!peerIsCurrent()) continue;
                if (!await authorityIsCurrent(cancellation) || socket.State != WebSocketState.Open) return;
                if (!peerIsCurrent()) continue;
                if (!grantIsCurrent()) continue;
                if (!await client.RecordListenPresenceAsync(credential, binding, ++ordinal, cancellation)) return;
            } while (await timer.WaitForNextTickAsync(cancellation));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            // An optional recorder failure must not interrupt WebSocket teardown.
            logger?.LogWarning("Listen presence recording stopped after an unexpected error.");
        }
    }
}

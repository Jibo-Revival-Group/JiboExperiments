using System.Net.WebSockets;
using System.Security.Cryptography;
using Jibo.Cloud.Api.Hosting;
using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Tests.Application;
using Microsoft.Extensions.Logging;
using Moq;

namespace Jibo.Cloud.Tests.Api;

public sealed class ListenPresenceMonitorTests
{
    [Theory]
    [InlineData("listen-closed")]
    [InlineData("lease-ended")]
    [InlineData("closed-during-lease-check")]
    [InlineData("recorder-refused")]
    [InlineData("recorder-faulted")]
    [InlineData("no-peer-activity")]
    [InlineData("peer-stale-after-authority-check")]
    [InlineData("grant-ended")]
    public async Task Stops_observing_when_the_socket_lease_or_recorder_stops(string scenario)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var socket = new Mock<WebSocket>();
        var leaseChecks = 0;
        socket.SetupGet(s => s.State).Returns(() => scenario switch
        {
            "listen-closed" => WebSocketState.Closed,
            "closed-during-lease-check" when leaseChecks > 0 => WebSocketState.Closed,
            _ => WebSocketState.Open
        });
        var client = new Mock<IListenPresenceClient>();
        client.SetupGet(c => c.ListenPresenceEnabled).Returns(true);
        var session = new byte[32];
        var seen = new List<long>();
        client.Setup(c => c.RecordListenPresenceAsync(It.IsAny<RuntimePairingCredentialEvidence>(), session,
            It.IsAny<long>(), timeout.Token)).Returns((RuntimePairingCredentialEvidence _, byte[] _, long ordinal, CancellationToken _) =>
        {
            seen.Add(ordinal);
            if (scenario == "recorder-faulted")
                return Task.FromException<bool>(new CryptographicException("Synthetic signing failure"));
            return Task.FromResult(scenario != "recorder-refused");
        });
        Task<bool> CheckAuthority(CancellationToken _)
        {
            leaseChecks++;
            return Task.FromResult(scenario != "grant-ended" && (scenario != "lease-ended" || leaseChecks < 3));
        }
        var freshnessChecks = 0;
        bool PeerIsCurrent()
        {
            if (++freshnessChecks >= 4 && scenario is ("no-peer-activity" or "peer-stale-after-authority-check"))
                socket.SetupGet(s => s.State).Returns(WebSocketState.Closed);
            return scenario != "no-peer-activity" &&
                (scenario != "peer-stale-after-authority-check" || freshnessChecks == 1);
        }

        var logger = new Mock<ILogger>();
        await new ListenPresenceMonitor(TimeSpan.FromMilliseconds(10), logger.Object).RunAsync(socket.Object, client.Object,
            RuntimeAccessTests.Evidence, session, PeerIsCurrent, CheckAuthority,
            () => true, timeout.Token);
        Assert.Equal(scenario switch
        {
            "lease-ended" => new long[] { 1, 2 },
            "recorder-refused" or "recorder-faulted" => new long[] { 1 },
            _ => Array.Empty<long>()
        }, seen);
        Assert.False(timeout.IsCancellationRequested);
        socket.Verify(s => s.Abort(), Times.Never);
        var logs = logger.Invocations.Where(call => call.Method.Name == nameof(ILogger.Log)).ToArray();
        if (scenario == "recorder-faulted")
        {
            var warning = Assert.Single(logs);
            Assert.Equal(LogLevel.Warning, warning.Arguments[0]);
            Assert.Equal("Listen presence recording stopped after an unexpected error.", warning.Arguments[2].ToString());
            Assert.Null(warning.Arguments[3]);
        }
        else Assert.Empty(logs);
    }

    [Fact]
    public async Task Skips_an_expired_grant_and_resumes_after_renewal_on_the_same_socket()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var socket = new Mock<WebSocket>();
        socket.SetupGet(s => s.State).Returns(WebSocketState.Open);
        var client = new Mock<IListenPresenceClient>();
        client.SetupGet(c => c.ListenPresenceEnabled).Returns(true);
        var binding = new byte[32];
        var evidence = RuntimeAccessTests.Evidence;
        var leaseChecks = 0;
        var seen = new List<(int LeaseCheck, long Ordinal)>();
        client.Setup(c => c.RecordListenPresenceAsync(evidence, binding,
            It.IsAny<long>(), timeout.Token)).Returns((RuntimePairingCredentialEvidence _, byte[] _, long ordinal, CancellationToken _) =>
        {
            seen.Add((leaseChecks, ordinal));
            return Task.FromResult(true);
        });

        await new ListenPresenceMonitor(TimeSpan.FromMilliseconds(10)).RunAsync(socket.Object, client.Object,
            evidence, binding, () => true, _ => Task.FromResult(++leaseChecks < 3),
            () => leaseChecks == 2, timeout.Token);

        Assert.Equal((2, 1L), Assert.Single(seen));
        Assert.Equal(3, leaseChecks);
        Assert.False(timeout.IsCancellationRequested);
        socket.Verify(s => s.Abort(), Times.Never);
    }
}

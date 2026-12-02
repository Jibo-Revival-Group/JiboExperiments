using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Jibo.Cloud.Application.Abstractions;
using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Domain.Models;
using Jibo.Cloud.Infrastructure.Persistence;

namespace Jibo.Cloud.Tests.Protocol;

public sealed class OobeProvisioningRetryTests
{
    private static Task<ProtocolDispatchResult> Call(JiboCloudProtocolService service, string operation, object body,
        string? firmware = null, string host = "api.openjibo.com") => service.DispatchAsync(new ProtocolEnvelope
    {
        ServicePrefix = "OOBE_20161026", Operation = operation, HostName = host,
        BodyText = JsonSerializer.Serialize(body), FirmwareVersion = firmware
    });

    private static JsonElement Payload(ProtocolDispatchResult result)
    {
        using var document = JsonDocument.Parse(result.BodyText);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task FirstProvisioningRecoversFromInterruptedSetupAndReconnectsToTheExplicitTarget()
    {
        const string target = "study.home.arpa";
        const string deviceId = "offline-first-boot";
        const string snapshot = "synthetic-study-recovery";
        var store = new InMemoryCloudStateStore();
        var originalLoopIds = store.GetLoops().Select(loop => loop.LoopId).ToHashSet();
        var proxy = DispatchProxy.Create<ICloudStateStore, StoreProxy>();
        var control = (StoreProxy)proxy;
        control.Store = store;
        var service = new JiboCloudProtocolService(proxy);
        Task<ProtocolDispatchResult> Dispatch(string operation, object body) => Call(service, operation, body, host: target);

        var request = new { deviceId, targetMode = "open-jibo-self-hosted", targetHost = target, rollbackSnapshotId = snapshot };
        var plan = Payload(await Dispatch("PlanConversion", request));
        Assert.False(plan.GetProperty("willWriteRobot").GetBoolean());
        Assert.Equal(target, plan.GetProperty("targetHost").GetString());
        Assert.DoesNotContain(store.GetDevices(), device => device.DeviceId == deviceId);

        var token = Payload(await Dispatch("PrepareRobot", request)).GetProperty("token").GetString()!;
        Assert.False(Payload(await Dispatch("GetStatus", new { token })).GetProperty("complete").GetBoolean());
        control.FailNextRegistrationMethod = nameof(ICloudStateStore.UpdateRobot);
        await Assert.ThrowsAsync<IOException>(() => Dispatch("SetupRobot", new { token, id = deviceId }));
        Assert.False(Payload(await Dispatch("VerifyConnection", new { token })).GetProperty("connected").GetBoolean());
        var retainedLoop = Assert.Single(store.GetLoops(), loop => !originalLoopIds.Contains(loop.LoopId));
        Assert.Equal(deviceId, retainedLoop.RobotFriendlyId);

        // Preserve fixture storage while restarting the protocol service and losing its in-memory tokens.
        service = new JiboCloudProtocolService(proxy);
        Assert.Equal(409, (await Dispatch("SetupRobot", new { token, id = deviceId })).StatusCode);
        var prepared = Payload(await Dispatch("PrepareRobot", request));
        var recoveryToken = prepared.GetProperty("token").GetString()!;
        Assert.NotEqual(token, recoveryToken);
        var recovered = await Dispatch("SetupRobot", new { token = recoveryToken, id = deviceId });
        Assert.Equal(200, recovered.StatusCode);
        var setup = Payload(recovered);
        Assert.Equal(retainedLoop.LoopId, setup.GetProperty("loopId").GetString());
        Assert.Equal(target, setup.GetProperty("targetHost").GetString());
        Assert.Equal(snapshot, setup.GetProperty("rollbackSnapshotId").GetString());
        Assert.False(setup.GetProperty("serviceMode").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(setup.GetProperty("accessKeyId").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(setup.GetProperty("secretAccessKey").GetString()));
        Assert.True(Payload(await Dispatch("GetStatus", new { token = recoveryToken })).GetProperty("complete").GetBoolean());

        var reconnect = await Dispatch("ReconnectRobot", new { token = recoveryToken, id = deviceId });
        Assert.Equal(200, reconnect.StatusCode);
        var reconnected = Payload(reconnect);
        Assert.Equal(retainedLoop.LoopId, reconnected.GetProperty("loopId").GetString());
        Assert.Equal(target, reconnected.GetProperty("targetHost").GetString());
        Assert.Equal(409, (await Dispatch("ReconnectRobot", new { token = recoveryToken, id = "different-unit" })).StatusCode);
        Assert.Single(store.GetDevices(), device => device.DeviceId == deviceId);
        Assert.Equal(retainedLoop.LoopId,
            Assert.Single(store.GetLoops(), loop => !originalLoopIds.Contains(loop.LoopId)).LoopId);
        Assert.DoesNotContain(store.GetDevices(), device => device.DeviceId == "different-unit");

        Assert.False(Payload(await Dispatch("VerifyConnection", new
        {
            token = recoveryToken, requireLiveRobotProof = true, requireFreshConnectionProof = true
        })).GetProperty("connected").GetBoolean());
        var observed = Payload(await Dispatch("VerifyConnection", new
        {
            token = recoveryToken,
            requireLiveRobotProof = true,
            requireFreshConnectionProof = true,
            connectionProofSource = "robot-conversion-harness",
            connectionProofId = "offline-first-boot-observation",
            connectionProofObservedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
            reportedConnectionHost = target,
            reportedHostMappings = new Dictionary<string, string>
            {
                ["api.jibo.com"] = target, ["api-socket.jibo.com"] = target,
                ["open-jibo-socket.openjibo.com"] = target, ["neo-hub.jibo.com"] = target, ["neohub.openjibo.com"] = target
            }
        }));
        Assert.True(observed.GetProperty("connected").GetBoolean());
        Assert.True(observed.GetProperty("reportedConnectionProof").GetProperty("fresh").GetBoolean());
    }

    private static async Task<string> Prepare(JiboCloudProtocolService service, string id) =>
        Payload(await Call(service, "PrepareRobot", new { deviceId = id, rollbackSnapshotId = "synthetic-recovery" }))
            .GetProperty("token").GetString()!;

    [Fact]
    public async Task UnknownExplicitTokenCannotPrepareRegisterOrVerifyThePrimaryRobot()
    {
        var store = new InMemoryCloudStateStore(); var service = new JiboCloudProtocolService(store);
        var before = JsonSerializer.Serialize(store.GetDevices()); var loops = JsonSerializer.Serialize(store.GetLoops());
        var result = await Call(service, "SetupRobot", new { token = "not-issued", id = "incoming-a", rollbackSnapshotId = "synthetic" });
        Assert.Equal(409, result.StatusCode);
        Assert.False(Payload(await Call(service, "GetStatus", new { token = "not-issued" })).GetProperty("prepared").GetBoolean());
        var proof = Payload(await Call(service, "VerifyConnection", new { token = "not-issued" }));
        Assert.False(proof.GetProperty("connected").GetBoolean());
        Assert.Equal(before, JsonSerializer.Serialize(store.GetDevices()));
        Assert.Equal(loops, JsonSerializer.Serialize(store.GetLoops()));
    }

    [Theory]
    [InlineData("SetupRobot", "open-jibo-self-hosted", "different.home.arpa", null)]
    [InlineData("ReconnectRobot", "open-jibo", "jibo.home.arpa", null)]
    [InlineData("SetupRobot", "open-jibo-self-hosted", "jibo.home.arpa", "different-recovery")]
    [InlineData("ReconnectRobot", "open-jibo-self-hosted", "jibo.home.arpa", "different-recovery")]
    public async Task PreparedTargetAndRecoveryReferenceCannotChangeDuringSetupOrReconnect(
        string operation, string targetMode, string targetHost, string? rollbackSnapshotId)
    {
        var store = new InMemoryCloudStateStore();
        var service = new JiboCloudProtocolService(store);
        var token = Payload(await Call(service, "PrepareRobot", new
        {
            deviceId = "incoming-a", targetMode = "open-jibo-self-hosted",
            targetHost = "jibo.home.arpa", rollbackSnapshotId = "synthetic-recovery"
        })).GetProperty("token").GetString();
        var before = JsonSerializer.Serialize(store.GetDevices());
        var loops = JsonSerializer.Serialize(store.GetLoops());

        var refused = await Call(service, operation, new { token, id = "incoming-a", targetMode, targetHost, rollbackSnapshotId });

        Assert.Equal(409, refused.StatusCode);
        Assert.Equal(before, JsonSerializer.Serialize(store.GetDevices()));
        Assert.Equal(loops, JsonSerializer.Serialize(store.GetLoops()));
        var pending = Payload(await Call(service, "GetStatus", new { token }));
        Assert.False(pending.GetProperty("complete").GetBoolean());
        Assert.Equal("jibo.home.arpa", pending.GetProperty("targetHost").GetString());
        Assert.Equal("synthetic-recovery", pending.GetProperty("rollbackSnapshotId").GetString());
        Assert.Equal(200, (await Call(service, operation, new { token, id = "incoming-a" })).StatusCode);
    }

    [Fact]
    public async Task TokenlessCompatibilityDoesNotCreateAReusablePreparedToken()
    {
        var store = new InMemoryCloudStateStore(); var service = new JiboCloudProtocolService(store);
        Assert.Equal(200, (await Call(service, "SetupRobot", new { id = "legacy-a" })).StatusCode);
        Assert.Equal(409, (await Call(service, "ReconnectRobot", new { token = "oobe-implicit-legacy-a", id = "legacy-a", rollbackSnapshotId = "synthetic" })).StatusCode);
        Assert.False(Payload(await Call(service, "GetStatus", new { token = "oobe-implicit-legacy-a" })).GetProperty("prepared").GetBoolean());
    }

    [Fact]
    public async Task SerialConflictDoesNotChangeRegistrationLoopsOrTokenCompletion()
    {
        var store = new InMemoryCloudStateStore(); var service = new JiboCloudProtocolService(store);
        store.UpsertDevice(new DeviceRegistration { DeviceId = "incoming-a", RobotId = "robot-a", FirmwareVersion = "original",
            VerifiedSerialNumber = "BOJW-1000-0017-1114-0008" });
        var token = Payload(await Call(service, "PrepareRobot", new { deviceId = "incoming-a", rollbackSnapshotId = "synthetic",
            serialNumber = "BOJW-1000-0017-1114-0009", serialVerified = true, serialVerificationMethod = "physical-label" })).GetProperty("token").GetString();
        var before = JsonSerializer.Serialize(store.GetDevices()); var loops = JsonSerializer.Serialize(store.GetLoops());
        Assert.Equal(409, (await Call(service, "SetupRobot", new { token, id = "incoming-a" }, "changed")).StatusCode);
        var status = Payload(await Call(service, "GetStatus", new { token }));
        Assert.False(status.GetProperty("complete").GetBoolean());
        Assert.Equal(before, JsonSerializer.Serialize(store.GetDevices()));
        Assert.Equal(loops, JsonSerializer.Serialize(store.GetLoops()));
        // The failed claim remains retryable with corrected explicit evidence.
        Assert.Equal(200, (await Call(service, "SetupRobot", new { token, id = "incoming-a",
            serialNumber = "BOJW-1000-0017-1114-0008", serialVerified = true, serialVerificationMethod = "physical-label" })).StatusCode);
    }

    [Fact]
    public async Task CompletedTokenCannotBeReboundToAnotherRobot()
    {
        var store = new InMemoryCloudStateStore(); var service = new JiboCloudProtocolService(store);
        var token = await Prepare(service, "planning-alias");
        // Preserve the legacy first-setup alias behavior, then bind the completed identity.
        Assert.Equal(200, (await Call(service, "SetupRobot", new { token, id = "incoming-a" })).StatusCode);
        Assert.Equal(409, (await Call(service, "ReconnectRobot", new { token, id = "incoming-b" })).StatusCode);
        Assert.Null(store.FindDeviceByFriendlyId("incoming-b"));
        Assert.Equal("incoming-a", Payload(await Call(service, "GetStatus", new { token })).GetProperty("deviceId").GetString());
    }

    [Fact]
    public async Task FreshAndConcurrentRetryTokensKeepOneLoopAndPreserveTheCurrentRobot()
    {
        var store = new InMemoryCloudStateStore();
        store.UpdateRobot(new DeviceRegistration { DeviceId = "current-control", RobotId = "current-robot", RegistrationSource = RobotRegistrationSources.Physical });
        var primary = JsonSerializer.Serialize(store.GetRobot()); var profile = JsonSerializer.Serialize(store.GetRobotProfile());
        var people = JsonSerializer.Serialize(store.GetPeople());
        var service = new JiboCloudProtocolService(store);
        var tokens = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Prepare(service, "incoming-a")));
        var replies = await Task.WhenAll(tokens.Select(token => Task.Run(() => Call(service, "SetupRobot", new { token, id = "incoming-a" }))));
        Assert.All(replies, reply => Assert.Equal(200, reply.StatusCode));
        var loop = Assert.Single(store.GetLoops(), loop => loop.RobotFriendlyId == "incoming-a");
        Assert.All(replies, reply => Assert.Equal(loop.LoopId, Payload(reply).GetProperty("loopId").GetString()));
        var second = await Prepare(service, "incoming-b");
        Assert.Equal(200, (await Call(service, "SetupRobot", new { token = second, id = "incoming-b" })).StatusCode);
        Assert.Single(store.GetLoops(), item => item.RobotFriendlyId == "incoming-b");
        Assert.Equal(primary, JsonSerializer.Serialize(store.GetRobot()));
        Assert.Equal(profile, JsonSerializer.Serialize(store.GetRobotProfile()));
        Assert.Equal(people, JsonSerializer.Serialize(store.GetPeople()));
        foreach (var token in tokens.Append(second))
            Assert.True(Payload(await Call(service, "VerifyConnection", new { token })).GetProperty("connected").GetBoolean());
    }

    [Fact]
    public async Task MissingPreparedDeviceCannotBorrowPrimaryOrFriendlyNameProof()
    {
        var store = new InMemoryCloudStateStore();
        store.UpdateRobot(new DeviceRegistration { DeviceId = "primary", RobotId = "primary-robot", FriendlyName = "incoming-a",
            HostMappings = new Dictionary<string, string> { ["api.jibo.com"] = "api.openjibo.com" } });
        var service = new JiboCloudProtocolService(store); var token = await Prepare(service, "incoming-a");
        var proof = Payload(await Call(service, "VerifyConnection", new { token }));
        Assert.False(proof.GetProperty("connected").GetBoolean());
        Assert.Equal(JsonValueKind.Null, proof.GetProperty("robotId").ValueKind);
        Assert.Empty(proof.GetProperty("storedHostMappings").EnumerateObject());
        Assert.Contains(proof.GetProperty("connectionBlockers").EnumerateArray(), item => item.GetString() == "prepared-device-not-registered");
    }

    [Fact]
    public async Task RegistrationFailureLeavesTokenIncompleteAndRetryReusesTheCreatedLoop()
    {
        var store = new InMemoryCloudStateStore();
        store.UpdateRobot(new DeviceRegistration { DeviceId = "current-control", RobotId = "current-robot" });
        var proxy = DispatchProxy.Create<ICloudStateStore, StoreProxy>(); var control = (StoreProxy)proxy;
        control.Store = store;
        control.FailNextRegistrationMethod = nameof(ICloudStateStore.UpsertDevice);
        var service = new JiboCloudProtocolService(proxy); var token = await Prepare(service, "incoming-a");
        await Assert.ThrowsAsync<IOException>(() => Call(service, "SetupRobot", new { token, id = "incoming-a" }));
        Assert.False(Payload(await Call(service, "GetStatus", new { token })).GetProperty("complete").GetBoolean());
        var loop = Assert.Single(store.GetLoops(), item => item.RobotFriendlyId == "incoming-a");
        var retry = await Call(service, "SetupRobot", new { token, id = "incoming-a" });
        Assert.Equal(200, retry.StatusCode); Assert.Equal(loop.LoopId, Payload(retry).GetProperty("loopId").GetString());
        Assert.Single(store.GetLoops(), item => item.RobotFriendlyId == "incoming-a");
        // Even a completed token cannot claim connection through a missing registration.
        control.HideDevice = "incoming-a";
        Assert.False(Payload(await Call(service, "VerifyConnection", new { token })).GetProperty("connected").GetBoolean());
    }

    public class StoreProxy : DispatchProxy
    {
        public ICloudStateStore Store { get; set; } = null!;
        public string? FailNextRegistrationMethod { get; set; }
        public string? HideDevice { get; set; }
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == FailNextRegistrationMethod)
            {
                FailNextRegistrationMethod = null;
                throw new IOException("Synthetic registration failure");
            }
            if (targetMethod.Name == nameof(ICloudStateStore.GetDevices) && HideDevice is not null)
                return Store.GetDevices().Where(item => item.DeviceId != HideDevice).ToArray();
            try { return targetMethod.Invoke(Store, args); }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw;
            }
        }
    }
}

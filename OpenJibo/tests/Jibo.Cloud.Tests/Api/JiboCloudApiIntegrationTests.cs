using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using Jibo.Cloud.Application.Abstractions;
using Jibo.Cloud.Application.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Jibo.Cloud.Tests.Api;

public sealed class JiboCloudApiIntegrationTests
{
    [Fact]
    public async Task Health_ReturnsCurrentVersion()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.True(body.Ok);
        Assert.Equal("OpenJibo Cloud Api", body.Service);
        Assert.Equal(OpenJiboCloudBuildInfo.Version, body.Version);
    }

    [Fact]
    public async Task ReplicaHealth_IsHiddenUnlessDeploymentSmokeIsEnabledAndAuthorized()
    {
        await using var disabledFactory = CreateFactory();
        var disabledResponse = await disabledFactory.CreateClient().GetAsync("/health/replica");
        Assert.Equal(HttpStatusCode.NotFound, disabledResponse.StatusCode);

        await using var enabledFactory = CreateFactory(enableReleaseSmoke: true);
        var client = enabledFactory.CreateClient();
        var forbiddenResponse = await client.GetAsync("/health/replica");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/replica");
        request.Headers.TryAddWithoutValidation(ReleaseSmokeAuthorizationOptions.SecretHeaderName,
            "integration-test-secret");
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<ReplicaHealthResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.True(body.Ok);
        Assert.False(string.IsNullOrWhiteSpace(body.Revision));
        Assert.False(string.IsNullOrWhiteSpace(body.Replica));
        Assert.Equal($"{body.Revision}/{body.Replica}", body.InstanceId);
    }

    [Fact]
    public async Task ProtocolResponse_ExposesReplicaOnlyToAuthorizedDeploymentSmoke()
    {
        await using var factory = CreateFactory(enableReleaseSmoke: true);
        var client = factory.CreateClient();

        using var ordinaryRequest = new HttpRequestMessage(HttpMethod.Post, "/");
        ordinaryRequest.Content = JsonContent.Create(new { });
        ordinaryRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Backup_20170222.List");
        ordinaryRequest.Headers.Host = "api.jibo.com";
        var ordinaryResponse = await client.SendAsync(ordinaryRequest);
        Assert.False(ordinaryResponse.Headers.Contains(ReleaseSmokeAuthorizationOptions.ReplicaInstanceHeaderName));
        Assert.False(ordinaryResponse.Headers.Contains(ReleaseSmokeAuthorizationOptions.ReplicaRevisionHeaderName));

        using var rejectedRequest = new HttpRequestMessage(HttpMethod.Post, "/");
        rejectedRequest.Content = JsonContent.Create(new { });
        rejectedRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Backup_20170222.List");
        rejectedRequest.Headers.TryAddWithoutValidation(ReleaseSmokeAuthorizationOptions.SecretHeaderName,
            "wrong-secret");
        rejectedRequest.Headers.Host = "api.jibo.com";
        var rejectedResponse = await client.SendAsync(rejectedRequest);
        Assert.False(rejectedResponse.Headers.Contains(ReleaseSmokeAuthorizationOptions.ReplicaInstanceHeaderName));
        Assert.False(rejectedResponse.Headers.Contains(ReleaseSmokeAuthorizationOptions.ReplicaRevisionHeaderName));

        using var smokeRequest = new HttpRequestMessage(HttpMethod.Post, "/");
        smokeRequest.Content = JsonContent.Create(new { });
        smokeRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Backup_20170222.List");
        smokeRequest.Headers.TryAddWithoutValidation(ReleaseSmokeAuthorizationOptions.SecretHeaderName,
            "integration-test-secret");
        smokeRequest.Headers.Host = "api.jibo.com";
        var smokeResponse = await client.SendAsync(smokeRequest);

        Assert.True(smokeResponse.Headers.TryGetValues(
            ReleaseSmokeAuthorizationOptions.ReplicaInstanceHeaderName, out var instances));
        Assert.Contains("/", Assert.Single(instances), StringComparison.Ordinal);
        Assert.True(smokeResponse.Headers.TryGetValues(
            ReleaseSmokeAuthorizationOptions.ReplicaRevisionHeaderName, out var revisions));
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(revisions)));
    }

    [Fact]
    public async Task Harness_ServesReleaseSmokeModuleAndModuleEntryPoint()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var page = await client.GetStringAsync("/portal/admin/harness/index.html");
        var module = await client.GetStringAsync("/harness/release-smoke.mjs");

        Assert.Contains("runReleaseSmoke", page, StringComparison.Ordinal);
        Assert.Contains("releaseTurnPercent", page, StringComparison.Ordinal);
        Assert.Contains("type=\"module\"", page, StringComparison.Ordinal);
        Assert.Contains("export async function runReleaseSmoke", module, StringComparison.Ordinal);
        Assert.Contains("connected fake robots with concurrent turns", module, StringComparison.Ordinal);
        Assert.Contains("turnLatencyMs", module, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HttpProtocolDispatch_HandlesCreateHubTokenTarget()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/");
        request.Content = JsonContent.Create(new { });
        request.Headers.TryAddWithoutValidation("X-Amz-Target", "Account_20160715.CreateHubToken");
        request.Headers.Host = "api.jibo.com";

        var response = await client.SendAsync(request);
        var payload = await response.Content.ReadFromJsonAsync<CreateHubTokenResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.False(string.IsNullOrWhiteSpace(payload.Token));
    }

    [Theory]
    [InlineData("Update_20160301", "CreateUpdate")]
    [InlineData("update_20160715", "CreateUpdate")]
    [InlineData("Update_20160301", "cReAtEuPdAtE")]
    [InlineData("Update_20160301", "RemoveUpdate")]
    [InlineData("update_20160715", "RemoveUpdate")]
    [InlineData("Update_20160715", "rEmOvEuPdAtE")]
    public async Task PublicUpdateMutations_AreForbiddenWithoutChangingManifestCatalog(
        string servicePrefix, string operation)
    {
        await using var factory = CreateFactory(enableReleaseSmoke: true);
        var client = factory.CreateClient();
        var stateStore = factory.Services.GetRequiredService<ICloudStateStore>();
        var existing = stateStore.CreateUpdate("1.0.0", "1.0.1", "Seeded fixture", "digest", 12,
            "robot", null, null);

        using var mutationRequest = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = operation.Equals("RemoveUpdate", StringComparison.OrdinalIgnoreCase)
                ? JsonContent.Create(new { id = existing.UpdateId })
                : JsonContent.Create(new
                {
                    fromVersion = "1.0.1",
                    toVersion = "1.0.2",
                    changes = "Must not be created",
                    subsystem = "robot"
                })
        };
        mutationRequest.Headers.TryAddWithoutValidation("X-Amz-Target", $"{servicePrefix}.{operation}");
        mutationRequest.Headers.TryAddWithoutValidation(ReleaseSmokeAuthorizationOptions.SecretHeaderName,
            "integration-test-secret");
        mutationRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "admin");
        mutationRequest.Headers.TryAddWithoutValidation("Cookie", "admin=true");
        mutationRequest.Headers.Host = "api.jibo.com";

        using var mutationResponse = await client.SendAsync(mutationRequest);
        Assert.Equal(HttpStatusCode.Forbidden, mutationResponse.StatusCode);
        Assert.Equal("no-store", mutationResponse.Headers.CacheControl?.ToString());
        Assert.Equal("application/json", mutationResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("{\"error\":\"forbidden\"}", await mutationResponse.Content.ReadAsStringAsync());
        Assert.Equal(new[] { existing.UpdateId }, stateStore.ListUpdates("robot").Select(update => update.UpdateId));
    }

    [Fact]
    public async Task UpdatePolling_RemainsAvailableAndEmptyWhenNoManifestMatches()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var stateStore = factory.Services.GetRequiredService<ICloudStateStore>();
        var stagedUpdate = stateStore.CreateUpdate("1.0.0", "1.0.1", "Pollable fixture", "digest", 12,
            "robot", null, null);

        using var emptyListRequest = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { subsystem = "empty-robot" })
        };
        emptyListRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Update_20160301.ListUpdates");
        emptyListRequest.Headers.Host = "api.jibo.com";
        using var emptyListResponse = await client.SendAsync(emptyListRequest);
        Assert.Equal(HttpStatusCode.OK, emptyListResponse.StatusCode);
        Assert.Equal("[]", await emptyListResponse.Content.ReadAsStringAsync());

        using var noUpdateRequest = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { subsystem = "empty-robot", fromVersion = "1.0.0" })
        };
        noUpdateRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Update_20160715.GetUpdateFrom");
        noUpdateRequest.Headers.Host = "api.jibo.com";
        using var noUpdateResponse = await client.SendAsync(noUpdateRequest);
        Assert.Equal(HttpStatusCode.NoContent, noUpdateResponse.StatusCode);

        using var matchingListRequest = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { subsystem = "robot" })
        };
        matchingListRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Update_20160301.ListUpdates");
        matchingListRequest.Headers.Host = "api.jibo.com";
        using var matchingListResponse = await client.SendAsync(matchingListRequest);
        Assert.Equal(HttpStatusCode.OK, matchingListResponse.StatusCode);
        Assert.Contains(stagedUpdate.UpdateId, await matchingListResponse.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        using var matchingGetRequest = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { subsystem = "robot", fromVersion = "1.0.0", filter = (string?)null })
        };
        matchingGetRequest.Headers.TryAddWithoutValidation("X-Amz-Target", "Update_20160715.GetUpdateFrom");
        matchingGetRequest.Headers.Host = "api.jibo.com";
        using var matchingGetResponse = await client.SendAsync(matchingGetRequest);
        Assert.Equal(HttpStatusCode.OK, matchingGetResponse.StatusCode);
        Assert.Contains(stagedUpdate.UpdateId, await matchingGetResponse.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("""{"subsystem":"robot"}""")]
    [InlineData("""{"subsystem":"robot","fromVersion":null}""")]
    [InlineData("""{"subsystem":"robot","fromVersion":1}""")]
    [InlineData("""{"subsystem":"robot","fromVersion":"  "}""")]
    [InlineData("""{"fromVersion":"1.0.0"}""")]
    [InlineData("""{"subsystem":false,"fromVersion":"1.0.0"}""")]
    [InlineData("""{"subsystem":"*","fromVersion":"1.0.0"}""")]
    [InlineData("""{"subsystem":" ALL ","fromVersion":"1.0.0"}""")]
    [InlineData("""{"subsystem":"robot","fromVersion":"1.0.0","filter":false}""")]
    [InlineData("""{"subsystem":"other","subsystem":"robot","fromVersion":"1.0.0"}""")]
    public async Task VersionedUpdatePolling_RequiresUnambiguousSubsystemAndSourceVersion(string body)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        factory.Services.GetRequiredService<ICloudStateStore>()
            .CreateUpdate("1.0.0", "1.0.1", "Pollable fixture", "digest", 12, "robot", null, null);

        foreach (var operation in new[] { "GetUpdateFrom", "ListUpdatesFrom" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation("X-Amz-Target", $"Update_20160715.{operation}");
            request.Headers.Host = "api.jibo.com";
            using var response = await client.SendAsync(request);
            var isList = operation == "ListUpdatesFrom";
            Assert.Equal(isList ? HttpStatusCode.OK : HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(isList ? "[]" : string.Empty, await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task HttpProtocolDispatch_RecordsExactAggregateApplicationBytes()
    {
        var metrics = new RecordingTransportMetrics();
        await using var factory = CreateFactory(metrics);
        var client = factory.CreateClient();
        const string requestBody = "{\"probe\":\"café\"}";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = new StringContent(requestBody, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("X-Amz-Target", "Account_20160715.CreateHubToken");
        request.Headers.Host = "api.jibo.com";

        var response = await client.SendAsync(request);
        var responseBytes = await response.Content.ReadAsByteArrayAsync();

        var inbound = Assert.Single(metrics.HttpPayloads, item => item.Direction == "in");
        var outbound = Assert.Single(metrics.HttpPayloads, item => item.Direction == "out");
        Assert.Equal(Encoding.UTF8.GetByteCount(requestBody), inbound.Bytes);
        Assert.Equal(responseBytes.Length, outbound.Bytes);
        Assert.All(metrics.HttpPayloads, item =>
        {
            Assert.Equal("protocol", item.EndpointClass);
            Assert.Equal("POST", item.Method);
            Assert.Equal(200, item.StatusCode);
        });
    }

    [Fact]
    public async Task WebSocket_MissingTokenOnNeoHubListen_ReturnsUnauthorized()
    {
        await using var factory = CreateFactory();
        var client = factory.Server.CreateWebSocketClient();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ConnectAsync(new Uri("ws://neo-hub.jibo.com/"), CancellationToken.None));

        Assert.Contains("401", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebSocket_MissingTokenOnSelfHostedListenRoute_ReturnsUnauthorized()
    {
        await using var factory = CreateFactory();
        var client = factory.Server.CreateWebSocketClient();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ConnectAsync(new Uri("ws://localhost/v1/listen"), CancellationToken.None));

        Assert.Contains("401", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebSocket_CreateHubTokenBearerOnExactListenRoute_Connects()
    {
        await using var factory = CreateFactory();
        var protocolClient = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.TryAddWithoutValidation("X-Amz-Target", "Account_20160715.CreateHubToken");
        request.Headers.Host = "api.jibo.com";

        var response = await protocolClient.SendAsync(request);
        var payload = await response.Content.ReadFromJsonAsync<CreateHubTokenResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payload);
        Assert.False(string.IsNullOrWhiteSpace(payload.Token));

        var webSocketClient = factory.Server.CreateWebSocketClient();
        webSocketClient.ConfigureRequest = socketRequest =>
            socketRequest.Headers.Authorization = $"Bearer {payload.Token}";

        using var socket = await webSocketClient.ConnectAsync(
            new Uri("ws://localhost/v1/listen"), CancellationToken.None);

        Assert.Equal(WebSocketState.Open, socket.State);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "test-complete", CancellationToken.None);
    }

    [Fact]
    public async Task WebSocket_TokenPathOnSelfHostedListenRoute_Connects()
    {
        await using var factory = CreateFactory();
        var client = factory.Server.CreateWebSocketClient();
        var token = await IssueHubTokenAsync(factory);

        using var socket =
            await client.ConnectAsync(new Uri($"ws://localhost/v1/listen/{token}"), CancellationToken.None);

        Assert.Equal(WebSocketState.Open, socket.State);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "test-complete", CancellationToken.None);
    }

    [Fact]
    public async Task WebSocket_TokenPathOnNeoHubListen_Connects()
    {
        await using var factory = CreateFactory();
        var client = factory.Server.CreateWebSocketClient();
        var token = await IssueHubTokenAsync(factory);

        using var socket =
            await client.ConnectAsync(new Uri($"ws://neo-hub.jibo.com/{token}"), CancellationToken.None);

        Assert.Equal(WebSocketState.Open, socket.State);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "test-complete", CancellationToken.None);
    }

    [Fact]
    public async Task WebSocket_UnknownTokenOnNeoHubListen_ReturnsUnauthorized()
    {
        await using var factory = CreateFactory();
        var client = factory.Server.CreateWebSocketClient();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ConnectAsync(new Uri("ws://neo-hub.jibo.com/not-an-issued-token"), CancellationToken.None));

        Assert.Contains("401", exception.Message, StringComparison.Ordinal);
    }

    private static async Task<string> IssueHubTokenAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.TryAddWithoutValidation("X-Amz-Target", "Account_20160715.CreateHubToken");
        request.Headers.Host = "api.jibo.com";

        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<CreateHubTokenResponse>();

        Assert.NotNull(payload);
        return payload.Token;
    }

    [Fact]
    public async Task ScheduledBackupPollReturnsOnlyTheAuthenticatedRobotsCommand()
    {
        var access = new Application.RuntimeAccessTests.Client();
        var commands = new RecordingBackupCommands(Guid.NewGuid());
        await using var root = CreateFactory();
        await using var factory = WithBackupPoll(root, access, commands);
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = SignedBackupPoll(factory);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var field = Assert.Single(json.RootElement.EnumerateObject());
            Assert.Equal("uploadId", field.Name);
            Assert.Equal(commands.UploadId, field.Value.GetGuid());
        }

        Assert.Equal(new[] { access.Identity.RobotId, access.Identity.RobotId }, commands.Polls);
        commands.UploadId = null;
        using var emptyRequest = SignedBackupPoll(factory);
        using var empty = await client.SendAsync(emptyRequest);
        Assert.Equal(HttpStatusCode.NoContent, empty.StatusCode);

        access.Allowed = false;
        using var deniedRequest = SignedBackupPoll(factory);
        using var denied = await client.SendAsync(deniedRequest);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(3, commands.Polls.Count);
    }

    [Theory]
    [InlineData("absent-source", HttpStatusCode.NotFound)]
    [InlineData("disabled-authorization", HttpStatusCode.Forbidden)]
    [InlineData("unsigned-target", HttpStatusCode.Forbidden)]
    [InlineData("modified-target", HttpStatusCode.Forbidden)]
    [InlineData("invalid-signature", HttpStatusCode.Forbidden)]
    [InlineData("mismatched-payload-digest", HttpStatusCode.Forbidden)]
    [InlineData("spoofed-device", HttpStatusCode.Forbidden)]
    [InlineData("caller-fields", HttpStatusCode.BadRequest)]
    public async Task ScheduledBackupPollRejectsRequestsBeforeConsultingCommandSource(
        string scenario, HttpStatusCode status)
    {
        IRuntimeAccessClient access = scenario == "disabled-authorization"
            ? new UnavailableRuntimeAccessClient(false)
            : new Application.RuntimeAccessTests.Client();
        var commands = new RecordingBackupCommands(Guid.NewGuid());
        await using var root = CreateFactory();
        await using var factory = WithBackupPoll(root, access, scenario == "absent-source" ? null : commands);
        using var client = factory.CreateClient();
        using var request = SignedBackupPoll(factory, scenario);
        using var response = await client.SendAsync(request);

        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Empty(commands.Polls);
    }

    [Theory]
    [InlineData("valid", HttpStatusCode.OK)]
    [InlineData("disabled", HttpStatusCode.NotFound)]
    [InlineData("unsigned-target", HttpStatusCode.Forbidden)]
    [InlineData("mismatched-payload-digest", HttpStatusCode.Forbidden)]
    [InlineData("spoofed-device", HttpStatusCode.Forbidden)]
    [InlineData("extra-field", HttpStatusCode.BadRequest)]
    [InlineData("numeric-digest", HttpStatusCode.BadRequest)]
    [InlineData("oversize", HttpStatusCode.BadRequest)]
    [InlineData("no-reservation", HttpStatusCode.Forbidden)]
    public async Task SignedBackupUploadAuthorizationUsesOnlyVerifiedRobotAndManifest(
        string scenario, HttpStatusCode expected)
    {
        var access = new Application.RuntimeAccessTests.Client();
        var uploads = new RecordingBackupUploads(scenario == "no-reservation" ? null : new string('a', 64));
        await using var root = CreateFactory();
        await using var factory = WithBackupPoll(root, access, null, scenario == "disabled" ? null : uploads);
        using var client = factory.CreateClient();
        var upload = Guid.NewGuid();
        var digest = new string('b', 64);
        var body = $"{{\"uploadId\":\"{upload}\",\"bytes\":42,\"sha256\":\"{digest}\"}}";
        if (scenario == "extra-field") body = body[..^1] + ",\"assignmentId\":\"forged\"}";
        if (scenario == "numeric-digest") body = body.Replace($"\"{digest}\"", new string('1', 64));
        if (scenario == "oversize") body += new string(' ', IScheduledBackupUploadAuthorizer.MaximumManifestBytes);
        using var request = SignedBackupPoll(factory, scenario, body, IScheduledBackupUploadAuthorizer.ProtocolTarget);
        using var response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (scenario is "valid" or "no-reservation")
        {
            Assert.Equal((access.Identity.RobotId, new ScheduledBackupUploadManifest(upload, 42, digest)),
                Assert.Single(uploads.Requests));
        }
        else
        {
            Assert.Empty(uploads.Requests);
        }

        if (expected == HttpStatusCode.OK)
        {
            using var reply = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var field = Assert.Single(reply.RootElement.EnumerateObject());
            Assert.Equal("uploadToken", field.Name);
            Assert.Equal(uploads.Token, field.Value.GetString());
        }
    }

    private sealed class RecordingBackupUploads(string? token) : IScheduledBackupUploadAuthorizer
    {
        public string? Token { get; } = token;
        public List<(Guid Robot, ScheduledBackupUploadManifest Manifest)> Requests { get; } = [];

        public Task<string?> AuthorizeAsync(Guid authenticatedRobotId, ScheduledBackupUploadManifest manifest,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add((authenticatedRobotId, manifest));
            return Task.FromResult(Token);
        }
    }

    private static WebApplicationFactory<Program> WithBackupPoll(WebApplicationFactory<Program> factory,
        IRuntimeAccessClient access, RecordingBackupCommands? commands, RecordingBackupUploads? uploads = null)
        => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("OpenJibo:ManagedPairingCredentialEvidence:Enabled", "true");
        builder.UseSetting("OpenJibo:ManagedPairingCredentialEvidence:HmacKey",
            RuntimeAccessIssuer.Encode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRuntimeAccessClient>();
            services.AddSingleton(access);
            if (commands is not null) services.AddSingleton<IScheduledBackupCommandSource>(commands);
            if (uploads is not null) services.AddSingleton<IScheduledBackupUploadAuthorizer>(uploads);
        });
    });

    private static HttpRequestMessage SignedBackupPoll(WebApplicationFactory<Program> factory, string scenario = "",
        string? manifest = null, string operation = IScheduledBackupCommandSource.ProtocolTarget)
    {
        var account = factory.Services.GetRequiredService<ICloudStateStore>().GetAccount();
        string[] signedHeaders = scenario == "unsigned-target"
            ? ["host", "x-amz-content-sha256", "x-amz-date"]
            : ["host", "x-amz-content-sha256", "x-amz-date", "x-amz-target"];
        var body = manifest ?? (scenario == "caller-fields" ? """{"robotId":"another-robot"}""" : string.Empty);
        var target = scenario == "modified-target" ? "Backup_20151111.List" : operation;
        var digest = scenario == "mismatched-payload-digest" ? new string('0', 64) : null;
        var signed = Protocol.AwsSigV4RequestVerifierTests.Sign(account, body, DateTimeOffset.UtcNow,
            signedHeaders, advertisedPayloadHash: digest, region: "api", target: target);
        var request = new HttpRequestMessage(HttpMethod.Post, "/")
        { Content = new StringContent(body, Encoding.UTF8, "application/x-amz-json-1.1") };
        foreach (var (name, value) in signed.Headers)
            request.Headers.TryAddWithoutValidation(name, scenario == "invalid-signature" && name == "Authorization"
                ? value[..^64] + new string('0', 64)
                : value);
        request.Headers.Remove("X-Amz-Target");
        request.Headers.TryAddWithoutValidation("X-Amz-Target", operation);
        if (scenario == "spoofed-device")
            request.Headers.TryAddWithoutValidation("X-Jibo-RobotId", "synthetic-wrong-device");
        return request;
    }

    private sealed class RecordingBackupCommands(Guid uploadId) : IScheduledBackupCommandSource
    {
        public Guid? UploadId { get; set; } = uploadId;
        public List<Guid> Polls { get; } = [];

        public Task<Guid?> PollAsync(Guid authenticatedRobotId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Polls.Add(authenticatedRobotId);
            return Task.FromResult(UploadId);
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(ITransportMetrics? transportMetrics = null,
        bool enableReleaseSmoke = false)
    {
        var root = Path.Combine(Path.GetTempPath(), $"openjibo-api-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("OpenJibo:Deployment:Mode", "self-hosted-isolated");
                builder.UseSetting("OpenJibo:Telemetry:DirectoryPath", Path.Combine(root, "websocket"));
                builder.UseSetting("OpenJibo:ProtocolTelemetry:DirectoryPath", Path.Combine(root, "http"));
                builder.UseSetting("OpenJibo:TurnTelemetry:DirectoryPath", Path.Combine(root, "turn"));
                builder.UseSetting("OpenJibo:State:PersistencePath", Path.Combine(root, "cloud-state.json"));
                builder.UseSetting("OpenJibo:PersonalMemory:PersistencePath",
                    Path.Combine(root, "personal-memory.json"));
                builder.UseSetting("OpenJibo:Media:DirectoryPath", Path.Combine(root, "media"));
                builder.UseSetting("OpenJibo:Stt:EnableLocalWhisperCpp", "false");
                builder.UseSetting("OpenJibo:Stt:EnableWhisperServer", "false");
                if (enableReleaseSmoke)
                {
                    builder.UseSetting("OpenJibo:ReleaseSmoke:Enabled", "true");
                    builder.UseSetting("OpenJibo:ReleaseSmoke:Secret", "integration-test-secret");
                }
                if (transportMetrics is not null)
                    builder.ConfigureServices(services => services.AddSingleton(transportMetrics));
            });
    }

    private sealed record HealthResponse(bool Ok, string Service, string Version);

    private sealed record ReplicaHealthResponse(bool Ok, string Revision, string Replica, string InstanceId);

    private sealed record CreateHubTokenResponse(string Token);

    private sealed class RecordingTransportMetrics : ITransportMetrics
    {
        public List<HttpPayloadRecord> HttpPayloads { get; } = [];

        public void HttpPayload(string direction, string endpointClass, string method, int statusCode, long bytes) =>
            HttpPayloads.Add(new HttpPayloadRecord(direction, endpointClass, method, statusCode, bytes));

        public void WebSocketConnectionOpened(string socketKind) { }
        public void WebSocketConnectionClosed(string socketKind) { }
        public void WebSocketMessage(string direction, string socketKind, string payloadClass, string? messageClass,
            long bytes)
        { }
        public void ActiveSessionsChanged(long delta) { }
        public void BufferedAudioAccepted(long bytes) { }
        public void BufferedAudioLimitRejected(long bytes) { }
        public void ActiveTurnsChanged(long delta) { }
        public void TurnPhaseCompleted(string phase, string outcome, double durationMilliseconds) { }
        public void TurnFinalizationSuppressed(string reason) { }
        public void TurnRepliesEmitted(long count, bool hasEndOfStream) { }
        public void PersistenceCacheAccess(string store, string result) { }
        public void PostgreSqlPoolConfigured(string store, int maximumConnections) { }
    }

    private sealed record HttpPayloadRecord(
        string Direction,
        string EndpointClass,
        string Method,
        int StatusCode,
        long Bytes);
}

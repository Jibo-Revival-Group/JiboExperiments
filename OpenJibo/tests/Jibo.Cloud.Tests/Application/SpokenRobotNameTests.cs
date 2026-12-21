using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Domain.Models;
using Jibo.Cloud.Infrastructure.Content;
using Jibo.Cloud.Infrastructure.Persistence;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Tests.Application;

public sealed class SpokenRobotNameTests
{
    [Fact]
    public async Task RobotReadsItsOwnUpdatedPortalNameAndCanReturnToJibo()
    {
        var store = new InMemoryCloudStateStore();
        store.UpsertDevice(new DeviceRegistration { DeviceId = "device-a", RobotId = "robot-a" });
        store.UpsertDevice(new DeviceRegistration { DeviceId = "device-b", RobotId = "robot-b" });
        store.RenameDeviceName("device-a", "Patrick");
        store.RenameDeviceName("device-b", "Pixel");
        var service = new JiboInteractionService(
            new JiboExperienceContentCache(new InMemoryJiboExperienceContentRepository()),
            new DefaultJiboRandomizer(), new InMemoryPersonalMemoryStore(), cloudStateStore: store);

        Assert.Equal("My name is Patrick.", (await service.BuildDecisionAsync(Turn("What's your name?", "device-a"))).ReplyText);
        Assert.Equal("My name is Pixel.", (await service.BuildDecisionAsync(Turn("What's your name?", "device-b"))).ReplyText);
        var combined = await service.BuildDecisionAsync(Turn("What are you and what's your name?", "device-a"));
        Assert.Contains("My name is Patrick.", combined.ReplyText);
        Assert.Equal("robot-a", store.FindDeviceByFriendlyId("device-a")!.RobotId);

        var unverified = await service.BuildDecisionAsync(Turn("What's your name?", "missing"));
        Assert.Equal("CCWhatsYourName", unverified.SkillPayload!["mim_id"]);
        store.RenameDeviceName("device-a", "Jibo");
        var reset = await service.BuildDecisionAsync(Turn("What's your name?", "device-a"));
        Assert.Equal("CCWhatsYourName", reset.SkillPayload!["mim_id"]);
    }

    private static TurnContext Turn(string transcript, string deviceId) => new()
    {
        RawTranscript = transcript,
        Attributes = new Dictionary<string, object?>
        {
            ["messageType"] = "LISTEN",
            ["listenRules"] = new[] { "launch" },
            ["registeredDeviceId"] = deviceId
        }
    };
}

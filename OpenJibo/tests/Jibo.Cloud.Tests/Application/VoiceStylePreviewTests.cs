using System.Text.Json;
using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Domain.Models;
using Jibo.Cloud.Infrastructure.Content;
using Jibo.Cloud.Infrastructure.Persistence;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Tests.Application;

public sealed class VoiceStylePreviewTests
{
    [Theory]
    [InlineData("Preview your normal voice.", "neutral")]
    [InlineData("Preview your enthusiastic voice.", "enthusiastic")]
    [InlineData("Please preview your sheepish voice.", "sheepish")]
    public async Task PreviewCarriesOneExplicitStyleInTheStockSpeechPayload(string transcript, string style)
    {
        var broker = new DemoConversationBroker(CreateService());
        var turn = MakeTurn(transcript);
        var plan = await broker.HandleTurnAsync(turn);
        Assert.Equal("voice_style_preview", plan.IntentName);
        Assert.Equal("griffin", Assert.Single(plan.Actions.OfType<SpeakAction>()).Voice);
        Assert.False(plan.FollowUp.KeepMicOpen);
        Assert.Empty(plan.Actions.OfType<ListenAction>());

        var messages = ResponsePlanToSocketMessagesMapper.Map(plan, turn, new CloudSession(), emitSkillActions: true);
        var envelopes = messages.Select(message => JsonSerializer.Deserialize<JsonElement>(message.Text!));
        var action = Assert.Single(envelopes, body => body.GetProperty("type").GetString() == "SKILL_ACTION");
        var play = action.GetProperty("data").GetProperty("action").GetProperty("config").GetProperty("jcp")
            .GetProperty("config").GetProperty("play");
        Assert.Equal($"<speak><style set='{style}'>I am glad we get to spend time together today.</style></speak>",
            play.GetProperty("esml").GetString());
        Assert.Equal($"voice-style-preview-{style}", play.GetProperty("meta").GetProperty("prompt_id").GetString());

        var next = await broker.HandleTurnAsync(MakeTurn("What's your cloud version?"));
        Assert.Equal("cloud_version", next.IntentName);
        Assert.Equal("griffin", Assert.Single(next.Actions.OfType<SpeakAction>()).Voice);
    }

    [Fact]
    public async Task PreviewDoesNotTakeOverAGalleryListen()
    {
        var decision = await CreateService().BuildDecisionAsync(MakeTurn("Preview your enthusiastic voice.",
            ["gallery/item_view"]));
        Assert.Equal("skill_listen", decision.IntentName);
    }

    private static JiboInteractionService CreateService() => new(
        new JiboExperienceContentCache(new InMemoryJiboExperienceContentRepository()),
        new DefaultJiboRandomizer(), new InMemoryPersonalMemoryStore());

    private static TurnContext MakeTurn(string transcript, string[]? listenRules = null) => new()
    {
        RawTranscript = transcript,
        Attributes = new Dictionary<string, object?>
        {
            ["messageType"] = "LISTEN",
            ["transID"] = "voice-style-preview-test",
            ["listenRules"] = listenRules ?? ["launch"]
        }
    };
}

using Jibo.Cloud.Application.Abstractions;
using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Infrastructure.Content;
using Jibo.Cloud.Infrastructure.Holidays;
using Jibo.Cloud.Infrastructure.Persistence;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Tests.Application;

public sealed class CountdownInteractionServiceTests
{
    [Fact]
    public async Task BuildDecisionAsync_Christmas_ReturnsDayCountFromReferenceDate()
    {
        var service = CreateService(LoadCatalog());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "hey jibo how long until christmas",
            NormalizedTranscript = "hey jibo how long until christmas",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-07-12T12:00:00-04:00"}}}"""
            }
        });

        Assert.Equal("countdown", decision.IntentName);
        Assert.Equal("Christmas Day is in 166 days.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_Monday_ReturnsDaysUntilNextMonday()
    {
        var service = CreateService(LoadCatalog());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how long until monday",
            NormalizedTranscript = "how long until monday",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-07-12T12:00:00-04:00"}}}"""
            }
        });

        Assert.Equal("countdown", decision.IntentName);
        Assert.Equal("Monday is in 1 day.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AprilNinth_ReturnsDaysUntilDate()
    {
        var service = CreateService(LoadCatalog());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how long until april ninth",
            NormalizedTranscript = "how long until april ninth",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-07-12T12:00:00-04:00"}}}"""
            }
        });

        Assert.Equal("countdown", decision.IntentName);
        Assert.Equal("April 9 is in 271 days.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnknownTarget_ReturnsClarification()
    {
        var service = CreateService(LoadCatalog());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how long until something unknown",
            NormalizedTranscript = "how long until something unknown"
        });

        Assert.Equal("countdown", decision.IntentName);
        Assert.Equal(
            "I didn't catch what you're asking about. Try asking how long until Christmas.",
            decision.ReplyText);
    }

    [Theory]
    [InlineData("how long until christmas", "Christmas Day is in 166 days.")]
    [InlineData("how many days till monday", "Monday is in 1 day.")]
    [InlineData("how long until april ninth", "April 9 is in 271 days.")]
    [InlineData("how long until something unknown", "I didn't catch what you're asking about.")]
    public async Task BuildDecisionAsync_CompoundCountdown_UsesOnlyItsTargetAndKeepsFollowingRequest(
        string question, string expectedReply)
    {
        var service = CreateService(LoadCatalog());
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = $"tell me a riddle, then {question}, then tell me your cloud version",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-07-12T12:00:00-04:00"}}}"""
            }
        });

        Assert.Equal("compound_conversation", decision.IntentName);
        Assert.Equal(new[] { "robot_tell_riddle", "countdown", "cloud_version" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        Assert.Contains(expectedReply, decision.ReplyText);
    }

    private static IHolidayCountdownCatalog LoadCatalog()
    {
        var catalogPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..",
            "..",
            "..",
            "..",
            "..",
            "src",
            "Jibo.Cloud",
            "dotnet",
            "src",
            "Jibo.Cloud.Infrastructure",
            "Content",
            "HolidayCountdownCatalog.json"));
        return new HolidayCountdownCatalogLoader().LoadFromFile(catalogPath);
    }

    private static JiboInteractionService CreateService(IHolidayCountdownCatalog catalog)
    {
        return new JiboInteractionService(
            new JiboExperienceContentCache(new InMemoryJiboExperienceContentRepository()),
            new FirstItemRandomizer(),
            new InMemoryPersonalMemoryStore(),
            holidayCountdownCatalog: catalog);
    }

    private sealed class FirstItemRandomizer : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items) => items[0];
    }
}

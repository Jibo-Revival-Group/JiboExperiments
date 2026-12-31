using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Infrastructure.Content;
using Jibo.Cloud.Infrastructure.Persistence;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Tests.Application;

public sealed class RepeatLastCommandInteractionServiceTests
{
    [Theory]
    [InlineData("hey jibo do that again")]
    [InlineData("Hey Jibo, once more, please.")]
    public async Task BuildDecisionAsync_RepeatRequest_ReplaysLastCommand(string transcript)
    {
        var store = new RepeatLastCommandStore();
        var service = CreateService(store, new FixedIndexRandomizer(3));

        var first = await service.BuildDecisionAsync(CreateTurn("hey jibo roll a dice", "robot-a"));
        Assert.Equal("roll_dice", first.IntentName);

        var repeat = await service.BuildDecisionAsync(CreateTurn(transcript, "robot-a"));
        Assert.Equal("roll_dice", repeat.IntentName);
        Assert.Equal("It landed on 4.", repeat.ReplyText);
    }

    [Theory]
    [InlineData("repeat", "robot_idle_repeat")]
    [InlineData("Come again?", "robot_idle_repeat")]
    [InlineData("Could you say that again?", "robot_idle_repeat")]
    [InlineData("Say what?", "robot_partial_say_what")]
    [InlineData("Nothing.", "robot_partial_nevermind")]
    [InlineData("You got that wrong.", "robot_acknowledges_wrong_answer")]
    [InlineData("continue", "robot_idle_continue")]
    [InlineData("I'm all done", "robot_idle_done")]
    [InlineData("Go on, please.", "robot_idle_continue")]
    [InlineData("Keep going", "robot_idle_continue")]
    [InlineData("We're all done", "robot_idle_done")]
    [InlineData("I am finished", "robot_idle_done")]
    [InlineData("We are finished", "robot_idle_done")]
    public async Task BuildDecisionAsync_IdleFollowUp_DoesNotReplaceReplayableCommand(
        string transcript, string expectedIntent)
    {
        var service = CreateService(new RepeatLastCommandStore(), new FixedIndexRandomizer(3));
        await service.BuildDecisionAsync(CreateTurn("roll a dice", "robot-a"));

        var followUp = await service.BuildDecisionAsync(CreateTurn(transcript, "robot-a"));
        var replay = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));

        Assert.Equal(expectedIntent, followUp.IntentName);
        Assert.Equal("roll_dice", replay.IntentName);
        Assert.Equal("It landed on 4.", replay.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoThatAgain_WithColdStore_ReturnsDontRemember()
    {
        var store = new RepeatLastCommandStore();
        var service = CreateService(store);

        var decision = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));

        Assert.Equal("repeat_last_command", decision.IntentName);
        Assert.Equal("I don't remember what you asked me to do. What would you like?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoThatAgain_DoesNotLeakAcrossRobots()
    {
        var store = new RepeatLastCommandStore();
        var service = CreateService(store, new FixedIndexRandomizer(3));

        await service.BuildDecisionAsync(CreateTurn("hey jibo roll a dice", "robot-a"));

        var robotB = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-b"));

        Assert.Equal("repeat_last_command", robotB.IntentName);
        Assert.Equal("I don't remember what you asked me to do. What would you like?", robotB.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoThatAgainTwice_ReplaysOriginalCommandBothTimes()
    {
        var store = new RepeatLastCommandStore();
        var service = CreateService(store, new FixedIndexRandomizer(3));

        await service.BuildDecisionAsync(CreateTurn("hey jibo roll a dice", "robot-a"));

        var firstRepeat = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));
        var secondRepeat = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));

        Assert.Equal("roll_dice", firstRepeat.IntentName);
        Assert.Equal("roll_dice", secondRepeat.IntentName);
        Assert.Equal("It landed on 4.", firstRepeat.ReplyText);
        Assert.Equal("It landed on 4.", secondRepeat.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_IncompleteCompoundDoesNotReplaceTheLastCompleteCommand()
    {
        var service = CreateService(new RepeatLastCommandStore());
        var original = await service.BuildDecisionAsync(CreateTurn("could you beatbox and tell me a riddle", "robot-a"));
        Assert.Equal("compound_pegasus_quips", original.IntentName);
        var incomplete = await service.BuildDecisionAsync(CreateTurn("what are your plans for nascar and tell me a rid", "robot-a"));
        Assert.Equal("compound_request_incomplete", incomplete.IntentName);

        var repeat = await service.BuildDecisionAsync(CreateTurn("repeat that", "robot-a"));

        Assert.Equal("compound_pegasus_quips", repeat.IntentName);
        Assert.Equal(new[] { "robot_beatbox", "robot_tell_riddle" },
            Assert.IsType<string[]>(repeat.SkillPayload?["component_intents"]));
        var sections = Assert.IsType<Dictionary<string, object?>[]>(repeat.SkillPayload?["compound_sections"]);
        Assert.Contains("boots and", Assert.IsType<string>(sections[0]["text"]), StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(Assert.IsType<string>(sections[1]["text"])));

        var newRequest = await service.BuildDecisionAsync(CreateTurn("tell me another riddle", "robot-a"));
        Assert.Equal("robot_tell_riddle", newRequest.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoThatAgain_AfterTtlExpires_ReturnsDontRemember()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = new RepeatLastCommandStore(TimeSpan.FromMinutes(30), clock);
        var service = CreateService(store, new FixedIndexRandomizer(3));

        await service.BuildDecisionAsync(CreateTurn("hey jibo roll a dice", "robot-a"));

        clock.Advance(TimeSpan.FromMinutes(31));

        var decision = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));

        Assert.Equal("repeat_last_command", decision.IntentName);
        Assert.Equal("I don't remember what you asked me to do. What would you like?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoThatAgain_WithinWindow_RenewsTtl()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = new RepeatLastCommandStore(TimeSpan.FromMinutes(30), clock);
        var service = CreateService(store, new FixedIndexRandomizer(3));

        await service.BuildDecisionAsync(CreateTurn("hey jibo roll a dice", "robot-a"));

        // Advance almost to expiry, then repeat ? that renews the window.
        clock.Advance(TimeSpan.FromMinutes(29));
        var midWindow = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));
        Assert.Equal("roll_dice", midWindow.IntentName);

        // Another 29 minutes from the renew should still hit.
        clock.Advance(TimeSpan.FromMinutes(29));
        var stillAlive = await service.BuildDecisionAsync(CreateTurn("do that again", "robot-a"));
        Assert.Equal("roll_dice", stillAlive.IntentName);
    }

    private static TurnContext CreateTurn(string transcript, string robotId)
    {
        return new TurnContext
        {
            SessionId = $"session-{robotId}",
            DeviceId = robotId,
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["robotId"] = robotId,
                ["friendlyId"] = robotId
            }
        };
    }

    private static JiboInteractionService CreateService(
        RepeatLastCommandStore store,
        IJiboRandomizer? randomizer = null)
    {
        return new JiboInteractionService(
            new JiboExperienceContentCache(new InMemoryJiboExperienceContentRepository()),
            randomizer ?? new FixedIndexRandomizer(0),
            new InMemoryPersonalMemoryStore(),
            repeatLastCommandStore: store);
    }

    private sealed class FixedIndexRandomizer(int index) : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items) => items[index];
    }

    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}

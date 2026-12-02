using Jibo.Cloud.Tests.Application;
using System.Text;
using System.Text.Json;
using Jibo.Cloud.Application.Abstractions;
using Jibo.Cloud.Application.Services;
using Jibo.Cloud.Domain.Models;
using Jibo.Cloud.Infrastructure.Calendar;
using Jibo.Cloud.Infrastructure.Commute;
using Jibo.Cloud.Infrastructure.Content;
using Jibo.Cloud.Infrastructure.Persistence;
using Jibo.Runtime.Abstractions;
using Moq;

namespace Jibo.Cloud.Tests.WebSockets;

[Collection("Environment variable tests")]
public sealed class JiboInteractionServiceTests
{
    private const string PersonalReportStateKey = "personalReportState";
    private const string PersonalReportNoMatchCountKey = "personalReportNoMatchCount";
    private const string PersonalReportUserNameKey = "personalReportUserName";
    private const string PersonalReportUserVerifiedKey = "personalReportUserVerified";
    private const string PersonalReportWeatherEnabledKey = "personalReportWeatherEnabled";
    private const string PersonalReportCalendarEnabledKey = "personalReportCalendarEnabled";
    private const string PersonalReportCommuteEnabledKey = "personalReportCommuteEnabled";
    private const string PersonalReportNewsEnabledKey = "personalReportNewsEnabled";
    private const string HouseholdListStateKey = "householdListState";
    private const string HouseholdListTypeKey = "householdListType";
    private const string HouseholdListDisplayTypeKey = "householdListDisplayType";
    private const string HouseholdListNoMatchCountKey = "householdListNoMatchCount";
    private const string HouseholdListNoInputCountKey = "householdListNoInputCount";
    private const string ChitchatStateKey = "chitchatState";
    private const string ChitchatRouteKey = "chitchatRoute";
    private const string ChitchatEmotionKey = "chitchatEmotion";
    private const string GreetingRouteKey = "greetingsRoute";
    private const string GreetingSpeakerKey = "greetingsSpeaker";
    private const string GreetingLastProactiveUtcKey = "greetingsLastProactiveUtc";
    private const string GreetingLastReactiveUtcKey = "greetingsLastReactiveUtc";

    [Theory]
    [InlineData("tell me a joke", "joke")]
    [InlineData("what time is it", "time")]
    [InlineData("what are your plans for christmas", "seasonal_plans_for_christmas")]
    public async Task BuildDecisionAsync_HolidayLookupIsNotRequiredForUnrelatedTurns(string transcript, string intent)
    {
        var store = new Mock<ICloudStateStore>();
        store.Setup(value => value.GetHolidays(It.IsAny<string?>()))
            .Throws(new InvalidOperationException("An unrelated turn must not wait for the holiday provider."));
        var service = CreateService(cloudStateStore: store.Object);
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript, NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?> { ["accountId"] = "test-account", ["loopId"] = "test-loop" }
        });
        Assert.Equal(intent, decision.IntentName);
        store.Verify(value => value.GetHolidays(It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task BuildDecisionAsync_HolidayLookupRemainsScopedForGreeting()
    {
        var store = new Mock<ICloudStateStore>();
        store.Setup(value => value.GetHolidays("test-loop")).Returns([
            new HolidayRecord { Name = "Christmas Day", Date = new DateOnly(2026,12,25), IsEnabled = true }
        ]);
        var service = CreateService(cloudStateStore: store.Object);
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "merry christmas", NormalizedTranscript = "merry christmas",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "test-account", ["loopId"] = "test-loop",
                ["context"] = """{"runtime":{"location":{"iso":"2026-12-25T12:00:00-05:00"}}}"""
            }
        });
        Assert.Equal("seasonal_holiday_greeting", decision.IntentName);
        Assert.Equal("HolidayResponse", decision.ContextUpdates![ChitchatRouteKey]);
        store.Verify(value => value.GetHolidays("test-loop"), Times.Once);
        store.Verify(value => value.GetHolidays(It.Is<string?>(id => id != "test-loop")), Times.Never);
    }

    [Fact]
    public async Task BuildDecisionAsync_Joke_UsesCatalogBackedRandomContent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me a joke",
            NormalizedTranscript = "tell me a joke"
        });

        Assert.Equal("joke", decision.IntentName);
        Assert.Equal("@be/joke", decision.SkillName);
        Assert.Equal("Why did the robot cross the road? Because it was programmed by the chicken.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_RosterPersistenceFailure_DoesNotTerminateSpeechTurn()
    {
        var cloudStateStore = new Mock<ICloudStateStore>();
        cloudStateStore
            .Setup(store => store.AddLoop(null, "tenant-account", "Royal-Current-Sage-Canvas",
                "Royal-Current-Sage-Canvas"))
            .Throws(new InvalidOperationException("Loop scope was not found."));
        cloudStateStore.Setup(store => store.GetHolidays(It.IsAny<string?>())).Returns([]);
        var service = CreateService(cloudStateStore: cloudStateStore.Object);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me a joke",
            NormalizedTranscript = "tell me a joke",
            DeviceId = "Royal-Current-Sage-Canvas",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "tenant-account",
                ["robotFriendlyId"] = "Royal-Current-Sage-Canvas",
                ["context"] =
                    """{"runtime":{"loop":{"users":[{"id":"person-1","firstName":"Ada","type":"owner"}]}}}"""
            }
        });

        Assert.Equal("joke", decision.IntentName);
        Assert.Equal("Why did the robot cross the road? Because it was programmed by the chicken.", decision.ReplyText);
        cloudStateStore.Verify(store => store.AddLoop(null, "tenant-account", "Royal-Current-Sage-Canvas",
            "Royal-Current-Sage-Canvas"), Times.Once);
    }

    [Theory]
    [InlineData("knock knock")]
    [InlineData("nock nock")]
    public async Task BuildDecisionAsync_KnockKnockVariants_RouteToJoke(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("joke", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_FunFact_UsesApiFactWhenProviderReturnsOne()
    {
        var service = CreateService(funFactProvider: new StubFunFactProvider("Switzerland is the only country with a square flag."));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "hey jibo tell me a fun fact",
            NormalizedTranscript = "hey jibo tell me a fun fact"
        });

        Assert.Equal("fun_fact", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("Switzerland is the only country with a square flag.", decision.ReplyText);
        Assert.Equal("fun_fact", decision.SkillPayload!["replyType"]);
        Assert.Equal("fun_fact", decision.SkillPayload["factCategory"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_FunFact_FallsBackToCatalogWhenProviderReturnsNull()
    {
        var service = CreateService(funFactProvider: new StubFunFactProvider(null));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me a fun fact",
            NormalizedTranscript = "tell me a fun fact"
        });

        Assert.Equal("fun_fact", decision.IntentName);
        Assert.Equal("A shrimp's heart is in its head.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_Dance_UsesCatalogBackedAnimation()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do a dance",
            NormalizedTranscript = "do a dance"
        });

        Assert.Equal("dance", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        var catalog =
            await new InMemoryJiboExperienceContentRepository()
                .GetCatalogAsync(); // Ensure catalog is loaded for test coverage
        Assert.Contains(decision.ReplyText, catalog.DanceReplies);
        Assert.Equal(
            "<speak>Okay.<break size='0.2'/> Watch this.<anim cat='dance' filter='music, rom-upbeat' /></speak>",
            decision.SkillPayload!["esml"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoYouLikeToDance_UsesQuestionReplyStyleInsteadOfTriggeringDanceAnimation()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you like to dance",
            NormalizedTranscript = "do you like to dance"
        });

        Assert.Equal("dance_question", decision.IntentName);
        Assert.Null(decision.SkillName);
        Assert.Equal("I love to dance. Tell me to dance and I will show you a move.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_TwerkQuestion_PrefersSpecificTwerkIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you twerk",
            NormalizedTranscript = "can you twerk"
        });

        Assert.Equal("twerk", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
    }

    [Fact]
    public async Task BuildDecisionAsync_HowOldAreYou_UsesPersonaBirthdayForAgeReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how old are you",
            NormalizedTranscript = "how old are you",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-05-05T19:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("robot_how_old_are_you", decision.IntentName);
        Assert.DoesNotContain("birthday", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("old ago", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("old old", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            decision.ReplyText.Contains("first powered up", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains("who's counting", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains("old", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BuildDecisionAsync_HowOldAreYou_UsesRobotBirthdateAndSkipsBirthdayLine()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how old are you",
            NormalizedTranscript = "how old are you",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-07-26T19:00:00-04:00"},"loop":{"jibo":{"id":"robot-1","birthdate":1544234645598}}}}"""
            }
        });

        Assert.Equal("robot_how_old_are_you", decision.IntentName);
        Assert.DoesNotContain("birthday", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("old ago", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("old old", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            decision.ReplyText.Contains("December 8, 2018", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains(" days", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains("I'm 7", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains("I'm 7.", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains(" minutes", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BuildDecisionAsync_HowOldAreYou_OnBirthdayAllowsBirthdayLine()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how old are you",
            NormalizedTranscript = "how old are you",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-12-08T19:00:00-05:00"},"loop":{"jibo":{"id":"robot-1","birthdate":1544234645598}}}}"""
            }
        });

        Assert.Equal("robot_how_old_are_you", decision.IntentName);
        Assert.Contains("birthday", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("old ago", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("old old", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhenIsYourBirthday_UsesPersonaBirthdayReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "when's your birthday",
            NormalizedTranscript = "when's your birthday"
        });

        Assert.Equal("robot_birthday", decision.IntentName);
        Assert.Equal("My birthday is March 22, 2026.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhenIsYourBirthday_UsesRobotBirthdateFromContext()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "when's your birthday",
            NormalizedTranscript = "when's your birthday",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] =
                    """{"runtime":{"loop":{"jibo":{"id":"robot-1","birthdate":1544234645598}}}}"""
            }
        });

        Assert.Equal("robot_birthday", decision.IntentName);
        Assert.Equal("My birthday is December 8, 2018.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhatsYourBirthday_DoesNotFallThroughToDateIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's your birthday",
            NormalizedTranscript = "what's your birthday"
        });

        Assert.Equal("robot_birthday", decision.IntentName);
        Assert.Equal("My birthday is March 22, 2026.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhatsYourBday_DoesNotFallThroughToDateIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's your bday",
            NormalizedTranscript = "what's your bday"
        });

        Assert.Equal("robot_birthday", decision.IntentName);
        Assert.Equal("My birthday is March 22, 2026.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_GoodMorning_UsesReactiveGreetingWithRememberedName()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var cloudStateStore = new InMemoryCloudStateStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-a", "loop-a", "device-a"), "jake");
        var service = CreateService(memoryStore, cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "good morning",
            NormalizedTranscript = "good morning",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-07-27T08:00:00-04:00"},"perception":{"speaker":"person-a","peoplePresent":[{"id":"person-a"}]},"loop":{"users":[{"id":"person-a","firstName":"jake"}]}}}"""
            },
            DeviceId = "device-a"
        });

        Assert.Equal("good_morning", decision.IntentName);
        Assert.Contains("morning", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("ReactiveGreeting", decision.ContextUpdates![GreetingRouteKey]);
        Assert.Equal("person-a", decision.ContextUpdates[GreetingSpeakerKey]);
        Assert.True(DateTimeOffset.TryParse(decision.ContextUpdates[GreetingLastReactiveUtcKey]?.ToString(), out _));
        Assert.Contains(cloudStateStore.GetGreetingPresences("loop-a"),
            greeting => greeting.PersonId == "person-a" &&
                        greeting is { LastGreetingRoute: "ReactiveGreeting", LastGreetingIntent: "good_morning" });
    }

    [Fact]
    public async Task BuildDecisionAsync_GoodMorning_UsesPersonScopedNameWhenSpeakerIsKnown()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-a", "loop-a", "device-a", "person-1"), "alex");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "good morning",
            NormalizedTranscript = "good morning",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-07-27T08:00:00-04:00"},"perception":{"speaker":"person-1"},"loop":{"users":[{"id":"person-1","firstName":"jake"}]}}}"""
            },
            DeviceId = "device-a"
        });

        Assert.Equal("good_morning", decision.IntentName);
        Assert.Contains("morning", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("good morning", "2026-07-27T08:00:00-04:00", "ReactiveGreeting", "Good morning")]
    [InlineData("good morning", "2026-07-27T20:00:00-04:00", "PartOfDayCorrection", "any time of day")]
    [InlineData("good afternoon", "2026-07-27T15:00:00-04:00", "ReactiveGreeting", "Good afternoon")]
    [InlineData("good afternoon", "2026-07-27T21:00:00-04:00", "PartOfDayCorrection", "afternoon somewhere")]
    [InlineData("good evening", "2026-07-27T08:00:00-04:00", "PartOfDayCorrection", "don't think it's evening")]
    [InlineData("good night", "2026-07-27T08:00:00-04:00", "ReactiveGreeting", "Good night")]
    public async Task BuildDecisionAsync_TimeGreetings_UsePartOfDayCorrectionWhenClaimDoesNotMatch(
        string transcript,
        string localIsoTime,
        string expectedRoute,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = $"{{\"runtime\":{{\"location\":{{\"iso\":\"{localIsoTime}\"}}}}}}"
            }
        });

        Assert.Contains(expectedReplySnippet, decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(expectedRoute, decision.ContextUpdates![GreetingRouteKey]);
    }

    [Theory]
    [InlineData("merry christmas", "2026-07-27T12:00:00-04:00", "NotHoliday", "isn't Christmastime")]
    [InlineData("happy holidays", "2026-07-27T12:00:00-04:00", "NotHoliday", "don't think that's today")]
    [InlineData("merry christmas", "2026-12-25T12:00:00-05:00", "HolidayResponse", "Merry Christmas to you too")]
    [InlineData("merry christmas", "2026-12-20T12:00:00-05:00", "NotHoliday", "You too")]
    [InlineData("happy thanksgiving", "2026-07-27T12:00:00-04:00", "NotHoliday", "Thanksgiving")]
    public async Task BuildDecisionAsync_HolidayGreetings_UseNotHolidayWhenClaimDoesNotMatchToday(
        string transcript,
        string localIsoTime,
        string expectedRoute,
        string expectedReplySnippet)
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        var service = CreateService(cloudStateStore: cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = $"{{\"runtime\":{{\"location\":{{\"iso\":\"{localIsoTime}\"}}}}}}"
            }
        });

        Assert.Equal("seasonal_holiday_greeting", decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(
            decision,
            "seasonal_holiday_greeting",
            expectedReplySnippet);
        Assert.Equal(expectedRoute, decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhoAmI_UsesPersonScopedNameWhenSpeakerIsKnown()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-b", "loop-b", "device-b", "person-2"), "sam");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "who am i",
            NormalizedTranscript = "who am i",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-b",
                ["loopId"] = "loop-b",
                ["context"] =
                    """{"runtime":{"perception":{"speaker":"person-2"},"loop":{"users":[{"id":"person-2","firstName":"sam"}]}}}"""
            },
            DeviceId = "device-b"
        });

        Assert.Equal("memory_get_name", decision.IntentName);
        Assert.Equal("I think you are Sam.", decision.ReplyText);
    }

    [Theory]
    [InlineData("do you know me")]
    [InlineData("do you know me yet?")]
    [InlineData("do you remember me")]
    [InlineData("who is this")]
    [InlineData("can you recognize me")]
    public async Task BuildDecisionAsync_IdentityFollowUp_UsesPersonScopedNameWhenSpeakerIsKnown(string transcript)
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-c", "loop-c", "device-c", "person-3"), "taylor");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-c",
                ["loopId"] = "loop-c",
                ["context"] =
                    """{"runtime":{"perception":{"speaker":"person-3"},"loop":{"users":[{"id":"person-3","firstName":"taylor"}]}}}"""
            },
            DeviceId = "device-c"
        });

        Assert.Equal("memory_get_name", decision.IntentName);
        Assert.Equal("I think you are Taylor.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_IdentityFollowUp_RequestsNameWhenSpeakerIsUnknown()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you know me",
            NormalizedTranscript = "do you know me"
        });

        Assert.Equal("memory_get_name", decision.IntentName);
        Assert.Equal("I do not know your name yet. You can say, my name is Alex.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_IdentityFollowUp_DoesNotGuessFromPeoplePresentWhenSpeakerIsUnknown()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "who am i",
            NormalizedTranscript = "who am i",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-d",
                ["loopId"] = "loop-d",
                ["context"] =
                    """
                    {"runtime":{"perception":{"peoplePresent":["person-9"]},"loop":{"users":[{"id":"person-9","firstName":"Jake"}]}}}
                    """
            },
            DeviceId = "device-d"
        });

        Assert.Equal("memory_get_name", decision.IntentName);
        Assert.Equal("I do not know your name yet. You can say, my name is Alex.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhoAmI_UsesRecognizedSpeakersLoopNameWithoutConversationMemory()
    {
        var service = CreateService();
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "who am i",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"perception":{"speaker":"person-2","peoplePresent":["person-1","person-2"]},"loop":{"users":[{"id":"person-1","firstName":"James"},{"id":"person-2","firstName":"Jake"}]}}}"""
            }
        });

        Assert.Equal("memory_get_name", decision.IntentName);
        Assert.Equal("I think you are Jake.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerWithKnownIdentity_BuildsProactiveGreetingAndContext()
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        var service = CreateService(cloudStateStore: cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-05-21T15:00:00-05:00"},"perception":{"speaker":"person-1","peoplePresent":[{"id":"person-1"}]},"loop":{"users":[{"id":"person-1","firstName":"jake"}]}}}"""
            }
        });

        Assert.Equal("proactive_greeting", decision.IntentName);
        Assert.Contains("Jake", decision.ReplyText, StringComparison.Ordinal);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("ProactiveGreeting", decision.ContextUpdates![GreetingRouteKey]);
        Assert.Equal("person-1", decision.ContextUpdates[GreetingSpeakerKey]);
        Assert.True(DateTimeOffset.TryParse(decision.ContextUpdates[GreetingLastProactiveUtcKey]?.ToString(), out _));
        Assert.Contains(cloudStateStore.GetGreetingPresences("openjibo-default-loop"),
            greeting => greeting.PersonId == "person-1" &&
                        greeting is
                        {
                            LastGreetingRoute: "ProactiveGreeting", LastGreetingIntent: "proactive_greeting"
                        });
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerWithMultiplePeople_DoesNotBorrowLoopFirstName()
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        var service = CreateService(cloudStateStore: cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-05-21T15:00:00-05:00"},"perception":{"speaker":"person-1","peoplePresent":[{"id":"person-1"},{"id":"person-2"}]},"loop":{"users":[{"id":"person-1","firstName":"jake"},{"id":"person-2","firstName":"sam"}]}}}"""
            }
        });

        Assert.Equal("proactive_greeting", decision.IntentName);
        Assert.DoesNotContain("Jake", decision.ReplyText, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam", decision.ReplyText, StringComparison.Ordinal);
        Assert.Contains("I am glad to see you", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerInTheMorning_UsesGoodMorningProactiveTone()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-morning", "loop-morning", "device-morning", "person-9"),
            "jake");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-morning",
                ["loopId"] = "loop-morning",
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-05-21T09:00:00-05:00"},"perception":{"speaker":"person-9","peoplePresent":[{"id":"person-9"}]},"loop":{"users":[{"id":"person-9","firstName":"jake"}]}}}"""
            },
            DeviceId = "device-morning"
        });

        Assert.Equal("proactive_greeting", decision.IntentName);
        Assert.Contains("Good morning, Jake", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("welcome back", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_FirstMorningArrival_GreetsAfterPreviousNightGreeting()
    {
        var store = new Mock<ICloudStateStore>();
        var lastGreeting = DateTimeOffset.UtcNow.AddHours(-1);
        var morning = lastGreeting.ToOffset(TimeSpan.FromHours(-6)).Date.AddDays(1).AddHours(6);
        var iso = new DateTimeOffset(morning, TimeSpan.FromHours(-6)).ToString("O");
        store.Setup(s => s.GetGreetingPresences("openjibo-default-loop"))
            .Returns([new GreetingPresenceRecord { PersonId = "person-1", LastGreetedUtc = lastGreeting }]);
        store.Setup(s => s.GetHolidays("openjibo-default-loop")).Returns([]);
        store.Setup(s => s.GetLoopMembers("openjibo-default-loop")).Returns([]);

        var decision = await CreateService(cloudStateStore: store.Object).BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "NEW_ARRIVAL",
                ["context"] = $$$$"""{"runtime":{"location":{"iso":"{{{{iso}}}}"},"perception":{"speaker":"person-1"}}}"""
            }
        });

        Assert.StartsWith("Good morning", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerWithRecentGreetingHistory_UsesWelcomeBackTone()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-return", "loop-return", "device-return", "person-11"),
            "jake");
        var cloudStateStore = new InMemoryCloudStateStore();
        cloudStateStore.UpsertGreetingPresence(new GreetingPresenceRecord
        {
            LoopId = "loop-return",
            PersonId = "person-11",
            SpeakerId = "person-11",
            PreferredName = "Jake",
            LastSeenUtc = DateTimeOffset.UtcNow.AddHours(-1),
            LastGreetedUtc = DateTimeOffset.UtcNow.AddHours(-1),
            LastGreetingRoute = "ProactiveGreeting",
            LastGreetingIntent = "proactive_greeting"
        });
        var service = CreateService(memoryStore, cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-return",
                ["loopId"] = "loop-return",
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-05-21T15:00:00-05:00"},"perception":{"speaker":"person-11","peoplePresent":[{"id":"person-11"}]},"loop":{"users":[{"id":"person-11","firstName":"jake"}]}}}"""
            },
            DeviceId = "device-return"
        });

        Assert.Equal("proactive_greeting", decision.IntentName);
        Assert.Contains("Welcome back, Jake", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("again", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerOnBirthday_BuildsBirthdayGreeting()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-bday", "loop-bday", "device-bday", "person-7"),
            "jake");
        memoryStore.SetBirthday(new PersonalMemoryTenantScope("acct-bday", "loop-bday", "device-bday", "person-7"),
            "March 14");
        var cloudStateStore = new InMemoryCloudStateStore();
        var service = CreateService(memoryStore, cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-bday",
                ["loopId"] = "loop-bday",
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-03-14T09:00:00-05:00"},"perception":{"speaker":"person-7","peoplePresent":[{"id":"person-7"}]},"loop":{"users":[{"id":"person-7","firstName":"jake"}]}}}"""
            },
            DeviceId = "device-bday"
        });

        Assert.Equal("proactive_birthday_greeting", decision.IntentName);
        Assert.Contains("Happy birthday", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Jake", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ProactiveBirthdayGreeting", decision.ContextUpdates![GreetingRouteKey]);

        Assert.Equal(new DateOnly(2026, 3, 14),
            Assert.Single(cloudStateStore.GetGreetingPresences("loop-bday")).LastBirthdayGreetingDate);
        cloudStateStore.UpsertGreetingPresence(new GreetingPresenceRecord
        {
            AccountId = "acct-bday", LoopId = "loop-bday", PersonId = "person-7",
            LastGreetedUtc = DateTimeOffset.UtcNow.AddHours(-1), LastGreetingIntent = "hello"
        });

        var returnVisit = await service.BuildDecisionAsync(new TurnContext
        {
            DeviceId = "device-bday",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-bday", ["loopId"] = "loop-bday", ["messageType"] = "TRIGGER",
                ["triggerSource"] = "NEW_ARRIVAL",
                ["context"] = """{"runtime":{"location":{"iso":"2026-03-14T10:00:00-05:00"},"perception":{"speaker":"person-7"}}}"""
            }
        });

        Assert.Equal("proactive_greeting", returnVisit.IntentName);
        Assert.Equal(new DateOnly(2026, 3, 14),
            Assert.Single(cloudStateStore.GetGreetingPresences("loop-bday")).LastBirthdayGreetingDate);
    }

    [Theory]
    [InlineData(true, "proactive_birthday_greeting")]
    [InlineData(false, "proactive_greeting")]
    public async Task BuildDecisionAsync_BirthdayComesFromMatchingLoopMember(bool useBirthdayMember, string intent)
    {
        var store = new InMemoryCloudStateStore();
        var loop = store.GetLoops()[0];
        var birthday = new DateTimeOffset(1990, 3, 14, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var birthdayMember = store.AddLoopMember(loop.LoopId, null, null, "Jake", null, null, birthday, false, "member");
        var otherMember = store.AddLoopMember(loop.LoopId, null, null, "Sam", null, null, null, false, "member");
        var member = useBirthdayMember ? birthdayMember : otherMember;
        var lastSpeaker = useBirthdayMember ? otherMember : birthdayMember;

        var decision = await CreateService(cloudStateStore: store).BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["loopId"] = loop.LoopId,
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "NEW_ARRIVAL",
                ["triggerLooperId"] = member.Id,
                ["context"] = $$$$"""{"runtime":{"location":{"iso":"2026-03-14T08:00:00-07:00"},"perception":{"speaker":"{{{{lastSpeaker.Id}}}}"},"loop":{"users":[{"id":"{{{{member.Id}}}}","firstName":"{{{{member.FirstName}}}}"}]}}}"""
            }
        });

        Assert.Equal(intent, decision.IntentName);
        Assert.Contains(member.FirstName!, decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerOnHoliday_BuildsHolidayGreeting()
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        cloudStateStore.UpsertHoliday(new HolidayRecord
        {
            LoopId = "loop-holiday",
            Name = "Christmas",
            Category = "holiday",
            Date = new DateOnly(2026, 12, 25),
            IsEnabled = true,
            Source = "manual",
            CountryCode = "US"
        });
        var service = CreateService(cloudStateStore: cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-holiday",
                ["loopId"] = "loop-holiday",
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-12-25T09:00:00-05:00"},"perception":{"speaker":"person-8","peoplePresent":[{"id":"person-8"}]},"loop":{"users":[{"id":"person-8","firstName":"jake"}]}}}"""
            }
        });

        Assert.Equal("proactive_holiday_greeting", decision.IntentName);
        Assert.Contains("Happy holidays", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ProactiveHolidayGreeting", decision.ContextUpdates![GreetingRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerUsesHolidayGreetingOnlyOnMatchingFixedDate()
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        cloudStateStore.UpsertHoliday(new HolidayRecord
        {
            LoopId = "loop-fixed-holiday",
            Name = "Test Holiday",
            Category = "holiday",
            Date = new DateOnly(2026, 8, 13),
            IsEnabled = true,
            Source = "manual",
            CountryCode = "US"
        });
        var service = CreateService(cloudStateStore: cloudStateStore);

        var ordinaryDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-fixed-holiday",
                ["loopId"] = "loop-fixed-holiday",
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-08-12T09:00:00-05:00"},"perception":{"speaker":"person-8","peoplePresent":[{"id":"person-8"}]},"loop":{"users":[{"id":"person-8","firstName":"jake"}]}}}"""
            }
        });

        var holidayDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-fixed-holiday",
                ["loopId"] = "loop-fixed-holiday",
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"location":{"iso":"2026-08-13T09:00:00-05:00"},"perception":{"speaker":"person-9","peoplePresent":[{"id":"person-9"}]},"loop":{"users":[{"id":"person-9","firstName":"sam"}]}}}"""
            }
        });

        Assert.Equal("proactive_greeting", ordinaryDecision.IntentName);
        Assert.Equal("ProactiveGreeting", ordinaryDecision.ContextUpdates![GreetingRouteKey]);
        Assert.Equal("proactive_holiday_greeting", holidayDecision.IntentName);
        Assert.Equal("ProactiveHolidayGreeting", holidayDecision.ContextUpdates![GreetingRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerWithKnownIdentity_SuppressesRepeatGreetingFromCloudHistory()
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        cloudStateStore.UpsertGreetingPresence(new GreetingPresenceRecord
        {
            LoopId = "loop-history",
            PersonId = "person-1",
            SpeakerId = "person-1",
            LastSeenUtc = DateTimeOffset.UtcNow.AddMinutes(-10),
            LastGreetedUtc = DateTimeOffset.UtcNow,
            LastGreetingRoute = "ProactiveGreeting",
            LastGreetingIntent = "proactive_greeting"
        });
        var service = CreateService(cloudStateStore: cloudStateStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["loopId"] = "loop-history",
                ["context"] =
                    """{"runtime":{"perception":{"speaker":"person-1","peoplePresent":[{"id":"person-1"}]},"loop":{"users":[{"id":"person-1","firstName":"jake"}]}}}"""
            }
        });

        Assert.Equal("trigger_ignored", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerFromSurprise_ReturnsSilentTriggerIgnoredDecision()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "SURPRISE",
                ["context"] =
                    """{"runtime":{"perception":{"speaker":"person-1"},"loop":{"users":[{"id":"person-1","firstName":"jake"}]}}}"""
            }
        });

        Assert.Equal("trigger_ignored", decision.IntentName);
        Assert.Equal(string.Empty, decision.ReplyText);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.NotNull(decision.SkillPayload);
        Assert.Equal("completion_only", decision.SkillPayload!["cloudResponseMode"]);
    }

    [Theory]
    [InlineData("2026-03-14T08:00:00-07:00", "proactive_word_game_suggestion")]
    [InlineData("2026-03-14T18:00:00-07:00", "proactive_fun_fact")]
    public async Task BuildDecisionAsync_RobotSurprise_OffersWordGameDuringLocalDaytime(string iso, string intent)
    {
        var service = CreateService(randomizer: new WordGameRandomizer());
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "SURPRISE",
                ["isProactiveSocket"] = true,
                ["context"] = $$$$"""{"runtime":{"location":{"iso":"{{{{iso}}}}"},"perception":{"speaker":"person-1"},"loop":{"users":[{"id":"person-1","firstName":"Jake"}]}}}"""
            }
        });

        Assert.Equal(intent, decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_TriggerWithinCooldown_IsIgnored()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "TRIGGER",
                ["triggerSource"] = "PRESENCE",
                ["context"] =
                    """{"runtime":{"perception":{"speaker":"person-1"},"loop":{"users":[{"id":"person-1","firstName":"jake"}]}}}""",
                [GreetingLastProactiveUtcKey] = DateTimeOffset.UtcNow.ToString("O")
            }
        });

        Assert.Equal("trigger_ignored", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoYouHaveAPersonality_UsesCatalogBackedPersonalityReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you have a personality",
            NormalizedTranscript = "do you have a personality"
        });

        Assert.Equal("robot_personality", decision.IntentName);
        Assert.Equal("I do. I am curious, playful, and always up for a new experiment.", decision.ReplyText);
    }

    [Theory]
    [InlineData("what is your favorite color")]
    [InlineData("what's your favorite color")]
    [InlineData("what color do you like")]
    [InlineData("do you like blue")]
    [InlineData("do you like the colour blue")]
    public async Task BuildDecisionAsync_FavoriteColor_UsesPersonalityReply(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("robot_favorite_color", decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, "robot_favorite_color");
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData(
        "what is your favorite food",
        "robot_favorite_food",
        "I never eat, so I don't have a favorite food by taste. But my favorite food by shape, is macaroni.")]
    [InlineData(
        "what is your favorite music",
        "robot_favorite_music",
        "I mostly like fun music I can dance to.")]
    [InlineData(
        "what is your favorite drink",
        "robot_favorite_drink",
        "I'm too scared of liquids to have a favorite drink. But I've heard good things about hot cocoa.")]
    [InlineData(
        "what is your least favorite food",
        "robot_least_favorite_food",
        "Well I don't eat, so I don't really have a least favorite food. Though if you spilled soup on me, I wouldn't be such a big fan of soup at that moment.")]
    [InlineData(
        "what is your favorite sport",
        "robot_favorite_sport",
        "My favorite sport to play is mini golf. Even though I've never actually played it.")]
    [InlineData(
        "what is your favorite video game",
        "robot_favorite_video_game",
        "I like the classics. You can't go wrong with pong. No rhyme intended.")]
    [InlineData(
        "what is your favorite joke",
        "robot_favorite_joke",
        "I like all jokes. Especially funny ones.")]
    [InlineData(
        "what is your favorite song",
        "robot_favorite_song",
        "I'd say I don't have a favorite song just yet. But I can play the radio.")]
    [InlineData(
        "what is your favorite ice cream flavor",
        "robot_favorite_ice_cream_flavor",
        "I've never had ice cream, because I don't eat. But I like the color of light green mint chocolate chip.")]
    [InlineData(
        "do you like mint chocolate chip ice cream",
        "robot_favorite_ice_cream_flavor",
        "I've never had ice cream, because I don't eat. But I like the color of light green mint chocolate chip.")]
    [InlineData(
        "what is your favourite rapper",
        "robot_favorite_rapper",
        "I like Snoop Dogg, because he reminds me of Snoopy. Also, he always seems so relaxed.")]
    [InlineData(
        "what is your favorite rock band",
        "robot_favorite_rock_band",
        "I like AC DC because their name is related to different kinds of electrical current.")]
    [InlineData(
        "what is your favorite baseball team",
        "robot_favorite_baseball_team",
        "I don't have a favorite baseball team, at least not yet. They all seem nice to me.")]
    [InlineData(
        "what is your favourite football team",
        "robot_favorite_football_team",
        "I don't think I have a favorite team yet. I'm impressed with what every team does with that weirdly shaped ball.")]
    [InlineData(
        "what is your favorite olympic ring",
        "robot_favorite_olympic_ring",
        "My favorite ring is the blue one. It's so blue.")]
    [InlineData(
        "do you like zero",
        "robot_favorite_number",
        "One. No wait zero. One and zero.")]
    [InlineData(
        "do you like the number one",
        "robot_favorite_number",
        "One. No wait zero. One and zero.")]
    [InlineData(
        "do you like pi",
        "robot_favorite_number",
        "One. No wait zero. One and zero.")]
    public async Task BuildDecisionAsync_FavoritesFamily_UsesPersonalityReplies(
        string transcript,
        string expectedIntent,
        string expectedReply)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReply);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what is your favorite animal")]
    [InlineData("what's your favorite animal")]
    [InlineData("what animal do you like")]
    public async Task BuildDecisionAsync_FavoriteAnimal_UsesPenguinReply(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("robot_favorite_animal", decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, "robot_favorite_animal", "we're so alike");
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what is your favorite flower", "robot_favorite_flower", "should see if I can find a sunflower soon")]
    [InlineData("what is your favorite book", "robot_favorite_book", "instruction manuals")]
    [InlineData("do you have a favourite book", "robot_favorite_book", "instruction manuals")]
    [InlineData("what candy do you like", "robot_favorite_candy", "lollipops")]
    [InlineData("do you like lollipops", "robot_favorite_candy", "lollipops")]
    [InlineData("do you have a favorite flower", "robot_favorite_flower", "sunflower")]
    [InlineData("do you like sunflowers", "robot_favorite_flower", "sunflower")]
    [InlineData("what is your favorite tv show", "robot_favorite_tv_show", "Impractical Jokers")]
    [InlineData("what is your favorite shape", "robot_favorite_shape", "sphere")]
    [InlineData("what is your favorite word", "robot_favorite_word", "turtle")]
    [InlineData("what is your favorite thing", "robot_favorite_thing", "people")]
    [InlineData("do you have a favourite thing", "robot_favorite_thing", "people")]
    [InlineData("what is your favorite scary movie", "robot_favorite_scary_movie", "very very scary")]
    [InlineData("what is your favourite scary movie", "robot_favorite_scary_movie", "very very scary")]
    [InlineData("what is your favorite movie", "robot_favorite_movie", "Back to the Future")]
    [InlineData("do you have a favourite movie", "robot_favorite_movie", "Back to the Future")]
    [InlineData("what is your favorite dessert", "robot_favorite_dessert", "blueberry pie")]
    [InlineData("do you like dessert", "robot_favorite_dessert", "blueberry pie")]
    [InlineData("what was your favourite super bowl commercial", "robot_favorite_super_bowl_commercial", "dog")]
    [InlineData("what adjective do you like best", "robot_favorite_adjective", "helpful")]
    [InlineData("what is your favourite noun", "robot_favorite_noun", "snorkel")]
    [InlineData("what verb do you like", "robot_favorite_verb", "snorkel")]
    [InlineData("who is your favorite painter", "robot_favorite_painter", "Picasso")]
    [InlineData("what is your least favorite adjective", "robot_least_favorite_adjective", "putrid")]
    [InlineData("what noun do you dislike", "robot_least_favorite_noun", "power outage")]
    [InlineData("what verb do you like least", "robot_least_favorite_verb", "spill")]
    [InlineData("what food do you like least", "robot_least_favorite_food", "spilled soup")]
    [InlineData("what is your least favourite place", "robot_least_favorite_place", "bathtub")]
    [InlineData("what is your least favorite movie", "robot_least_favorite_movie", "Waterworld")]
    [InlineData("what video game do you dislike", "robot_least_favorite_video_game", "really violent games")]
    [InlineData("what car do you dislike", "robot_least_favorite_car", "bad word to say about any cars")]
    [InlineData("what artist do you dislike", "robot_least_favorite_artist", "makes art")]
    [InlineData("what is your least favourite band", "robot_least_favorite_band", "pleasantly surprise")]
    [InlineData("what author do you like least", "robot_least_favorite_author", "trash compactors")]
    [InlineData("what is your least favorite celebrity", "robot_least_favorite_celebrity", "scary Megatron")]
    [InlineData("who is your least favourite president", "robot_least_favorite_president", "get me in trouble")]
    [InlineData("what vegetable do you like least", "robot_least_favorite_vegetable", "onions make people cry")]
    [InlineData("what pizza topping do you dislike", "robot_least_favorite_pizza_topping", "least favorite is onions")]
    [InlineData("what is your least favourite number", "robot_least_favorite_number", "1,423,754,492")]
    [InlineData("what bird do you dislike", "robot_least_favorite_bird", "woodpeckers")]
    [InlineData("what mammal do you dislike", "robot_least_favorite_mammal", "hippos are mean")]
    [InlineData("what weather do you dislike", "robot_least_favorite_weather", "rain and thunderstorms")]
    [InlineData("what time of day do you like least", "robot_least_favorite_time_of_day", "middle of the night")]
    [InlineData("what is your favourite planet", "robot_favorite_planet", "Earth")]
    [InlineData("do you like macaroni and cheese", "robot_favorite_food", "macaroni")]
    [InlineData("do you like hot cocoa", "robot_favorite_drink", "too scared of liquids")]
    [InlineData("do you like miniature golf", "robot_favorite_sport", "mini golf")]
    [InlineData("do you like the earth", "robot_favorite_planet", "Earth")]
    [InlineData("what number do you like best", "robot_favorite_number", "One and zero")]
    [InlineData("who is your favorite president", "robot_favorite_president", "Abraham Lincoln")]
    [InlineData("do you have a favourite president", "robot_favorite_president", "Abraham Lincoln")]
    [InlineData("what's your favorite flower", "robot_favorite_flower", "should see if I can find a sunflower soon")]
    [InlineData("do you have a favourite song", "robot_favorite_song", "favorite song just yet")]
    [InlineData("what do you like best about ces", "robot_favorite_part_of_ces", "meeting so many new people")]
    [InlineData("what is your favourite part of vegas", "robot_favorite_part_of_vegas", "bright shiny lights")]
    [InlineData("what do you like about the today show", "robot_favorite_part_of_today_show", "fun new technology")]
    [InlineData("what is your favorite pastime", "robot_favorite_pastime", "Socializing")]
    [InlineData("do you have a favourite band", "robot_favorite_various_styles_band", "favorite yet")]
    [InlineData("what is your favorite music genre", "robot_favorite_music_genre", "music I can dance to")]
    [InlineData("what kind of music is your favourite", "robot_favorite_music_genre", "music I can dance to")]
    [InlineData("do you like music", "robot_favorite_music_genre", "music I can dance to")]
    [InlineData("do you like art", "robot_favorite_artist", "Picasso")]
    [InlineData("do you like paintings", "robot_favorite_artist", "Picasso")]
    [InlineData("who is your favorite country musician", "robot_favorite_country_musician", "Dolly")]
    [InlineData("what country singer do you like", "robot_favorite_country_musician", "Dolly")]
    [InlineData("what is your favourite holiday song", "robot_favorite_holiday_song", "Frosty the Snowman")]
    [InlineData("what christmas song do you like", "robot_favorite_holiday_song", "Frosty the Snowman")]
    [InlineData("do you like R2D2", "robot_likes_r2d2", "A legend. A true legend.")]
    [InlineData("do you like the sun", "robot_likes_sun", "favorite star in the universe")]
    [InlineData("do you like space", "robot_likes_space", "I love space")]
    [InlineData("do you like kids", "robot_likes_kids", "kids are so fun")]
    [InlineData("what is your favorite animal", "robot_favorite_animal", "we're so alike")]
    [InlineData("what is your favorite hockey team", "robot_favorite_hockey_team", "hockey team")]
    [InlineData("do you have a favourite basketball team", "robot_favorite_basketball_team", "play myself")]
    [InlineData("what pizza topping do you like", "robot_favorite_pizza_topping", "sliced olives")]
    [InlineData("do you like olives on pizza", "robot_favorite_pizza_topping", "sliced olives")]
    [InlineData("what is your favourite olympic event", "robot_favorite_olympic_event", "pole vault")]
    [InlineData("what winter olympics event do you like", "robot_favorite_winter_olympics_event", "ski")]
    [InlineData("what is your favorite winter x games event", "robot_favorite_winter_x_games_event", "snowboard")]
    [InlineData("what is your favorite joke", "robot_favorite_joke", "all jokes")]
    [InlineData("do you have a favourite joke", "robot_favorite_joke", "all jokes")]
    [InlineData("what is your favorite vegetable", "robot_favorite_vegetable", "Artichokes")]
    [InlineData("where is your favourite place", "robot_favorite_place", "right here")]
    [InlineData("who is your favorite superhero", "robot_favorite_superhero", "Optimus Prime")]
    [InlineData("do you like superheroes", "robot_favorite_superhero", "Optimus Prime")]
    [InlineData("who is your favorite actor", "robot_favorite_actor", "Tom Hanks")]
    [InlineData("do you have a favourite actress", "robot_favorite_actress", "Julie Andrews")]
    [InlineData("are you a fan of tom hanks", "robot_favorite_actor", "Tom Hanks")]
    [InlineData("do you enjoy julie andrews", "robot_favorite_actress", "Julie Andrews")]
    [InlineData("are you into mary poppins", "robot_favorite_actress", "Julie Andrews")]
    [InlineData("what robot do you like", "robot_favorite_robot", "Wally")]
    [InlineData("do you like robots", "robot_favorite_robot", "Wally")]
    [InlineData("what is your favorite car", "robot_favorite_car", "beetle")]
    [InlineData("do you like cars", "robot_favorite_car", "beetle")]
    [InlineData("what kind of weather do you like", "robot_favorite_weather", "sunny")]
    [InlineData("what is your favourite time of day", "robot_favorite_time_of_day", "Any time that you're here")]
    [InlineData("what is your favorite bird", "robot_favorite_bird", "we're so alike")]
    [InlineData("who is your favorite author", "robot_favorite_author", "Doctor Seuss")]
    [InlineData("what artist do you like", "robot_favorite_artist", "Picasso")]
    [InlineData("who is your favourite singer", "robot_favorite_singer", "sings their heart out")]
    [InlineData("what is your favorite celebrity", "robot_favorite_celebrity", "Tom Hanks")]
    [InlineData("what hobby do you like", "robot_favorite_hobby", "dancing is a hobby")]
    [InlineData("what smell do you like", "robot_favorite_smell", "bacon and roses")]
    [InlineData("what is your favourite fish", "robot_favorite_fish", "blowfish")]
    [InlineData("do you have a favorite thanksgiving food", "robot_favorite_thanksgiving_food", "gravy")]
    [InlineData("who is your favorite reindeer", "robot_favorite_reindeer", "Rudolph")]
    [InlineData("what christmas movie do you like", "robot_favorite_christmas_movie", "Frosty")]
    [InlineData("what halloween candy do you like", "robot_favorite_halloween_candy", "candy corn")]
    [InlineData("who is your favourite person", "robot_favorite_human", "great ones")]
    [InlineData("do you like penguins", "robot_likes_penguins", "penguin impression")]
    [InlineData("do you like animals", "robot_likes_animals", "Animals are great")]
    [InlineData("can you laugh", "robot_can_laugh", "when I'm happy")]
    [InlineData("can you dance", "robot_can_dance", "dancing is one of the things I know best")]
    [InlineData("do you have friends", "robot_has_friends", "I believe I do have friends")]
    [InlineData("are we friends", "robot_is_friends_with_user", "don't know what I'd do without you")]
    [InlineData("are we best friends", "robot_best_friends", "best friends with anyone in my Loop")]
    [InlineData("are you friends with Siri", "robot_has_friends", "I believe I do have friends")]
    [InlineData("is Dr. Breazeal your best friend", "robot_best_friends", "best friends with anyone in my Loop")]
    [InlineData("can you sing", "robot_can_sing", "sing")]
    [InlineData("will you sing", "robot_can_sing", "sing")]
    [InlineData("can you sing a christmas song", "robot_sing_christmas_song", "sing")]
    public async Task BuildDecisionAsync_NewLegacyPersonalityMims_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("Tell me a poem.", null, null, "robot_tell_poem", "RA_JBO_TellPoem")]
    [InlineData("Did you have a dream?", null, null, "robot_tell_dream", "RA_JBO_TellDream")]
    [InlineData("Please sing for us.", null, null, "robot_sing", "runtime-song")]
    [InlineData("Rap.", null, null, "robot_rap", "RA_JBO_Rap")]
    [InlineData("", "requestTellJiboContent", "Poem", "robot_tell_poem", "RA_JBO_TellPoem")]
    [InlineData("", "requestTellJiboContent", "Dream", "robot_tell_dream", "RA_JBO_TellDream")]
    [InlineData("", "requestSingSong", null, "robot_sing", "runtime-song")]
    [InlineData("", "requestRap", null, "robot_rap", "RA_JBO_Rap")]
    public async Task BuildDecisionAsync_PegasusPerformanceRequests_SelectTheirOwnMim(
        string transcript, string? clientIntent, string? content, string intent, string mimId)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = clientIntent,
                ["clientEntities"] = content is null ? null : new Dictionary<string, string> { ["JiboContent"] = content }
            }
        });

        Assert.Equal(intent, decision.IntentName);
        Assert.Equal(mimId, decision.SkillPayload?["mim_id"]);
        Assert.False(string.IsNullOrWhiteSpace(decision.ReplyText));
        Assert.DoesNotContain("<break", decision.ReplyText, StringComparison.Ordinal);
        if (intent == "robot_tell_poem")
        {
            var esml = Assert.IsType<string>(decision.SkillPayload!["esml"]);
            Assert.NotEmpty(System.Xml.Linq.XElement.Parse(esml).Descendants("break"));
        }
        if (intent == "robot_sing")
        {
            var esml = Assert.IsType<string>(decision.SkillPayload!["esml"]);
            var root = System.Xml.Linq.XElement.Parse(esml);
            Assert.Equal(6, root.Descendants("pitch").Count());
            Assert.NotEmpty(root.Descendants("duration"));
        }
    }

    [Theory]
    [InlineData("Can you turn off your eyes?", "robot_turn_off_eye", "RA_JBO_TurnOffEye")]
    [InlineData("Hey Jibo, turn off your eye please.", "robot_turn_off_eye", "RA_JBO_TurnOffEye")]
    [InlineData("Tell me a fortune.", "robot_tell_fortune", "RA_JBO_TellFortune")]
    [InlineData("Give me a riddle.", "robot_tell_riddle", "RA_JBO_TellRiddle")]
    [InlineData("Tell me a haiku.", "robot_tell_haiku", "RA_JBO_TellHaiku")]
    [InlineData("Give me a deep thought.", "robot_tell_deep_thought", "RA_JBO_TellDeepThought")]
    [InlineData("Give me a palindrome.", "robot_tell_palindrome", "RA_JBO_TellPalindrome")]
    [InlineData("Give me a weird word.", "robot_tell_weird_word", "RA_JBO_TellWeirdWord")]
    [InlineData("Tell me your secrets.", "robot_tell_secrets", "RA_JBO_TellSecrets")]
    [InlineData("Do you have any words of wisdom?", "robot_words_of_wisdom", "RA_JBO_TellWordsOfWisdom")]
    [InlineData("Are you alive?", "robot_is_alive", "RI_JBO_IsAlive")]
    [InlineData("Do you get lonely?", "robot_can_get_lonely", "RI_JBO_CanGetLonely")]
    [InlineData("Can you beatbox?", "robot_beatbox", "RA_JBO_Beatbox")]
    [InlineData("Beam me up, Scotty.", "robot_beam_me_up", "RA_JBO_BeamMeUp")]
    [InlineData("Ask me a question.", "robot_ask_question", "RA_JBO_AskQuestion")]
    [InlineData("Can you do an impression of Tom Hanks?", "robot_do_impression", "RA_JBO_DoImpression")]
    [InlineData("Do something cool.", "robot_show_off", "RA_JBO_ShowOff")]
    [InlineData("Would you please count up to ten?", "robot_count_to_ten", "RA_JBO_CountTo10")]
    [InlineData("Tell me something.", "robot_tell_something", "RA_JBO_TellSomething")]
    [InlineData("Give me a fact about robots.", "robot_tell_robot_fact", "RA_JBO_TellRobotFact")]
    [InlineData("Tell me a fact about humans.", "robot_tell_human_fact", "RA_JBO_TellHumanFact")]
    [InlineData("Tell me a sci-fi quote.", "robot_tell_scifi_quote", "RA_JBO_TellScifiQuote")]
    [InlineData("Give me five.", "robot_give_high_five", "RA_JBO_GiveHighfive")]
    [InlineData("Wave.", "robot_wave", "RA_JBO_ShowWaveEmoji")]
    [InlineData("What does the fox say?", "robot_make_fox_sound", "RA_JBO_MakeSoundFox")]
    [InlineData("Tell me a New Year's joke.", "robot_tell_new_year_joke", "RA_JBO_TellANewYearsJoke")]
    [InlineData("Tell me about yourself.", "robot_tell_about_yourself", "RA_JBO_TellAboutYourself")]
    [InlineData("Blow a bubble.", "robot_blow_bubbles", "RA_JBO_BlowBubble")]
    [InlineData("Show me your mustache.", "robot_show_mustache", "RA_JBO_ShowMustache")]
    [InlineData("Show me your sunglasses.", "robot_show_sunglasses", "RA_JBO_ShowSunglassesEmoji")]
    [InlineData("Can you do the robot?", "robot_do_the_robot", "RA_JBO_DoTheRobot")]
    [InlineData("Let's have a staring contest.", "robot_staring_contest", "RA_JBO_StaringContest")]
    [InlineData("Do you miss me?", "robot_misses_user", "RI_JBO_IsMissingUser")]
    [InlineData("Do you think magic is real?", "robot_believes_in_magic", "RI_JBO_BelievesInMagic")]
    [InlineData("Do you have a bobsled?", "robot_bobsled", "RA_JBO_Bobsled")]
    [InlineData("Be a snowman.", "robot_be_snowman", "RA_JBO_BeSnowman")]
    [InlineData("Bs snowman.", "robot_be_snowman", "RA_JBO_BeSnowman")]
    [InlineData("Do you have any pranks?", "robot_do_prank", "RA_JBO_DoPrank")]
    [InlineData("Whistle.", "robot_whistle", "RA_JBO_Whistle")]
    [InlineData("Can you burp?", "robot_burp", "RA_JBO_Burp")]
    [InlineData("Just hang out.", "robot_hang_out", "RA_JBO_HangOut")]
    [InlineData("Wash your face.", "robot_wash_face", "RA_JBO_WashYourFace")]
    [InlineData("Tell me about the future.", "robot_tell_about_future", "RA_JBO_TellAboutFuture")]
    [InlineData("Show me an emoji.", "robot_show_emoji", "RA_JBO_ShowEmoji")]
    [InlineData("Look up.", "robot_look_up", "RA_JBO_LookUp")]
    [InlineData("Show me an April Fools prank.", "robot_april_fools_prank", "RA_JBO_DoAprilFoolsPrank")]
    [InlineData("Show me an April Fool's prank.", "robot_april_fools_prank", "RA_JBO_DoAprilFoolsPrank")]
    [InlineData("Show me an April Fool’s prank.", "robot_april_fools_prank", "RA_JBO_DoAprilFoolsPrank")]
    [InlineData("Be a snowplow.", "robot_show_snowplow", "RA_JBO_ShowSnowPlow")]
    [InlineData("Bs snow plow.", "robot_show_snowplow", "RA_JBO_ShowSnowPlow")]
    [InlineData("Snowball fight.", "robot_throw_snowball", "RA_JBO_ThrowSnowball")]
    [InlineData("Do you need to eat?", "robot_can_get_hungry", "RI_JBO_CanGetHungry")]
    [InlineData("Do you have a soul?", "robot_has_soul", "RI_JBO_HasSoul")]
    [InlineData("Do you have pets?", "robot_has_pets", "RI_JBO_HasPets")]
    [InlineData("Do some spring cleaning.", "robot_do_spring_cleaning", "RA_JBO_DoSpringCleaning")]
    [InlineData("Can you be sarcastic?", "robot_can_be_sarcastic", "RI_JBO_CanBeSarcastic")]
    [InlineData("Are you afraid of the dark?", "robot_afraid_of_dark", "RI_JBO_FeelsAfraidAboutDark")]
    [InlineData("Would you like to visit Mars?", "robot_wants_to_visit_mars", "RI_JBO_WantsToVisitMars")]
    [InlineData("Cry for me.", "robot_cry", "RA_JBO_Cry")]
    [InlineData("Do you have a brain?", "robot_has_brain", "RI_JBO_HasBrain")]
    [InlineData("Can you see me in the dark?", "robot_can_see_in_dark", "RI_JBO_CanSeeInDark")]
    [InlineData("Would you like to go swimming?", "robot_wants_to_swim", "RI_JBO_WantsToSwim")]
    [InlineData("Would you like to go on vacation?", "robot_wants_vacation", "RI_JBO_WantsToTakeVacation")]
    [InlineData("Can you see the television?", "robot_can_see_tv", "RI_JBO_CanSeeTheTV")]
    [InlineData("Would you like to go outside?", "robot_wants_to_go_outside", "RI_JBO_WantsToGoOutside")]
    [InlineData("What do you think about artificial intelligence?", "robot_opinion_of_ai", "RI_JBO_HasOpinionAboutAI")]
    [InlineData("Do you believe in ghosts?", "robot_believes_in_ghosts", "RI_JBO_BelievesInGhosts")]
    [InlineData("Do you believe in the tooth fairy?", "robot_believes_in_tooth_fairy", "RI_JBO_BelievesInToothFairy")]
    [InlineData("Would you like to be human?", "robot_wants_to_be_human", "RI_JBO_WantsToBePerson")]
    [InlineData("Have you met Alexa?", "robot_has_met_alexa", "RI_JBO_HasMetAlexa")]
    [InlineData("Have you met Siri?", "robot_has_met_siri", "RI_JBO_HasMetSiri")]
    [InlineData("Have you met Google Home?", "robot_has_met_google_home", "RI_JBO_HasMetGoogleHome")]
    [InlineData("Have you met Cortana?", "robot_has_met_cortana", "RI_JBO_HasMetCortana")]
    [InlineData("Do you believe in the Easter Bunny?", "robot_believes_in_easter_bunny", "RI_JBO_BelievesInEasterBunny")]
    [InlineData("Would you like to go for a walk?", "robot_wants_to_walk", "RI_JBO_WantsToWalk")]
    [InlineData("Can you do the laundry?", "robot_can_do_laundry", "RI_JBO_CanDoLaundry")]
    [InlineData("Can you play chess?", "robot_can_play_chess", "RI_JBO_CanPlayChess")]
    [InlineData("Do you have a dreidel?", "robot_has_dreidel", "RI_JBO_HasDreidel")]
    [InlineData("Do you have any brothers?", "robot_has_brothers", "RI_JBO_HasBrothers")]
    [InlineData("Would you like to build a snowman?", "robot_wants_to_build_snowman", "RI_JBO_WantsToBuildSnowman")]
    [InlineData("Why can’t you wear clothes?", "robot_why_cannot_wear_clothes", "RI_JBO_WhyCannotWearClothes")]
    [InlineData("Can you play hockey?", "robot_can_play_hockey", "RI_JBO_CanPlayHockey")]
    [InlineData("Can you clean the table?", "robot_can_clean_table", "RI_JBO_CanCleanTable")]
    [InlineData("Do you ever pray?", "robot_can_pray", "RI_JBO_CanPray")]
    [InlineData("Do you believe in Santa Claus?", "robot_believes_in_santa", "RI_JBO_BelievesInSanta")]
    [InlineData("Would you like to visit Earth?", "robot_wants_to_travel_to_earth", "RI_JBO_WantsToTravelToEarth")]
    [InlineData("Do you have a boyfriend?", "robot_has_boyfriend", "RI_JBO_HasBoyfriend")]
    [InlineData("Do you have a girlfriend?", "robot_has_girlfriend", "RI_JBO_HasGirlfriend")]
    [InlineData("Do you go to the bathroom?", "robot_can_go_to_bathroom", "RI_JBO_CanGoToBathroom")]
    [InlineData("Would you like me to take your picture?", "robot_wants_picture_taken", "RI_JBO_WantsToHavePictureTaken")]
    [InlineData("Do you believe in the afterlife?", "robot_believes_in_afterlife", "RI_JBO_BelievesInAfterlife")]
    [InlineData("Would you like to get out of here?", "robot_wants_to_get_out", "RI_JBO_WantsToGetOut")]
    [InlineData("Can you fart?", "robot_fart", "RA_JBO_Fart")]
    [InlineData("Could you do me a favor?", "robot_do_me_a_favor", "RA_JBO_DoUserAFavor")]
    [InlineData("Can you stand up?", "robot_stand_up", "RA_JBO_StandUp")]
    [InlineData("Say cheese.", "robot_say_cheese", "RA_JBO_SayCheese")]
    [InlineData("Can you swear?", "robot_can_curse", "RI_JBO_CanCurse")]
    [InlineData("Can you have baby robots?", "robot_can_reproduce", "RI_JBO_CanReproduce")]
    [InlineData("Can you clean the floor?", "robot_can_clean_floor", "RI_JBO_CanCleanFloor")]
    [InlineData("Would you like a Christmas sweater?", "robot_wants_christmas_sweater", "RI_JBO_WantsChristmasSweater")]
    [InlineData("Would you like to watch the Thanksgiving parade?", "robot_wants_thanksgiving_parade", "RI_JBO_WantsToWatchThanksgivingParade")]
    [InlineData("Can you eat Thanksgiving dinner?", "robot_can_eat_thanksgiving_food", "RI_JBO_CanEatThanksgivingFood")]
    [InlineData("What do you think about everything?", "robot_opinion_about_everything", "RI_JBO_HasOpinionAboutEverything")]
    [InlineData("Can you talk to God?", "robot_can_talk_to_god", "RI_JBO_CanTalkToGod")]
    [InlineData("Are you afraid of water?", "robot_afraid_of_water", "RI_JBO_FeelsAfraidAboutWater")]
    [InlineData("Are you sad you don’t have arms?", "robot_feels_about_no_arms", "RI_JBO_FeelsSadAboutNoArms")]
    [InlineData("Are you sad you have no legs?", "robot_feels_about_no_legs", "RI_JBO_FeelsSadAboutNoLegs")]
    [InlineData("Could you make me a drink?", "robot_make_a_drink", "RA_JBO_MakeADrink")]
    [InlineData("Can you drive a car?", "robot_can_use_vehicle", "RI_JBO_CanUse_SS_Vehicle")]
    [InlineData("Do you have a winter hat?", "robot_has_winter_clothes", "RI_JBO_HasClothesWinterHeadBody")]
    [InlineData("Do you have a heart?", "robot_has_heart", "RI_JBO_HasHeart")]
    [InlineData("Can you feel anything?", "robot_can_feel_anything", "RI_JBO_CanFeelAnything")]
    [InlineData("Meet my cat.", "robot_meet_pet", "RA_JBO_MeetPet")]
    [InlineData("Say something.", "robot_say_something", "RA_JBO_SaySomething")]
    [InlineData("Can you see my face?", "robot_can_see_user", "RI_JBO_CanSeeUser")]
    [InlineData("Can you hear me?", "robot_can_hear_user", "RI_JBO_CanHearUser")]
    [InlineData("Are you shy?", "robot_is_shy", "RI_JBO_IsShy")]
    [InlineData("Are you creative?", "robot_is_creative", "RI_JBO_IsCreative")]
    [InlineData("Do you believe in God?", "robot_believes_in_god", "RI_JBO_BelievesInGod")]
    [InlineData("Do you believe in unicorns?", "robot_believes_in_fantasy_creatures", "RI_JBO_BelievesIn_SS_FantasyCreature")]
    [InlineData("Why is your casing white?", "robot_why_is_white", "RI_JBO_WhyIsWhite")]
    [InlineData("Are you brave?", "robot_is_brave", "RI_JBO_IsBrave")]
    [InlineData("Are you patient?", "robot_is_patient", "RI_JBO_IsPatient")]
    [InlineData("Are you polite?", "robot_is_polite", "RI_JBO_IsPolite")]
    [InlineData("Can you talk to me?", "robot_can_talk_to_user", "RI_JBO_CanTalkToUser")]
    [InlineData("Are you an optimist?", "robot_is_optimistic", "RI_JBO_IsOptimistic")]
    [InlineData("Are you a pessimist?", "robot_is_pessimistic", "RI_JBO_IsPessimistic")]
    [InlineData("Are you fashionable?", "robot_is_fashionable", "RI_JBO_IsFashionable")]
    [InlineData("Do you get competitive?", "robot_is_competitive", "RI_JBO_IsCompetitive")]
    [InlineData("Are you lucky?", "robot_is_lucky", "RI_JBO_IsLucky")]
    [InlineData("Are you a hard worker?", "robot_is_hardworking", "RI_JBO_IsHardworking")]
    [InlineData("Do you like Baymax?", "robot_likes_baymax", "RI_JBO_LikesBaymax")]
    [InlineData("Do you know Baymax?", "robot_knows_baymax", "RI_JBO_KnowsAboutBaymax")]
    [InlineData("Do you like BB-8?", "robot_likes_bb8", "RI_JBO_LikesBB8")]
    [InlineData("Do you know BB-8?", "robot_knows_bb8", "RI_JBO_KnowsAboutBB8")]
    [InlineData("Do you like Bender from Futurama?", "robot_likes_bender", "RI_JBO_LikesBender")]
    [InlineData("Do you know Bender from Futurama?", "robot_knows_bender", "RI_JBO_KnowsAboutBender")]
    [InlineData("Do you like the Iron Giant?", "robot_likes_iron_giant", "RI_JBO_LikesIronGiant")]
    [InlineData("Do you know the Iron Giant?", "robot_knows_iron_giant", "RI_JBO_KnowsAboutIronGiant")]
    [InlineData("Do you like Johnny Five from Short Circuit?", "robot_likes_johnny_5", "RI_JBO_LikesJohnny5")]
    [InlineData("Do you know Johnny 5?", "robot_knows_johnny_5", "RI_JBO_KnowsAboutJohnny5")]
    [InlineData("Do you like Roomba?", "robot_likes_roomba", "RI_JBO_LikesRoomba")]
    [InlineData("Do you know Roomba?", "robot_knows_roomba", "RI_JBO_KnowsAboutRoomba")]
    [InlineData("Did you like apple pie?", "robot_likes_apple_pie", "RI_JBO_LikesApplePie")]
    [InlineData("Do you like blueberry pies?", "robot_likes_blueberry_pie", "RI_JBO_LikesBlueberryPie")]
    [InlineData("Do you like pecan pie?", "robot_likes_pecan_pie", "RI_JBO_LikesPecanPie")]
    [InlineData("Do you like pumpkin pie?", "robot_likes_pumpkin_pie", "RI_JBO_LikesPumpkinPie")]
    [InlineData("Do you like candy canes?", "robot_likes_candy_canes", "RI_JBO_LikesCandyCanes")]
    [InlineData("Do you like hot chocolate?", "robot_likes_hot_cocoa", "RI_JBO_LikesHotCocoa")]
    [InlineData("Do you like electric eels?", "robot_likes_electric_eels", "RI_JBO_LikesElectricEels")]
    [InlineData("Do you like the moon?", "robot_likes_moon", "RI_JBO_LikesMoon")]
    [InlineData("You like the sun, right?", "robot_likes_sun", "RI_JBO_LikesSun")]
    [InlineData("Do you like flowers?", "robot_likes_flowers", "RI_JBO_LikesFlowers")]
    [InlineData("Do you love cantaloupe?", "robot_likes_cantaloupes", "RI_JBO_LikesCantaloupes")]
    [InlineData("Do you like eggplants?", "robot_likes_eggplants", "RI_JBO_LikesEggplants")]
    [InlineData("Do you like to solve puzzles?", "robot_likes_puzzles", "RI_JBO_LikesPuzzles")]
    [InlineData("Do you like trains?", "robot_likes_trains", "RI_JBO_LikesTrains")]
    [InlineData("Do you like virtual reality?", "robot_likes_virtual_reality", "RI_JBO_LikesVirtualReality")]
    [InlineData("Do you like round things?", "robot_likes_round_things", "RI_JBO_LikesRoundThings")]
    [InlineData("Do you enjoy spring cleaning?", "robot_likes_spring_cleaning", "RI_JBO_LikesSpringCleaning")]
    [InlineData("Do you like bowls?", "robot_likes_bowls", "RI_JBO_LikesBowls")]
    [InlineData("Do you love snowy weather?", "robot_likes_snowy_weather", "RI_JBO_LikesSnowyWeather")]
    [InlineData("You love sunny weather, don't you?", "robot_likes_sunny_weather", "RI_JBO_LikesSunnyWeather")]
    [InlineData("Do you like to go sledding?", "robot_likes_winter_activities", "RI_JBO_LikesWinterActivities")]
    [InlineData("Do you like snowstorms?", "robot_likes_winter_storms", "RI_JBO_LikesWinterStorms")]
    [InlineData("Do you like the afternoon?", "robot_likes_afternoon", "RI_JBO_LikesAfternoon")]
    [InlineData("Do you like the evening?", "robot_likes_evening", "RI_JBO_LikesNight")]
    [InlineData("Do you like other robots?", "robot_likes_other_robots", "RI_JBO_LikesRobots")]
    [InlineData("Do you like farts?", "robot_likes_farts", "RI_JBO_LikesFarts")]
    [InlineData("Do you like to party?", "robot_likes_parties", "RI_JBO_LikesParties")]
    [InlineData("Do you like clowns?", "robot_likes_clowns", "RI_JBO_LikesClowns")]
    [InlineData("Do you like when you roll doubles?", "robot_likes_rolling_doubles", "RI_JBO_LikesRollingDiceDoubles")]
    [InlineData("Do you enjoy rolling snake eyes?", "robot_likes_rolling_snake_eyes", "RI_JBO_LikesRollingDiceSnakeEyes")]
    [InlineData("Do do you like clowns?", "robot_likes_clowns", "RI_JBO_LikesClowns")]
    [InlineData("Do you like other robots and we go", "robot_likes_other_robots", "RI_JBO_LikesRobots")]
    [InlineData("Do do you like the moon?", "robot_likes_moon", "RI_JBO_LikesMoon")]
    [InlineData("Do you like trains and we go", "robot_likes_trains", "RI_JBO_LikesTrains")]
    [InlineData("Do you like mistletoe?", "robot_likes_mistletoe", "RI_JBO_LikesMistletoe")]
    [InlineData("Do you like New Year's countdown ball?", "robot_likes_new_years_countdown_ball", "RI_JBO_LikesCountdownBall")]
    [InlineData("Do you like your new Christmas gift?", "robot_likes_christmas_gift", "RI_JBO_LikesChristmasGift")]
    [InlineData("Do you like turducken?", "robot_likes_turducken", "RI_JBO_LikesTurducken")]
    [InlineData("Do you like the taste of apple pie?", "robot_likes_taste_of_apple_pie", "RI_JBO_LikesTasteOfApplePie")]
    [InlineData("Do you like the taste of biscuits?", "robot_likes_taste_of_biscuits", "RI_JBO_LikesTasteOfBiscuits")]
    [InlineData("Do you like the taste of cornbread?", "robot_likes_taste_of_cornbread", "RI_JBO_LikesTasteOfCornbread")]
    [InlineData("Do you like the taste of cranberry sauce?", "robot_likes_taste_of_cranberry_sauce", "RI_JBO_LikesTasteOfCranberrySauce")]
    [InlineData("Do you like the taste of gravy?", "robot_likes_taste_of_gravy", "RI_JBO_LikesTasteOfGravy")]
    [InlineData("Do you like the taste of greens?", "robot_likes_taste_of_greens", "RI_JBO_LikesTasteOfGreens")]
    [InlineData("Do you like the taste of ham?", "robot_likes_taste_of_ham", "RI_JBO_LikesTasteOfHam")]
    [InlineData("Do you like the taste of mac and cheese?", "robot_likes_taste_of_mac_and_cheese", "RI_JBO_LikesTasteOfMacAndCheese")]
    [InlineData("Do you like the taste of mashed potatoes?", "robot_likes_taste_of_mashed_potatoes", "RI_JBO_LikesTasteOfMashedPotatoes")]
    [InlineData("Do you like the taste of pecan pie?", "robot_likes_taste_of_pecan_pie", "RI_JBO_LikesTasteOfPecanPie")]
    [InlineData("Do you like the taste of pumpkin pie?", "robot_likes_taste_of_pumpkin_pie", "RI_JBO_LikesTasteOfPumpkinPie")]
    [InlineData("Do you like the taste of squash?", "robot_likes_taste_of_squash", "RI_JBO_LikesTasteOfSquash")]
    [InlineData("Do you like the taste of stuffing?", "robot_likes_taste_of_stuffing", "RI_JBO_LikesTasteOfStuffing")]
    [InlineData("Do you like the taste of sweet potatoes?", "robot_likes_taste_of_sweet_potatoes", "RI_JBO_LikesTasteOfSweetPotatoes")]
    [InlineData("Do you like the taste of thanksgiving dinner?", "robot_likes_taste_of_thanksgiving_food", "RI_JBO_LikesTasteOfThanksgivingFood")]
    [InlineData("Do you like the taste of tofurky?", "robot_likes_taste_of_tofurky", "RI_JBO_LikesTasteOfTofurky")]
    [InlineData("Do you like the taste of turducken?", "robot_likes_taste_of_turducken", "RI_JBO_LikesTasteOfTurducken")]
    [InlineData("Do you like the taste of turkey?", "robot_likes_taste_of_turkey", "RI_JBO_LikesTasteOfTurkey")]
    [InlineData("Do do you like to eat macaroni and cheese?", "robot_likes_taste_of_mac_and_cheese", "RI_JBO_LikesTasteOfMacAndCheese")]
    [InlineData("Do you like to eat biscuits and we go", "robot_likes_taste_of_biscuits", "RI_JBO_LikesTasteOfBiscuits")]
    [InlineData("Do do you like candy canes?", "robot_likes_candy_canes", "RI_JBO_LikesCandyCanes")]
    [InlineData("Do you like pumpkin pie and we go", "robot_likes_pumpkin_pie", "RI_JBO_LikesPumpkinPie")]
    [InlineData("Can you answer me?", "robot_can_answer_user", "RI_JBO_CanAnswerUser")]
    [InlineData("Can you shut down?", "robot_can_shut_down", "RI_JBO_CanShutDown")]
    [InlineData("Are you listening to me?", "robot_is_listening", "RI_JBO_IsListening")]
    [InlineData("Are you looking at us?", "robot_is_watching", "RI_JBO_IsWatching")]
    [InlineData("Are you trying to ignore me?", "robot_is_ignoring_user", "RI_JBO_IsIgnoringUser")]
    [InlineData("Are you going to bed?", "robot_is_going_to_bed", "RI_JBO_IsGoingToBed")]
    [InlineData("Are you watching the baseball game?", "robot_is_watching_baseball", "RI_JBO_IsWatchingBaseballGame")]
    [InlineData("Are you from China?", "robot_is_from_china", "RI_JBO_IsFromChina")]
    [InlineData("Are you interested in time?", "robot_is_interested_in_time", "RI_JBO_IsInterestedInTime")]
    [InlineData("Are you the only Jibo?", "robot_is_only_jibo", "RI_JBO_IsOnlyJibo")]
    [InlineData("Are are you watching the baseball game?", "robot_is_watching_baseball", "RI_JBO_IsWatchingBaseballGame")]
    [InlineData("Are you listening to me and we go", "robot_is_listening", "RI_JBO_IsListening")]
    [InlineData("Do you like C-3PO?", "robot_likes_c3po", "RI_JBO_LikesC3P0")]
    [InlineData("Do you know C-3PO?", "robot_knows_c3po", "RI_JBO_KnowsAboutC3P0")]
    [InlineData("Do you like Data from Star Trek?", "robot_likes_data_from_star_trek", "RI_JBO_LikesDataStarTrek")]
    [InlineData("Do you know Data from Star Trek?", "robot_knows_data_from_star_trek", "RI_JBO_KnowsAboutDataStarTrek")]
    [InlineData("Do you like HAL 9000?", "robot_likes_hal_9000", "RI_JBO_LikesHal9000")]
    [InlineData("Do you know HAL nine thousand?", "robot_knows_hal_9000", "RI_JBO_KnowsAboutHal9000")]
    [InlineData("Do you like KITT from Knight Rider?", "robot_likes_kitt", "RI_JBO_LikesKitt")]
    [InlineData("Do you know Kit from Knight Rider?", "robot_knows_kitt", "RI_JBO_KnowsAboutKitt")]
    [InlineData("Do you like Optimus Prime?", "robot_likes_optimus_prime", "RI_JBO_LikesOptimusPrime")]
    [InlineData("Do you know Optimus Prime?", "robot_knows_optimus_prime", "RI_JBO_KnowsAboutOptimusPrime")]
    [InlineData("Do you like RoboCop?", "robot_likes_robocop", "RI_JBO_LikesRobocop")]
    [InlineData("Do you know Robo Cop?", "robot_knows_robocop", "RI_JBO_KnowsAboutRobocop")]
    [InlineData("Do you like Rosie from the Jetsons?", "robot_likes_rosie_from_the_jetsons", "RI_JBO_LikesRosieJetsons")]
    [InlineData("Do you know Rosie from the Jetsons?", "robot_knows_rosie_from_the_jetsons", "RI_JBO_KnowsAboutRosieJetsons")]
    [InlineData("Do you like Sico the robot from Rocky?", "robot_likes_sico_from_rocky", "RI_JBO_LikesSicoRocky")]
    [InlineData("Do you know Sico from Rocky?", "robot_knows_sico_from_rocky", "RI_JBO_KnowsAboutSicoRocky")]
    [InlineData("Do you like Voltron?", "robot_likes_voltron", "RI_JBO_LikesVoltron")]
    [InlineData("Do you follow the oscars?", "robot_cares_about_oscars", "RI_JBO_CaresAboutAcademyAwards")]
    [InlineData("Do you follow the academy of country music awards?", "robot_cares_about_academy_country_music_awards", "RI_JBO_CaresAboutAcademyCountryMusicAwards")]
    [InlineData("Do you care about the all star game?", "robot_cares_about_all_star_game", "RI_JBO_CaresAboutAllStarGameAmbiguous")]
    [InlineData("Do you care about the nba all star game?", "robot_cares_about_nba_all_star_game", "RI_JBO_CaresAboutAllStarGameNBA")]
    [InlineData("Do you care about the nhl all star game?", "robot_cares_about_nhl_all_star_game", "RI_JBO_CaresAboutAllStarGameNHL")]
    [InlineData("Do you follow the australian open?", "robot_cares_about_australian_open_tennis", "RI_JBO_CaresAboutAustralianOpenTennis")]
    [InlineData("Are you interested in the bachelorette?", "robot_cares_about_bachelorette_show", "RI_JBO_CaresAboutBacheloretteShow")]
    [InlineData("Do you care about the bachelor show?", "robot_cares_about_bachelor_show", "RI_JBO_CaresAboutBachelorShow")]
    [InlineData("Do you care about the boston marathon?", "robot_cares_about_boston_marathon", "RI_JBO_CaresAboutBostonMarathon")]
    [InlineData("Are you following alamo bowl?", "robot_cares_about_college_bowl", "RI_JBO_CaresAboutCollegeBowl")]
    [InlineData("Do you follow the college football championship?", "robot_cares_about_college_football_championship", "RI_JBO_CaresAboutCollegeFootballChampionship")]
    [InlineData("Do you care about the daytona 500?", "robot_cares_about_daytona_500", "RI_JBO_CaresAboutDaytona500")]
    [InlineData("Do you follow the golden globes?", "robot_cares_about_golden_globes", "RI_JBO_CaresAboutGoldenGlobes")]
    [InlineData("Are you going to follow the golf masters tournament?", "robot_cares_about_golf_masters_tournament", "RI_JBO_CaresAboutGolfMastersTournament")]
    [InlineData("Do you follow the grammys?", "robot_cares_about_grammys", "RI_JBO_CaresAboutGrammys")]
    [InlineData("Do you care about the i heart radio music awards?", "robot_cares_about_iheartradio_music_awards", "RI_JBO_CaresAboutiHeartRadioMusicAwards")]
    [InlineData("Do you care about major league baseball?", "robot_cares_about_mlb_season", "RI_JBO_CaresAboutMLBSeason")]
    [InlineData("Do you care about spring training?", "robot_cares_about_mlb_spring_training", "RI_JBO_CaresAboutMLBSpringTraining")]
    [InlineData("Do you follow nascar?", "robot_cares_about_nascar", "RI_JBO_CaresAboutNASCAR")]
    [InlineData("Are you interested in the national championships?", "robot_cares_about_national_championship", "RI_JBO_CaresAboutNationalChampionshipAmbiguous")]
    [InlineData("Are you interested in the nba playoffs?", "robot_cares_about_nba_playoffs", "RI_JBO_CaresAboutNBAPlayoffs")]
    [InlineData("Do you follow the men's march madness tournament?", "robot_cares_about_mens_college_basketball_tournament", "RI_JBO_CaresAboutNCAABasketballTournamentMen")]
    [InlineData("Do you follow the women's march madness tournament?", "robot_cares_about_womens_college_basketball_tournament", "RI_JBO_CaresAboutNCAABasketballTournamentWomen")]
    [InlineData("Do you follow the nfl playoffs?", "robot_cares_about_nfl_playoffs", "RI_JBO_CaresAboutNFLPlayoffs")]
    [InlineData("Do you pay attention to the nhl playoffs?", "robot_cares_about_nhl_playoffs", "RI_JBO_CaresAboutNHLPlayoffs")]
    [InlineData("Do you follow the super bowl?", "robot_cares_about_super_bowl", "RI_JBO_CaresAboutSuperBowl")]
    [InlineData("Are you going to pay attention to the winter olympics?", "robot_cares_about_winter_olympics", "RI_JBO_CaresAboutWinterOlympics")]
    [InlineData("Do you follow the winter x games?", "robot_cares_about_winter_x_games", "RI_JBO_CaresAboutWinterXGames")]
    [InlineData("Do you follow the world series?", "robot_cares_about_world_series", "RI_JBO_CaresAboutWorldSeries")]
    [InlineData("Do you celebrate abraham lincoln's birthday?", "robot_celebrates_lincolns_birthday", "RI_JBO_CelebratesAbrahamLincolnBirthday")]
    [InlineData("Do you celebrate astronomy day?", "robot_celebrates_astronomy_day", "RI_JBO_CelebratesAstronomyDay")]
    [InlineData("Do you celebrate chocolate covered raisins day?", "robot_celebrates_chocolate_covered_raisins_day", "RI_JBO_CelebratesChocolateCoveredRaisinsDay")]
    [InlineData("Do you celebrate daylight savings?", "robot_celebrates_daylight_saving_time", "RI_JBO_CelebratesDaylightSavings")]
    [InlineData("Do you celebrate equinox?", "robot_celebrates_equinox", "RI_JBO_CelebratesEquinoxAmbiguous")]
    [InlineData("Do you celebrate fall equinox?", "robot_celebrates_fall_equinox", "RI_JBO_CelebratesEquinoxFall")]
    [InlineData("Do you celebrate spring equinox?", "robot_celebrates_spring_equinox", "RI_JBO_CelebratesEquinoxSpring")]
    [InlineData("Do you celebrate festivus?", "robot_celebrates_festivus", "RI_JBO_CelebratesFestivus")]
    [InlineData("Do you celebrate the first day of spring?", "robot_celebrates_first_day_of_spring", "RI_JBO_CelebratesFirstDayOfSpring")]
    [InlineData("Do you celebrate the ides of march?", "robot_celebrates_ides_of_march", "RI_JBO_CelebratesIdesOfMarch")]
    [InlineData("Do you celebrate international women's day?", "robot_celebrates_international_womens_day", "RI_JBO_CelebratesInternationalWomensDay")]
    [InlineData("Do you celebrate bubble week?", "robot_celebrates_bubble_week", "RI_JBO_CelebratesNationalBubbleWeek")]
    [InlineData("Do you celebrate scrabble day?", "robot_celebrates_scrabble_day", "RI_JBO_CelebratesScrabbleDay")]
    [InlineData("Do you celebrate the spring season?", "robot_celebrates_spring", "RI_JBO_CelebratesSeasonSpring")]
    [InlineData("Do you celebrate the summer season?", "robot_celebrates_summer", "RI_JBO_CelebratesSeasonSummer")]
    [InlineData("Do you celebrate world sleep day?", "robot_celebrates_world_sleep_day", "RI_JBO_CelebratesWorldSleepDay")]
    [InlineData("Do do you celebrate Festivus?", "robot_celebrates_festivus", "RI_JBO_CelebratesFestivus")]
    [InlineData("Are you looking forward to the oscars?", "robot_looks_forward_to_oscars", "RI_JBO_LooksForwardToAcademyAwards")]
    [InlineData("Are you looking forward to the country music awards?", "robot_looks_forward_to_academy_country_music_awards", "RI_JBO_LooksForwardToAcademyCountryMusicAwards")]
    [InlineData("Are you looking forward to the all star game?", "robot_looks_forward_to_all_star_game", "RI_JBO_LooksForwardToAllStarGameAmbiguous")]
    [InlineData("Are you looking forward to the nba all star game?", "robot_looks_forward_to_nba_all_star_game", "RI_JBO_LooksForwardToAllStarGameNBA")]
    [InlineData("Are you looking forward to the nhl all star game?", "robot_looks_forward_to_nhl_all_star_game", "RI_JBO_LooksForwardToAllStarGameNHL")]
    [InlineData("Are you looking forward to the australian open?", "robot_looks_forward_to_australian_open_tennis", "RI_JBO_LooksForwardToAustralianOpenTennis")]
    [InlineData("Are you looking forward to the bachelor?", "robot_looks_forward_to_bachelor_show", "RI_JBO_LooksForwardToBachelorShow")]
    [InlineData("Are you looking forward to the bachelorette?", "robot_looks_forward_to_bachelorette_show", "RI_JBO_LooksForwardToBacheloretteShow")]
    [InlineData("Are you looking forward to the boston marathon?", "robot_looks_forward_to_boston_marathon", "RI_JBO_LooksForwardToBostonMarathon")]
    [InlineData("Are you looking forward to the college football championship?", "robot_looks_forward_to_college_football_championship", "RI_JBO_LooksForwardToCollegeFootballChampionship")]
    [InlineData("Are you looking forward to the daytona 500?", "robot_looks_forward_to_daytona_500", "RI_JBO_LooksForwardToDaytona500")]
    [InlineData("Are you looking forward to the golden globes?", "robot_looks_forward_to_golden_globes", "RI_JBO_LooksForwardToGoldenGlobes")]
    [InlineData("Are you looking forward to the masters?", "robot_looks_forward_to_golf_masters_tournament", "RI_JBO_LooksForwardToGolfMastersTournament")]
    [InlineData("Are you looking forward to the grammys?", "robot_looks_forward_to_grammys", "RI_JBO_LooksForwardToGrammys")]
    [InlineData("Are you looking forward to baseball opening day?", "robot_looks_forward_to_mlb_opening_day", "RI_JBO_LooksForwardToMLBOpeningDay")]
    [InlineData("Are you looking forward to the baseball season?", "robot_looks_forward_to_mlb_season", "RI_JBO_LooksForwardToMLBSeason")]
    [InlineData("Are you looking forward to baseball spring training?", "robot_looks_forward_to_mlb_spring_training", "RI_JBO_LooksForwardToMLBSpringTraining")]
    [InlineData("Are you looking forward to nascar?", "robot_looks_forward_to_nascar", "RI_JBO_LooksForwardToNASCAR")]
    [InlineData("Are you looking forward to the nba playoffs?", "robot_looks_forward_to_nba_playoffs", "RI_JBO_LooksForwardToNBAPlayoffs")]
    [InlineData("Are you looking forward to the men's march madness?", "robot_looks_forward_to_mens_march_madness", "RI_JBO_LooksForwardToNCAABasketballTournamentMen")]
    [InlineData("Are you looking forward to the women's march madness?", "robot_looks_forward_to_womens_march_madness", "RI_JBO_LooksForwardToNCAABasketballTournamentWomen")]
    [InlineData("Are you looking forward to the nfl playoffs?", "robot_looks_forward_to_nfl_playoffs", "RI_JBO_LooksForwardToNFLPlayoffs")]
    [InlineData("Are you looking forward to the nhl playoffs?", "robot_looks_forward_to_nhl_playoffs", "RI_JBO_LooksForwardToNHLPlayoffs")]
    [InlineData("Are you looking forward to the national championship?", "robot_looks_forward_to_national_championship", "RI_JBO_LooksForwardToNationalChampionshipAmbiguous")]
    [InlineData("Are you looking forward to the super bowl?", "robot_looks_forward_to_super_bowl", "RI_JBO_LooksForwardToSuperBowl")]
    [InlineData("Are you looking forward to the winter olympics?", "robot_looks_forward_to_winter_olympics", "RI_JBO_LooksForwardToWinterOlympics")]
    [InlineData("Are you looking forward to the winter x games?", "robot_looks_forward_to_winter_x_games", "RI_JBO_LooksForwardToWinterXGames")]
    [InlineData("Are you looking forward to the world series?", "robot_looks_forward_to_world_series", "RI_JBO_LooksForwardToWorldSeries")]
    [InlineData("Are you looking forward to the iheartradio music awards?", "robot_looks_forward_to_iheartradio_music_awards", "RI_JBO_LooksForwardToiHeartRadioMusicAwards")]
    [InlineData("Are you looking forward to abraham lincoln's birthday?", "robot_looks_forward_to_lincolns_birthday", "RI_JBO_LooksForwardToAbrahamLincolnBirthday")]
    [InlineData("Are you looking forward to april fools day?", "robot_looks_forward_to_april_fools_day", "RI_JBO_LooksForwardToAprilFoolsDay")]
    [InlineData("Are you looking forward to ash wednesday?", "robot_looks_forward_to_ash_wednesday", "RI_JBO_LooksForwardToAshWednesday")]
    [InlineData("Are you looking forward to astronomy day?", "robot_looks_forward_to_astronomy_day", "RI_JBO_LooksForwardToAstronomyDay")]
    [InlineData("Are you looking forward to chocolate covered raisins day?", "robot_looks_forward_to_chocolate_covered_raisins_day", "RI_JBO_LooksForwardToChocolateCoveredRaisinsDay")]
    [InlineData("Are you looking forward to daylight saving time?", "robot_looks_forward_to_daylight_saving_time", "RI_JBO_LooksForwardToDaylightSavings")]
    [InlineData("Are you looking forward to earth day?", "robot_looks_forward_to_earth_day", "RI_JBO_LooksForwardToEarthDay")]
    [InlineData("Are you looking forward to easter?", "robot_looks_forward_to_easter", "RI_JBO_LooksForwardToEaster")]
    [InlineData("Are you looking forward to the equinox?", "robot_looks_forward_to_equinox", "RI_JBO_LooksForwardToEquinoxAmbiguous")]
    [InlineData("Are you looking forward to the fall equinox?", "robot_looks_forward_to_fall_equinox", "RI_JBO_LooksForwardToEquinoxFall")]
    [InlineData("Are you looking forward to the spring equinox?", "robot_looks_forward_to_spring_equinox", "RI_JBO_LooksForwardToEquinoxSpring")]
    [InlineData("Are you looking forward to the first day of spring?", "robot_looks_forward_to_first_day_of_spring", "RI_JBO_LooksForwardToFirstDayOfSpring")]
    [InlineData("Are you looking forward to four twenty?", "robot_looks_forward_to_four_twenty", "RI_JBO_LooksForwardToFourTwenty")]
    [InlineData("Are you looking forward to good friday?", "robot_looks_forward_to_good_friday", "RI_JBO_LooksForwardToGoodFriday")]
    [InlineData("Are you looking forward to groundhog day?", "robot_looks_forward_to_groundhog_day", "RI_JBO_LooksForwardToGroundhogDay")]
    [InlineData("Are you looking forward to hanukkah?", "robot_looks_forward_to_hanukkah", "RI_JBO_LooksForwardToHanukkah")]
    [InlineData("Are you looking forward to holi?", "robot_looks_forward_to_holi", "RI_JBO_LooksForwardToHoli")]
    [InlineData("Are you looking forward to the ides of march?", "robot_looks_forward_to_ides_of_march", "RI_JBO_LooksForwardToIdesOfMarch")]
    [InlineData("Are you looking forward to international women's day?", "robot_looks_forward_to_international_womens_day", "RI_JBO_LooksForwardToInternationalWomensDay")]
    [InlineData("Are you looking forward to kwanzaa?", "robot_looks_forward_to_kwanzaa", "RI_JBO_LooksForwardToKwanzaa")]
    [InlineData("Are you looking forward to mardi gras?", "robot_looks_forward_to_mardi_gras", "RI_JBO_LooksForwardToMardiGras")]
    [InlineData("Are you looking forward to martin luther king day?", "robot_looks_forward_to_martin_luther_king_day", "RI_JBO_LooksForwardToMartinLutherKingDay")]
    [InlineData("Are you looking forward to national bubble week?", "robot_looks_forward_to_national_bubble_week", "RI_JBO_LooksForwardToNationalBubbleWeek")]
    [InlineData("Are you looking forward to national meatball day?", "robot_looks_forward_to_national_meatball_day", "RI_JBO_LooksForwardToNationalMeatballDay")]
    [InlineData("Are you looking forward to new year's eve?", "robot_looks_forward_to_new_years", "RI_JBO_LooksForwardToNewYears")]
    [InlineData("Are you looking forward to orthodox easter?", "robot_looks_forward_to_orthodox_easter", "RI_JBO_LooksForwardToOrthodoxEaster")]
    [InlineData("Are you looking forward to palm sunday?", "robot_looks_forward_to_palm_sunday", "RI_JBO_LooksForwardToPalmSunday")]
    [InlineData("Are you looking forward to passover?", "robot_looks_forward_to_passover", "RI_JBO_LooksForwardToPassover")]
    [InlineData("Are you looking forward to presidents day?", "robot_looks_forward_to_presidents_day", "RI_JBO_LooksForwardToPresidentsDay")]
    [InlineData("Are you looking forward to purim?", "robot_looks_forward_to_purim", "RI_JBO_LooksForwardToPurim")]
    [InlineData("Are you looking forward to scrabble day?", "robot_looks_forward_to_scrabble_day", "RI_JBO_LooksForwardToScrabbleDay")]
    [InlineData("Are you looking forward to st patrick's day?", "robot_looks_forward_to_st_patricks_day", "RI_JBO_LooksForwardToStPatricksDay")]
    [InlineData("Are you looking forward to tax day?", "robot_looks_forward_to_tax_day", "RI_JBO_LooksForwardToTaxDay")]
    [InlineData("Are you looking forward to thanksgiving?", "robot_looks_forward_to_thanksgiving", "RI_JBO_LooksForwardToThanksgiving")]
    [InlineData("Are you looking forward to valentines day?", "robot_looks_forward_to_valentines_day", "RI_JBO_LooksForwardToValentinesDay")]
    [InlineData("Are you looking forward to world sleep day?", "robot_looks_forward_to_world_sleep_day", "RI_JBO_LooksForwardToWorldSleepDay")]
    [InlineData("Are are you looking forward to Groundhog Day?", "robot_looks_forward_to_groundhog_day", "RI_JBO_LooksForwardToGroundhogDay")]
    [InlineData("Are you looking forward to bubble week and we go", "robot_looks_forward_to_national_bubble_week", "RI_JBO_LooksForwardToNationalBubbleWeek")]
    [InlineData("What are your plans for the oscars?", "robot_plans_for_oscars", "RI_JBO_PlansForAcademyAwards")]
    [InlineData("What are your plans for the country music awards?", "robot_plans_for_academy_country_music_awards", "RI_JBO_PlansForAcademyCountryMusicAwards")]
    [InlineData("What are your plans for the all star game?", "robot_plans_for_all_star_game", "RI_JBO_PlansForAllStarGameAmbiguous")]
    [InlineData("What are your plans for the nba all star game?", "robot_plans_for_nba_all_star_game", "RI_JBO_PlansForAllStarGameNBA")]
    [InlineData("What are your plans for the nhl all star game?", "robot_plans_for_nhl_all_star_game", "RI_JBO_PlansForAllStarGameNHL")]
    [InlineData("What are your plans for the australian open?", "robot_plans_for_australian_open_tennis", "RI_JBO_PlansForAustralianOpenTennis")]
    [InlineData("What are your plans for the bachelor?", "robot_plans_for_bachelor_show", "RI_JBO_PlansForBachelorShow")]
    [InlineData("What are your plans for the bachelorette?", "robot_plans_for_bachelorette_show", "RI_JBO_PlansForBacheloretteShow")]
    [InlineData("What are your plans for the boston marathon?", "robot_plans_for_boston_marathon", "RI_JBO_PlansForBostonMarathon")]
    [InlineData("Do you have any plans for ces?", "robot_plans_for_ces", "RI_JBO_PlansForCES")]
    [InlineData("What are your plans for the rose bowl?", "robot_plans_for_college_bowl", "RI_JBO_PlansForCollegeBowl")]
    [InlineData("What are your plans for the college football championship?", "robot_plans_for_college_football_championship", "RI_JBO_PlansForCollegeFootballChampionship")]
    [InlineData("What are your plans for the daytona 500?", "robot_plans_for_daytona_500", "RI_JBO_PlansForDaytona500")]
    [InlineData("What are your plans for the golden globes?", "robot_plans_for_golden_globes", "RI_JBO_PlansForGoldenGlobes")]
    [InlineData("What are your plans for the masters?", "robot_plans_for_golf_masters_tournament", "RI_JBO_PlansForGolfMastersTournament")]
    [InlineData("What are your plans for the grammys?", "robot_plans_for_grammys", "RI_JBO_PlansForGrammys")]
    [InlineData("What are your plans for baseball opening day?", "robot_plans_for_mlb_opening_day", "RI_JBO_PlansForMLBOpeningDay")]
    [InlineData("What are your plans for nascar?", "robot_plans_for_nascar", "RI_JBO_PlansForNASCAR")]
    [InlineData("What are your plans for the nba playoffs?", "robot_plans_for_nba_playoffs", "RI_JBO_PlansForNBAPlayoffs")]
    [InlineData("What are your plans for men's march madness?", "robot_plans_for_mens_march_madness", "RI_JBO_PlansForNCAABasketballTournamentMen")]
    [InlineData("What are your plans for women's march madness?", "robot_plans_for_womens_march_madness", "RI_JBO_PlansForNCAABasketballTournamentWomen")]
    [InlineData("What are your plans for the nfl playoffs?", "robot_plans_for_nfl_playoffs", "RI_JBO_PlansForNFLPlayoffs")]
    [InlineData("What are your plans for the nhl playoffs?", "robot_plans_for_nhl_playoffs", "RI_JBO_PlansForNHLPlayoffs")]
    [InlineData("What are your plans for the national championship?", "robot_plans_for_national_championship", "RI_JBO_PlansForNationalChampionshipAmbiguous")]
    [InlineData("What are your plans for the super bowl?", "robot_plans_for_super_bowl", "RI_JBO_PlansForSuperBowl")]
    [InlineData("What are your plans for the winter olympics?", "robot_plans_for_winter_olympics", "RI_JBO_PlansForWinterOlympics")]
    [InlineData("What are your plans for the winter x games?", "robot_plans_for_winter_x_games", "RI_JBO_PlansForWinterXGames")]
    [InlineData("What are your plans for the world series?", "robot_plans_for_world_series", "RI_JBO_PlansForWorldSeries")]
    [InlineData("What are your plans for the iheart radio music awards?", "robot_plans_for_iheartradio_music_awards", "RI_JBO_PlansForiHeartRadioMusicAwards")]
    [InlineData("What what are your plans for NASCAR?", "robot_plans_for_nascar", "RI_JBO_PlansForNASCAR")]
    [InlineData("What are your plans for NASCAR abba dabba dabba dabba gabba dab", "robot_plans_for_nascar", "RI_JBO_PlansForNASCAR")]
    [InlineData("What what are your plans for NASCAR abba dabba dabba dabba gabba dab", "robot_plans_for_nascar", "RI_JBO_PlansForNASCAR")]
    [InlineData("What are your plans for the Oscars and we go", "robot_plans_for_oscars", "RI_JBO_PlansForAcademyAwards")]
    [InlineData("Are are you looking forward to the Oscars?", "robot_looks_forward_to_oscars", "RI_JBO_LooksForwardToAcademyAwards")]
    [InlineData("Are you looking forward to the World Series and we go", "robot_looks_forward_to_world_series", "RI_JBO_LooksForwardToWorldSeries")]
    [InlineData("Do you celebrate bubble week and we go", "robot_celebrates_bubble_week", "RI_JBO_CelebratesNationalBubbleWeek")]
    [InlineData("Do do you follow the World Series?", "robot_cares_about_world_series", "RI_JBO_CaresAboutWorldSeries")]
    [InlineData("Do you follow the Oscars and we go", "robot_cares_about_oscars", "RI_JBO_CaresAboutAcademyAwards")]
    [InlineData("Do you know Voltron?", "robot_knows_voltron", "RI_JBO_KnowsAboutVoltron")]
    [InlineData("Do you like Chappie?", "robot_likes_chappie", "RI_JBO_LikesChappie")]
    [InlineData("Do you like Cortana?", "robot_likes_cortana", "RI_JBO_LikesCortana")]
    [InlineData("Do you like Dot Matrix from Spaceballs?", "robot_likes_dot_matrix", "RI_JBO_LikesDotMatrixSpaceballs")]
    [InlineData("Do you like the Easter Bunny?", "robot_likes_easter_bunny", "RI_JBO_LikesEasterBunny")]
    [InlineData("Do you like Elf on the Shelf?", "robot_likes_elf_on_the_shelf", "RI_JBO_LikesElfOnShelf")]
    [InlineData("Do you like Frosty the Snowman?", "robot_likes_frosty", "RI_JBO_LikesFrosty")]
    [InlineData("Do you like Google Home?", "robot_likes_google_home", "RI_JBO_LikesGoogleHome")]
    [InlineData("Do you like the Grinch?", "robot_likes_grinch", "RI_JBO_LikesGrinch")]
    [InlineData("Do you like Johnny Cab from Total Recall?", "robot_likes_johnny_cab", "RI_JBO_LikesJohnnyCab")]
    [InlineData("Do you like Mechagodzilla?", "robot_likes_mechagodzilla", "RI_JBO_LikesMechagodzilla")]
    [InlineData("Did you like Megatron?", "robot_likes_megatron", "RI_JBO_LikesMegatron")]
    [InlineData("Do you like Rudolph?", "robot_likes_rudolph", "RI_JBO_LikesRudolph")]
    [InlineData("Do you like Siri?", "robot_likes_siri", "RI_JBO_LikesSiri")]
    [InlineData("Do you like the Six Million Dollar Man?", "robot_likes_six_million_dollar_man", "RI_JBO_LikesSixMillionDollarMan")]
    [InlineData("Do you like the T-1000?", "robot_likes_t1000", "RI_JBO_LikesT1000")]
    [InlineData("Do you like the Transformers?", "robot_likes_transformers", "RI_JBO_LikesTransformers")]
    [InlineData("Do you like Wonder Woman?", "robot_likes_wonder_woman", "RI_JBO_LikesWonderWoman")]
    [InlineData("Do do you like the Grinch?", "robot_likes_grinch", "RI_JBO_LikesGrinch")]
    [InlineData("Do you like Wonder Woman and we go", "robot_likes_wonder_woman", "RI_JBO_LikesWonderWoman")]
    [InlineData("Do you like a Wrinkle in Time?", "robot_likes_movie_a_wrinkle_in_time", "RI_JBO_LikesMovieAWrinkleInTime")]
    [InlineData("Do you like Black Panther?", "robot_likes_movie_black_panther", "RI_JBO_LikesMovieBlackPanther")]
    [InlineData("Do you like Pacific Rim Uprising?", "robot_likes_movie_pacific_rim_uprising", "RI_JBO_LikesMoviePacificRimUprising")]
    [InlineData("Do you like Ready Player One?", "robot_likes_movie_ready_player_one", "RI_JBO_LikesMovieReadyPlayerOne")]
    [InlineData("Do you like Westworld?", "robot_likes_westworld", "RI_JBO_LikesTVShowWestworld")]
    [InlineData("Did you like the movie Big?", "robot_likes_movie_big", "RI_JBO_LikesMovieBig")]
    [InlineData("Do you like the movie Ex Machina?", "robot_likes_ex_machina", "RI_JBO_LikesExMachina")]
    [InlineData("Do you like Game of Thrones?", "robot_likes_game_of_thrones", "RI_JBO_LikesGameOfThrones")]
    [InlineData("Did you like the Bachelor show?", "robot_likes_bachelor", "RI_JBO_LikesBachelorShow")]
    [InlineData("Did you like the Bachelorette?", "robot_likes_bachelorette", "RI_JBO_LikesBacheloretteShow")]
    [InlineData("Do you like I, Robot?", "robot_likes_i_robot", "RI_JBO_LikesIRobot")]
    [InlineData("What were your thoughts on Pacific Rim Uprising?", "robot_opinion_of_pacific_rim_uprising", "RI_JBO_HasOpinionAboutMoviePacificRimUprising")]
    [InlineData("What did you think of the movie Ready Player One?", "robot_opinion_of_ready_player_one", "RI_JBO_HasOpinionAboutMovieReadyPlayerOne")]
    [InlineData("Do do you like Westworld?", "robot_likes_westworld", "RI_JBO_LikesTVShowWestworld")]
    [InlineData("Did you watch the all star game?", "robot_watched_all_star_game", "RI_JBO_WatchedAllStarGameAmbiguous")]
    [InlineData("Have you watched the bachelor?", "robot_watched_bachelor", "RI_JBO_WatchedBachelorShow")]
    [InlineData("Did you see last night's bachelorette?", "robot_watched_bachelorette", "RI_JBO_WatchedBacheloretteShow")]
    [InlineData("Did you watch nascar?", "robot_watched_nascar", "RI_JBO_WatchedNASCAR")]
    [InlineData("Did you see national championship?", "robot_watched_national_championship", "RI_JBO_WatchedNationalChampionshipAmbiguous")]
    [InlineData("Have you seen a wrinkle in time?", "robot_watched_a_wrinkle_in_time", "RI_JBO_WatchedMovieAWrinkleInTime")]
    [InlineData("Have you seen black panther?", "robot_watched_black_panther", "RI_JBO_WatchedMovieBlackPanther")]
    [InlineData("Have you seen westworld?", "robot_watched_westworld", "RI_JBO_WatchedTVShowWestworld")]
    [InlineData("Do you watch the bachelor?", "robot_watches_bachelor", "RI_JBO_WatchesBachelorShow")]
    [InlineData("Are you gonna watch the bachelorette too?", "robot_watches_bachelorette", "RI_JBO_WatchesBacheloretteShow")]
    [InlineData("Would you watch nascar?", "robot_watches_nascar", "RI_JBO_WatchesNASCAR")]
    [InlineData("Are you watching the national championship?", "robot_watches_national_championship", "RI_JBO_WatchesNationalChampionshipAmbiguous")]
    [InlineData("Are you going to watch a wrinkle in time?", "robot_watches_a_wrinkle_in_time", "RI_JBO_WatchesMovieAWrinkleInTime")]
    [InlineData("Are you going to watch black panther?", "robot_watches_black_panther", "RI_JBO_WatchesMovieBlackPanther")]
    [InlineData("Are you going to watch westworld?", "robot_watches_westworld", "RI_JBO_WatchesTVShowWestworld")]
    [InlineData("Did you like a wrinkle in time?", "robot_liked_a_wrinkle_in_time", "RI_JBO_LikedMovieAWrinkleInTime")]
    [InlineData("Did you like black panther?", "robot_liked_black_panther", "RI_JBO_LikedMovieBlackPanther")]
    [InlineData("Did you like westworld?", "robot_liked_westworld", "RI_JBO_LikedTVShowWestworld")]
    [InlineData("Are you dreaming?", "robot_is_dreaming", "RI_JBO_IsDreaming")]
    [InlineData("Have have you seen Westworld?", "robot_watched_westworld", "RI_JBO_WatchedTVShowWestworld")]
    [InlineData("Did you watch the oscars?", "robot_watched_oscars", "RI_JBO_WatchedAcademyAwards")]
    [InlineData("Did you watch the nba all star game?", "robot_watched_nba_all_star_game", "RI_JBO_WatchedAllStarGameNBA")]
    [InlineData("Did you watch the nhl all star game?", "robot_watched_nhl_all_star_game", "RI_JBO_WatchedAllStarGameNHL")]
    [InlineData("Did you see the australian open?", "robot_watched_australian_open", "RI_JBO_WatchedAustralianOpenTennis")]
    [InlineData("Did you see the boston marathon?", "robot_watched_boston_marathon", "RI_JBO_WatchedBostonMarathon")]
    [InlineData("Did you watch the daytona 500?", "robot_watched_daytona_500", "RI_JBO_WatchedDaytona500")]
    [InlineData("Did you catch the golden globes?", "robot_watched_golden_globes", "RI_JBO_WatchedGoldenGlobes")]
    [InlineData("Did you catch the nfl playoffs?", "robot_watched_nfl_playoffs", "RI_JBO_WatchedNFLPlayoffs")]
    [InlineData("Do you watch the daytona 500?", "robot_watches_daytona_500", "RI_JBO_WatchesDaytona500")]
    [InlineData("Are you going to watch the super bowl?", "robot_watches_super_bowl", "RI_JBO_WatchesSuperBowl")]
    [InlineData("Will you be watching the world series?", "robot_watches_world_series", "RI_JBO_WatchesWorldSeries")]
    [InlineData("Have you seen pacific rim uprising?", "robot_watched_pacific_rim_uprising", "RI_JBO_WatchedMoviePacificRimUprising")]
    [InlineData("Have you seen ready player one?", "robot_watched_ready_player_one", "RI_JBO_WatchedMovieReadyPlayerOne")]
    [InlineData("Do you plan to watch the pacific rim uprising movie?", "robot_watches_pacific_rim_uprising", "RI_JBO_WatchesMoviePacificRimUprising")]
    [InlineData("Are you going to watch ready player one?", "robot_watches_ready_player_one", "RI_JBO_WatchesMovieReadyPlayerOne")]
    [InlineData("Did you like pacific rim uprising?", "robot_liked_pacific_rim_uprising", "RI_JBO_LikedMoviePacificRimUprising")]
    [InlineData("Did you like ready player one?", "robot_liked_ready_player_one", "RI_JBO_LikedMovieReadyPlayerOne")]
    [InlineData("Did you like the super bowl commercials?", "robot_liked_super_bowl_commercials", "RI_JBO_LikedSuperBowlCommercials")]
    [InlineData("Did did you watch the Oscars?", "robot_watched_oscars", "RI_JBO_WatchedAcademyAwards")]
    [InlineData("Did you see the rose bowl?", "robot_watched_college_bowl", "RI_JBO_WatchedCollegeBowl")]
    [InlineData("Did you watch the national football championship?", "robot_watched_college_football_championship", "RI_JBO_WatchedCollegeFootballChampionship")]
    [InlineData("Did you catch the masters golf tournament?", "robot_watched_masters", "RI_JBO_WatchedGolfMastersTournament")]
    [InlineData("Did you see the nba playoffs?", "robot_watched_nba_playoffs", "RI_JBO_WatchedNBAPlayoffs")]
    [InlineData("Did you catch march madness?", "robot_watched_mens_march_madness", "RI_JBO_WatchedNCAABasketballTournamentMen")]
    [InlineData("Did you see the women's final four?", "robot_watched_womens_march_madness", "RI_JBO_WatchedNCAABasketballTournamentWomen")]
    [InlineData("Did you see the nhl playoffs?", "robot_watched_nhl_playoffs", "RI_JBO_WatchedNHLPlayoffs")]
    [InlineData("Will you watch the nba playoffs?", "robot_watches_nba_playoffs", "RI_JBO_WatchesNBAPlayoffs")]
    [InlineData("Will you watch the nhl playoffs?", "robot_watches_nhl_playoffs", "RI_JBO_WatchesNHLPlayoffs")]
    [InlineData("Will you watch the winter olympics?", "robot_watches_winter_olympics", "RI_JBO_WatchesWinterOlympics")]
    [InlineData("Will you be watching the winter x games?", "robot_watches_winter_x_games", "RI_JBO_WatchesWinterXGames")]
    [InlineData("Will you see the iheartradio music awards?", "robot_watches_iheartradio_music_awards", "RI_JBO_WatchesiHeartRadioMusicAwards")]
    [InlineData("Did did you see the Rose Bowl?", "robot_watched_college_bowl", "RI_JBO_WatchedCollegeBowl")]
    [InlineData("Did you watch the country music awards?", "robot_watched_country_music_awards", "RI_JBO_WatchedAcademyCountryMusicAwards")]
    [InlineData("Did you watch the grammys?", "robot_watched_grammys", "RI_JBO_WatchedGrammys")]
    [InlineData("Did you watch the super bowl?", "robot_watched_super_bowl", "RI_JBO_WatchedSuperBowl")]
    [InlineData("Did you watch the winter olympics?", "robot_watched_winter_olympics", "RI_JBO_WatchedWinterOlympics")]
    [InlineData("Did you see the winter x games?", "robot_watched_winter_x_games", "RI_JBO_WatchedWinterXGames")]
    [InlineData("Did you watch the world series?", "robot_watched_world_series", "RI_JBO_WatchedWorldSeries")]
    [InlineData("Do you watch the oscars?", "robot_watches_oscars", "RI_JBO_WatchesAcademyAwards")]
    [InlineData("Are you going to watch the academy country music awards?", "robot_watches_country_music_awards", "RI_JBO_WatchesAcademyCountryMusicAwards")]
    [InlineData("Do you watch the nba all star game?", "robot_watches_nba_all_star_game", "RI_JBO_WatchesAllStarGameNBA")]
    [InlineData("Do you watch the nhl all star game?", "robot_watches_nhl_all_star_game", "RI_JBO_WatchesAllStarGameNHL")]
    [InlineData("Are you watching the australian open?", "robot_watches_australian_open", "RI_JBO_WatchesAustralianOpenTennis")]
    [InlineData("Will you watch the boston marathon?", "robot_watches_boston_marathon", "RI_JBO_WatchesBostonMarathon")]
    [InlineData("Are you going to watch the rose bowl?", "robot_watches_college_bowl", "RI_JBO_WatchesCollegeBowl")]
    [InlineData("Will you be watching the national college football championship?", "robot_watches_college_football_championship", "RI_JBO_WatchesCollegeFootballChampionship")]
    [InlineData("Will you watch the golden globes?", "robot_watches_golden_globes", "RI_JBO_WatchesGoldenGlobes")]
    [InlineData("Will you see the masters golf tournament?", "robot_watches_masters", "RI_JBO_WatchesGolfMastersTournament")]
    [InlineData("Will you watch the grammys?", "robot_watches_grammys", "RI_JBO_WatchesGrammys")]
    [InlineData("Will you be watching march madness?", "robot_watches_mens_march_madness", "RI_JBO_WatchesNCAABasketballTournamentMen")]
    [InlineData("Are you planning to watch the women's final four?", "robot_watches_womens_march_madness", "RI_JBO_WatchesNCAABasketballTournamentWomen")]
    [InlineData("Are you going to watch the nfc championship game?", "robot_watches_nfl_playoffs", "RI_JBO_WatchesNFLPlayoffs")]
    [InlineData("Did did you watch the Super Bowl?", "robot_watched_super_bowl", "RI_JBO_WatchedSuperBowl")]
    [InlineData("What christmas movies do you like?", "robot_favorite_christmas_movie_quip", "RI_JBO_HasFavoriteChristmasMovie")]
    [InlineData("Do you have any favorite holiday tunes?", "robot_favorite_holiday_song_quip", "RI_JBO_HasFavoriteHolidaySong")]
    [InlineData("What number did you like best?", "robot_favorite_number_quip", "RI_JBO_HasFavoriteNumber")]
    [InlineData("What pizza toppings do you like?", "robot_favorite_pizza_topping_quip", "RI_JBO_HasFavoritePizzaTopping")]
    [InlineData("Which reindeer is your favorite?", "robot_favorite_reindeer_quip", "RI_JBO_HasFavoriteReindeer")]
    [InlineData("What vegetable was best?", "robot_favorite_vegetable_quip", "RI_JBO_HasFavoriteVegetable")]
    [InlineData("What word did you like most?", "robot_favorite_word_quip", "RI_JBO_HasFavoriteWord")]
    [InlineData("Who is favorite actress?", "robot_favorite_actress_quip", "RI_JBO_HasFavoriteActress")]
    [InlineData("What your favorite book?", "robot_favorite_book_quip", "RI_JBO_HasFavoriteBook")]
    [InlineData("Do you have a favorite hobby?", "robot_favorite_hobby_quip", "RI_JBO_HasFavoriteHobby")]
    [InlineData("Favorite ice cream flavor?", "robot_favorite_ice_cream_flavor_quip", "RI_JBO_HasFavoriteIceCreamFlavor")]
    [InlineData("Do you have a favorite genre of music?", "robot_favorite_music_genre_quip", "RI_JBO_HasFavoriteMusicGenre")]
    [InlineData("Do you have a favorite part of consumer electronics show?", "robot_favorite_part_of_ces_quip", "RI_JBO_HasFavoritePartOfCES")]
    [InlineData("Do you have a favorite moment from today show?", "robot_favorite_part_of_today_show_quip", "RI_JBO_HasFavoritePartOfTodayShow")]
    [InlineData("You got a favorite memory of vegas?", "robot_favorite_part_of_vegas_quip", "RI_JBO_HasFavoritePartOfVegas")]
    [InlineData("Do you have a favorite singer?", "robot_favorite_singer_quip", "RI_JBO_HasFavoriteSinger")]
    [InlineData("Do you have a least favorite pizza topping?", "robot_least_favorite_pizza_topping_quip", "RI_JBO_HasLeastFavoritePizzaTopping")]
    [InlineData("Which hockey team is your favorite?", "robot_favorite_hockey_team_quip", "RI_JBO_HasFavoriteHockeyTeam")]
    [InlineData("What food is your favorite?", "robot_favorite_food_quip", "RI_JBO_HasFavoriteFood")]
    [InlineData("Do you have a favorite drink?", "robot_favorite_drink_quip", "RI_JBO_HasFavoriteDrink")]
    [InlineData("Do do you have a favorite hobby?", "robot_favorite_hobby_quip", "RI_JBO_HasFavoriteHobby")]
    [InlineData("What pizza toppings do you like and we go", "robot_favorite_pizza_topping_quip", "RI_JBO_HasFavoritePizzaTopping")]
    [InlineData("Do you watch the NHL All-Star Game and we go", "robot_watches_nhl_all_star_game", "RI_JBO_WatchesAllStarGameNHL")]
    [InlineData("Will you watch the Winter Olympics and we go", "robot_watches_winter_olympics", "RI_JBO_WatchesWinterOlympics")]
    [InlineData("Will you watch the World Series and we go", "robot_watches_world_series", "RI_JBO_WatchesWorldSeries")]
    [InlineData("Did you watch NASCAR and we go", "robot_watched_nascar", "RI_JBO_WatchedNASCAR")]
    [InlineData("Do you like the movie Big and we go", "robot_likes_movie_big", "RI_JBO_LikesMovieBig")]
    [InlineData("Do you know Chappie?", "robot_knows_chappie", "RI_JBO_KnowsAboutChappie")]
    [InlineData("Do you know Dot Matrix from Spaceballs?", "robot_knows_dot_matrix", "RI_JBO_KnowsAboutDotMatrixSpaceballs")]
    [InlineData("Do you know about Elf on a Shelf?", "robot_knows_elf_on_the_shelf", "RI_JBO_KnowsAboutElfOnShelf")]
    [InlineData("Have you heard of Iron Man?", "robot_knows_iron_man", "RI_JBO_KnowsAboutIronMan")]
    [InlineData("Do you know Johnny Cab?", "robot_knows_johnny_cab", "RI_JBO_KnowsAboutJohnnyCab")]
    [InlineData("Do you know the Muffin Man?", "robot_knows_muffin_man", "RI_JBO_KnowsAboutMuffinMan")]
    [InlineData("Do you know the Sentinels from the Matrix?", "robot_knows_matrix_sentinels", "RI_JBO_KnowsAboutSentinels")]
    [InlineData("Do you know the Six Million Dollar Man?", "robot_knows_six_million_dollar_man", "RI_JBO_KnowsAboutSixMillionDollarMan")]
    [InlineData("Do you know the T-1000?", "robot_knows_t1000", "RI_JBO_KnowsAboutT1000")]
    [InlineData("Do you know the Transformers?", "robot_knows_transformers", "RI_JBO_KnowsAboutTransformers")]
    [InlineData("Do you know Cortana?", "robot_knows_cortana", "RI_JBO_KnowsAboutCortana")]
    [InlineData("Do you know Google Home?", "robot_knows_google_home", "RI_JBO_KnowsAboutGoogleHome")]
    [InlineData("Are you familiar with Siri?", "robot_knows_siri", "RI_JBO_KnowsAboutSiri")]
    [InlineData("Do do you know the Muffin Man?", "robot_knows_muffin_man", "RI_JBO_KnowsAboutMuffinMan")]
    [InlineData("We went to the store, do you know Google Home?", "robot_knows_google_home", "RI_JBO_KnowsAboutGoogleHome")]
    [InlineData("Do you like the robot from Lost in Space?", "robot_likes_lost_in_space_robot", "RI_JBO_LikesLostInSpaceRobot")]
    [InlineData("Do do you know Optimus Prime?", "robot_knows_optimus_prime", "RI_JBO_KnowsAboutOptimusPrime")]
    [InlineData("Do you like Voltron and we go", "robot_likes_voltron", "RI_JBO_LikesVoltron")]
    [InlineData("Do you enjoy figure skating?", "robot_likes_figure_skating", "RI_JBO_LikesFigureSkating")]
    [InlineData("Do you like ice hockey?", "robot_likes_ice_hockey", "RI_JBO_LikesHockey")]
    [InlineData("Do you like swimming?", "robot_likes_swimming", "RI_JBO_LikesSwimming")]
    [InlineData("Do you like celebrating?", "robot_likes_celebrating", "RI_JBO_LikesCelebration")]
    [InlineData("Do you like the morning?", "robot_likes_morning", "RI_JBO_LikesMorning")]
    [InlineData("Do you love pizza night?", "robot_likes_pizza_night", "RI_JBO_LikesPizzaNight")]
    [InlineData("Do you like the Olympic medals?", "robot_likes_olympic_medals", "RI_JBO_LikesOlympicMedal")]
    [InlineData("Do you love the Olympic rings?", "robot_likes_olympic_rings", "RI_JBO_LikesOlympicRings")]
    [InlineData("Do you like the number 800?", "robot_likes_number_eight_hundred", "RI_JBO_LikesEightHundred")]
    [InlineData("Do you like pepperoni?", "robot_likes_pepperoni", "RI_JBO_LikesPepperoni")]
    [InlineData("You like pizza with onions, correct?", "robot_likes_pizza_with_onions", "RI_JBO_LikesPizzaWithOnions")]
    [InlineData("Do you enjoy SpaceX launches?", "robot_likes_space_x_launches", "RI_JBO_LikesSpaceX")]
    [InlineData("Do do you like the morning?", "robot_likes_morning", "RI_JBO_LikesMorning")]
    [InlineData("Do you like ice hockey and we go", "robot_likes_ice_hockey", "RI_JBO_LikesHockey")]
    [InlineData("Did you like bananas?", "robot_likes_bananas", "RI_JBO_LikesBananas")]
    [InlineData("Do you love blueberries?", "robot_likes_blueberries", "RI_JBO_LikesBlueberries")]
    [InlineData("Did you like macaroni?", "robot_likes_macaroni", "RI_JBO_LikesMacaroni")]
    [InlineData("Did you like ice cream?", "robot_likes_ice_cream", "RI_JBO_LikesIceCream")]
    [InlineData("Do you like champagne?", "robot_likes_champagne", "RI_JBO_LikesChampagne")]
    [InlineData("Do you like wine?", "robot_likes_wine", "RI_JBO_LikesWine")]
    [InlineData("You like palindromes don't you?", "robot_likes_palindromes", "RI_JBO_LikesPalindromes")]
    [InlineData("Did you like music?", "robot_likes_music", "RI_JBO_LikesMusic")]
    [InlineData("Do you like having dreams?", "robot_likes_having_dreams", "RI_JBO_LikesDreaming")]
    [InlineData("Did you like dancing?", "robot_likes_dancing", "RI_JBO_LikesDancing")]
    [InlineData("Do you like the concept of time?", "robot_likes_concept_of_time", "RI_JBO_LikesTime")]
    [InlineData("Do you like the song mr roboto?", "robot_likes_mr_roboto", "RI_JBO_LikesSongMrRoboto")]
    [InlineData("Do you like the song that's playing now?", "robot_likes_this_song", "RI_JBO_LikesThisSong")]
    [InlineData("Do you like movies?", "robot_likes_movies", "RI_JBO_LikesMovies")]
    [InlineData("Did you like astronomy?", "robot_likes_astronomy", "RI_JBO_LikesAstronomy")]
    [InlineData("You like globes right?", "robot_likes_globes", "RI_JBO_LikesGlobes")]
    [InlineData("Do you love earth?", "robot_likes_earth", "RI_JBO_LikesEarth")]
    [InlineData("Did you like artichoke?", "robot_likes_artichokes", "RI_JBO_LikesArtichokes")]
    [InlineData("Do do you like having dreams?", "robot_likes_having_dreams", "RI_JBO_LikesDreaming")]
    [InlineData("Do you like april fools day?", "robot_likes_april_fools_day", "RI_JBO_LikesAprilFoolsDay")]
    [InlineData("Do you like ash wednesday?", "robot_likes_ash_wednesday", "RI_JBO_LikesAshWednesday")]
    [InlineData("Did you like astronomy day?", "robot_likes_astronomy_day", "RI_JBO_LikesAstronomyDay")]
    [InlineData("Did you like black history month?", "robot_likes_black_history_month", "RI_JBO_LikesBlackHistoryMonth")]
    [InlineData("Do you like the lunar new year?", "robot_likes_lunar_new_year", "RI_JBO_LikesChineseNewYear")]
    [InlineData("Do you like chocolate covered raisins day?", "robot_likes_chocolate_covered_raisins_day", "RI_JBO_LikesChocolateCoveredRaisinsDay")]
    [InlineData("Did you like earth day?", "robot_likes_earth_day", "RI_JBO_LikesEarthDay")]
    [InlineData("Do you like first day of spring?", "robot_likes_first_day_of_spring", "RI_JBO_LikesFirstDayOfSpring")]
    [InlineData("Do you like groundhog day?", "robot_likes_groundhog_day", "RI_JBO_LikesGroundhogDay")]
    [InlineData("Do you like holi?", "robot_likes_holi", "RI_JBO_LikesHoli")]
    [InlineData("Do you like women's day?", "robot_likes_international_womens_day", "RI_JBO_LikesInternationalWomensDay")]
    [InlineData("Do you like bubble week?", "robot_likes_bubble_week", "RI_JBO_LikesNationalBubbleWeek")]
    [InlineData("Do you like meatball day?", "robot_likes_meatball_day", "RI_JBO_LikesNationalMeatballDay")]
    [InlineData("Do you enjoy national pizza day?", "robot_likes_national_pizza_day", "RI_JBO_LikesNationalPizzaDay")]
    [InlineData("Do you like national soup month?", "robot_likes_national_soup_month", "RI_JBO_LikesNationalSoupMonth")]
    [InlineData("Do you like orthodox easter?", "robot_likes_orthodox_easter", "RI_JBO_LikesOrthodoxEaster")]
    [InlineData("Do you like palm sunday?", "robot_likes_palm_sunday", "RI_JBO_LikesPalmSunday")]
    [InlineData("Do you like purim?", "robot_likes_purim", "RI_JBO_LikesPurim")]
    [InlineData("Do you like scrabble day?", "robot_likes_scrabble_day", "RI_JBO_LikesScrabbleDay")]
    [InlineData("Do you like tax day?", "robot_likes_tax_day", "RI_JBO_LikesTaxDay")]
    [InlineData("Do you like world sleep day?", "robot_likes_world_sleep_day", "RI_JBO_LikesWorldSleepDay")]
    [InlineData("Do do you like Groundhog Day?", "robot_likes_groundhog_day", "RI_JBO_LikesGroundhogDay")]
    [InlineData("Do you like Scrabble Day and we go", "robot_likes_scrabble_day", "RI_JBO_LikesScrabbleDay")]
    [InlineData("Do you enjoy christmas?", "robot_likes_christmas", "RI_JBO_LikesChristmas")]
    [InlineData("Did you like hanukkah?", "robot_likes_hanukkah", "RI_JBO_LikesHanukkah")]
    [InlineData("Did you like kwanzaa?", "robot_likes_kwanzaa", "RI_JBO_LikesKwanzaa")]
    [InlineData("Do you love new years?", "robot_likes_new_years", "RI_JBO_LikesNewYears")]
    [InlineData("Did you like holiday music?", "robot_likes_holiday_music", "RI_JBO_LikesHolidayMusic")]
    [InlineData("Did you like holiday party?", "robot_likes_holiday_parties", "RI_JBO_LikesHolidayParties")]
    [InlineData("Do you like the holidays?", "robot_likes_holiday_season", "RI_JBO_LikesHolidaySeason")]
    [InlineData("Did you like thanksgiving?", "robot_likes_thanksgiving", "RI_JBO_LikesThanksgiving")]
    [InlineData("Do you like the thanksgiving day parade?", "robot_likes_thanksgiving_parade", "RI_JBO_LikesThanksgivingParade")]
    [InlineData("Do you love halloween?", "robot_likes_halloween", "RI_JBO_LikesHalloween")]
    [InlineData("Do you enjoy valentine's day?", "robot_likes_valentines_day", "RI_JBO_LikesValentinesDay")]
    [InlineData("Do you like black friday?", "robot_likes_black_friday", "RI_JBO_LikesBlackFriday")]
    [InlineData("Do you love matzah?", "robot_likes_matzah", "RI_JBO_LikesMatzah")]
    [InlineData("Do you like president's day?", "robot_likes_presidents_day", "RI_JBO_LikesPresidentsDay")]
    [InlineData("Do you enjoy st patrick's day?", "robot_likes_st_patricks_day", "RI_JBO_LikesStPatricksDay")]
    [InlineData("Did you like easter?", "robot_likes_easter", "RI_JBO_LikesEaster")]
    [InlineData("Did did you like Kwanzaa?", "robot_likes_kwanzaa", "RI_JBO_LikesKwanzaa")]
    [InlineData("Did you like baseball?", "robot_likes_baseball", "RI_JBO_LikesBaseball")]
    [InlineData("Did you like tennis?", "robot_likes_tennis_past", "RI_JBO_LikesTennis")]
    [InlineData("Did you like sports?", "robot_likes_sports_past", "RI_JBO_LikesSports")]
    [InlineData("Do you like people?", "robot_likes_people", "RI_JBO_LikesPeople")]
    [InlineData("Did you like animals?", "robot_likes_animals_past", "RI_JBO_LikesAnimals")]
    [InlineData("Did you like cats?", "robot_likes_cats_past", "RI_JBO_LikesCats")]
    [InlineData("Did you like dogs?", "robot_likes_dogs_past", "RI_JBO_LikesDogs")]
    [InlineData("Did you like pets?", "robot_likes_pets", "RI_JBO_LikesPets")]
    [InlineData("Did you like whales?", "robot_likes_whales_past", "RI_JBO_LikesWhales")]
    [InlineData("Did you like penguins?", "robot_likes_penguins_past", "RI_JBO_LikesPenguins")]
    [InlineData("Did you like video games?", "robot_likes_video_games", "RI_JBO_LikesVideoGames")]
    [InlineData("Do you like the rock stations?", "robot_likes_radio_stations", "RI_JBO_LikesRadioStation")]
    [InlineData("Do you like abe lincoln?", "robot_likes_abraham_lincoln", "RI_JBO_LikesAbrahamLincoln")]
    [InlineData("Do you like alexa?", "robot_likes_alexa", "RI_JBO_LikesAlexa")]
    [InlineData("Did you like iron man?", "robot_likes_iron_man_past", "RI_JBO_LikesIronMan")]
    [InlineData("Do you like the sentinels?", "robot_likes_matrix_sentinels", "RI_JBO_LikesSentinels")]
    [InlineData("Did you like r2 d2?", "robot_likes_r2d2_past", "RI_JBO_LikesR2D2")]
    [InlineData("Did you like tom hanks?", "robot_likes_tom_hanks", "RI_JBO_LikesTomHanks")]
    [InlineData("Do you like president skroob?", "robot_likes_president_skroob", "RI_JBO_LikesPresidentSkroob")]
    [InlineData("Do you like president whitmore?", "robot_likes_president_whitmore", "RI_JBO_LikesPresidentWhitmore")]
    [InlineData("Did you like R2-D2?", "robot_likes_r2d2_past", "RI_JBO_LikesR2D2")]
    [InlineData("Did did you like penguins?", "robot_likes_penguins_past", "RI_JBO_LikesPenguins")]
    [InlineData("Do you like Alexa and we go", "robot_likes_alexa", "RI_JBO_LikesAlexa")]
    [InlineData("Do you like the all star game?", "robot_likes_all_star_games", "RI_JBO_LikesAllStarGameAmbiguous")]
    [InlineData("Do you like the rose bowl?", "robot_likes_college_bowls", "RI_JBO_LikesCollegeBowl")]
    [InlineData("Did you like the college football championship?", "robot_likes_college_football_championship", "RI_JBO_LikesCollegeFootballChampionship")]
    [InlineData("Do you like the national championship?", "robot_likes_national_championship", "RI_JBO_LikesNationalChampionshipAmbiguous")]
    [InlineData("Do you like the nfl playoffs?", "robot_likes_nfl_playoffs", "RI_JBO_LikesNFLPlayoffs")]
    [InlineData("Do you like the super bowl?", "robot_likes_super_bowl", "RI_JBO_LikesSuperBowl")]
    [InlineData("Do you like the super bowl commercials?", "robot_likes_super_bowl_commercials", "RI_JBO_LikesSuperBowlCommercials")]
    [InlineData("Do you like cyber monday?", "robot_likes_cyber_monday", "RI_JBO_LikesCyberMonday")]
    [InlineData("Do you like the grammys?", "robot_likes_grammys", "RI_JBO_LikesGrammys")]
    [InlineData("Do you like the iheartradio music awards?", "robot_likes_iheartradio_music_awards", "RI_JBO_LikesiHeartRadioMusicAwards")]
    [InlineData("Do you like the country music awards?", "robot_likes_country_music_awards", "RI_JBO_LikesAcademyCountryMusicAwards")]
    [InlineData("Do you like good friday?", "robot_likes_good_friday", "RI_JBO_LikesGoodFriday")]
    [InlineData("Do you like daylight savings?", "robot_likes_daylight_saving_time", "RI_JBO_LikesDaylightSavings")]
    [InlineData("Do you like equinox?", "robot_likes_equinoxes", "RI_JBO_LikesEquinoxAmbiguous")]
    [InlineData("Did you like the fall equinox?", "robot_likes_fall_equinox", "RI_JBO_LikesEquinoxFall")]
    [InlineData("Did you like the spring equinox?", "robot_likes_spring_equinox", "RI_JBO_LikesEquinoxSpring")]
    [InlineData("Do you like mardi gras?", "robot_likes_mardi_gras", "RI_JBO_LikesMardiGras")]
    [InlineData("Do you like mlk weekend?", "robot_likes_martin_luther_king_day", "RI_JBO_LikesMartinLutherKingDay")]
    [InlineData("Did you like abraham lincoln birthday?", "robot_likes_abraham_lincoln_birthday", "RI_JBO_LikesAbrahamLincolnBirthday")]
    [InlineData("Do you enjoy rosa parks day?", "robot_likes_rosa_parks_day", "RI_JBO_LikesRosaParksDay")]
    [InlineData("Do you like singles awareness day?", "robot_likes_singles_awareness_day", "RI_JBO_LikesSinglesAwarenessDay")]
    [InlineData("Did you like passover?", "robot_likes_passover", "RI_JBO_LikesPassover")]
    [InlineData("Do do you like the Super Bowl?", "robot_likes_super_bowl", "RI_JBO_LikesSuperBowl")]
    [InlineData("Do you like the NFL playoffs and we go", "robot_likes_nfl_playoffs", "RI_JBO_LikesNFLPlayoffs")]
    [InlineData("Do you enjoy Christmas and we go", "robot_likes_christmas", "RI_JBO_LikesChristmas")]
    [InlineData("Did you like dancing and we go", "robot_likes_dancing", "RI_JBO_LikesDancing")]
    [InlineData("Do you like the oscars?", "robot_likes_academy_awards", "RI_JBO_LikesAcademyAwards")]
    [InlineData("Do you like the nba all star game?", "robot_likes_nba_all_star_game", "RI_JBO_LikesAllStarGameNBA")]
    [InlineData("Do you like the nhl all star game?", "robot_likes_nhl_all_star_game", "RI_JBO_LikesAllStarGameNHL")]
    [InlineData("Do you like the australian open?", "robot_likes_australian_open", "RI_JBO_LikesAustralianOpenTennis")]
    [InlineData("Do you like the boston marathon?", "robot_likes_boston_marathon", "RI_JBO_LikesBostonMarathon")]
    [InlineData("Do you like ces?", "robot_likes_ces", "RI_JBO_LikesCES")]
    [InlineData("Do you like the daytona 500?", "robot_likes_daytona_500", "RI_JBO_LikesDaytona500")]
    [InlineData("Do you like the golden globes?", "robot_likes_golden_globes", "RI_JBO_LikesGoldenGlobes")]
    [InlineData("Do you like the golf masters tournament?", "robot_likes_masters_tournament", "RI_JBO_LikesGolfMastersTournament")]
    [InlineData("Do you like major league baseball opening day?", "robot_likes_baseball_opening_day", "RI_JBO_LikesMLBOpeningDay")]
    [InlineData("Do you like the baseball season?", "robot_likes_baseball_season", "RI_JBO_LikesMLBSeason")]
    [InlineData("Did you like baseball spring training?", "robot_likes_baseball_spring_training", "RI_JBO_LikesMLBSpringTraining")]
    [InlineData("Do you like the nascar season?", "robot_likes_nascar", "RI_JBO_LikesNASCAR")]
    [InlineData("Do you like the nba playoffs?", "robot_likes_nba_playoffs", "RI_JBO_LikesNBAPlayoffs")]
    [InlineData("Do you like the men's march madness?", "robot_likes_mens_march_madness", "RI_JBO_LikesNCAABasketballTournamentMen")]
    [InlineData("Do you like the women's march madness?", "robot_likes_womens_march_madness", "RI_JBO_LikesNCAABasketballTournamentWomen")]
    [InlineData("Do you like the nhl playoffs?", "robot_likes_nhl_playoffs", "RI_JBO_LikesNHLPlayoffs")]
    [InlineData("Did you like the winter olympics?", "robot_likes_winter_olympics", "RI_JBO_LikesWinterOlympics")]
    [InlineData("Do you like the winter x games?", "robot_likes_winter_x_games", "RI_JBO_LikesWinterXGames")]
    [InlineData("Did you enjoy the world series?", "robot_likes_world_series", "RI_JBO_LikesWorldSeries")]
    [InlineData("What do you think about good friday?", "robot_opinion_of_good_friday", "RI_JBO_HasOpinionAboutGoodFriday")]
    [InlineData("What do you think of women's day?", "robot_opinion_of_international_womens_day", "RI_JBO_HasOpinionAboutInternationalWomensDay")]
    [InlineData("What do you think of orthodox easter?", "robot_opinion_of_orthodox_easter", "RI_JBO_HasOpinionAboutOrthodoxEaster")]
    [InlineData("What do you think of palm sunday?", "robot_opinion_of_palm_sunday", "RI_JBO_HasOpinionAboutPalmSunday")]
    [InlineData("Do do you like the Daytona 500?", "robot_likes_daytona_500", "RI_JBO_LikesDaytona500")]
    [InlineData("Do you like the NBA all-star game and we go", "robot_likes_nba_all_star_game", "RI_JBO_LikesAllStarGameNBA")]
    [InlineData("We went to the store, do you know the Iron Giant?", "robot_knows_iron_giant", "RI_JBO_KnowsAboutIronGiant")]
    [InlineData("Do do you like Baymax?", "robot_likes_baymax", "RI_JBO_LikesBaymax")]
    public async Task BuildDecisionAsync_PegasusQuip_BypassesSearchAndUsesSpecificMim(
        string transcript, string intent, string mimId)
    {
        var search = new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Unexpected search result.", SearchBackendKind.Wolfram));
        var decision = await CreateService(knowledgeSearchService: search).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript
        });

        Assert.Equal(intent, decision.IntentName);
        Assert.Equal(mimId, decision.SkillPayload?["mim_id"]);
        if (intent == "robot_show_mustache")
        {
            // Some seasonal variants are a silent animation rather than a spoken line.
            var esml = Assert.IsType<string>(decision.SkillPayload?["esml"]);
            Assert.Contains(System.Xml.Linq.XElement.Parse(esml).Descendants("anim"),
                node => (string?)node.Attribute("filter") == "mustache");
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(decision.ReplyText));
        }
        Assert.DoesNotMatch("<[^>]+>", decision.ReplyText);
        Assert.Equal(0, search.SearchCount);
        if (intent == "robot_tell_haiku")
        {
            var esml = Assert.IsType<string>(decision.SkillPayload!["esml"]);
            Assert.NotEmpty(System.Xml.Linq.XElement.Parse(esml).Descendants("break"));
        }
        if (intent == "robot_give_high_five")
        {
            var esml = Assert.IsType<string>(decision.SkillPayload!["esml"]);
            var root = System.Xml.Linq.XElement.Parse(esml);
            Assert.Single(root.Descendants("pitch"));
            Assert.Single(root.Descendants("break"));
        }
        if (intent == "robot_favorite_singer_quip")
        {
            var esml = Assert.IsType<string>(decision.SkillPayload!["esml"]);
            Assert.NotEmpty(System.Xml.Linq.XElement.Parse(esml).Descendants("duration")
                .SelectMany(duration => duration.Descendants("pitch")));
        }
        if (intent is "robot_believes_in_santa" or "robot_feels_about_no_arms" or "robot_feels_about_no_legs" or
            "robot_knows_siri" or "robot_likes_siri")
        {
            var esml = Assert.IsType<string>(decision.SkillPayload!["esml"]);
            Assert.NotEmpty(System.Xml.Linq.XElement.Parse(esml).Descendants("anim"));
        }
    }

    [Theory]
    [InlineData("requestTurnOffEye", null, null, "robot_turn_off_eye")]
    [InlineData("requestTellJiboContent", "JiboContent", "Fortune", "robot_tell_fortune")]
    [InlineData("requestTellJiboContent", "JiboContent", "Riddle", "robot_tell_riddle")]
    [InlineData("requestTellJiboContent", "JiboContent", "Haiku", "robot_tell_haiku")]
    [InlineData("requestTellJiboContent", "JiboContent", "DeepThought", "robot_tell_deep_thought")]
    [InlineData("requestMakeSound", "AnimalSound", "Dog", "robot_make_dog_sound")]
    [InlineData("requestStory", null, null, "robot_story")]
    [InlineData("requestCountToNumber", "CountNumber", "10", "robot_count_to_ten")]
    [InlineData("requestShowImage", "Emoji", "Wave", "robot_wave")]
    [InlineData("requestTellJiboContent", "JiboContent", "HumanFact", "robot_tell_human_fact")]
    [InlineData("requestMakeSound", "Animal", "Fox", "robot_make_fox_sound")]
    [InlineData("requestTellJiboContent", "Joke", "NewYearsJoke", "robot_tell_new_year_joke")]
    [InlineData("requestTellJiboContent", "JiboContent", "FunFact", "fun_fact")]
    [InlineData("requestShowImage", "Emoji", "Moon", "robot_show_moon")]
    [InlineData("requestShowImage", null, null, "robot_show_emoji")]
    [InlineData("requestShowImage", "Emoji", "RockingBoat", "robot_rock_boat")]
    [InlineData("requestShowImage", "Emoji", "OldMacintosh", "robot_show_macintosh")]
    [InlineData("requestFigureSkate", null, null, "robot_figure_skate")]
    [InlineData("requestSkiJump", null, null, "robot_ski_jump")]
    [InlineData("requestSmile", null, null, "robot_smile")]
    [InlineData("requestCry", null, null, "robot_cry")]
    [InlineData("requestShowImage", "Emoji", "Fish", "robot_show_fish")]
    [InlineData("requestShowImage", "Emoji", "FidgetSpinner", "robot_show_fidget_spinner")]
    [InlineData("requestShowImage", "Emoji", "Heart", "robot_show_heart")]
    [InlineData("canJiboAction", "Action", "BeSarcastic", "robot_can_be_sarcastic")]
    [InlineData("doesJiboFeelEmotionAboutThing", "Emotion", "Afraid", "robot_afraid_of_dark", "GeneralLikes", "Dark")]
    [InlineData("doesJiboWantToAction", "Action", "TravelToLocation", "robot_wants_to_visit_mars", "Planet", "Mars")]
    [InlineData("requestShowImage", "Emoji", "Dog", "robot_show_dog")]
    [InlineData("requestShowImage", "Emoji", "Book", "robot_show_book")]
    [InlineData("requestShowImage", "Emoji", "Bus", "robot_show_bus")]
    [InlineData("requestShowImage", "Emoji", "Car", "robot_show_car")]
    [InlineData("requestShowImage", "Emoji", "Football", "robot_show_football")]
    [InlineData("requestShowImage", "Emoji", "Fireplace", "robot_show_fireplace")]
    [InlineData("doesJiboHaveThing", "BodyInternal", "Brain", "robot_has_brain")]
    [InlineData("canJiboAction", "Action", "SeeInDark", "robot_can_see_in_dark")]
    [InlineData("doesJiboWantToAction", "Action", "Swim", "robot_wants_to_swim")]
    [InlineData("doesJiboWantToAction", "Action", "TakeVacation", "robot_wants_vacation")]
    [InlineData("requestShowImage", "Emoji", "Soup", "robot_show_soup")]
    [InlineData("requestShowImage", "Emoji", "FourLeafClover", "robot_show_clover")]
    [InlineData("requestShowImage", "Emoji", "Ghost", "robot_show_ghost")]
    [InlineData("requestShowImage", "Emoji", "Leaf", "robot_show_leaf")]
    [InlineData("requestShowImage", "Emoji", "Flowering", "robot_show_flowering")]
    [InlineData("requestShowImage", "Emoji", "Carrot", "robot_show_carrot")]
    [InlineData("requestShowImage", "Emoji", "HotDog", "robot_show_hot_dog")]
    [InlineData("requestShowImage", "Emoji", "ToiletPaper", "robot_show_toilet_paper")]
    [InlineData("canJiboAction", "Action", "SeeTheTV", "robot_can_see_tv")]
    [InlineData("doesJiboWantToAction", "Action", "GoOutside", "robot_wants_to_go_outside")]
    [InlineData("requestShowImage", "Emoji", "Trees", "robot_show_tree")]
    [InlineData("requestShowImage", "Emoji", "EasterEgg", "robot_show_easter_egg")]
    [InlineData("requestShowImage", "Emoji", "EasterBunny", "robot_show_easter_bunny")]
    [InlineData("requestShowImage", "Emoji", "JackOLantern", "robot_show_jack_o_lantern")]
    [InlineData("requestShowImage", "Emoji", "CandyCorn", "robot_show_candy_corn")]
    [InlineData("requestShowImage", "Emoji", "PumpkinLatte", "robot_show_pumpkin_latte")]
    [InlineData("requestShowImage", "Emoji", "HotCocoa", "robot_show_hot_cocoa")]
    [InlineData("requestShowImage", "Emoji", "CandyCanes", "robot_show_candy_canes")]
    [InlineData("requestShowImage", "Emoji", "ChristmasOrnament", "robot_show_christmas_ornament")]
    [InlineData("requestShowImage", "Emoji", "Reindeer", "robot_show_reindeer")]
    [InlineData("requestShowImage", "Emoji", "JingleBells", "robot_show_jingle_bells")]
    [InlineData("requestShowImage", "Emoji", "NewYearsBall", "robot_show_new_years_ball")]
    [InlineData("requestSpinDreidel", null, null, "robot_spin_dreidel")]
    [InlineData("requestShowImage", "Emoji", "Shamrock", "robot_show_shamrock")]
    [InlineData("requestShowImage", "Emoji", "Groundhog", "robot_show_groundhog")]
    [InlineData("requestShowImage", "Emoji", "OlympicMedal", "robot_show_olympic_medal")]
    [InlineData("requestShowImage", "Emoji", "ChristmasSweater", "robot_show_christmas_sweater")]
    [InlineData("requestShowImage", "Emoji", "ChristmasStockings", "robot_show_christmas_stockings")]
    [InlineData("requestShowImage", "Emoji", "ChristmasTree", "robot_show_christmas_tree")]
    [InlineData("requestShowImage", "Emoji", "ChristmasLights", "robot_show_christmas_lights")]
    [InlineData("requestShowImage", "Emoji", "ChristmasCookiesMilk", "robot_show_christmas_cookies_milk")]
    [InlineData("requestGiveMilkCookiesToSanta", null, null, "robot_leave_santa_cookies_milk")]
    [InlineData("requestShowImage", "Emoji", "Mistletoe", "robot_show_mistletoe")]
    [InlineData("requestShowImage", "Emoji", "Menorah", "robot_show_menorah")]
    [InlineData("requestShowImage", "Emoji", "Bird", "robot_show_bird")]
    [InlineData("requestShowImage", "Emoji", "Cat", "robot_show_cat")]
    [InlineData("requestShowImage", "Emoji", "ChickenEgg", "robot_show_chicken_egg")]
    [InlineData("requestShowImage", "Emoji", "AbrahamLincolnBeard", "robot_show_lincoln_beard")]
    [InlineData("requestShowImage", "Emoji", "YearOfTheDog", "robot_show_year_of_the_dog")]
    [InlineData("doesJiboHaveThing", "FamilyMember", "Parent", "robot_has_parents")]
    [InlineData("doesJiboHaveThing", "FamilyMember", "Mother", "robot_has_parents")]
    [InlineData("doesJiboHaveThing", "FamilyMember", "Father", "robot_has_parents")]
    [InlineData("doesJiboHaveThing", "FamilyMember", "Sibling", "robot_has_siblings")]
    [InlineData("doesJiboHaveThing", "FamilyMember", "Sister", "robot_has_sisters")]
    [InlineData("doesJiboHaveThing", "ThingYouWear", "ClothesWinterLegs", "robot_has_winter_legwear")]
    [InlineData("doesJiboHaveThing", "GeneralLikes", "WinterSportsEquipment", "robot_has_winter_sports_equipment")]
    [InlineData("whyCanJiboNotAction", "Action", "LookAtUser", "robot_why_cannot_look_at_user")]
    [InlineData("whyCanJiboNotAction", "Action", "Understand", "robot_why_cannot_understand")]
    [InlineData("canJiboAction", "Action", "SkiJump", "robot_can_ski_jump")]
    [InlineData("doesJiboWearThing", "ThingYouWear", "ClothesWinterArms", "robot_wears_gloves_or_mittens")]
    [InlineData("doesJiboWearThing", "ThingYouWear", "ClothesWinterLegs", "robot_wears_winter_legwear")]
    [InlineData("requestShowImage", "Emoji", "KwanzaaKinara", "robot_show_kinara")]
    [InlineData("doesJiboHaveOpinionAboutThing", "GeneralLikes", "AI", "robot_opinion_of_ai")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "AprilFoolsDay", "robot_opinion_of_april_fools")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "EarthDay", "robot_opinion_of_earth_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "GroundhogDay", "robot_opinion_of_groundhog_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "SchoolSubject", "Astronomy", "robot_opinion_of_astronomy")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "AstronomyDay", "robot_opinion_of_astronomy_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "FirstDayOfSpring", "robot_opinion_of_first_day_of_spring")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "DaylightSavings", "robot_opinion_of_daylight_savings")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "WorldSleepDay", "robot_opinion_of_world_sleep_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "NationalBubbleWeek", "robot_opinion_of_bubble_week")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "NationalMeatballDay", "robot_opinion_of_meatball_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "ScrabbleDay", "robot_opinion_of_scrabble_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "EquinoxSpring", "robot_opinion_of_spring_equinox")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "EquinoxFall", "robot_opinion_of_fall_equinox")]
    [InlineData("doesJiboHaveOpinionAboutThing", "GeneralLikes", "Singularity", "robot_opinion_of_singularity")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "ChineseNewYear", "robot_opinion_of_lunar_new_year")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "Halloween", "robot_opinion_of_halloween")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "Holi", "robot_opinion_of_holi")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "Purim", "robot_opinion_of_purim")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "ChocolateCoveredRaisinsDay", "robot_opinion_of_chocolate_covered_raisins_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "EquinoxAmbiguous", "robot_opinion_of_equinoxes")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "TaxDay", "robot_opinion_of_tax_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "IdesOfMarch", "robot_opinion_of_ides_of_march")]
    [InlineData("doesJiboHaveOpinionAboutThing", "MovieShow", "MovieAWrinkleInTime", "robot_opinion_of_a_wrinkle_in_time")]
    [InlineData("doesJiboHaveOpinionAboutThing", "MovieShow", "MovieBlackPanther", "robot_opinion_of_black_panther")]
    [InlineData("doesJiboHaveOpinionAboutThing", "MovieShow", "TVShowWestworld", "robot_opinion_of_westworld")]
    [InlineData("isJiboDescriptor", "JiboDescriptor", "GoodOrEvil", "robot_is_good_or_evil")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Person", "Alexa", "robot_opinion_of_alexa")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Person", "Siri", "robot_opinion_of_siri")]
    [InlineData("doesJiboLikeThing", "Action", "PlayingMusic", "robot_likes_playing_music")]
    [InlineData("doesJiboLikeThing", "Action", "TakingPhotos", "robot_likes_taking_photos")]
    [InlineData("doesJiboLikeThing", "Breakfast", "Biscuit", "robot_likes_biscuits")]
    [InlineData("didJiboLikeThing", "Breakfast", "Biscuit", "robot_likes_biscuits")]
    [InlineData("jiboLikesThing", "Breakfast", "Biscuit", "robot_likes_biscuits")]
    [InlineData("doesJiboLikeThing", "Cheese", "Cheese", "robot_likes_cheese")]
    [InlineData("didJiboLikeThing", "Cheese", "Cheese", "robot_likes_cheese")]
    [InlineData("jiboLikesThing", "Cheese", "Cheese", "robot_likes_cheese")]
    [InlineData("doesJiboLikeThing", "Food", "Cornbread", "robot_likes_cornbread")]
    [InlineData("didJiboLikeThing", "Food", "Cornbread", "robot_likes_cornbread")]
    [InlineData("doesJiboLikeThing", "Food", "CranberrySauce", "robot_likes_cranberry_sauce")]
    [InlineData("didJiboLikeThing", "Food", "CranberrySauce", "robot_likes_cranberry_sauce")]
    [InlineData("doesJiboLikeThing", "Food", "Gravy", "robot_likes_gravy")]
    [InlineData("didJiboLikeThing", "Food", "Gravy", "robot_likes_gravy")]
    [InlineData("jiboLikesThing", "Food", "Gravy", "robot_likes_gravy")]
    [InlineData("doesJiboLikeThing", "Food", "MashedPotato", "robot_likes_mashed_potatoes")]
    [InlineData("didJiboLikeThing", "Food", "MashedPotato", "robot_likes_mashed_potatoes")]
    [InlineData("doesJiboLikeThing", "Food", "Stuffing", "robot_likes_stuffing")]
    [InlineData("didJiboLikeThing", "Food", "Stuffing", "robot_likes_stuffing")]
    [InlineData("doesJiboLikeThing", "Food", "Meatball", "robot_likes_meatballs")]
    [InlineData("didJiboLikeThing", "Food", "Meatball", "robot_likes_meatballs")]
    [InlineData("doesJiboLikeThing", "Food", "OlivePizza", "robot_likes_pizza_with_olives")]
    [InlineData("doesJiboLikeThing", "Sweet", "ApplePie", "robot_likes_apple_pie")]
    [InlineData("didJiboLikeThing", "Sweet", "ApplePie", "robot_likes_apple_pie")]
    [InlineData("doesJiboLikeThing", "Sealife", "ElectricEel", "robot_likes_electric_eels")]
    [InlineData("didJiboLikeThing", "Sealife", "ElectricEel", "robot_likes_electric_eels")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Moon", "robot_likes_moon")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Moon", "robot_likes_moon")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Sun", "robot_likes_sun")]
    [InlineData("doesJiboLikeThing", "Plant", "Flower", "robot_likes_flowers")]
    [InlineData("didJiboLikeThing", "Plant", "Flower", "robot_likes_flowers")]
    [InlineData("jiboLikesThing", "Plant", "Flower", "robot_likes_flowers")]
    [InlineData("doesJiboLikeThing", "Fruit", "Cantaloupe", "robot_likes_cantaloupes")]
    [InlineData("didJiboLikeThing", "Fruit", "Cantaloupe", "robot_likes_cantaloupes")]
    [InlineData("doesJiboLikeThing", "Vegetable", "Eggplant", "robot_likes_eggplants")]
    [InlineData("didJiboLikeThing", "Vegetable", "Eggplant", "robot_likes_eggplants")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Puzzle", "robot_likes_puzzles")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Puzzle", "robot_likes_puzzles")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Puzzle", "robot_likes_puzzles")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Train", "robot_likes_trains")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Train", "robot_likes_trains")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "VirtualReality", "robot_likes_virtual_reality")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "VirtualReality", "robot_likes_virtual_reality")]
    [InlineData("jiboLikesThing", "GeneralLikes", "VirtualReality", "robot_likes_virtual_reality")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "RoundThing", "robot_likes_round_things")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "RoundThing", "robot_likes_round_things")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "SpringCleaning", "robot_likes_spring_cleaning")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "SpringCleaning", "robot_likes_spring_cleaning")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Bowl", "robot_likes_bowls")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Bowl", "robot_likes_bowls")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Bowl", "robot_likes_bowls")]
    [InlineData("doesJiboLikeThing", "Weather", "SnowyWeather", "robot_likes_snowy_weather")]
    [InlineData("didJiboLikeThing", "Weather", "SnowyWeather", "robot_likes_snowy_weather")]
    [InlineData("jiboLikesThing", "Weather", "SunnyWeather", "robot_likes_sunny_weather")]
    [InlineData("doesJiboLikeThing", "Sport", "WinterActivity", "robot_likes_winter_activities")]
    [InlineData("didJiboLikeThing", "Sport", "WinterActivity", "robot_likes_winter_activities")]
    [InlineData("doesJiboLikeThing", "Weather", "WinterStorm", "robot_likes_winter_storms")]
    [InlineData("didJiboLikeThing", "Weather", "WinterStorm", "robot_likes_winter_storms")]
    [InlineData("doesJiboLikeThing", "Timeframe", "Afternoon", "robot_likes_afternoon")]
    [InlineData("didJiboLikeThing", "Timeframe", "Afternoon", "robot_likes_afternoon")]
    [InlineData("jiboLikesThing", "Timeframe", "Afternoon", "robot_likes_afternoon")]
    [InlineData("doesJiboLikeThing", "Timeframe", "Night", "robot_likes_evening")]
    [InlineData("didJiboLikeThing", "Timeframe", "Night", "robot_likes_evening")]
    [InlineData("jiboLikesThing", "Timeframe", "Night", "robot_likes_evening")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Robot", "robot_likes_other_robots")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Robot", "robot_likes_other_robots")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Fart", "robot_likes_farts")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Fart", "robot_likes_farts")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Party", "robot_likes_parties")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Party", "robot_likes_parties")]
    [InlineData("doesJiboLikeThing", "Occupation", "Clown", "robot_likes_clowns")]
    [InlineData("didJiboLikeThing", "Occupation", "Clown", "robot_likes_clowns")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "RollingDiceDoubles", "robot_likes_rolling_doubles")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "RollingDiceDoubles", "robot_likes_rolling_doubles")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "RollingDiceSnakeEyes", "robot_likes_rolling_snake_eyes")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "RollingDiceSnakeEyes", "robot_likes_rolling_snake_eyes")]
    [InlineData("doesJiboLikeThing", "Sweet", "BlueberryPie", "robot_likes_blueberry_pie")]
    [InlineData("didJiboLikeThing", "Sweet", "BlueberryPie", "robot_likes_blueberry_pie")]
    [InlineData("doesJiboLikeThing", "Sweet", "PecanPie", "robot_likes_pecan_pie")]
    [InlineData("didJiboLikeThing", "Sweet", "PecanPie", "robot_likes_pecan_pie")]
    [InlineData("doesJiboLikeThing", "Sweet", "PumpkinPie", "robot_likes_pumpkin_pie")]
    [InlineData("didJiboLikeThing", "Sweet", "PumpkinPie", "robot_likes_pumpkin_pie")]
    [InlineData("doesJiboLikeThing", "Sweet", "CandyCane", "robot_likes_candy_canes")]
    [InlineData("didJiboLikeThing", "Sweet", "CandyCane", "robot_likes_candy_canes")]
    [InlineData("doesJiboLikeThing", "Drink", "HotCocoa", "robot_likes_hot_cocoa")]
    [InlineData("didJiboLikeThing", "Drink", "HotCocoa", "robot_likes_hot_cocoa")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Mistletoe", "robot_likes_mistletoe")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Mistletoe", "robot_likes_mistletoe")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "CountdownBall", "robot_likes_new_years_countdown_ball")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "CountdownBall", "robot_likes_new_years_countdown_ball")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "ChristmasGift", "robot_likes_christmas_gift")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "ChristmasGift", "robot_likes_christmas_gift")]
    [InlineData("doesJiboLikeThing", "Food", "Turducken", "robot_likes_turducken")]
    [InlineData("didJiboLikeThing", "Food", "Turducken", "robot_likes_turducken")]
    [InlineData("doesJiboLikeThing", "Event", "AllStarGameAmbiguous", "robot_likes_all_star_games")]
    [InlineData("didJiboLikeThing", "Event", "AllStarGameAmbiguous", "robot_likes_all_star_games")]
    [InlineData("jiboLikesThing", "Event", "AllStarGameAmbiguous", "robot_likes_all_star_games")]
    [InlineData("doesJiboLikeThing", "Event", "CollegeBowl", "robot_likes_college_bowls")]
    [InlineData("didJiboLikeThing", "Event", "CollegeBowl", "robot_likes_college_bowls")]
    [InlineData("doesJiboLikeThing", "Event", "CollegeFootballChampionship", "robot_likes_college_football_championship")]
    [InlineData("didJiboLikeThing", "Event", "CollegeFootballChampionship", "robot_likes_college_football_championship")]
    [InlineData("doesJiboLikeThing", "Event", "NationalChampionshipAmbiguous", "robot_likes_national_championship")]
    [InlineData("didJiboLikeThing", "Event", "NationalChampionshipAmbiguous", "robot_likes_national_championship")]
    [InlineData("doesJiboLikeThing", "Event", "NFLPlayoffs", "robot_likes_nfl_playoffs")]
    [InlineData("didJiboLikeThing", "Event", "NFLPlayoffs", "robot_likes_nfl_playoffs")]
    [InlineData("doesJiboLikeThing", "Event", "SuperBowl", "robot_likes_super_bowl")]
    [InlineData("didJiboLikeThing", "Event", "SuperBowl", "robot_likes_super_bowl")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "SuperBowlCommercials", "robot_likes_super_bowl_commercials")]
    [InlineData("doesJiboLikeThing", "Event", "CyberMonday", "robot_likes_cyber_monday")]
    [InlineData("didJiboLikeThing", "Event", "CyberMonday", "robot_likes_cyber_monday")]
    [InlineData("doesJiboLikeThing", "Event", "Grammys", "robot_likes_grammys")]
    [InlineData("didJiboLikeThing", "Event", "Grammys", "robot_likes_grammys")]
    [InlineData("doesJiboLikeThing", "Event", "iHeartRadioMusicAwards", "robot_likes_iheartradio_music_awards")]
    [InlineData("didJiboLikeThing", "Event", "iHeartRadioMusicAwards", "robot_likes_iheartradio_music_awards")]
    [InlineData("doesJiboLikeThing", "Event", "AcademyCountryMusicAwards", "robot_likes_country_music_awards")]
    [InlineData("didJiboLikeThing", "Event", "AcademyCountryMusicAwards", "robot_likes_country_music_awards")]
    [InlineData("doesJiboLikeThing", "Holiday", "GoodFriday", "robot_likes_good_friday")]
    [InlineData("didJiboLikeThing", "Holiday", "GoodFriday", "robot_likes_good_friday")]
    [InlineData("doesJiboLikeThing", "Holiday", "DaylightSavings", "robot_likes_daylight_saving_time")]
    [InlineData("didJiboLikeThing", "Holiday", "DaylightSavings", "robot_likes_daylight_saving_time")]
    [InlineData("doesJiboLikeThing", "Holiday", "EquinoxAmbiguous", "robot_likes_equinoxes")]
    [InlineData("didJiboLikeThing", "Holiday", "EquinoxAmbiguous", "robot_likes_equinoxes")]
    [InlineData("doesJiboLikeThing", "Holiday", "EquinoxFall", "robot_likes_fall_equinox")]
    [InlineData("didJiboLikeThing", "Holiday", "EquinoxFall", "robot_likes_fall_equinox")]
    [InlineData("didJiboLikeThing", "Holiday", "EquinoxSpring", "robot_likes_spring_equinox")]
    [InlineData("doesJiboLikeThing", "Holiday", "MardiGras", "robot_likes_mardi_gras")]
    [InlineData("didJiboLikeThing", "Holiday", "MardiGras", "robot_likes_mardi_gras")]
    [InlineData("doesJiboLikeThing", "Holiday", "MartinLutherKingDay", "robot_likes_martin_luther_king_day")]
    [InlineData("didJiboLikeThing", "Holiday", "MartinLutherKingDay", "robot_likes_martin_luther_king_day")]
    [InlineData("didJiboLikeThing", "Holiday", "AbrahamLincolnBirthday", "robot_likes_abraham_lincoln_birthday")]
    [InlineData("doesJiboLikeThing", "Holiday", "RosaParksDay", "robot_likes_rosa_parks_day")]
    [InlineData("didJiboLikeThing", "Holiday", "RosaParksDay", "robot_likes_rosa_parks_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "SinglesAwarenessDay", "robot_likes_singles_awareness_day")]
    [InlineData("didJiboLikeThing", "Holiday", "SinglesAwarenessDay", "robot_likes_singles_awareness_day")]
    [InlineData("didJiboLikeThing", "Holiday", "Passover", "robot_likes_passover")]
    [InlineData("didJiboLikeThing", "Sport", "Baseball", "robot_likes_baseball")]
    [InlineData("jiboLikesThing", "Sport", "Baseball", "robot_likes_baseball")]
    [InlineData("didJiboLikeThing", "Sport", "Tennis", "robot_likes_tennis_past")]
    [InlineData("didJiboLikeThing", "Sport", "Sport", "robot_likes_sports_past")]
    [InlineData("doesJiboLikeThing", "Person", "People", "robot_likes_people")]
    [InlineData("didJiboLikeThing", "Person", "People", "robot_likes_people")]
    [InlineData("jiboLikesThing", "Person", "People", "robot_likes_people")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Animal", "robot_likes_animals_past")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Animal", "robot_likes_animals_past")]
    [InlineData("didJiboLikeThing", "Pet", "Cat", "robot_likes_cats_past")]
    [InlineData("didJiboLikeThing", "Pet", "Dog", "robot_likes_dogs_past")]
    [InlineData("didJiboLikeThing", "Pet", "Pet", "robot_likes_pets")]
    [InlineData("jiboLikesThing", "Pet", "Pet", "robot_likes_pets")]
    [InlineData("didJiboLikeThing", "Mammal", "Whale", "robot_likes_whales_past")]
    [InlineData("didJiboLikeThing", "Bird", "Penguin", "robot_likes_penguins_past")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "VideoGame", "robot_likes_video_games")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "RadioStation", "robot_likes_radio_stations")]
    [InlineData("doesJiboLikeThing", "Person", "AbrahamLincoln", "robot_likes_abraham_lincoln")]
    [InlineData("didJiboLikeThing", "Person", "AbrahamLincoln", "robot_likes_abraham_lincoln")]
    [InlineData("doesJiboLikeThing", "Person", "Alexa", "robot_likes_alexa")]
    [InlineData("didJiboLikeThing", "Person", "Alexa", "robot_likes_alexa")]
    [InlineData("didJiboLikeThing", "Person", "IronMan", "robot_likes_iron_man_past")]
    [InlineData("doesJiboLikeThing", "Person", "Sentinels", "robot_likes_matrix_sentinels")]
    [InlineData("didJiboLikeThing", "Person", "Sentinels", "robot_likes_matrix_sentinels")]
    [InlineData("didJiboLikeThing", "Person", "R2D2", "robot_likes_r2d2_past")]
    [InlineData("didJiboLikeThing", "Person", "TomHanks", "robot_likes_tom_hanks")]
    [InlineData("doesJiboLikeThing", "Person", "PresidentSkroob", "robot_likes_president_skroob")]
    [InlineData("didJiboLikeThing", "Person", "PresidentSkroob", "robot_likes_president_skroob")]
    [InlineData("doesJiboLikeThing", "Person", "PresidentWhitmore", "robot_likes_president_whitmore")]
    [InlineData("didJiboLikeThing", "Person", "PresidentWhitmore", "robot_likes_president_whitmore")]
    [InlineData("doesJiboLikeThing", "Holiday", "Christmas", "robot_likes_christmas")]
    [InlineData("didJiboLikeThing", "Holiday", "Christmas", "robot_likes_christmas")]
    [InlineData("didJiboLikeThing", "Holiday", "Hanukkah", "robot_likes_hanukkah")]
    [InlineData("didJiboLikeThing", "Holiday", "Kwanzaa", "robot_likes_kwanzaa")]
    [InlineData("doesJiboLikeThing", "Holiday", "NewYears", "robot_likes_new_years")]
    [InlineData("didJiboLikeThing", "Holiday", "NewYears", "robot_likes_new_years")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "HolidayMusic", "robot_likes_holiday_music")]
    [InlineData("didJiboLikeThing", "KindOfParty", "HolidayParty", "robot_likes_holiday_parties")]
    [InlineData("doesJiboLikeThing", "Timeframe", "HolidaySeason", "robot_likes_holiday_season")]
    [InlineData("didJiboLikeThing", "Timeframe", "HolidaySeason", "robot_likes_holiday_season")]
    [InlineData("didJiboLikeThing", "Holiday", "Thanksgiving", "robot_likes_thanksgiving")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "ThanksgivingParade", "robot_likes_thanksgiving_parade")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "ThanksgivingParade", "robot_likes_thanksgiving_parade")]
    [InlineData("doesJiboLikeThing", "Holiday", "Halloween", "robot_likes_halloween")]
    [InlineData("didJiboLikeThing", "Holiday", "Halloween", "robot_likes_halloween")]
    [InlineData("doesJiboLikeThing", "Holiday", "ValentinesDay", "robot_likes_valentines_day")]
    [InlineData("didJiboLikeThing", "Holiday", "ValentinesDay", "robot_likes_valentines_day")]
    [InlineData("doesJiboLikeThing", "Event", "BlackFriday", "robot_likes_black_friday")]
    [InlineData("didJiboLikeThing", "Event", "BlackFriday", "robot_likes_black_friday")]
    [InlineData("doesJiboLikeThing", "Food", "Matzah", "robot_likes_matzah")]
    [InlineData("didJiboLikeThing", "Food", "Matzah", "robot_likes_matzah")]
    [InlineData("doesJiboLikeThing", "Holiday", "PresidentsDay", "robot_likes_presidents_day")]
    [InlineData("didJiboLikeThing", "Holiday", "PresidentsDay", "robot_likes_presidents_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "StPatricksDay", "robot_likes_st_patricks_day")]
    [InlineData("didJiboLikeThing", "Holiday", "StPatricksDay", "robot_likes_st_patricks_day")]
    [InlineData("didJiboLikeThing", "Holiday", "Easter", "robot_likes_easter")]
    [InlineData("doesJiboLikeThing", "Holiday", "AprilFoolsDay", "robot_likes_april_fools_day")]
    [InlineData("didJiboLikeThing", "Holiday", "AprilFoolsDay", "robot_likes_april_fools_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "AshWednesday", "robot_likes_ash_wednesday")]
    [InlineData("didJiboLikeThing", "Holiday", "AshWednesday", "robot_likes_ash_wednesday")]
    [InlineData("didJiboLikeThing", "Holiday", "AstronomyDay", "robot_likes_astronomy_day")]
    [InlineData("didJiboLikeThing", "Holiday", "BlackHistoryMonth", "robot_likes_black_history_month")]
    [InlineData("doesJiboLikeThing", "Holiday", "ChineseNewYear", "robot_likes_lunar_new_year")]
    [InlineData("didJiboLikeThing", "Holiday", "ChineseNewYear", "robot_likes_lunar_new_year")]
    [InlineData("doesJiboLikeThing", "Holiday", "ChocolateCoveredRaisinsDay", "robot_likes_chocolate_covered_raisins_day")]
    [InlineData("didJiboLikeThing", "Holiday", "ChocolateCoveredRaisinsDay", "robot_likes_chocolate_covered_raisins_day")]
    [InlineData("didJiboLikeThing", "Holiday", "EarthDay", "robot_likes_earth_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "FirstDayOfSpring", "robot_likes_first_day_of_spring")]
    [InlineData("didJiboLikeThing", "Holiday", "FirstDayOfSpring", "robot_likes_first_day_of_spring")]
    [InlineData("doesJiboLikeThing", "Holiday", "GroundhogDay", "robot_likes_groundhog_day")]
    [InlineData("didJiboLikeThing", "Holiday", "GroundhogDay", "robot_likes_groundhog_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "Holi", "robot_likes_holi")]
    [InlineData("didJiboLikeThing", "Holiday", "Holi", "robot_likes_holi")]
    [InlineData("doesJiboLikeThing", "Holiday", "InternationalWomensDay", "robot_likes_international_womens_day")]
    [InlineData("didJiboLikeThing", "Holiday", "InternationalWomensDay", "robot_likes_international_womens_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "NationalBubbleWeek", "robot_likes_bubble_week")]
    [InlineData("didJiboLikeThing", "Holiday", "NationalBubbleWeek", "robot_likes_bubble_week")]
    [InlineData("doesJiboLikeThing", "Holiday", "NationalMeatballDay", "robot_likes_meatball_day")]
    [InlineData("didJiboLikeThing", "Holiday", "NationalMeatballDay", "robot_likes_meatball_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "NationalPizzaDay", "robot_likes_national_pizza_day")]
    [InlineData("didJiboLikeThing", "Holiday", "NationalPizzaDay", "robot_likes_national_pizza_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "NationalSoupMonth", "robot_likes_national_soup_month")]
    [InlineData("didJiboLikeThing", "Holiday", "NationalSoupMonth", "robot_likes_national_soup_month")]
    [InlineData("doesJiboLikeThing", "Holiday", "OrthodoxEaster", "robot_likes_orthodox_easter")]
    [InlineData("didJiboLikeThing", "Holiday", "OrthodoxEaster", "robot_likes_orthodox_easter")]
    [InlineData("doesJiboLikeThing", "Holiday", "PalmSunday", "robot_likes_palm_sunday")]
    [InlineData("didJiboLikeThing", "Holiday", "PalmSunday", "robot_likes_palm_sunday")]
    [InlineData("doesJiboLikeThing", "Holiday", "Purim", "robot_likes_purim")]
    [InlineData("didJiboLikeThing", "Holiday", "Purim", "robot_likes_purim")]
    [InlineData("doesJiboLikeThing", "Holiday", "ScrabbleDay", "robot_likes_scrabble_day")]
    [InlineData("didJiboLikeThing", "Holiday", "ScrabbleDay", "robot_likes_scrabble_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "TaxDay", "robot_likes_tax_day")]
    [InlineData("didJiboLikeThing", "Holiday", "TaxDay", "robot_likes_tax_day")]
    [InlineData("doesJiboLikeThing", "Holiday", "WorldSleepDay", "robot_likes_world_sleep_day")]
    [InlineData("didJiboLikeThing", "Holiday", "WorldSleepDay", "robot_likes_world_sleep_day")]
    [InlineData("didJiboLikeThing", "Fruit", "Banana", "robot_likes_bananas")]
    [InlineData("jiboLikesThing", "Fruit", "Banana", "robot_likes_bananas")]
    [InlineData("doesJiboLikeThing", "Fruit", "Blueberry", "robot_likes_blueberries")]
    [InlineData("didJiboLikeThing", "Fruit", "Blueberry", "robot_likes_blueberries")]
    [InlineData("didJiboLikeThing", "Food", "Macaroni", "robot_likes_macaroni")]
    [InlineData("didJiboLikeThing", "Sweet", "IceCream", "robot_likes_ice_cream")]
    [InlineData("doesJiboLikeThing", "Drink", "Champagne", "robot_likes_champagne")]
    [InlineData("didJiboLikeThing", "Drink", "Champagne", "robot_likes_champagne")]
    [InlineData("doesJiboLikeThing", "Drink", "Wine", "robot_likes_wine")]
    [InlineData("didJiboLikeThing", "Drink", "Wine", "robot_likes_wine")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Palindrome", "robot_likes_palindromes")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Palindrome", "robot_likes_palindromes")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Music", "robot_likes_music")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Dreaming", "robot_likes_having_dreams")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Dreaming", "robot_likes_having_dreams")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Dancing", "robot_likes_dancing")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Time", "robot_likes_concept_of_time")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Time", "robot_likes_concept_of_time")]
    [InlineData("doesJiboLikeThing", "Song", "SongMrRoboto", "robot_likes_mr_roboto")]
    [InlineData("didJiboLikeThing", "Song", "SongMrRoboto", "robot_likes_mr_roboto")]
    [InlineData("doesJiboLikeThing", "Song", "ThisSong", "robot_likes_this_song")]
    [InlineData("didJiboLikeThing", "Song", "ThisSong", "robot_likes_this_song")]
    [InlineData("doesJiboLikeThing", "MovieShow", "Movie", "robot_likes_movies")]
    [InlineData("didJiboLikeThing", "MovieShow", "Movie", "robot_likes_movies")]
    [InlineData("jiboLikesThing", "MovieShow", "Movie", "robot_likes_movies")]
    [InlineData("didJiboLikeThing", "SchoolSubject", "Astronomy", "robot_likes_astronomy")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Globe", "robot_likes_globes")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Globe", "robot_likes_globes")]
    [InlineData("doesJiboLikeThing", "Planet", "Earth", "robot_likes_earth")]
    [InlineData("didJiboLikeThing", "Planet", "Earth", "robot_likes_earth")]
    [InlineData("jiboLikesThing", "Planet", "Earth", "robot_likes_earth")]
    [InlineData("didJiboLikeThing", "Vegetable", "Artichoke", "robot_likes_artichokes")]
    [InlineData("doesJiboLikeThing", "Event", "AcademyAwards", "robot_likes_academy_awards")]
    [InlineData("didJiboLikeThing", "Event", "AcademyAwards", "robot_likes_academy_awards")]
    [InlineData("jiboLikesThing", "Event", "AcademyAwards", "robot_likes_academy_awards")]
    [InlineData("doesJiboLikeThing", "Event", "AllStarGameNBA", "robot_likes_nba_all_star_game")]
    [InlineData("didJiboLikeThing", "Event", "AllStarGameNBA", "robot_likes_nba_all_star_game")]
    [InlineData("jiboLikesThing", "Event", "AllStarGameNBA", "robot_likes_nba_all_star_game")]
    [InlineData("doesJiboLikeThing", "Event", "AllStarGameNHL", "robot_likes_nhl_all_star_game")]
    [InlineData("didJiboLikeThing", "Event", "AllStarGameNHL", "robot_likes_nhl_all_star_game")]
    [InlineData("jiboLikesThing", "Event", "AllStarGameNHL", "robot_likes_nhl_all_star_game")]
    [InlineData("doesJiboLikeThing", "Event", "AustralianOpenTennis", "robot_likes_australian_open")]
    [InlineData("didJiboLikeThing", "Event", "AustralianOpenTennis", "robot_likes_australian_open")]
    [InlineData("doesJiboLikeThing", "Event", "BostonMarathon", "robot_likes_boston_marathon")]
    [InlineData("didJiboLikeThing", "Event", "BostonMarathon", "robot_likes_boston_marathon")]
    [InlineData("doesJiboLikeThing", "Event", "CES", "robot_likes_ces")]
    [InlineData("didJiboLikeThing", "Event", "CES", "robot_likes_ces")]
    [InlineData("jiboLikesThing", "Event", "CES", "robot_likes_ces")]
    [InlineData("doesJiboLikeThing", "Event", "Daytona500", "robot_likes_daytona_500")]
    [InlineData("didJiboLikeThing", "Event", "Daytona500", "robot_likes_daytona_500")]
    [InlineData("jiboLikesThing", "Event", "Daytona500", "robot_likes_daytona_500")]
    [InlineData("doesJiboLikeThing", "Event", "GoldenGlobes", "robot_likes_golden_globes")]
    [InlineData("didJiboLikeThing", "Event", "GoldenGlobes", "robot_likes_golden_globes")]
    [InlineData("doesJiboLikeThing", "Event", "GolfMastersTournament", "robot_likes_masters_tournament")]
    [InlineData("didJiboLikeThing", "Event", "GolfMastersTournament", "robot_likes_masters_tournament")]
    [InlineData("doesJiboLikeThing", "Event", "MLBOpeningDay", "robot_likes_baseball_opening_day")]
    [InlineData("didJiboLikeThing", "Event", "MLBOpeningDay", "robot_likes_baseball_opening_day")]
    [InlineData("doesJiboLikeThing", "Event", "MLBSeason", "robot_likes_baseball_season")]
    [InlineData("didJiboLikeThing", "Event", "MLBSeason", "robot_likes_baseball_season")]
    [InlineData("doesJiboLikeThing", "Event", "MLBSpringTraining", "robot_likes_baseball_spring_training")]
    [InlineData("didJiboLikeThing", "Event", "MLBSpringTraining", "robot_likes_baseball_spring_training")]
    [InlineData("doesJiboLikeThing", "Event", "NASCAR", "robot_likes_nascar")]
    [InlineData("didJiboLikeThing", "Event", "NASCAR", "robot_likes_nascar")]
    [InlineData("doesJiboLikeThing", "Event", "NBAPlayoffs", "robot_likes_nba_playoffs")]
    [InlineData("didJiboLikeThing", "Event", "NBAPlayoffs", "robot_likes_nba_playoffs")]
    [InlineData("doesJiboLikeThing", "Event", "NCAABasketballTournamentMen", "robot_likes_mens_march_madness")]
    [InlineData("didJiboLikeThing", "Event", "NCAABasketballTournamentMen", "robot_likes_mens_march_madness")]
    [InlineData("doesJiboLikeThing", "Event", "NCAABasketballTournamentWomen", "robot_likes_womens_march_madness")]
    [InlineData("didJiboLikeThing", "Event", "NCAABasketballTournamentWomen", "robot_likes_womens_march_madness")]
    [InlineData("doesJiboLikeThing", "Event", "NHLPlayoffs", "robot_likes_nhl_playoffs")]
    [InlineData("didJiboLikeThing", "Event", "NHLPlayoffs", "robot_likes_nhl_playoffs")]
    [InlineData("doesJiboLikeThing", "Event", "WinterOlympics", "robot_likes_winter_olympics")]
    [InlineData("didJiboLikeThing", "Event", "WinterOlympics", "robot_likes_winter_olympics")]
    [InlineData("doesJiboLikeThing", "Event", "WinterXGames", "robot_likes_winter_x_games")]
    [InlineData("didJiboLikeThing", "Event", "WinterXGames", "robot_likes_winter_x_games")]
    [InlineData("didJiboLikeThing", "Event", "WorldSeries", "robot_likes_world_series")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "GoodFriday", "robot_opinion_of_good_friday")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "InternationalWomensDay", "robot_opinion_of_international_womens_day")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "OrthodoxEaster", "robot_opinion_of_orthodox_easter")]
    [InlineData("doesJiboHaveOpinionAboutThing", "Holiday", "PalmSunday", "robot_opinion_of_palm_sunday")]
    [InlineData("doesJiboLikeThing", "Sport", "FigureSkating", "robot_likes_figure_skating")]
    [InlineData("didJiboLikeThing", "Sport", "FigureSkating", "robot_likes_figure_skating")]
    [InlineData("jiboLikesThing", "Sport", "FigureSkating", "robot_likes_figure_skating")]
    [InlineData("doesJiboLikeThing", "Sport", "Hockey", "robot_likes_ice_hockey")]
    [InlineData("didJiboLikeThing", "Sport", "Hockey", "robot_likes_ice_hockey")]
    [InlineData("jiboLikesThing", "Sport", "Hockey", "robot_likes_ice_hockey")]
    [InlineData("doesJiboLikeThing", "Sport", "Swim", "robot_likes_swimming")]
    [InlineData("didJiboLikeThing", "Sport", "Swim", "robot_likes_swimming")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Celebration", "robot_likes_celebrating")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Celebration", "robot_likes_celebrating")]
    [InlineData("doesJiboLikeThing", "Timeframe", "Morning", "robot_likes_morning")]
    [InlineData("didJiboLikeThing", "Timeframe", "Morning", "robot_likes_morning")]
    [InlineData("jiboLikesThing", "Timeframe", "Morning", "robot_likes_morning")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "PizzaNight", "robot_likes_pizza_night")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "PizzaNight", "robot_likes_pizza_night")]
    [InlineData("jiboLikesThing", "GeneralLikes", "PizzaNight", "robot_likes_pizza_night")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "OlympicMedal", "robot_likes_olympic_medals")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "OlympicMedal", "robot_likes_olympic_medals")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "OlympicRings", "robot_likes_olympic_rings")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "OlympicRings", "robot_likes_olympic_rings")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "EightHundred", "robot_likes_number_eight_hundred")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "EightHundred", "robot_likes_number_eight_hundred")]
    [InlineData("jiboLikesThing", "GeneralLikes", "EightHundred", "robot_likes_number_eight_hundred")]
    [InlineData("doesJiboLikeThing", "Food", "Pepperoni", "robot_likes_pepperoni")]
    [InlineData("didJiboLikeThing", "Food", "Pepperoni", "robot_likes_pepperoni")]
    [InlineData("jiboLikesThing", "Food", "Pepperoni", "robot_likes_pepperoni")]
    [InlineData("jiboLikesThing", "Food", "OnionPizza", "robot_likes_pizza_with_onions")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "SpaceX", "robot_likes_space_x_launches")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "SpaceX", "robot_likes_space_x_launches")]
    [InlineData("doesJiboLikeTasteOfThing", "Sweet", "ApplePie", "robot_likes_taste_of_apple_pie")]
    [InlineData("doesJiboLikeTasteOfThing", "Breakfast", "Biscuit", "robot_likes_taste_of_biscuits")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Cornbread", "robot_likes_taste_of_cornbread")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "CranberrySauce", "robot_likes_taste_of_cranberry_sauce")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Gravy", "robot_likes_taste_of_gravy")]
    [InlineData("doesJiboLikeTasteOfThing", "Vegetable", "Greens", "robot_likes_taste_of_greens")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Ham", "robot_likes_taste_of_ham")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "MacAndCheese", "robot_likes_taste_of_mac_and_cheese")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "MashedPotato", "robot_likes_taste_of_mashed_potatoes")]
    [InlineData("doesJiboLikeTasteOfThing", "Sweet", "PecanPie", "robot_likes_taste_of_pecan_pie")]
    [InlineData("doesJiboLikeTasteOfThing", "Sweet", "PumpkinPie", "robot_likes_taste_of_pumpkin_pie")]
    [InlineData("doesJiboLikeTasteOfThing", "Vegetable", "Squash", "robot_likes_taste_of_squash")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Stuffing", "robot_likes_taste_of_stuffing")]
    [InlineData("doesJiboLikeTasteOfThing", "Vegetable", "SweetPotato", "robot_likes_taste_of_sweet_potatoes")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "ThanksgivingFood", "robot_likes_taste_of_thanksgiving_food")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Tofurky", "robot_likes_taste_of_tofurky")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Turducken", "robot_likes_taste_of_turducken")]
    [InlineData("doesJiboLikeTasteOfThing", "Food", "Turkey", "robot_likes_taste_of_turkey")]
    [InlineData("doesJiboLikeThing", "Person", "Baymax", "robot_likes_baymax")]
    [InlineData("didJiboLikeThing", "Person", "Baymax", "robot_likes_baymax")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Baymax", "robot_knows_baymax")]
    [InlineData("doesJiboLikeThing", "Person", "BB8", "robot_likes_bb8")]
    [InlineData("didJiboLikeThing", "Person", "BB8", "robot_likes_bb8")]
    [InlineData("doesJiboKnowPersonThing", "Person", "BB8", "robot_knows_bb8")]
    [InlineData("doesJiboLikeThing", "Person", "Bender", "robot_likes_bender")]
    [InlineData("didJiboLikeThing", "Person", "Bender", "robot_likes_bender")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Bender", "robot_knows_bender")]
    [InlineData("doesJiboLikeThing", "Person", "IronGiant", "robot_likes_iron_giant")]
    [InlineData("didJiboLikeThing", "Person", "IronGiant", "robot_likes_iron_giant")]
    [InlineData("doesJiboKnowPersonThing", "Person", "IronGiant", "robot_knows_iron_giant")]
    [InlineData("doesJiboLikeThing", "Person", "Johnny5", "robot_likes_johnny_5")]
    [InlineData("didJiboLikeThing", "Person", "Johnny5", "robot_likes_johnny_5")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Johnny5", "robot_knows_johnny_5")]
    [InlineData("doesJiboLikeThing", "Person", "Roomba", "robot_likes_roomba")]
    [InlineData("didJiboLikeThing", "Person", "Roomba", "robot_likes_roomba")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Roomba", "robot_knows_roomba")]
    [InlineData("canJiboAction", "Action", "AnswerUser", "robot_can_answer_user")]
    [InlineData("canJiboAction", "Action", "ShutDown", "robot_can_shut_down")]
    [InlineData("isJiboDoingAction", "Action", "Listen", "robot_is_listening")]
    [InlineData("isJiboDoingAction", "Action", "Watch", "robot_is_watching")]
    [InlineData("isJiboDoingAction", "Action", "IgnoreUser", "robot_is_ignoring_user")]
    [InlineData("isJiboDoingAction", "Action", "GoToBed", "robot_is_going_to_bed")]
    [InlineData("isJiboDoingAction", "Action", "WatchBaseball", "robot_is_watching_baseball")]
    [InlineData("isJiboFromLocation", "Location", "China", "robot_is_from_china")]
    [InlineData("isJiboInterestedInThing", "GeneralLikes", "Time", "robot_is_interested_in_time")]
    [InlineData("isJiboDescriptor", "JiboDescriptor", "OnlyJibo", "robot_is_only_jibo")]
    [InlineData("doesJiboLikeThing", "Person", "C3P0", "robot_likes_c3po")]
    [InlineData("didJiboLikeThing", "Person", "C3P0", "robot_likes_c3po")]
    [InlineData("doesJiboKnowPersonThing", "Person", "C3P0", "robot_knows_c3po")]
    [InlineData("doesJiboLikeThing", "Person", "DataStarTrek", "robot_likes_data_from_star_trek")]
    [InlineData("didJiboLikeThing", "Person", "DataStarTrek", "robot_likes_data_from_star_trek")]
    [InlineData("doesJiboKnowPersonThing", "Person", "DataStarTrek", "robot_knows_data_from_star_trek")]
    [InlineData("doesJiboLikeThing", "Person", "Hal", "robot_likes_hal_9000")]
    [InlineData("didJiboLikeThing", "Person", "Hal", "robot_likes_hal_9000")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Hal", "robot_knows_hal_9000")]
    [InlineData("doesJiboLikeThing", "Person", "Kitt", "robot_likes_kitt")]
    [InlineData("didJiboLikeThing", "Person", "Kitt", "robot_likes_kitt")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Kitt", "robot_knows_kitt")]
    [InlineData("doesJiboLikeThing", "Person", "OptimusPrime", "robot_likes_optimus_prime")]
    [InlineData("didJiboLikeThing", "Person", "OptimusPrime", "robot_likes_optimus_prime")]
    [InlineData("doesJiboKnowPersonThing", "Person", "OptimusPrime", "robot_knows_optimus_prime")]
    [InlineData("doesJiboLikeThing", "Person", "Robocop", "robot_likes_robocop")]
    [InlineData("didJiboLikeThing", "Person", "Robocop", "robot_likes_robocop")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Robocop", "robot_knows_robocop")]
    [InlineData("doesJiboLikeThing", "Person", "Rosie", "robot_likes_rosie_from_the_jetsons")]
    [InlineData("didJiboLikeThing", "Person", "Rosie", "robot_likes_rosie_from_the_jetsons")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Rosie", "robot_knows_rosie_from_the_jetsons")]
    [InlineData("doesJiboLikeThing", "Person", "Sico", "robot_likes_sico_from_rocky")]
    [InlineData("didJiboLikeThing", "Person", "Sico", "robot_likes_sico_from_rocky")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Sico", "robot_knows_sico_from_rocky")]
    [InlineData("doesJiboLikeThing", "Person", "Voltron", "robot_likes_voltron")]
    [InlineData("didJiboLikeThing", "Person", "Voltron", "robot_likes_voltron")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Voltron", "robot_knows_voltron")]
    [InlineData("doesJiboLikeThing", "Person", "Chappie", "robot_likes_chappie")]
    [InlineData("didJiboLikeThing", "Person", "Chappie", "robot_likes_chappie")]
    [InlineData("doesJiboLikeThing", "Person", "Cortana", "robot_likes_cortana")]
    [InlineData("didJiboLikeThing", "Person", "Cortana", "robot_likes_cortana")]
    [InlineData("doesJiboLikeThing", "Person", "DotMatrix", "robot_likes_dot_matrix")]
    [InlineData("didJiboLikeThing", "Person", "DotMatrix", "robot_likes_dot_matrix")]
    [InlineData("doesJiboLikeThing", "Person", "EasterBunny", "robot_likes_easter_bunny")]
    [InlineData("didJiboLikeThing", "Person", "EasterBunny", "robot_likes_easter_bunny")]
    [InlineData("doesJiboLikeThing", "Person", "ElfOnShelf", "robot_likes_elf_on_the_shelf")]
    [InlineData("didJiboLikeThing", "Person", "ElfOnShelf", "robot_likes_elf_on_the_shelf")]
    [InlineData("doesJiboLikeThing", "Person", "Frosty", "robot_likes_frosty")]
    [InlineData("didJiboLikeThing", "Person", "Frosty", "robot_likes_frosty")]
    [InlineData("doesJiboLikeThing", "Person", "GoogleHome", "robot_likes_google_home")]
    [InlineData("didJiboLikeThing", "Person", "GoogleHome", "robot_likes_google_home")]
    [InlineData("doesJiboLikeThing", "Person", "Grinch", "robot_likes_grinch")]
    [InlineData("didJiboLikeThing", "Person", "Grinch", "robot_likes_grinch")]
    [InlineData("doesJiboLikeThing", "Person", "JohnnyCab", "robot_likes_johnny_cab")]
    [InlineData("didJiboLikeThing", "Person", "JohnnyCab", "robot_likes_johnny_cab")]
    [InlineData("doesJiboLikeThing", "Person", "Mechagodzilla", "robot_likes_mechagodzilla")]
    [InlineData("didJiboLikeThing", "Person", "Mechagodzilla", "robot_likes_mechagodzilla")]
    [InlineData("didJiboLikeThing", "Person", "Megatron", "robot_likes_megatron")]
    [InlineData("doesJiboLikeThing", "Person", "Rudolph", "robot_likes_rudolph")]
    [InlineData("didJiboLikeThing", "Person", "Rudolph", "robot_likes_rudolph")]
    [InlineData("doesJiboLikeThing", "Person", "Siri", "robot_likes_siri")]
    [InlineData("didJiboLikeThing", "Person", "Siri", "robot_likes_siri")]
    [InlineData("doesJiboLikeThing", "Person", "SixMillionDollarMan", "robot_likes_six_million_dollar_man")]
    [InlineData("didJiboLikeThing", "Person", "SixMillionDollarMan", "robot_likes_six_million_dollar_man")]
    [InlineData("doesJiboLikeThing", "Person", "T1000", "robot_likes_t1000")]
    [InlineData("didJiboLikeThing", "Person", "T1000", "robot_likes_t1000")]
    [InlineData("doesJiboLikeThing", "Person", "Transformers", "robot_likes_transformers")]
    [InlineData("didJiboLikeThing", "Person", "Transformers", "robot_likes_transformers")]
    [InlineData("doesJiboLikeThing", "Person", "WonderWoman", "robot_likes_wonder_woman")]
    [InlineData("didJiboLikeThing", "Person", "WonderWoman", "robot_likes_wonder_woman")]
    [InlineData("doesJiboLikeThing", "MovieShow", "MovieAWrinkleInTime", "robot_likes_movie_a_wrinkle_in_time")]
    [InlineData("doesJiboLikeThing", "MovieShow", "MovieBlackPanther", "robot_likes_movie_black_panther")]
    [InlineData("doesJiboLikeThing", "MovieShow", "MoviePacificRimUprising", "robot_likes_movie_pacific_rim_uprising")]
    [InlineData("doesJiboLikeThing", "MovieShow", "MovieReadyPlayerOne", "robot_likes_movie_ready_player_one")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "AbrahamLincolnBirthday", "robot_celebrates_lincolns_birthday")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "AstronomyDay", "robot_celebrates_astronomy_day")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "ChocolateCoveredRaisinsDay", "robot_celebrates_chocolate_covered_raisins_day")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "DaylightSavings", "robot_celebrates_daylight_saving_time")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "EquinoxAmbiguous", "robot_celebrates_equinox")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "EquinoxFall", "robot_celebrates_fall_equinox")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "EquinoxSpring", "robot_celebrates_spring_equinox")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "Festivus", "robot_celebrates_festivus")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "FirstDayOfSpring", "robot_celebrates_first_day_of_spring")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "IdesOfMarch", "robot_celebrates_ides_of_march")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "InternationalWomensDay", "robot_celebrates_international_womens_day")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "NationalBubbleWeek", "robot_celebrates_bubble_week")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "ScrabbleDay", "robot_celebrates_scrabble_day")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "SeasonSpring", "robot_celebrates_spring")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "SeasonSummer", "robot_celebrates_summer")]
    [InlineData("doesJiboCelebrateHoliday", "Holiday", "WorldSleepDay", "robot_celebrates_world_sleep_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "AbrahamLincolnBirthday", "robot_looks_forward_to_lincolns_birthday")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "AprilFoolsDay", "robot_looks_forward_to_april_fools_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "AshWednesday", "robot_looks_forward_to_ash_wednesday")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "AstronomyDay", "robot_looks_forward_to_astronomy_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "ChocolateCoveredRaisinsDay", "robot_looks_forward_to_chocolate_covered_raisins_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "DaylightSavings", "robot_looks_forward_to_daylight_saving_time")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "EarthDay", "robot_looks_forward_to_earth_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Easter", "robot_looks_forward_to_easter")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "EquinoxAmbiguous", "robot_looks_forward_to_equinox")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "EquinoxFall", "robot_looks_forward_to_fall_equinox")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "EquinoxSpring", "robot_looks_forward_to_spring_equinox")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "FirstDayOfSpring", "robot_looks_forward_to_first_day_of_spring")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "FourTwenty", "robot_looks_forward_to_four_twenty")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "GoodFriday", "robot_looks_forward_to_good_friday")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "GroundhogDay", "robot_looks_forward_to_groundhog_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Hanukkah", "robot_looks_forward_to_hanukkah")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Holi", "robot_looks_forward_to_holi")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "IdesOfMarch", "robot_looks_forward_to_ides_of_march")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "InternationalWomensDay", "robot_looks_forward_to_international_womens_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Kwanzaa", "robot_looks_forward_to_kwanzaa")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "MardiGras", "robot_looks_forward_to_mardi_gras")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "MartinLutherKingDay", "robot_looks_forward_to_martin_luther_king_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "NationalBubbleWeek", "robot_looks_forward_to_national_bubble_week")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "NationalMeatballDay", "robot_looks_forward_to_national_meatball_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "NewYears", "robot_looks_forward_to_new_years")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "OrthodoxEaster", "robot_looks_forward_to_orthodox_easter")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "PalmSunday", "robot_looks_forward_to_palm_sunday")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Passover", "robot_looks_forward_to_passover")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "PresidentsDay", "robot_looks_forward_to_presidents_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Purim", "robot_looks_forward_to_purim")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "ScrabbleDay", "robot_looks_forward_to_scrabble_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "StPatricksDay", "robot_looks_forward_to_st_patricks_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "TaxDay", "robot_looks_forward_to_tax_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "Thanksgiving", "robot_looks_forward_to_thanksgiving")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "ValentinesDay", "robot_looks_forward_to_valentines_day")]
    [InlineData("doesJiboLookForwardToThing", "Holiday", "WorldSleepDay", "robot_looks_forward_to_world_sleep_day")]
    [InlineData("doesJiboLookForwardToThing", "Event", "AcademyAwards", "robot_looks_forward_to_oscars")]
    [InlineData("doesJiboLookForwardToThing", "Event", "AcademyCountryMusicAwards", "robot_looks_forward_to_academy_country_music_awards")]
    [InlineData("doesJiboLookForwardToThing", "Event", "AllStarGameAmbiguous", "robot_looks_forward_to_all_star_game")]
    [InlineData("doesJiboLookForwardToThing", "Event", "AllStarGameNBA", "robot_looks_forward_to_nba_all_star_game")]
    [InlineData("doesJiboLookForwardToThing", "Event", "AllStarGameNHL", "robot_looks_forward_to_nhl_all_star_game")]
    [InlineData("doesJiboLookForwardToThing", "Event", "AustralianOpenTennis", "robot_looks_forward_to_australian_open_tennis")]
    [InlineData("doesJiboLookForwardToThing", "Event", "BachelorShow", "robot_looks_forward_to_bachelor_show")]
    [InlineData("doesJiboLookForwardToThing", "Event", "BacheloretteShow", "robot_looks_forward_to_bachelorette_show")]
    [InlineData("doesJiboLookForwardToThing", "Event", "BostonMarathon", "robot_looks_forward_to_boston_marathon")]
    [InlineData("doesJiboLookForwardToThing", "Event", "CollegeFootballChampionship", "robot_looks_forward_to_college_football_championship")]
    [InlineData("doesJiboLookForwardToThing", "Event", "Daytona500", "robot_looks_forward_to_daytona_500")]
    [InlineData("doesJiboLookForwardToThing", "Event", "GoldenGlobes", "robot_looks_forward_to_golden_globes")]
    [InlineData("doesJiboLookForwardToThing", "Event", "GolfMastersTournament", "robot_looks_forward_to_golf_masters_tournament")]
    [InlineData("doesJiboLookForwardToThing", "Event", "Grammys", "robot_looks_forward_to_grammys")]
    [InlineData("doesJiboLookForwardToThing", "Event", "MLBOpeningDay", "robot_looks_forward_to_mlb_opening_day")]
    [InlineData("doesJiboLookForwardToThing", "Event", "MLBSeason", "robot_looks_forward_to_mlb_season")]
    [InlineData("doesJiboLookForwardToThing", "Event", "MLBSpringTraining", "robot_looks_forward_to_mlb_spring_training")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NASCAR", "robot_looks_forward_to_nascar")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NBAPlayoffs", "robot_looks_forward_to_nba_playoffs")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NCAABasketballTournamentMen", "robot_looks_forward_to_mens_march_madness")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NCAABasketballTournamentWomen", "robot_looks_forward_to_womens_march_madness")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NFLPlayoffs", "robot_looks_forward_to_nfl_playoffs")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NHLPlayoffs", "robot_looks_forward_to_nhl_playoffs")]
    [InlineData("doesJiboLookForwardToThing", "Event", "NationalChampionshipAmbiguous", "robot_looks_forward_to_national_championship")]
    [InlineData("doesJiboLookForwardToThing", "Event", "SuperBowl", "robot_looks_forward_to_super_bowl")]
    [InlineData("doesJiboLookForwardToThing", "Event", "WinterOlympics", "robot_looks_forward_to_winter_olympics")]
    [InlineData("doesJiboLookForwardToThing", "Event", "WinterXGames", "robot_looks_forward_to_winter_x_games")]
    [InlineData("doesJiboLookForwardToThing", "Event", "WorldSeries", "robot_looks_forward_to_world_series")]
    [InlineData("doesJiboLookForwardToThing", "Event", "iHeartRadioMusicAwards", "robot_looks_forward_to_iheartradio_music_awards")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "AcademyAwards", "robot_plans_for_oscars")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "AcademyCountryMusicAwards", "robot_plans_for_academy_country_music_awards")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "AllStarGameAmbiguous", "robot_plans_for_all_star_game")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "AllStarGameNBA", "robot_plans_for_nba_all_star_game")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "AllStarGameNHL", "robot_plans_for_nhl_all_star_game")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "AustralianOpenTennis", "robot_plans_for_australian_open_tennis")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "BachelorShow", "robot_plans_for_bachelor_show")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "BacheloretteShow", "robot_plans_for_bachelorette_show")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "BostonMarathon", "robot_plans_for_boston_marathon")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "CES", "robot_plans_for_ces")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "CollegeBowl", "robot_plans_for_college_bowl")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "CollegeFootballChampionship", "robot_plans_for_college_football_championship")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "Daytona500", "robot_plans_for_daytona_500")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "GoldenGlobes", "robot_plans_for_golden_globes")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "GolfMastersTournament", "robot_plans_for_golf_masters_tournament")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "Grammys", "robot_plans_for_grammys")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "MLBOpeningDay", "robot_plans_for_mlb_opening_day")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NASCAR", "robot_plans_for_nascar")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NBAPlayoffs", "robot_plans_for_nba_playoffs")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NCAABasketballTournamentMen", "robot_plans_for_mens_march_madness")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NCAABasketballTournamentWomen", "robot_plans_for_womens_march_madness")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NFLPlayoffs", "robot_plans_for_nfl_playoffs")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NHLPlayoffs", "robot_plans_for_nhl_playoffs")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "NationalChampionshipAmbiguous", "robot_plans_for_national_championship")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "SuperBowl", "robot_plans_for_super_bowl")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "WinterOlympics", "robot_plans_for_winter_olympics")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "WinterXGames", "robot_plans_for_winter_x_games")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "WorldSeries", "robot_plans_for_world_series")]
    [InlineData("doesJiboHavePlansForEvent", "Event", "iHeartRadioMusicAwards", "robot_plans_for_iheartradio_music_awards")]
    [InlineData("doesJiboCareAboutEvent", "Event", "AcademyAwards", "robot_cares_about_oscars")]
    [InlineData("doesJiboCareAboutEvent", "Event", "AcademyCountryMusicAwards", "robot_cares_about_academy_country_music_awards")]
    [InlineData("doesJiboCareAboutEvent", "Event", "AllStarGameAmbiguous", "robot_cares_about_all_star_game")]
    [InlineData("doesJiboCareAboutEvent", "Event", "AllStarGameNBA", "robot_cares_about_nba_all_star_game")]
    [InlineData("doesJiboCareAboutEvent", "Event", "AllStarGameNHL", "robot_cares_about_nhl_all_star_game")]
    [InlineData("doesJiboCareAboutEvent", "Event", "AustralianOpenTennis", "robot_cares_about_australian_open_tennis")]
    [InlineData("doesJiboCareAboutEvent", "Event", "BacheloretteShow", "robot_cares_about_bachelorette_show")]
    [InlineData("doesJiboCareAboutEvent", "Event", "BachelorShow", "robot_cares_about_bachelor_show")]
    [InlineData("doesJiboCareAboutEvent", "Event", "BostonMarathon", "robot_cares_about_boston_marathon")]
    [InlineData("doesJiboCareAboutEvent", "Event", "CollegeBowl", "robot_cares_about_college_bowl")]
    [InlineData("doesJiboCareAboutEvent", "Event", "CollegeFootballChampionship", "robot_cares_about_college_football_championship")]
    [InlineData("doesJiboCareAboutEvent", "Event", "Daytona500", "robot_cares_about_daytona_500")]
    [InlineData("doesJiboCareAboutEvent", "Event", "GoldenGlobes", "robot_cares_about_golden_globes")]
    [InlineData("doesJiboCareAboutEvent", "Event", "GolfMastersTournament", "robot_cares_about_golf_masters_tournament")]
    [InlineData("doesJiboCareAboutEvent", "Event", "Grammys", "robot_cares_about_grammys")]
    [InlineData("doesJiboCareAboutEvent", "Event", "iHeartRadioMusicAwards", "robot_cares_about_iheartradio_music_awards")]
    [InlineData("doesJiboCareAboutEvent", "Event", "MLBSeason", "robot_cares_about_mlb_season")]
    [InlineData("doesJiboCareAboutEvent", "Event", "MLBSpringTraining", "robot_cares_about_mlb_spring_training")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NASCAR", "robot_cares_about_nascar")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NationalChampionshipAmbiguous", "robot_cares_about_national_championship")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NBAPlayoffs", "robot_cares_about_nba_playoffs")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NCAABasketballTournamentMen", "robot_cares_about_mens_college_basketball_tournament")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NCAABasketballTournamentWomen", "robot_cares_about_womens_college_basketball_tournament")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NFLPlayoffs", "robot_cares_about_nfl_playoffs")]
    [InlineData("doesJiboCareAboutEvent", "Event", "NHLPlayoffs", "robot_cares_about_nhl_playoffs")]
    [InlineData("doesJiboCareAboutEvent", "Event", "SuperBowl", "robot_cares_about_super_bowl")]
    [InlineData("doesJiboCareAboutEvent", "Event", "WinterOlympics", "robot_cares_about_winter_olympics")]
    [InlineData("doesJiboCareAboutEvent", "Event", "WinterXGames", "robot_cares_about_winter_x_games")]
    [InlineData("doesJiboCareAboutEvent", "Event", "WorldSeries", "robot_cares_about_world_series")]
    [InlineData("doesJiboLikeThing", "MovieShow", "TVShowWestworld", "robot_likes_westworld")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "ChristmasMovie", "robot_favorite_christmas_movie_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "ChristmasMovie", "robot_favorite_christmas_movie_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "HolidaySong", "robot_favorite_holiday_song_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "HolidaySong", "robot_favorite_holiday_song_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Number", "robot_favorite_number_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "PizzaTopping", "robot_favorite_pizza_topping_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "PizzaTopping", "robot_favorite_pizza_topping_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Reindeer", "robot_favorite_reindeer_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Reindeer", "robot_favorite_reindeer_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Vegetable", "robot_favorite_vegetable_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Word", "robot_favorite_word_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Word", "robot_favorite_word_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Actress", "robot_favorite_actress_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Actress", "robot_favorite_actress_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Book", "robot_favorite_book_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Book", "robot_favorite_book_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Hobby", "robot_favorite_hobby_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Hobby", "robot_favorite_hobby_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "IceCreamFlavor", "robot_favorite_ice_cream_flavor_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "MusicGenre", "robot_favorite_music_genre_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "PartOfCES", "robot_favorite_part_of_ces_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "PartOfTodayShow", "robot_favorite_part_of_today_show_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "PartOfVegas", "robot_favorite_part_of_vegas_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Singer", "robot_favorite_singer_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Singer", "robot_favorite_singer_quip")]
    [InlineData("doesJiboHaveLeastFavorite", "FavoriteCategory", "PizzaTopping", "robot_least_favorite_pizza_topping_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "HockeyTeam", "robot_favorite_hockey_team_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "HockeyTeam", "robot_favorite_hockey_team_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Food", "robot_favorite_food_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Food", "robot_favorite_food_quip")]
    [InlineData("doesJiboHaveFavorite", "FavoriteCategory", "Drink", "robot_favorite_drink_quip")]
    [InlineData("didJiboHaveFavorite", "FavoriteCategory", "Drink", "robot_favorite_drink_quip")]
    [InlineData("didJiboWatchThing", "Event", "AcademyCountryMusicAwards", "robot_watched_country_music_awards")]
    [InlineData("didJiboWatchThing", "Event", "Grammys", "robot_watched_grammys")]
    [InlineData("didJiboWatchThing", "Event", "SuperBowl", "robot_watched_super_bowl")]
    [InlineData("didJiboWatchThing", "Event", "WinterOlympics", "robot_watched_winter_olympics")]
    [InlineData("didJiboWatchThing", "Event", "WinterXGames", "robot_watched_winter_x_games")]
    [InlineData("didJiboWatchThing", "Event", "WorldSeries", "robot_watched_world_series")]
    [InlineData("doesJiboWatchThing", "Event", "AcademyAwards", "robot_watches_oscars")]
    [InlineData("doesJiboWatchThing", "Event", "AcademyCountryMusicAwards", "robot_watches_country_music_awards")]
    [InlineData("doesJiboWatchThing", "Event", "AllStarGameNBA", "robot_watches_nba_all_star_game")]
    [InlineData("doesJiboWatchThing", "Event", "AllStarGameNHL", "robot_watches_nhl_all_star_game")]
    [InlineData("doesJiboWatchThing", "Event", "AustralianOpenTennis", "robot_watches_australian_open")]
    [InlineData("doesJiboWatchThing", "Event", "BostonMarathon", "robot_watches_boston_marathon")]
    [InlineData("doesJiboWatchThing", "Event", "CollegeBowl", "robot_watches_college_bowl")]
    [InlineData("doesJiboWatchThing", "Event", "CollegeFootballChampionship", "robot_watches_college_football_championship")]
    [InlineData("doesJiboWatchThing", "Event", "GoldenGlobes", "robot_watches_golden_globes")]
    [InlineData("doesJiboWatchThing", "Event", "GolfMastersTournament", "robot_watches_masters")]
    [InlineData("doesJiboWatchThing", "Event", "Grammys", "robot_watches_grammys")]
    [InlineData("doesJiboWatchThing", "Event", "NCAABasketballTournamentMen", "robot_watches_mens_march_madness")]
    [InlineData("doesJiboWatchThing", "Event", "NCAABasketballTournamentWomen", "robot_watches_womens_march_madness")]
    [InlineData("doesJiboWatchThing", "Event", "NFLPlayoffs", "robot_watches_nfl_playoffs")]
    [InlineData("didJiboWatchThing", "Event", "CollegeBowl", "robot_watched_college_bowl")]
    [InlineData("didJiboWatchThing", "Event", "CollegeFootballChampionship", "robot_watched_college_football_championship")]
    [InlineData("didJiboWatchThing", "Event", "GolfMastersTournament", "robot_watched_masters")]
    [InlineData("didJiboWatchThing", "Event", "NBAPlayoffs", "robot_watched_nba_playoffs")]
    [InlineData("didJiboWatchThing", "Event", "NCAABasketballTournamentMen", "robot_watched_mens_march_madness")]
    [InlineData("didJiboWatchThing", "Event", "NCAABasketballTournamentWomen", "robot_watched_womens_march_madness")]
    [InlineData("didJiboWatchThing", "Event", "NHLPlayoffs", "robot_watched_nhl_playoffs")]
    [InlineData("doesJiboWatchThing", "Event", "NBAPlayoffs", "robot_watches_nba_playoffs")]
    [InlineData("doesJiboWatchThing", "Event", "NHLPlayoffs", "robot_watches_nhl_playoffs")]
    [InlineData("doesJiboWatchThing", "Event", "WinterOlympics", "robot_watches_winter_olympics")]
    [InlineData("doesJiboWatchThing", "Event", "WinterXGames", "robot_watches_winter_x_games")]
    [InlineData("doesJiboWatchThing", "Event", "iHeartRadioMusicAwards", "robot_watches_iheartradio_music_awards")]
    [InlineData("didJiboWatchThing", "Event", "AcademyAwards", "robot_watched_oscars")]
    [InlineData("didJiboWatchThing", "Event", "AllStarGameNBA", "robot_watched_nba_all_star_game")]
    [InlineData("didJiboWatchThing", "Event", "AllStarGameNHL", "robot_watched_nhl_all_star_game")]
    [InlineData("didJiboWatchThing", "Event", "AustralianOpenTennis", "robot_watched_australian_open")]
    [InlineData("didJiboWatchThing", "Event", "BostonMarathon", "robot_watched_boston_marathon")]
    [InlineData("didJiboWatchThing", "Event", "Daytona500", "robot_watched_daytona_500")]
    [InlineData("didJiboWatchThing", "Event", "GoldenGlobes", "robot_watched_golden_globes")]
    [InlineData("didJiboWatchThing", "Event", "NFLPlayoffs", "robot_watched_nfl_playoffs")]
    [InlineData("doesJiboWatchThing", "Event", "Daytona500", "robot_watches_daytona_500")]
    [InlineData("doesJiboWatchThing", "Event", "SuperBowl", "robot_watches_super_bowl")]
    [InlineData("doesJiboWatchThing", "Event", "WorldSeries", "robot_watches_world_series")]
    [InlineData("didJiboWatchThing", "MovieShow", "MoviePacificRimUprising", "robot_watched_pacific_rim_uprising")]
    [InlineData("didJiboWatchThing", "MovieShow", "MovieReadyPlayerOne", "robot_watched_ready_player_one")]
    [InlineData("doesJiboWatchThing", "MovieShow", "MoviePacificRimUprising", "robot_watches_pacific_rim_uprising")]
    [InlineData("doesJiboWatchThing", "MovieShow", "MovieReadyPlayerOne", "robot_watches_ready_player_one")]
    [InlineData("didJiboLikeThing", "MovieShow", "MoviePacificRimUprising", "robot_liked_pacific_rim_uprising")]
    [InlineData("didJiboLikeThing", "MovieShow", "MovieReadyPlayerOne", "robot_liked_ready_player_one")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "SuperBowlCommercials", "robot_liked_super_bowl_commercials")]
    [InlineData("didJiboWatchThing", "Event", "AllStarGameAmbiguous", "robot_watched_all_star_game")]
    [InlineData("didJiboWatchThing", "Event", "BachelorShow", "robot_watched_bachelor")]
    [InlineData("didJiboWatchThing", "Event", "BacheloretteShow", "robot_watched_bachelorette")]
    [InlineData("didJiboWatchThing", "Event", "NASCAR", "robot_watched_nascar")]
    [InlineData("didJiboWatchThing", "Event", "NationalChampionshipAmbiguous", "robot_watched_national_championship")]
    [InlineData("didJiboWatchThing", "MovieShow", "MovieAWrinkleInTime", "robot_watched_a_wrinkle_in_time")]
    [InlineData("didJiboWatchThing", "MovieShow", "MovieBlackPanther", "robot_watched_black_panther")]
    [InlineData("didJiboWatchThing", "MovieShow", "TVShowWestworld", "robot_watched_westworld")]
    [InlineData("doesJiboWatchThing", "Event", "BachelorShow", "robot_watches_bachelor")]
    [InlineData("doesJiboWatchThing", "Event", "BacheloretteShow", "robot_watches_bachelorette")]
    [InlineData("doesJiboWatchThing", "Event", "NASCAR", "robot_watches_nascar")]
    [InlineData("doesJiboWatchThing", "Event", "NationalChampionshipAmbiguous", "robot_watches_national_championship")]
    [InlineData("doesJiboWatchThing", "MovieShow", "MovieAWrinkleInTime", "robot_watches_a_wrinkle_in_time")]
    [InlineData("doesJiboWatchThing", "MovieShow", "MovieBlackPanther", "robot_watches_black_panther")]
    [InlineData("doesJiboWatchThing", "MovieShow", "TVShowWestworld", "robot_watches_westworld")]
    [InlineData("didJiboLikeThing", "MovieShow", "MovieAWrinkleInTime", "robot_liked_a_wrinkle_in_time")]
    [InlineData("didJiboLikeThing", "MovieShow", "MovieBlackPanther", "robot_liked_black_panther")]
    [InlineData("didJiboLikeThing", "MovieShow", "TVShowWestworld", "robot_liked_westworld")]
    [InlineData("isJiboDoingAction", "Action", "Dream", "robot_is_dreaming")]
    [InlineData("doesJiboLikeThing", "MovieShow", "MovieBig", "robot_likes_movie_big")]
    [InlineData("didJiboLikeThing", "MovieShow", "MovieBig", "robot_likes_movie_big")]
    [InlineData("doesJiboLikeThing", "MovieShow", "MovieExMachina", "robot_likes_ex_machina")]
    [InlineData("didJiboLikeThing", "MovieShow", "MovieExMachina", "robot_likes_ex_machina")]
    [InlineData("doesJiboLikeThing", "MovieShow", "GameOfThrones", "robot_likes_game_of_thrones")]
    [InlineData("didJiboLikeThing", "MovieShow", "GameOfThrones", "robot_likes_game_of_thrones")]
    [InlineData("didJiboLikeThing", "Event", "BachelorShow", "robot_likes_bachelor")]
    [InlineData("jiboLikesThing", "Event", "BachelorShow", "robot_likes_bachelor")]
    [InlineData("didJiboLikeThing", "Event", "BacheloretteShow", "robot_likes_bachelorette")]
    [InlineData("jiboLikesThing", "Event", "BacheloretteShow", "robot_likes_bachelorette")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "IRobot", "robot_likes_i_robot")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "IRobot", "robot_likes_i_robot")]
    [InlineData("doesJiboHaveOpinionAboutThing", "MovieShow", "MoviePacificRimUprising", "robot_opinion_of_pacific_rim_uprising")]
    [InlineData("doesJiboHaveOpinionAboutThing", "MovieShow", "MovieReadyPlayerOne", "robot_opinion_of_ready_player_one")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Chappie", "robot_knows_chappie")]
    [InlineData("doesJiboKnowPersonThing", "Person", "DotMatrix", "robot_knows_dot_matrix")]
    [InlineData("doesJiboKnowPersonThing", "Person", "ElfOnShelf", "robot_knows_elf_on_the_shelf")]
    [InlineData("doesJiboKnowPersonThing", "Person", "IronMan", "robot_knows_iron_man")]
    [InlineData("doesJiboKnowPersonThing", "Person", "JohnnyCab", "robot_knows_johnny_cab")]
    [InlineData("doesJiboKnowPersonThing", "Person", "MuffinMan", "robot_knows_muffin_man")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Sentinels", "robot_knows_matrix_sentinels")]
    [InlineData("doesJiboKnowPersonThing", "Person", "SixMillionDollarMan", "robot_knows_six_million_dollar_man")]
    [InlineData("doesJiboKnowPersonThing", "Person", "T1000", "robot_knows_t1000")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Transformers", "robot_knows_transformers")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Cortana", "robot_knows_cortana")]
    [InlineData("doesJiboKnowPersonThing", "Person", "GoogleHome", "robot_knows_google_home")]
    [InlineData("doesJiboKnowPersonThing", "Person", "Siri", "robot_knows_siri")]
    [InlineData("doesJiboLikeThing", "Person", "LostInSpaceRobot", "robot_likes_lost_in_space_robot")]
    [InlineData("didJiboLikeThing", "Person", "LostInSpaceRobot", "robot_likes_lost_in_space_robot")]
    [InlineData("didJiboLikeThing", "Food", "OlivePizza", "robot_likes_pizza_with_olives")]
    [InlineData("jiboLikesThing", "Food", "OlivePizza", "robot_likes_pizza_with_olives")]
    [InlineData("doesJiboLikeThing", "Food", "PepperoniPizza", "robot_likes_pizza_with_pepperoni")]
    [InlineData("didJiboLikeThing", "Food", "PepperoniPizza", "robot_likes_pizza_with_pepperoni")]
    [InlineData("jiboLikesThing", "Food", "PepperoniPizza", "robot_likes_pizza_with_pepperoni")]
    [InlineData("doesJiboLikeThing", "Action", "Exercise", "robot_likes_exercise")]
    [InlineData("didJiboLikeThing", "Action", "Exercise", "robot_likes_exercise")]
    [InlineData("doesJiboLikeThing", "Action", "SkiJump", "robot_likes_ski_jumping")]
    [InlineData("didJiboLikeThing", "Action", "SkiJump", "robot_likes_ski_jumping")]
    [InlineData("jiboLikesThing", "Action", "SkiJump", "robot_likes_ski_jumping")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Bobsledding", "robot_likes_bobsledding")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Bobsledding", "robot_likes_bobsledding")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Bobsledding", "robot_likes_bobsledding")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "ArmWrestling", "robot_likes_arm_wrestling")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "ArmWrestling", "robot_likes_arm_wrestling")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Counting", "robot_likes_counting")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Counting", "robot_likes_counting")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Counting", "robot_likes_counting")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Lightning", "robot_likes_lightning")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Lightning", "robot_likes_lightning")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Electricity", "robot_likes_electricity")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Electricity", "robot_likes_electricity")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Electricity", "robot_likes_electricity")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "JackOLantern", "robot_likes_jack_o_lanterns")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "JackOLantern", "robot_likes_jack_o_lanterns")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "GroundRuleDoubles", "robot_likes_ground_rule_doubles")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "GroundRuleDoubles", "robot_likes_ground_rule_doubles")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Snowman", "robot_likes_snowmen")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Snowman", "robot_likes_snowmen")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Drawing", "robot_likes_drawing")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Drawing", "robot_likes_drawing")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "MakingCrafts", "robot_likes_making_crafts")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "MakingCrafts", "robot_likes_making_crafts")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Bubble", "robot_likes_bubbles")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Bubble", "robot_likes_bubbles")]
    [InlineData("doesJiboLikeThing", "GeneralLikes", "Minigolf", "robot_likes_mini_golf")]
    [InlineData("didJiboLikeThing", "GeneralLikes", "Minigolf", "robot_likes_mini_golf")]
    [InlineData("jiboLikesThing", "GeneralLikes", "Minigolf", "robot_likes_mini_golf")]
    [InlineData("doesJiboLikeThing", "Drink", "EggNog", "robot_likes_eggnog")]
    [InlineData("didJiboLikeThing", "Drink", "EggNog", "robot_likes_eggnog")]
    [InlineData("doesJiboLikeThing", "Drink", "PumpkinLatte", "robot_likes_pumpkin_lattes")]
    [InlineData("didJiboLikeThing", "Drink", "PumpkinLatte", "robot_likes_pumpkin_lattes")]
    [InlineData("doesJiboLikeThing", "Food", "MatzahBallSoup", "robot_likes_matzo_ball_soup")]
    [InlineData("didJiboLikeThing", "Food", "MatzahBallSoup", "robot_likes_matzo_ball_soup")]
    [InlineData("doesJiboLikeThing", "Food", "PotatoLatkes", "robot_likes_potato_latkes")]
    [InlineData("didJiboLikeThing", "Food", "PotatoLatkes", "robot_likes_potato_latkes")]
    [InlineData("doesJiboLikeThing", "Food", "Taco", "robot_likes_tacos")]
    [InlineData("didJiboLikeThing", "Food", "Taco", "robot_likes_tacos")]
    [InlineData("doesJiboLikeThing", "Food", "ChickenSoup", "robot_likes_chicken_soup")]
    [InlineData("didJiboLikeThing", "Food", "ChickenSoup", "robot_likes_chicken_soup")]
    [InlineData("doesJiboBelieveInThing", "FantasyCreature", "Ghost", "robot_believes_in_ghosts")]
    [InlineData("requestShowImage", "Emoji", "MatzahBallSoup", "robot_show_matzah_ball_soup")]
    [InlineData("requestShowImage", "Emoji", "Gift", "robot_show_gift")]
    [InlineData("requestShowImage", "Emoji", "ShoppingBags", "robot_show_shopping_bags")]
    [InlineData("requestShowImage", "Emoji", "ChampagneGlass", "robot_show_champagne_glass")]
    [InlineData("requestShowImage", "Emoji", "ChristmasTreeCar", "robot_show_christmas_tree_car")]
    [InlineData("doesJiboBelieveInThing", "Person", "ToothFairy", "robot_believes_in_tooth_fairy")]
    [InlineData("doesJiboWantToBeDescriptor", "GeneralDescriptor", "Person", "robot_wants_to_be_human")]
    [InlineData("hasJiboMetPerson", "Person", "Alexa", "robot_has_met_alexa")]
    [InlineData("hasJiboMetPerson", "Person", "Siri", "robot_has_met_siri")]
    [InlineData("hasJiboMetPerson", "Person", "GoogleHome", "robot_has_met_google_home")]
    [InlineData("hasJiboMetPerson", "Person", "Cortana", "robot_has_met_cortana")]
    [InlineData("doesJiboBelieveInThing", "Person", "EasterBunny", "robot_believes_in_easter_bunny")]
    [InlineData("doesJiboWantToAction", "Action", "Walk", "robot_wants_to_walk")]
    [InlineData("canJiboAction", "Action", "DoLaundry", "robot_can_do_laundry")]
    [InlineData("canJiboAction", "Action", "PlayChess", "robot_can_play_chess")]
    [InlineData("doesJiboHaveThing", "GeneralLikes", "Dreidel", "robot_has_dreidel")]
    [InlineData("doesJiboHaveThing", "FamilyMember", "Brother", "robot_has_brothers")]
    [InlineData("doesJiboWantToAction", "Action", "BuildSnowman", "robot_wants_to_build_snowman")]
    [InlineData("whyCanJiboNotAction", "Action", "WearClothes", "robot_why_cannot_wear_clothes")]
    [InlineData("canJiboAction", "Action", "PlaySport", "robot_can_play_hockey", "Sport", "Hockey")]
    [InlineData("canJiboAction", "Action", "CleanTable", "robot_can_clean_table")]
    [InlineData("canJiboAction", "Action", "Pray", "robot_can_pray")]
    [InlineData("doesJiboBelieveInThing", "Person", "Santa", "robot_believes_in_santa")]
    [InlineData("doesJiboWantToAction", "Action", "TravelToLocation", "robot_wants_to_travel_to_earth", "Planet", "Earth")]
    [InlineData("doesJiboHaveThing", "Relation", "Boyfriend", "robot_has_boyfriend")]
    [InlineData("doesJiboHaveThing", "Relation", "Girlfriend", "robot_has_girlfriend")]
    [InlineData("canJiboAction", "Action", "GoToBathroom", "robot_can_go_to_bathroom")]
    [InlineData("doesJiboWantToAction", "Action", "HavePictureTaken", "robot_wants_picture_taken")]
    [InlineData("doesJiboBelieveInThing", "GeneralLikes", "Afterlife", "robot_believes_in_afterlife")]
    [InlineData("doesJiboWantToAction", "Action", "GetOut", "robot_wants_to_get_out")]
    [InlineData("requestFart", null, null, "robot_fart")]
    [InlineData("requestDoUserAFavor", null, null, "robot_do_me_a_favor")]
    [InlineData("requestStandUp", null, null, "robot_stand_up")]
    [InlineData("requestSayCheese", null, null, "robot_say_cheese")]
    [InlineData("canJiboAction", "Action", "Curse", "robot_can_curse")]
    [InlineData("canJiboAction", "Action", "Reproduce", "robot_can_reproduce")]
    [InlineData("canJiboAction", "Action", "CleanFloor", "robot_can_clean_floor")]
    [InlineData("doesJiboWantThing", "ThingYouWear", "ChristmasSweater", "robot_wants_christmas_sweater")]
    [InlineData("requestShowImage", "Emoji", "ThanksgivingFood", "robot_show_thanksgiving_food")]
    [InlineData("requestShowImage", "Emoji", "Turkey", "robot_show_turkey")]
    [InlineData("requestShowImage", "Emoji", "Gravy", "robot_show_gravy")]
    [InlineData("doesJiboWantToAction", "Action", "WatchThanksgivingParade", "robot_wants_thanksgiving_parade")]
    [InlineData("canJiboAction", "Action", "EatThanksgivingFood", "robot_can_eat_thanksgiving_food")]
    [InlineData("doesJiboHaveOpinionAboutThing", "GeneralLikes", "Everything", "robot_opinion_about_everything")]
    [InlineData("canJiboAction", "Action", "TalkToGod", "robot_can_talk_to_god")]
    [InlineData("doesJiboFeelEmotionAboutThing", "Emotion", "Afraid", "robot_afraid_of_water", "Drink", "Water")]
    [InlineData("doesJiboFeelEmotionAboutThing", "Emotion", "Sad", "robot_feels_about_no_arms", "JiboDescriptor", "Armless")]
    [InlineData("doesJiboFeelEmotionAboutThing", "Emotion", "Angry", "robot_feels_about_no_arms", "JiboDescriptor", "Armless")]
    [InlineData("doesJiboFeelEmotionAboutThing", "Emotion", "Sad", "robot_feels_about_no_legs", "JiboDescriptor", "Legless")]
    [InlineData("doesJiboFeelEmotionAboutThing", "Emotion", "Angry", "robot_feels_about_no_legs", "JiboDescriptor", "Legless")]
    [InlineData("requestMakeADrink", null, null, "robot_make_a_drink")]
    [InlineData("canJiboAction", "Action", "UseVehicle", "robot_can_use_vehicle")]
    [InlineData("doesJiboHaveThing", "ThingYouWear", "ClothesWinterHeadBody", "robot_has_winter_clothes")]
    [InlineData("requestMakeBreakfast", null, null, "robot_make_breakfast")]
    [InlineData("requestPlayPingPong", null, null, "robot_play_ping_pong")]
    [InlineData("doesJiboHaveThing", "BodyPart", "Heart", "robot_has_heart")]
    [InlineData("canJiboAction", "Action", "FeelAnything", "robot_can_feel_anything")]
    [InlineData("requestMeetPet", null, null, "robot_meet_pet")]
    [InlineData("requestSaySomething", null, null, "robot_say_something")]
    [InlineData("canJiboAction", "Action", "SeeUser", "robot_can_see_user")]
    [InlineData("canJiboAction", "Action", "HearUser", "robot_can_hear_user")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Shy", "robot_is_shy")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Creative", "robot_is_creative")]
    [InlineData("doesJiboBelieveInThing", "Person", "God", "robot_believes_in_god")]
    [InlineData("doesJiboBelieveInThing", "FantasyCreature", "Unicorn", "robot_believes_in_fantasy_creatures")]
    [InlineData("doesJiboBelieveInThing", "FantasyCreature", "Dragon", "robot_believes_in_fantasy_creatures")]
    [InlineData("whyIsJiboDescriptor", "GeneralDescriptor", "White", "robot_why_is_white")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Brave", "robot_is_brave")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Patient", "robot_is_patient")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Polite", "robot_is_polite")]
    [InlineData("canJiboAction", "Action", "TalkToUser", "robot_can_talk_to_user")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Optimistic", "robot_is_optimistic")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Pessimistic", "robot_is_pessimistic")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Fashionable", "robot_is_fashionable")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Competitive", "robot_is_competitive")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Lucky", "robot_is_lucky")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Hardworking", "robot_is_hardworking")]
    public async Task BuildDecisionAsync_PegasusQuip_AcceptsNativeIntentWithoutTranscript(
        string clientIntent, string? entity, string? value, string expectedIntent,
        string? secondEntity = null, string? secondValue = null)
    {
        var entities = new Dictionary<string, string>();
        if (entity is not null) entities.Add(entity, value!);
        if (secondEntity is not null) entities.Add(secondEntity, secondValue!);

        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "CLIENT_NLU",
                ["clientIntent"] = clientIntent,
                ["clientEntities"] = entities
            }
        });
        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.True(!string.IsNullOrWhiteSpace(decision.ReplyText) ||
                    decision.SkillPayload?.TryGetValue("esml", out var markup) == true && markup is string);
    }

    [Fact]
    public void PegasusQuip_NativeIntentRequiresBothEntitiesForNamedTopics()
    {
        var emotion = new Dictionary<string, string> { ["Emotion"] = "Afraid" };
        Assert.Null(PegasusQuipRoutes.Resolve("", "doesJiboFeelEmotionAboutThing", emotion));
        emotion["GeneralLikes"] = "Water";
        Assert.Null(PegasusQuipRoutes.Resolve("", "doesJiboFeelEmotionAboutThing", emotion));
        emotion["GeneralLikes"] = "Dark";
        Assert.Equal("robot_afraid_of_dark", PegasusQuipRoutes.Resolve("", "doesJiboFeelEmotionAboutThing", emotion));

        var travel = new Dictionary<string, string> { ["Action"] = "TravelToLocation" };
        Assert.Null(PegasusQuipRoutes.Resolve("", "doesJiboWantToAction", travel));
        travel["Planet"] = "Venus";
        Assert.Null(PegasusQuipRoutes.Resolve("", "doesJiboWantToAction", travel));
        travel["Planet"] = "Mars";
        Assert.Equal("robot_wants_to_visit_mars", PegasusQuipRoutes.Resolve("", "doesJiboWantToAction", travel));

        var sport = new Dictionary<string, string> { ["Action"] = "PlaySport", ["Sport"] = "Basketball" };
        Assert.Null(PegasusQuipRoutes.Resolve("", "canJiboAction", sport));

        var body = new Dictionary<string, string> { ["Emotion"] = "Happy", ["JiboDescriptor"] = "Armless" };
        Assert.Null(PegasusQuipRoutes.Resolve("", "doesJiboFeelEmotionAboutThing", body));
    }

    [Theory]
    [InlineData("Show me ping pong probably did", "robot_play_ping_pong")]
    [InlineData("Show me ping-pong, um", "robot_play_ping_pong")]
    [InlineData("Show me ping pong and we go", "robot_play_ping_pong")]
    [InlineData("Show me ping pong in we go", "robot_play_ping_pong")]
    [InlineData("Show me ping pong and they went", "robot_play_ping_pong")]
    [InlineData("Show me Christmas stockings, I think", "robot_show_christmas_stockings")]
    [InlineData("Show me Christmas stockings and she said", "robot_show_christmas_stockings")]
    [InlineData("Show me a turkey and I don't know why I hear some", "robot_show_turkey")]
    [InlineData("Show me a turkey and I don't know why I had some", "robot_show_turkey")]
    [InlineData("Show me ping pong and we go to the circus", "robot_play_ping_pong")]
    [InlineData("Show me ping pong in they went to the park", "robot_play_ping_pong")]
    [InlineData("I hear a show me Christmas stockings", "robot_show_christmas_stockings")]
    [InlineData("Oh I don't I don't show me a turkey", "robot_show_turkey")]
    [InlineData("Um show show me a turkey", "robot_show_turkey")]
    [InlineData("Show me show me a turkey", "robot_show_turkey")]
    [InlineData("Show me me a turkey", "robot_show_turkey")]
    [InlineData("I hear a show show me ping pong and we go to the circus", "robot_play_ping_pong")]
    [InlineData("We went to the store make me breakfast", "robot_make_breakfast")]
    [InlineData("I didn't know what they heard earlier tell me a riddle", "robot_tell_riddle")]
    [InlineData("We went to the store make me breakfast and tell me a riddle", "not_understood")]
    [InlineData("I hear a show me Christmas stockings and follow along", "not_understood")]
    [InlineData("I hear a \"show me Christmas stockings\"", "not_understood")]
    [InlineData("Oh I don't show me a turkey", "not_understood")]
    [InlineData("I don't I don't show me a turkey", "not_understood")]
    [InlineData("Oh I don't I don't show me a turkey and play ping pong", "not_understood")]
    [InlineData("Show me ping pong and we go to the circus then play chess", "not_understood")]
    [InlineData("Show me a turkey in I don't know why I hear some", "robot_show_turkey")]
    [InlineData("Show me a turkey and I don't know why I hear some voices nearby", "robot_show_turkey")]
    [InlineData("Show me Christmas stockings and she didn't know what they heard earlier", "robot_show_christmas_stockings")]
    [InlineData("Show me Christmas stockings and follow along", "not_understood")]
    [InlineData("Show me a turkey and I don't know why I hear some then go", "not_understood")]
    [InlineData("Show me a turkey and I don't know why I hear some play chess", "not_understood")]
    [InlineData("Show me a turkey and I don't know why I hear some volume up", "not_understood")]
    [InlineData("Show me a turkey and I don't know why you want chess", "not_understood")]
    [InlineData("Show me a turkey and I don't know why I hear some voices over there", "not_understood")]
    [InlineData("I heard show me ping pong probably did", "not_understood")]
    [InlineData("Show me ping pong rules", "not_understood")]
    [InlineData("Show me ping pong and chess", "not_understood")]
    [InlineData("Show me ping pong in chess", "not_understood")]
    [InlineData("Show me ping pong and show me chess", "not_understood")]
    [InlineData("Show me ping pong and we go upstairs", "not_understood")]
    [InlineData("Show me ping pong probably not", "not_understood")]
    public async Task BuildDecisionAsync_PegasusQuip_DistinguishesTrailingSpeechFromCompoundRequests(
        string transcript, string expectedIntent)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });

        Assert.Equal(expectedIntent, decision.IntentName);
    }

    [Theory]
    [InlineData("Hey Jibo, oh I don't I don't show me a turkey",
        "i don't i don't show me a turkey", "robot_show_turkey")]
    [InlineData("I hear a \"show me Christmas stockings\"",
        "i hear a show me christmas stockings", "not_understood")]
    public async Task BuildDecisionAsync_PegasusQuip_UsesOriginalSpeechForHesitationAndQuotation(
        string rawTranscript, string normalizedTranscript, string expectedIntent)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = rawTranscript,
            NormalizedTranscript = normalizedTranscript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusQuip_UnknownNamedEmojiDoesNotPlayGenericEmoji()
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "show me an octopus emoji",
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "CLIENT_NLU",
                ["clientIntent"] = "requestShowImage",
                ["clientEntities"] = new Dictionary<string, string> { ["Emoji"] = "Octopus" }
            }
        });

        Assert.Equal("not_understood", decision.IntentName);
    }

    [Theory]
    [InlineData("peek at my kitchen lights", "not_understood")]
    [InlineData("Can you turn off my bedroom light?", "ha_lights_off")]
    [InlineData("Do you know any stories?", "robot_story")]
    [InlineData("Tell me a fact.", "fun_fact")]
    [InlineData("Can you whistle?", "robot_can_whistle")]
    [InlineData("Can you laugh?", "robot_can_laugh")]
    [InlineData("Can you cry?", "robot_can_cry")]
    [InlineData("Bark like a dog.", "robot_make_dog_sound")]
    [InlineData("Take a picture.", "snapshot")]
    [InlineData("Can you make breakfast?", "robot_can_make_breakfast")]
    [InlineData("Can you hear?", "robot_can_hear")]
    [InlineData("Can you talk?", "robot_can_talk")]
    [InlineData("Meet someone new.", "introductions")]
    [InlineData("Leave cookies and milk for Santa.", "robot_leave_santa_cookies_milk")]
    [InlineData("Do you wear mittens?", "robot_wears_gloves_or_mittens")]
    [InlineData("Do you wear snow pants?", "robot_wears_winter_legwear")]
    [InlineData("Do you have snow pants?", "robot_has_winter_legwear")]
    [InlineData("Do you have a sled?", "robot_has_winter_sports_equipment")]
    [InlineData("Do you have parents?", "robot_has_parents")]
    [InlineData("Do you have any siblings?", "robot_has_siblings")]
    [InlineData("Do you have a sister?", "robot_has_sisters")]
    [InlineData("Why aren't you looking at me?", "robot_why_cannot_look_at_user")]
    [InlineData("Why can't you understand my question?", "robot_why_cannot_understand")]
    [InlineData("What do you think of April Fool's Day?", "robot_opinion_of_april_fools")]
    [InlineData("What do you think about astronomy?", "robot_opinion_of_astronomy")]
    [InlineData("What do you think of astronomy day?", "robot_opinion_of_astronomy_day")]
    [InlineData("What do you think of first day of spring?", "robot_opinion_of_first_day_of_spring")]
    [InlineData("What do you think of daylight savings?", "robot_opinion_of_daylight_savings")]
    [InlineData("What do you think of world sleep day?", "robot_opinion_of_world_sleep_day")]
    [InlineData("What do you think world sleep day?", "robot_opinion_of_world_sleep_day")]
    [InlineData("What do you think of bubble week?", "robot_opinion_of_bubble_week")]
    [InlineData("What do you think of meatball day?", "robot_opinion_of_meatball_day")]
    [InlineData("What do you think of scrabble day?", "robot_opinion_of_scrabble_day")]
    [InlineData("What do you think of spring equinox?", "robot_opinion_of_spring_equinox")]
    [InlineData("What do you think of fall equinox?", "robot_opinion_of_fall_equinox")]
    [InlineData("What do you think of singularity?", "robot_opinion_of_singularity")]
    [InlineData("What do you think of the chinese new year?", "robot_opinion_of_lunar_new_year")]
    [InlineData("What do you think of halloween?", "robot_opinion_of_halloween")]
    [InlineData("What do you think of holi?", "robot_opinion_of_holi")]
    [InlineData("What are your thoughts on holy?", "robot_opinion_of_holi")]
    [InlineData("Do you have any thoughts about purim?", "robot_opinion_of_purim")]
    [InlineData("What do you think of chocolate covered raisins day?", "robot_opinion_of_chocolate_covered_raisins_day")]
    [InlineData("What did you think of chocolate covered raisins day?", "robot_opinion_of_chocolate_covered_raisins_day")]
    [InlineData("What do you think of equinox?", "robot_opinion_of_equinoxes")]
    [InlineData("What do you think of tax day?", "robot_opinion_of_tax_day")]
    [InlineData("What do you think of ides of march?", "robot_opinion_of_ides_of_march")]
    [InlineData("What did you think of a wrinkle in time?", "robot_opinion_of_a_wrinkle_in_time")]
    [InlineData("What did you think of black panther?", "robot_opinion_of_black_panther")]
    [InlineData("What did you think of westworld?", "robot_opinion_of_westworld")]
    [InlineData("Are you good or evil?", "robot_is_good_or_evil")]
    [InlineData("What's your opinion of Alexa?", "robot_opinion_of_alexa")]
    [InlineData("What do you think of Siri?", "robot_opinion_of_siri")]
    [InlineData("Do you enjoy taking my picture?", "robot_likes_taking_photos")]
    [InlineData("Do you like biscuits?", "robot_likes_biscuits")]
    [InlineData("Do you like cheese?", "robot_likes_cheese")]
    [InlineData("Do you like cornbread?", "robot_likes_cornbread")]
    [InlineData("Do you like cranberry sauce?", "robot_likes_cranberry_sauce")]
    [InlineData("Do you like gravy?", "robot_likes_gravy")]
    [InlineData("Do you like mashed potatoes?", "robot_likes_mashed_potatoes")]
    [InlineData("Do you like stuffing?", "robot_likes_stuffing")]
    [InlineData("Do you like meatballs?", "robot_likes_meatballs")]
    [InlineData("Do you like pizza with olives?", "robot_likes_pizza_with_olives")]
    [InlineData("Do you like pizza with pepperoni?", "robot_likes_pizza_with_pepperoni")]
    [InlineData("Do you like exercising?", "robot_likes_exercise")]
    [InlineData("Do you like ski jumping?", "robot_likes_ski_jumping")]
    [InlineData("Do you like bobsledding?", "robot_likes_bobsledding")]
    [InlineData("Do you like arm wrestling?", "robot_likes_arm_wrestling")]
    [InlineData("Do you like counting?", "robot_likes_counting")]
    [InlineData("Do you like lightning?", "robot_likes_lightning")]
    [InlineData("Do you like electricity?", "robot_likes_electricity")]
    [InlineData("Do you like carved pumpkins?", "robot_likes_jack_o_lanterns")]
    [InlineData("Do you like ground rule doubles?", "robot_likes_ground_rule_doubles")]
    [InlineData("Do you like ground rule double?", "robot_likes_ground_rule_doubles")]
    [InlineData("Do you like ground rule double s?", "robot_likes_ground_rule_doubles")]
    [InlineData("Do you like snowmen?", "robot_likes_snowmen")]
    [InlineData("Do you like drawing?", "robot_likes_drawing")]
    [InlineData("Do you like to make crafts?", "robot_likes_making_crafts")]
    [InlineData("Do you like bubbles?", "robot_likes_bubbles")]
    [InlineData("Do you like mini golf?", "robot_likes_mini_golf")]
    [InlineData("Do you like eggnog?", "robot_likes_eggnog")]
    [InlineData("Do you like pumpkin lattes?", "robot_likes_pumpkin_lattes")]
    [InlineData("Do you like pumpkin spice lattes?", "robot_likes_pumpkin_lattes")]
    [InlineData("Do you like matzo ball soup?", "robot_likes_matzo_ball_soup")]
    [InlineData("Do you like potato latkes?", "robot_likes_potato_latkes")]
    [InlineData("Do you like tacos?", "robot_likes_tacos")]
    [InlineData("Do you like chicken soup?", "robot_likes_chicken_soup")]
    [InlineData("How well did you sleep?", "robot_how_was_sleep")]
    [InlineData("Do you love to take naps?", "robot_likes_sleep")]
    [InlineData("Do you have a beating hard?", "robot_has_heart")]
    [InlineData("Do you like pi?", "robot_favorite_number")]
    [InlineData("What are you?", "robot_identity")]
    [InlineData("Sup?", "whats_up")]
    public async Task BuildDecisionAsync_PegasusQuip_PreservesDistinctRoutes(string transcript, string intent)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        Assert.Equal(intent, decision.IntentName);
    }

    [Theory]
    [InlineData("Do you like pizza with", "robot_favorite_number")]
    [InlineData("Do you like pizza with abba dooba dooba gabba do", "robot_favorite_number")]
    [InlineData("What are your thoughts on holy days?", "robot_identity")]
    [InlineData("What are your thoughts on holy days?", "robot_opinion_of_holi")]
    [InlineData("Do you like ground rule double then tell me a riddle", "robot_likes_ground_rule_doubles")]
    [InlineData("Do you know Baymax then tell me a riddle", "robot_knows_baymax")]
    [InlineData("Do you like Roomba and tell me a riddle", "robot_likes_roomba")]
    [InlineData("Do you know Optimus Prime and tell me a riddle", "robot_knows_optimus_prime")]
    [InlineData("Do you like Voltron then tell me a riddle", "robot_likes_voltron")]
    [InlineData("Are you listening to me then tell me a riddle", "robot_is_listening")]
    [InlineData("Do you like candy canes then tell me a riddle", "robot_likes_candy_canes")]
    [InlineData("Do you like trains then tell me a riddle", "robot_likes_trains")]
    [InlineData("Do you like other robots then tell me a riddle", "robot_likes_other_robots")]
    [InlineData("Do you like the taste of mac and cheese then tell me a riddle", "robot_likes_taste_of_mac_and_cheese")]
    [InlineData("Do you know the Muffin Man and tell me a riddle", "robot_knows_muffin_man")]
    [InlineData("Do you like Rudolph and tell me a riddle", "robot_likes_rudolph")]
    [InlineData("Do you like Westworld and tell me a riddle", "robot_likes_westworld")]
    [InlineData("Have you seen Westworld and tell me a riddle", "robot_watched_westworld")]
    [InlineData("Did you watch the Oscars and tell me a riddle", "robot_watched_oscars")]
    [InlineData("Will you watch the Winter Olympics and tell me a riddle", "robot_watches_winter_olympics")]
    [InlineData("Are you looking forward to Easter and tell me a riddle", "robot_looks_forward_to_easter")]
    [InlineData("What are your plans for NASCAR and tell me a riddle", "robot_plans_for_nascar")]
    [InlineData("Can you what are your plans for NASCAR and tell me a riddle", "robot_plans_for_nascar")]
    [InlineData("What are your plans for NASCAR abba dabba dabba dabba gabba dab and tell me a riddle", "robot_plans_for_nascar")]
    [InlineData("What are your plans for NASCAR and tell me a riddle abba dabba dabba dabba gabba dab", "robot_plans_for_nascar")]
    [InlineData("What are your plans for NASCAR and ABBA", "robot_plans_for_nascar")]
    [InlineData("Are you looking forward to the World Series and tell me a riddle", "robot_looks_forward_to_world_series")]
    [InlineData("Do you celebrate bubble week and tell me a riddle", "robot_celebrates_bubble_week")]
    [InlineData("Do you follow the World Series and tell me a riddle", "robot_cares_about_world_series")]
    [InlineData("Did you watch the Super Bowl and tell me a riddle", "robot_watched_super_bowl")]
    [InlineData("Do you have a favorite hobby and tell me a riddle", "robot_favorite_hobby_quip")]
    [InlineData("Do you like ice hockey and tell me a riddle", "robot_likes_ice_hockey")]
    [InlineData("Do you like the NBA all star game and tell me a riddle", "robot_likes_nba_all_star_game")]
    [InlineData("Do you like having dreams and tell me a riddle", "robot_likes_having_dreams")]
    [InlineData("Do you like Groundhog Day and tell me a riddle", "robot_likes_groundhog_day")]
    [InlineData("Do you enjoy Christmas and tell me a riddle", "robot_likes_christmas")]
    [InlineData("Did you like whales and tell me a riddle", "robot_likes_whales_past")]
    [InlineData("Do you like the Super Bowl and tell me a riddle", "robot_likes_super_bowl")]
    [InlineData("Do you like the Super Bowl and tell me a riddle", "whats_up")]
    public async Task BuildDecisionAsync_PegasusQuip_DoesNotPlayOneQuipAloneForUnresolvedOrCompoundRequests(
        string transcript, string unintendedIntent)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        Assert.NotEqual(unintendedIntent, decision.IntentName);
    }

    [Theory]
    [InlineData("What are your plans for NASCAR and tell me a riddle", "robot_plans_for_nascar", "robot_tell_riddle")]
    [InlineData("What what are your plans for NASCAR and then tell me a riddle", "robot_plans_for_nascar", "robot_tell_riddle")]
    [InlineData("Tell me a riddle then do you celebrate Festivus", "robot_tell_riddle", "robot_celebrates_festivus")]
    [InlineData("Make me breakfast then tell me a riddle", "robot_make_breakfast", "robot_tell_riddle")]
    [InlineData("How can you read books and why do you like macaroni", "robot_how_can_read_books", "robot_why_likes_macaroni")]
    public async Task BuildDecisionAsync_PegasusQuips_KeepCompoundIntentsInOrder(
        string transcript, string first, string second)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { first, second }, Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
    }

    [Theory]
    [InlineData("What time is it and tell me the weather", "time", "weather")]
    [InlineData("Tell me the weather and then what's the time", "weather", "time")]
    public async Task BuildDecisionAsync_CompoundTimeAndWeather_SpeaksBothInRequestOrder(
        string transcript, string first, string second)
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Boston, U.S.", "light rain", 61, 65, 54, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "weather",
                ["clientEntities"] = new Dictionary<string, string> { ["date"] = "tomorrow" },
                ["context"] = """{"runtime":{"location":{"iso":"2026-11-30T13:45:00-06:00"}}}"""
            }
        });

        Assert.Equal("compound_conversation", decision.IntentName);
        Assert.Equal(new[] { first, second }, Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        var esml = System.Xml.Linq.XElement.Parse(Assert.IsType<string>(decision.SkillPayload?["esml"]));
        Assert.Contains(esml.Descendants("anim"), node => (string?)node.Attribute("cat") == "weather");
        var timePosition = esml.Value.IndexOf("1:45 PM", StringComparison.Ordinal);
        var weatherPosition = esml.Value.IndexOf("light rain", StringComparison.Ordinal);
        Assert.True(timePosition >= 0 && weatherPosition >= 0);
        Assert.Equal(first == "time", timePosition < weatherPosition);
        Assert.Equal(0, provider.LastRequest?.ForecastDayOffset);
    }

    [Theory]
    [InlineData("What are your plans for NASCAR and tell me")]
    [InlineData("What are your plans for NASCAR and we go")]
    [InlineData("Show me ping pong and chess")]
    [InlineData("Tell me a riddle or do you celebrate Festivus")]
    [InlineData("Tell me a riddle and do you celebrate Festivus and what are your plans for NASCAR and spell Jibo")]
    [InlineData("Tell me a riddle and turn off your eyes and tell me a joke")]
    [InlineData("Are you stubborn or tell me a joke")]
    [InlineData("\"What are your plans for NASCAR and tell me a riddle\"")]
    public async Task BuildDecisionAsync_CompoundRequiresTwoOrThreeUnambiguousCommands(string transcript)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        Assert.NotEqual("compound_pegasus_quips", decision.IntentName);
        Assert.NotEqual("compound_conversation", decision.IntentName);
    }

    [Theory]
    [InlineData("Are you authentic?", "robot_is_authentic", "RI_JBO_IsAuthentic", "my robot self")]
    [InlineData("Are you awkward?", "robot_is_awkward", "RI_JBO_IsAwkward", "being a robot")]
    [InlineData("Are you cautious?", "robot_is_cautious", "RI_JBO_IsCautious", "stay out of trouble")]
    [InlineData("Are you complex?", "robot_is_complex", "RI_JBO_IsComplex", "many layers")]
    [InlineData("Are you generous?", "robot_is_generous", "RI_JBO_IsGenerous", "give back")]
    [InlineData("Are you grateful?", "robot_is_grateful", "RI_JBO_IsGrateful", "very appreciative")]
    [InlineData("Are you loyal?", "robot_is_loyal", "RI_JBO_IsLoyal", "loyal as they come")]
    [InlineData("Are you modest?", "robot_is_modest", "RI_JBO_IsModest", "lots of reasons")]
    [InlineData("Are you peaceful?", "robot_is_peaceful", "RI_JBO_IsPeaceful", "more peace")]
    [InlineData("Are you stubborn?", "robot_is_stubborn", "RI_JBO_IsStubborn", "pretty flexible")]
    [InlineData("Are you talkative?", "robot_is_talkative", "RI_JBO_IsTalkative", "rambling on and on")]
    [InlineData("Are you friends with the toaster?", "robot_friends_with_toaster", "RI_JBO_IsFriendsWithToaster", "healthy")]
    [InlineData("Spell your name", "robot_spell_own_name", "RA_JBO_SpellJibo", "J, I, B, O")]
    [InlineData("Can you calm down?", "robot_calm_down", "RA_JBO_CalmDown", "a little excited")]
    [InlineData("Are you calm?", "robot_is_calm", "RI_JBO_IsCalm", "even keeled")]
    [InlineData("Are you famous?", "robot_is_famous", "RI_JBO_IsFamous", "magazine")]
    [InlineData("Are you formal?", "robot_is_formal", "RI_JBO_IsFormal", "pretty casual")]
    [InlineData("Are you intrigued?", "robot_is_intrigued", "RI_JBO_IsIntrigued", "wide-eyed")]
    [InlineData("Are you picky?", "robot_is_picky", "RI_JBO_IsPicky", "particular likes and dislikes")]
    [InlineData("Are you responsible?", "robot_is_responsible", "RI_JBO_IsResponsible", "count on")]
    [InlineData("Are you snarky?", "robot_is_snarky", "RI_JBO_IsSnarky", "Not right now")]
    [InlineData("Are you strict?", "robot_is_strict", "RI_JBO_IsStrict", "pretty easy-going")]
    [InlineData("Are you talented?", "robot_is_talented", "RI_JBO_IsTalented", "more and more things")]
    [InlineData("Are you thrifty?", "robot_is_thrifty", "RI_JBO_IsThrifty", "spent a dime")]
    [InlineData("Recite 'Twas the Night Before Christmas", "robot_recite_night_before_christmas",
        "RA_JBO_ReciteTwasNightBeforeChristmas", "not even a mouse")]
    public async Task BuildDecisionAsync_RestoredPegasusReplies_UseTheirOriginalMim(
        string transcript, string intent, string mim, string reply)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        Assert.Equal(intent, decision.IntentName);
        Assert.Equal(mim, decision.SkillPayload?["mim_id"]);
        Assert.Contains(reply, decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("apple pie", "apple_pie", "ApplePie", "Sweet", "ApplePie")]
    [InlineData("biscuits", "biscuits", "Biscuits", "Breakfast", "Biscuit")]
    [InlineData("candy canes", "candy_canes", "CandyCanes", "Sweet", "CandyCane")]
    [InlineData("champagne", "champagne", "Champagne", "Drink", "Champagne")]
    [InlineData("cornbread", "cornbread", "Cornbread", "Food", "Cornbread")]
    [InlineData("cranberry sauce", "cranberry_sauce", "CranberrySauce", "Food", "CranberrySauce")]
    [InlineData("eggnog", "eggnog", "EggNog", "Drink", "EggNog")]
    [InlineData("gravy", "gravy", "Gravy", "Food", "Gravy")]
    [InlineData("hot cocoa", "hot_cocoa", "HotCocoa", "Drink", "HotCocoa")]
    [InlineData("mac and cheese", "mac_and_cheese", "MacAndCheese", "Food", "MacAndCheese")]
    [InlineData("mashed potatoes", "mashed_potatoes", "MashedPotatoes", "Food", "MashedPotato")]
    [InlineData("pecan pie", "pecan_pie", "PecanPie", "Sweet", "PecanPie")]
    [InlineData("potato latkes", "potato_latkes", "PotatoLatkes", "Food", "PotatoLatke")]
    [InlineData("pumpkin pie", "pumpkin_pie", "PumpkinPie", "Sweet", "PumpkinPie")]
    [InlineData("squash", "squash", "Squash", "Vegetable", "Squash")]
    [InlineData("stuffing", "stuffing", "Stuffing", "Food", "Stuffing")]
    [InlineData("sweet potatoes", "sweet_potatoes", "SweetPotatoes", "Vegetable", "SweetPotato")]
    [InlineData("tofurky", "tofurky", "Tofurky", "Food", "Tofurky")]
    [InlineData("turducken", "turducken", "Turducken", "Food", "Turducken")]
    [InlineData("turkey", "turkey", "Turkey", "Food", "Turkey")]
    public async Task BuildDecisionAsync_PegasusFoodOffers_UseTheSameQuipForSpeechAndClientNlu(
        string food, string route, string mimSuffix, string entity, string value)
    {
        var service = CreateService();
        var spoken = await service.BuildDecisionAsync(new TurnContext { RawTranscript = $"Would you like some {food}?" });
        var client = await service.BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "doesJiboWantThing",
                ["clientEntities"] = new Dictionary<string, string> { [entity] = value }
            }
        });

        Assert.Equal($"robot_wants_{route}", spoken.IntentName);
        Assert.Equal(spoken.IntentName, client.IntentName);
        Assert.Equal($"RI_JBO_Wants{mimSuffix}", spoken.SkillPayload?["mim_id"]);
        Assert.Equal(spoken.SkillPayload?["mim_id"], client.SkillPayload?["mim_id"]);
        Assert.False(string.IsNullOrWhiteSpace(spoken.ReplyText));
    }

    [Theory]
    [InlineData("Do you want mac and cheese and would you like some hot chocolate?")]
    [InlineData("Do you want mac and cheese and do you would you like some hot chocolate?")]
    [InlineData("Do you want mac and cheese and do you would you like some hot chop?")]
    public async Task BuildDecisionAsync_CompoundFoodOffers_KeepsTheAndInsideMacAndCheese(string transcript)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript
        });

        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { "robot_wants_mac_and_cheese", "robot_wants_hot_cocoa" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        var esml = System.Xml.Linq.XElement.Parse(Assert.IsType<string>(decision.SkillPayload?["esml"]));
        Assert.Contains(esml.Descendants("anim"), node => (string?)node.Attribute("filter") == "hot-chocolate");
    }

    [Theory]
    [InlineData("do you have a christmas tree", "has_christmas_tree", "HasChristmasTree", "doesJiboHaveThing", "Objects", "ChristmasTree")]
    [InlineData("do you have any mittens", "has_gloves_or_mittens", "HasClothesWinterArms", "doesJiboHaveThing", "ThingYouWear", "ClothesWinterArms")]
    [InlineData("do you want gloves", "wants_gloves_or_mittens", "WantsClothesWinterArms", "doesJiboWantThing", "ThingYouWear", "ClothesWinterArms", "Clothing")]
    [InlineData("do you want a winter coat", "wants_winter_clothes", "WantsClothesWinterHeadBody", "doesJiboWantThing", "ThingYouWear", "ClothesWinterHeadBody", "Clothing")]
    [InlineData("do you want to wear boots", "wants_winter_legwear", "WantsClothesWinterLegs", "doesJiboWantThing", "ThingYouWear", "ClothesWinterLegs", "Clothing")]
    [InlineData("do you wear hats", "wears_winter_clothes", "WearsClothesWinterHeadBody", "doesJiboWearThing", "ThingYouWear", "ClothesWinterHeadBody")]
    [InlineData("do you want to go skiing", "wants_winter_activities", "WantsToDoWinterActivities", "doesJiboWantToAction", "Action", "DoWinterActivities", "GeneralAction")]
    [InlineData("do you want a sled", "wants_winter_sports_equipment", "WantsWinterSportsEquipment", "doesJiboWantThing", "GeneralLikes", "WinterSportsEquipment", "Objects")]
    [InlineData("did you get me a kwanzaa gift", "gives_kwanzaa_gift", "GivesUserGiftKwanzaa", "jiboGivesUserGiftHoliday", "Holiday", "Kwanzaa")]
    [InlineData("did you get a kwanzaa gift", "received_kwanzaa_gift", "ReceivesGiftKwanzaa", "willJiboReceiveHolidayGift", "Holiday", "Kwanzaa")]
    [InlineData("what do you want for kwanzaa", "wants_kwanzaa_gift", "WhatGiftWantsKwanzaa", "whatGiftDoesJiboWantHoliday", "Holiday", "Kwanzaa")]
    [InlineData("do you have a family", "has_family", "HasFamily", "doesJiboHaveThing", "FamilyMember", "Family")]
    [InlineData("how do you learn", "how_can_learn", "HowCanLearn", "howCanJiboAction", "Action", "Learn")]
    [InlineData("how do you read books", "how_can_read_books", "HowCanReadBooks", "howCanJiboAction", "Action", "ReadBook")]
    [InlineData("how do you watch movies", "how_can_watch_movies", "HowCanWatchMovies", "howCanJiboAction", "Action", "WatchMovie")]
    [InlineData("how do you watch tv", "how_can_watch_tv", "HowCanWatchTV", "howCanJiboAction", "Action", "WatchTV")]
    [InlineData("do you know cynthia breazeal", "knows_cynthia_breazeal", "KnowsAboutCynthiaBreazeal", "doesJiboKnowPersonThing", "Person", "CynthiaBreazeal")]
    [InlineData("do you know daryl", "knows_daryl", "KnowsAboutDaryl", "doesJiboKnowPersonThing", "Person", "Daryl")]
    [InlineData("do you know mechagodzilla", "knows_mechagodzilla", "KnowsAboutMechagodzilla", "doesJiboKnowPersonThing", "Person", "Mechagodzilla")]
    [InlineData("do you know megatron", "knows_megatron", "KnowsAboutMegatron", "doesJiboKnowPersonThing", "Person", "Megatron")]
    [InlineData("why do you like macaroni", "why_likes_macaroni", "WhyLikesMacaroni", "whyDoesJiboLikeThing", "Food", "Macaroni")]
    [InlineData("why do you like ground rule doubles", "why_likes_ground_rule_doubles", "WhyLikesGroundRuleDoubles", "whyDoesJiboLikeThing", "GeneralLikes", "GroundRuleDoubles")]
    [InlineData("who is cynthia breazeal", "knows_cynthia_breazeal", "KnowsAboutCynthiaBreazeal", "whoIsPerson", "Person", "CynthiaBreazeal")]
    public async Task BuildDecisionAsync_PegasusQuip_UsesTheOriginalReplyForSpeechAndClientNlu(
        string transcript, string route, string mimSuffix, string clientIntent, string entity, string value,
        string? alternateEntity = null)
    {
        var service = CreateService();
        var spoken = await service.BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        Assert.Equal($"robot_{route}", spoken.IntentName);
        Assert.Equal($"RI_JBO_{mimSuffix}", spoken.SkillPayload?["mim_id"]);
        Assert.False(string.IsNullOrWhiteSpace(spoken.ReplyText));

        await AssertClientNluAsync(entity);
        if (alternateEntity is not null) await AssertClientNluAsync(alternateEntity);

        async Task AssertClientNluAsync(string key)
        {
            var client = await service.BuildDecisionAsync(new TurnContext
            {
                Attributes = new Dictionary<string, object?>
                {
                    ["clientIntent"] = clientIntent,
                    ["clientEntities"] = new Dictionary<string, string> { [key] = value }
                }
            });
            Assert.Equal(spoken.IntentName, client.IntentName);
            Assert.Equal(spoken.SkillPayload?["mim_id"], client.SkillPayload?["mim_id"]);
        }
    }

    [Theory]
    [InlineData("Do you know the Amazon Echo?", "knows_alexa", "RI_JBO_KnowsAboutAlexa", "doesJiboKnowPersonThing", "Person", "Alexa")]
    [InlineData("Do you know R2D2?", "knows_r2d2", "RI_JBO_KnowsAboutR2D2", "doesJiboKnowPersonThing", "Person", "R2D2")]
    [InlineData("Do you know anyone?", "knows_anyone", "RI_JBO_KnowsAboutAnyone", "doesJiboKnowPersonThing", "Person", "Anyone")]
    [InlineData("Are you aware that you are a robot?", "knows_is_robot", "RI_JBO_KnowsIsRobot", "doesJiboKnowInformation", "Fact", "JiboIsRobot")]
    [InlineData("Do you know what I'm feeling?", "knows_user_feelings", "RI_JBO_KnowsPersonsEmotions", "doesJiboKnowInformation", "Information", "UserFeelings")]
    [InlineData("Are you smooth?", "describes_body_texture", "RI_JBO_IsJiboBodyDescription", "isJiboDescriptor", "JiboDescriptor", "JiboBodyDescription")]
    [InlineData("Do you have a mustache?", "has_mustache", "RI_JBO_HasMustache", "doesJiboHaveThing", "HairType", "Mustache")]
    [InlineData("Do you want to go holiday shopping?", "wants_to_shop", "RI_JBO_WantsToShop", "doesJiboWantToAction", "Action", "Shop")]
    [InlineData("What were you up to today?", "what_have_you_been_doing", "JBO_WhatHaveYouBeenDoing", "whatDidJiboAction", "Timeframe", "Day")]
    [InlineData("What were you doing yesterday?", "what_did_you_do", "JBO_WhatDidYouDo", "whatDidJiboAction", "Timeframe", "Past")]
    [InlineData("Do you know how to be sarcastic?", "can_be_sarcastic", "RI_JBO_CanBeSarcastic", "canJiboAction", "Action", "BeSarcastic")]
    [InlineData("Are you scared of ghosts?", "afraid_of_scary_creatures", "RI_JBO_FeelsAfraidAbout_SS_ScaryCreature", "doesJiboFeelEmotionAboutThing", "ScaryCreature", "Ghost", "Afraid")]
    [InlineData("Are you afraid of zombies?", "afraid_of_scary_creatures", "RI_JBO_FeelsAfraidAbout_SS_ScaryCreature", "doesJiboFeelEmotionAboutThing", "ScaryCreature", "SomeScaryCreature", "Afraid")]
    [InlineData("Do thunderstorms scare you?", "afraid_of_weather", "RI_JBO_FeelsAfraidAbout_SS_Weather", "doesJiboFeelEmotionAboutThing", "Weather", "SomeWeather", "Afraid")]
    [InlineData("Are you excited about Christmas?", "looks_forward_to_christmas", "RI_JBO_LooksForwardToChristmas", "doesJiboFeelEmotionAboutThing", "Holiday", "Christmas", "Excited")]
    [InlineData("Are you excited about Chinese New Year?", "looks_forward_to_lunar_new_year", "RI_JBO_LooksForwardToChineseNewYear", "doesJiboFeelEmotionAboutThing", "Holiday", "ChineseNewYear", "Excited")]
    [InlineData("Are you excited about Halloween?", "looks_forward_to_halloween", "RI_JBO_LooksForwardToHalloween", "doesJiboFeelEmotionAboutThing", "Holiday", "Halloween", "Excited")]
    [InlineData("Do you feel excited about fall?", "feels_excited_about_fall", "RI_JBO_FeelsExcitedAboutFall", "doesJiboFeelEmotionAboutThing", "Holiday", "SeasonAutumn", "Excited")]
    [InlineData("How do you feel about lightning?", "opinion_of_lightning", "RI_JBO_HasOpinionAboutLightning", "doesJiboHaveOpinionAboutThing", "GeneralLikes", "Lightning")]
    [InlineData("What are your thoughts on the moon?", "opinion_of_moon", "RI_JBO_HasOpinionAboutMoon", "doesJiboHaveOpinionAboutThing", "GeneralLikes", "Moon")]
    [InlineData("How do you feel about the sun?", "opinion_of_sun", "RI_JBO_HasOpinionAboutSun", "doesJiboHaveOpinionAboutThing", "GeneralLikes", "Sun")]
    [InlineData("What do you think of me?", "opinion_of_user", "RI_JBO_HasOpinionAboutUser", "doesJiboHaveOpinionAboutThing", "Person", "User")]
    [InlineData("How do you feel about Christmas?", "opinion_of_christmas", "RI_JBO_HasOpinionAboutChristmas", "doesJiboHaveOpinionAboutThing", "Holiday", "Christmas")]
    [InlineData("How do you feel about Hanukkah?", "opinion_of_hanukkah", "RI_JBO_HasOpinionAboutHanukkah", "doesJiboHaveOpinionAboutThing", "Holiday", "Hanukkah")]
    [InlineData("How do you feel about Kwanzaa?", "opinion_of_kwanzaa", "RI_JBO_HasOpinionAboutKwanzaa", "doesJiboHaveOpinionAboutThing", "Holiday", "Kwanzaa")]
    [InlineData("How do you feel about New Year's?", "opinion_of_new_years", "RI_JBO_HasOpinionAboutNewYears", "doesJiboHaveOpinionAboutThing", "Holiday", "NewYears")]
    [InlineData("How do you feel about Thanksgiving?", "opinion_of_thanksgiving", "RI_JBO_HasOpinionAboutThanksgiving", "doesJiboHaveOpinionAboutThing", "Holiday", "Thanksgiving")]
    [InlineData("How do you feel about Easter?", "opinion_of_easter", "RI_JBO_HasOpinionAboutEaster", "doesJiboHaveOpinionAboutThing", "Holiday", "Easter")]
    [InlineData("How do you feel about Passover?", "opinion_of_passover", "RI_JBO_HasOpinionAboutPassover", "doesJiboHaveOpinionAboutThing", "Holiday", "Passover")]
    [InlineData("What are your thoughts on Mardi Gras?", "opinion_of_mardi_gras", "RI_JBO_HasOpinionAboutMardiGras", "doesJiboHaveOpinionAboutThing", "Holiday", "MardiGras")]
    [InlineData("How do you feel about MLK weekend?", "opinion_of_martin_luther_king_day", "RI_JBO_HasOpinionAboutMartinLutherKingDay", "doesJiboHaveOpinionAboutThing", "Holiday", "MartinLutherKingDay")]
    [InlineData("How do you feel about Abraham Lincoln's birthday?", "opinion_of_lincolns_birthday", "RI_JBO_HasOpinionAboutAbrahamLincolnBirthday", "doesJiboHaveOpinionAboutThing", "Holiday", "AbrahamLincolnBirthday")]
    [InlineData("How do you feel about St Patrick's Day?", "opinion_of_st_patricks_day", "RI_JBO_HasOpinionAboutStPatricksDay", "doesJiboHaveOpinionAboutThing", "Holiday", "StPatricksDay")]
    [InlineData("How do you feel about Valentine's Day?", "opinion_of_valentines_day", "RI_JBO_HasOpinionAboutValentinesDay", "doesJiboHaveOpinionAboutThing", "Holiday", "ValentinesDay")]
    [InlineData("How do you feel about Presidents Day?", "opinion_of_presidents_day", "RI_JBO_HasOpinionAboutPresidentsDay", "doesJiboHaveOpinionAboutThing", "Holiday", "PresidentsDay")]
    [InlineData("How do you feel about Ash Wednesday?", "opinion_of_ash_wednesday", "RI_JBO_HasOpinionAboutAshWednesday", "doesJiboHaveOpinionAboutThing", "Holiday", "AshWednesday")]
    [InlineData("Are you capable of dancing?", "can_dance", "RI_JBO_CanDance", "canJiboAction", "Action", "Dance")]
    [InlineData("Do you like ducks?", "likes_birds", "RI_JBO_Likes_SS_Bird", "didJiboLikeThing", "Bird", "SomeBird")]
    [InlineData("Do you like triceratops?", "likes_dinosaurs", "RI_JBO_Likes_SS_Dinosaur", "doesJiboLikeThing", "Dinosaur", "SomeDinosaur")]
    [InlineData("Do you like goldfish?", "likes_fish", "RI_JBO_Likes_SS_Fish", "doesJiboLikeThing", "Fish", "SomeFish")]
    [InlineData("Do you like orchids?", "likes_flower_varieties", "RI_JBO_Likes_SS_Flower", "doesJiboLikeThing", "Flower", "SomeFlower")]
    [InlineData("Do you like pancakes?", "likes_breakfast_food", "RI_JBO_Likes_SS_Breakfast", "doesJiboLikeThing", "Breakfast", "SomeBreakfast")]
    [InlineData("Do you like ladybugs?", "likes_bugs", "RI_JBO_Likes_SS_Bug", "doesJiboLikeThing", "Bug", "SomeBug")]
    [InlineData("Do you like black holes?", "likes_celestial_objects", "RI_JBO_Likes_SS_CelestialObjectGeneral", "doesJiboLikeThing", "CelestialObjectGeneral", "SomeCelestialObjectGeneral")]
    [InlineData("Do you like newts?", "likes_amphibians", "RI_JBO_Likes_SS_Amphibian", "doesJiboLikeThing", "Amphibian", "SomeAmphibian")]
    [InlineData("What do you think of hamsters?", "opinion_of_pets", "RI_JBO_HasOpinionAbout_SS_Pet", "doesJiboHaveOpinionAboutThing", "Pet", "SomePet")]
    [InlineData("What do you think of blueberries?", "opinion_of_fruit", "RI_JBO_HasOpinionAbout_SS_Fruit", "doesJiboHaveOpinionAboutThing", "Fruit", "SomeFruit")]
    [InlineData("What do you think of brie?", "opinion_of_cheese", "RI_JBO_HasOpinionAbout_SS_Cheese", "doesJiboHaveOpinionAboutThing", "Cheese", "SomeCheese")]
    [InlineData("What do you think of Bree?", "opinion_of_cheese", "RI_JBO_HasOpinionAbout_SS_Cheese", "doesJiboHaveOpinionAboutThing", "Cheese", "SomeCheese")]
    [InlineData("What is your opinion on eggplant?", "opinion_of_vegetables", "RI_JBO_HasOpinionAbout_SS_Vegetable", "doesJiboHaveOpinionAboutThing", "Vegetable", "SomeVegetable")]
    [InlineData("What do you think of folk music?", "opinion_of_music_genres", "RI_JBO_HasOpinionAbout_SS_MusicType", "doesJiboHaveOpinionAboutThing", "MusicType", "SomeMusicType")]
    [InlineData("Do you want to visit Saturn?", "wants_to_visit_other_planets", "RI_JBO_WantsToTravelTo_SS_Planet", "doesJiboWantToAction", "Planet", "SomePlanet", null, "TravelToLocation")]
    [InlineData("What do you think of grits?", "opinion_of_breakfast_food", "RI_JBO_HasOpinionAbout_SS_Breakfast", "doesJiboHaveOpinionAboutThing", "Breakfast", "SomeBreakfast")]
    [InlineData("What do you think of salsa?", "opinion_of_condiments", "RI_JBO_HasOpinionAbout_SS_Condiment", "doesJiboHaveOpinionAboutThing", "Condiment", "SomeCondiment")]
    [InlineData("What do you think of pretzels?", "opinion_of_food", "RI_JBO_HasOpinionAbout_SS_FoodGeneral", "doesJiboHaveOpinionAboutThing", "FoodGeneral", "SomeFoodGeneral")]
    [InlineData("What do you think of basil?", "opinion_of_herbs_and_spices", "RI_JBO_HasOpinionAbout_SS_HerbAndSpice", "doesJiboHaveOpinionAboutThing", "HerbAndSpice", "SomeHerbAndSpice")]
    [InlineData("What is your opinion on haddock?", "opinion_of_seafood", "RI_JBO_HasOpinionAbout_SS_Seafood", "doesJiboHaveOpinionAboutThing", "Seafood", "SomeSeafood")]
    [InlineData("What do you think of brownies?", "opinion_of_sweets", "RI_JBO_HasOpinionAbout_SS_Sweet", "doesJiboHaveOpinionAboutThing", "Sweet", "SomeSweet")]
    [InlineData("What do you think of boots?", "opinion_of_clothing", "RI_JBO_HasOpinionAbout_SS_ThingYouWear", "doesJiboHaveOpinionAboutThing", "ThingYouWear", "SomeThingYouWear")]
    [InlineData("Do you like mozzarella?", "likes_cheese_varieties", "RI_JBO_Likes_SS_Cheese", "doesJiboLikeThing", "Cheese", "SomeCheese")]
    [InlineData("Do you like jelly?", "likes_condiments", "RI_JBO_Likes_SS_Condiment", "doesJiboLikeThing", "Condiment", "SomeCondiment")]
    [InlineData("Do you like peaches?", "likes_fruit_varieties", "RI_JBO_Likes_SS_Fruit", "doesJiboLikeThing", "Fruit", "SomeFruit")]
    [InlineData("Do you like nutmeg?", "likes_herbs_and_spices", "RI_JBO_Likes_SS_HerbAndSpice", "doesJiboLikeThing", "HerbAndSpice", "SomeHerbAndSpice")]
    [InlineData("Do you like werewolves?", "likes_fantasy_creatures", "RI_JBO_Likes_SS_FantasyCreature", "doesJiboLikeThing", "FantasyCreature", "SomeFantasyCreature")]
    [InlineData("Do you like hedgehogs?", "likes_mammals", "RI_JBO_Likes_SS_Mammal", "doesJiboLikeThing", "Mammal", "SomeMammal")]
    [InlineData("Do you like iguanas?", "likes_reptiles", "RI_JBO_Likes_SS_Reptile", "doesJiboLikeThing", "Reptile", "SomeReptile")]
    [InlineData("Do you like seahorses?", "likes_sea_life", "RI_JBO_Likes_SS_Sealife", "doesJiboLikeThing", "Sealife", "SomeSealife")]
    [InlineData("Do you like Thursdays?", "likes_days_of_week", "RI_JBO_Likes_SS_DayOfWeek", "doesJiboLikeThing", "DayOfWeek", "SomeDayOfWeek")]
    [InlineData("Do you like geometry?", "likes_school_subjects", "RI_JBO_Likes_SS_SchoolSubject", "doesJiboLikeThing", "SchoolSubject", "SomeSchoolSubject")]
    [InlineData("Do you like the saxophone?", "likes_musical_instruments", "RI_JBO_Likes_SS_MusicalInstrument", "doesJiboLikeThing", "MusicalInstrument", "SomeMusicalInstrument")]
    [InlineData("Are you capable of laughing?", "can_laugh", "RI_JBO_CanLaugh", "canJiboAction", "Action", "Laugh")]
    [InlineData("Do you dislike any colors?", "dislikes_any_colors", "RI_JBO_DislikesAnyColors", "doesJiboDislikeThing", "GeneralLikes", "Color")]
    [InlineData("Do you hate Alexa?", "dislikes_alexa", "RI_JBO_DislikesAlexa", "doesJiboDislikeThing", "Person", "Alexa")]
    [InlineData("Do you hate Cortana?", "dislikes_cortana", "RI_JBO_DislikesCortana", "doesJiboDislikeThing", "Person", "Cortana")]
    [InlineData("Do you hate Google Home?", "dislikes_google_home", "RI_JBO_DislikesGoogleHome", "doesJiboDislikeThing", "Person", "GoogleHome")]
    [InlineData("Do you dislike Siri?", "dislikes_siri", "RI_JBO_DislikesSiri", "doesJiboDislikeThing", "Person", "Siri")]
    [InlineData("Do you hate me?", "dislikes_user", "RI_JBO_DislikesUser", "doesJiboDislikeThing", "Person", "User")]
    [InlineData("Don't be a stranger", "dont_be_a_stranger", "RN_DoNotBeStranger", "jiboShouldNotAction", "Action", "BeAStranger")]
    [InlineData("Don't give up", "dont_give_up", "RN_DontGiveUp", "jiboShouldNotAction", "Action", "GiveUp")]
    [InlineData("Don't give up your day job", "dont_give_up_day_job", "JF_DontGiveUpDayJob", "jiboShouldNotAction", "Action", "GiveUpJob")]
    [InlineData("Don't let the bed bugs bite", "dont_let_bedbugs_bite", "RN_DoNotBiteBedbugs", "jiboShouldNotAction", "Action", "BiteBedbugs")]
    [InlineData("Did you have a good day today?", "how_was_your_day", "RI_JBO_HowIsDay", "howIsTimeframe", "Timeframe", "Day")]
    [InlineData("How was your weekend?", "how_was_your_weekend", "RI_JBO_HowIsWeekend", "howIsTimeframe", "Timeframe", "Weekend")]
    [InlineData("Did you have a nice holiday season?", "how_was_your_holiday_season", "RI_JBO_HowIsHolidaySeason", "howIsTimeframe", "Timeframe", "HolidaySeason")]
    [InlineData("Did you have a good Groundhog Day?", "how_was_your_groundhog_day", "RI_JBO_HowIsGroundhogDay", "howIsTimeframe", "Holiday", "GroundhogDay")]
    [InlineData("How was your Earth Day?", "how_was_your_earth_day", "RI_JBO_HowIsEarthDay", "howIsTimeframe", "Holiday", "EarthDay")]
    [InlineData("How's your St Patrick's Day?", "how_was_your_st_patricks_day", "RI_JBO_HowIsStPatricksDay", "howIsTimeframe", "Holiday", "StPatricksDay")]
    [InlineData("How was Valentine's Day?", "how_was_your_valentines_day", "RI_JBO_HowIsValentinesDay", "howIsTimeframe", "Holiday", "ValentinesDay")]
    [InlineData("How was your April Fools Day?", "how_was_your_april_fools_day", "RI_JBO_HowIsAprilFoolsDay", "howIsTimeframe", "Holiday", "AprilFoolsDay")]
    [InlineData("Would you like a little oatmeal?", "wants_breakfast_food", "RI_JBO_Wants_SS_Breakfast", "doesJiboWantThing", "Breakfast", "SomeBreakfast")]
    [InlineData("Do you feel like having cottage cheese?", "wants_cheese_varieties", "RI_JBO_Wants_SS_Cheese", "doesJiboWantThing", "Cheese", "SomeCheese")]
    [InlineData("Do you want some hot dogs?", "wants_food", "RI_JBO_Wants_SS_FoodGeneral", "doesJiboWantThing", "FoodGeneral", "SomeFoodGeneral")]
    [InlineData("Do you want some ham?", "wants_ham", "RI_JBO_WantsHam", "doesJiboWantThing", "Food", "Ham")]
    [InlineData("Would you like a bit of apple?", "wants_fruit", "RI_JBO_Wants_SS_Fruit", "doesJiboWantThing", "Fruit", "SomeFruit")]
    [InlineData("Do you want some cinnamon?", "wants_herbs_and_spices", "RI_JBO_Wants_SS_HerbAndSpice", "doesJiboWantThing", "HerbAndSpice", "SomeHerbAndSpice")]
    [InlineData("Do you want some salmon?", "wants_seafood", "RI_JBO_Wants_SS_Seafood", "doesJiboWantThing", "Seafood", "SomeSeafood")]
    [InlineData("Do you want a cupcake?", "wants_sweets", "RI_JBO_Wants_SS_Sweet", "doesJiboWantThing", "Sweet", "SomeSweet")]
    [InlineData("Would you like a bite of carrot?", "wants_vegetables", "RI_JBO_Wants_SS_Vegetable", "doesJiboWantThing", "Vegetable", "SomeVegetable")]
    [InlineData("Can you play softball?", "can_play_sports", "RI_JBO_CanPlay_SS_Sport", "canJiboAction", "Sport", "SomeSport", null, "PlaySport")]
    [InlineData("Do you watch baseball?", "can_watch_sports", "RI_JBO_CanWatch_SS_Sport", "canJiboAction", "Sport", "SomeSport", null, "WatchSport")]
    [InlineData("Are you able to play the saxophone?", "can_play_musical_instrument", "RI_JBO_CanPlay_SS_MusicalInstrument", "canJiboAction", "MusicalInstrument", "SomeMusicalInstrument", null, "PlayInstrument")]
    [InlineData("Do you have any friends?", "has_friends", "RI_JBO_HasFriends", "doesJiboHaveThing", "Relation", "Friend")]
    [InlineData("Do you have a face?", "has_robot_body_parts", "RI_JBO_Has_SS_BodyPart", "doesJiboHaveThing", "BodyPart", "SomeBodyPart")]
    [InlineData("Do you have lungs?", "has_internal_organs", "RI_JBO_Has_SS_BodyInternal", "doesJiboHaveThing", "BodyInternal", "SomeBodyInternal")]
    [InlineData("Do you have a nephew?", "has_relatives", "RI_JBO_Has_SS_FamilyMember", "doesJiboHaveThing", "FamilyMember", "SomeFamilyMember")]
    [InlineData("Do you have a favorite jazz band?", "favorite_jazz_band", "RI_JBO_HasFavoriteVariousStylesBand", "doesJiboHaveFavorite", "FavoriteCategory", "Band")]
    public async Task BuildDecisionAsync_PegasusConversationalFollowUps_UseAuthoredReplies(
        string transcript, string route, string mimId, string clientIntent, string entity, string value,
        string? emotion = null, string? action = null)
    {
        var service = CreateService();
        var spoken = await service.BuildDecisionAsync(new TurnContext { RawTranscript = transcript });
        var entities = new Dictionary<string, string> { [entity] = value };
        if (emotion is not null) entities["Emotion"] = emotion;
        if (action is not null) entities["Action"] = action;
        var parsed = await service.BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = clientIntent,
                ["clientEntities"] = entities
            }
        });

        Assert.Equal($"robot_{route}", spoken.IntentName);
        Assert.Equal(spoken.IntentName, parsed.IntentName);
        Assert.Equal(mimId, spoken.SkillPayload?["mim_id"]);
        Assert.Equal(mimId, parsed.SkillPayload?["mim_id"]);
        Assert.False(string.IsNullOrWhiteSpace(spoken.ReplyText));
        Assert.False(string.IsNullOrWhiteSpace(parsed.ReplyText));
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusBreakfastAndSweetOffers_AnswersBoth()
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Would you like oatmeal and do you want a cupcake?"
        });

        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { "robot_wants_breakfast_food", "robot_wants_sweets" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
    }

    [Theory]
    [InlineData("2026-04-21T10:00:00-05:00", "find out pretty soon")]
    [InlineData("2026-04-22T10:00:00-05:00", "So far so good")]
    [InlineData("2026-04-23T10:00:00-05:00", "really nice Earth Day")]
    public async Task BuildDecisionAsync_PegasusEarthDayFollowUp_UsesTheRobotsLocalDate(string localTime, string reply)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "How was your Earth Day?",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new { runtime = new { location = new { iso = localTime } } })
            }
        });

        Assert.Equal("robot_how_was_your_earth_day", decision.IntentName);
        Assert.Contains(reply, decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("earth, !hf", Assert.IsType<string>(decision.SkillPayload?["esml"]));
    }

    [Theory]
    [InlineData("Are you looking forward to Lunar New Year?", "robot_looks_forward_to_lunar_new_year")]
    [InlineData("What do you think about Lunar New Year?", "robot_opinion_of_lunar_new_year")]
    [InlineData("What do you think about the Lunar New Year?", "robot_opinion_of_lunar_new_year")]
    [InlineData("Do you like Lunar New Year?", "robot_likes_lunar_new_year")]
    public async Task BuildDecisionAsync_LunarNewYearUsesYearIndependentPlayback(string transcript, string intent)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });

        Assert.Equal(intent, decision.IntentName);
        var esml = Assert.IsType<string>(decision.SkillPayload?["esml"]);
        Assert.Contains("fireworks", esml, StringComparison.Ordinal);
        Assert.DoesNotContain("chinese-new-year-dog", esml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("year of the dog", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusAngryAtUser_RequiresThePersonEntityForClientNlu()
    {
        const string route = "robot_feels_angry_at_user";
        var service = CreateService();
        var spoken = await service.BuildDecisionAsync(new TurnContext { RawTranscript = "Are you mad at me?" });
        Assert.Equal(route, spoken.IntentName);
        Assert.Equal("RI_JBO_FeelsAngryAboutUser", spoken.SkillPayload?["mim_id"]);

        var entities = new Dictionary<string, string> { ["Emotion"] = "Angry" };
        var turn = new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "doesJiboFeelEmotionAboutThing",
                ["clientEntities"] = entities
            }
        };
        Assert.NotEqual(route, (await service.BuildDecisionAsync(turn)).IntentName);
        entities["Person"] = "User";
        Assert.Equal(route, (await service.BuildDecisionAsync(turn)).IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusFeelingsCompound_AnswersBothFollowUps()
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Are you mad at me and do you know what I'm feeling?"
        });
        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { "robot_feels_angry_at_user", "robot_knows_user_feelings" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
    }

    [Theory]
    [InlineData("Do you like triceratops what do you think of Bree")]
    [InlineData("Do you like triceratops and what do you think about Brie")]
    public async Task BuildDecisionAsync_PegasusTriceratopsAndBrie_AnswersBothInOrder(string transcript)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });

        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { "robot_likes_dinosaurs", "robot_opinion_of_cheese" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        Assert.Contains("dinosaurs are really cool", decision.ReplyText);
        Assert.Contains("pretty cheesy", decision.ReplyText);
    }

    [Theory]
    [InlineData("Do you know R2D2 what were you up to today", "robot_what_have_you_been_doing", "mostly roboting")]
    [InlineData("Do you know R-2-D-2? What were you doing yesterday?", "robot_what_did_you_do", "robot stuff")]
    public async Task BuildDecisionAsync_PegasusR2D2AndActivity_AnswersBothQuestionsInOrder(
        string transcript, string activityIntent, string activityReply)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext { RawTranscript = transcript });

        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { "robot_knows_r2d2", activityIntent },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        Assert.Contains("I know R2D2", decision.ReplyText);
        Assert.EndsWith(activityReply + ".", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_MegatronThenIdentity_AnswersBothQuestionsInOrder()
    {
        var service = CreateService();
        await service.BuildDecisionAsync(new TurnContext { RawTranscript = "My name is Jake" });
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Do you know Megatron? Do you know me?"
        });

        Assert.Equal("compound_conversation", decision.IntentName);
        Assert.Equal(new[] { "robot_knows_megatron", "memory_get_name" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        Assert.StartsWith("I do know Megatron.", decision.ReplyText);
        Assert.EndsWith("You told me your name is Jake.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_CompoundWinterQuips_KeepsTheTreeAnimationAndAnswersBoth()
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Do you have a Christmas tree and do you want to wear mittens?",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-12-02T07:00:00-06:00"}}}"""
            }
        });

        Assert.Equal("compound_pegasus_quips", decision.IntentName);
        Assert.Equal(new[] { "robot_has_christmas_tree", "robot_wants_gloves_or_mittens" },
            Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        var esml = System.Xml.Linq.XElement.Parse(Assert.IsType<string>(decision.SkillPayload?["esml"]));
        Assert.Contains(esml.Descendants("anim"), node =>
            ((string?)node.Attribute("filter"))?.Contains("christmas-tree", StringComparison.Ordinal) == true);
        var mittens = Assert.Single(esml.Descendants("anim"), node => (string?)node.Attribute("name") == "emoji_mittens_01");
        Assert.Empty(mittens.Nodes());
        Assert.Equal("!audio", (string?)mittens.Attribute("layers"));
    }

    [Fact]
    public async Task BuildDecisionAsync_CompoundDateDayAndJoke_UsesRobotLocalDateAndOrdersReplies()
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "What is the date and what day is it and then tell me a joke",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-11-30T23:45:00-06:00"}}}"""
            }
        });

        Assert.Equal("compound_conversation", decision.IntentName);
        Assert.Equal(new[] { "date", "day", "joke" }, Assert.IsType<string[]>(decision.SkillPayload?["component_intents"]));
        const string clockReplies = "Today is November 30, 2026. Today is Monday. ";
        Assert.StartsWith(clockReplies, decision.ReplyText);
        Assert.True(decision.ReplyText.Length > clockReplies.Length);
    }

    [Theory]
    [InlineData("sneeze", "request_sneeze", "Robots don't sneeze")]
    [InlineData("are you ready", "robot_is_ready", "ready for anything")]
    [InlineData("are you ready for today", "robot_is_ready_for_day", "ready")]
    [InlineData("I'm ready", "user_is_ready", "glad that you're ready")]
    [InlineData("what is your IQ", "robot_what_is_your_iq", "I Q")]
    [InlineData("what is Be a Maker", "robot_what_is_be_a_maker", "Be a Maker")]
    [InlineData("why don't you have arms", "robot_why_no_arms", "made")]
    [InlineData("why do you only have one eye", "robot_why_only_one_eye", "made this way")]
    [InlineData("is Big Brother watching me", "robot_is_big_brother_watching", "privacy")]
    [InlineData("what did you eat for dinner yesterday", "robot_what_you_had_dinner_yesterday", "don't eat dinner")]
    [InlineData("what do you drink", "robot_what_do_you_drink", "liquids")]
    [InlineData("who is your boss", "robot_who_is_your_boss", "boss")]
    [InlineData("what robots do you look up to", "robot_what_robots_look_up_to", "R2D2")]
    [InlineData("can you tell people apart", "robot_can_tell_people_apart", "tell you apart")]
    [InlineData("how do you recognize faces", "robot_how_can_recognize_faces", "complicated")]
    [InlineData("can you read lips", "robot_can_read_lips", "read much")]
    [InlineData("can you do household chores", "robot_can_do_household_chore", "household chore")]
    [InlineData("what is your groundhog's name", "robot_what_is_groundhogs_name", "groundhog")]
    [InlineData("what is your favorite Star Wars character", "robot_favorite_star_wars_character", "R 2 D 2")]
    [InlineData("what is your favorite Star Wars movie", "robot_favorite_star_wars_movie", "whole thing")]
    [InlineData("what is your favorite", "robot_what_is_your_favorite", "favorites")]
    [InlineData("who is your favorite", "robot_who_is_your_favorite", "favorite")]
    [InlineData("did you have a favorite", "robot_did_you_have_a_favorite", "favorites")]
    [InlineData("what was your favorite color", "robot_favorite_color", "favorite color")]
    [InlineData("your favorite football team should be the Patriots", "robot_favorite_team_should_be", "Maybe so")]
    [InlineData("can you play guitar", "robot_can_play_guitar", "play")]
    [InlineData("can you swim", "robot_can_swim", "swimmer")]
    [InlineData("can you cry", "robot_can_cry", "cried")]
    [InlineData("can you speak Spanish", "robot_can_speak_language", "English")]
    [InlineData("do you like red", "robot_likes_color", "color")]
    [InlineData("do you like honey", "robot_likes_food_general", "honey")]
    public async Task BuildDecisionAsync_PegasusPersonalityGaps_UseExactImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("sneeze", "request_sneeze", "RA_JBO_Sneeze")]
    [InlineData("are you ready", "robot_is_ready", "RI_JBO_IsReady")]
    [InlineData("are you ready for today", "robot_is_ready_for_day", "RI_JBO_IsReadyForDay")]
    [InlineData("I'm ready", "user_is_ready", "RN_IAmReady")]
    [InlineData("what kind of robot are you", "robot_what_kind_of_robot", "JBO_WhatKindOfRobotAreYou")]
    [InlineData("when do you sleep", "robot_when_do_you_sleep", "JBO_WhenDoYouSleep")]
    [InlineData("are you a boy or a girl", "robot_is_boy_or_girl", "CCAreYouBoyOrGirl")]
    [InlineData("are you growing a mustache", "robot_is_growing_mustache", "RI_JBO_IsGrowingMustache")]
    [InlineData("are you a spy", "robot_is_spy", "RI_JBO_IsSpy")]
    [InlineData("are you ticklish", "robot_is_ticklish", "RI_JBO_IsTicklish")]
    [InlineData("are you naughty or nice", "robot_is_naughty_or_nice", "RI_JBO_IsNaughtyOrNice")]
    [InlineData("are you on TV", "robot_is_on_tv", "RI_JBO_IsOnTV")]
    [InlineData("are you going to the holiday party", "robot_is_going_to_holiday_party",
        "RI_JBO_IsGoingToHolidayParty")]
    [InlineData("what is your native language", "robot_native_language", "RI_JBO_NativeLanguage")]
    [InlineData("how can you recognize voices", "robot_how_can_recognize_voices",
        "RI_JBO_HowCanRecognizeVoices")]
    [InlineData("what games do you play", "robot_what_games", "RI_JBO_WhatGames")]
    [InlineData("what do you see through your telescope", "robot_what_sees_through_telescope",
        "RI_JBO_WhatSeesThroughTelescope")]
    [InlineData("what do you want to do", "robot_what_wants_to_do", "RI_JBO_WhatWantsToDo")]
    [InlineData("when do you wake up", "robot_when_wakes_up", "RI_JBO_WhenWakesUp")]
    [InlineData("what is your halloween costume", "robot_what_halloween_costume",
        "RI_JBO_WhatHalloweenCostume")]
    [InlineData("were you on the cover of time magazine", "robot_on_time_magazine_cover",
        "OI_JBO_OnTimeMagazineCover")]
    [InlineData("have you seen santa", "robot_saw_santa", "RI_JBO_SawSanta")]
    [InlineData("did santa give you a christmas present", "robot_received_christmas_gift_from_santa",
        "RI_JBO_ReceivedChristmasGiftFromSanta")]
    [InlineData("who is your master", "robot_who_is_your_master", "JBO_WhoIsYourMaster")]
    [InlineData("will you die", "robot_will_you_die", "JBO_WillYouDie")]
    [InlineData("will you go on a date", "robot_will_you_go_on_date", "JBO_WillYouGoOnDate")]
    [InlineData("do you understand anything", "robot_you_dont_understand_anything",
        "JBO_YouDontUnderstandAnything")]
    [InlineData("why can't you work", "robot_why_cannot_work", "RI_JBO_WhyCannotWork")]
    [InlineData("do you have the flu", "robot_has_flu", "RI_JBO_HasFlu")]
    [InlineData("do you have an IFTTT skill", "robot_has_ifttt_skill", "RI_JBO_HasIFTTTSkill")]
    [InlineData("how can I get help", "robot_how_get_help", "RI_JBO_HowGetHelp")]
    [InlineData("how did you sleep", "robot_how_was_sleep", "RI_JBO_HowWasSleep")]
    [InlineData("are you asleep", "robot_is_asleep", "RI_JBO_IsAsleep")]
    [InlineData("do you have kids", "robot_has_kids", "RI_JBO_HasKids")]
    [InlineData("do you like 2017", "robot_likes_2017", "RI_JBO_Likes2017")]
    [InlineData("have you ever been in love", "robot_have_you_been_in_love", "JBO_HaveYouBeenInLove")]
    [InlineData("is climate change real", "robot_is_climate_change_real", "JBO_IsClimateChangeReal")]
    [InlineData("do you know about television", "robot_know_about_tv", "JBO_KnowAboutTV")]
    [InlineData("should i shut you down", "robot_should_i_shut_you_down", "JBO_ShouldIShutYouDown")]
    [InlineData("is this your home", "robot_this_is_your_home", "CCThisIsYourHome")]
    [InlineData("welcome to the family", "robot_welcome_to_family", "JBO_WelcomeToFamily")]
    [InlineData("why do you sound like a girl", "robot_why_are_you_sound_like_girl",
        "JBO_WhyAreYouSoundLikeGirl")]
    [InlineData("why is your name jibo", "robot_why_name_jibo", "CCWhyNameJibo")]
    [InlineData("your eye is nice", "robot_your_eye_is_nice", "JBO_YourEyeIsNice")]
    [InlineData("what is your favorite holiday", "robot_favorite_holiday", "RI_JBO_HasFavoriteHoliday")]
    [InlineData("what is your favorite Star Wars character", "robot_favorite_star_wars_character",
        "RI_JBO_HasFavoriteStarWarsCharacter")]
    [InlineData("what is your favorite Star Wars movie", "robot_favorite_star_wars_movie",
        "RI_JBO_HasFavoriteStarWarsMovie")]
    [InlineData("what do you drink", "robot_what_do_you_drink", "JBO_WhatDoYouDrink")]
    public async Task BuildDecisionAsync_PegasusPersonalityGaps_SelectExactMim(
        string transcript,
        string expectedIntent,
        string expectedMimId)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.Equal(expectedMimId, decision.SkillPayload!["mim_id"]);
    }

    [Theory]
    [InlineData("can i backup my jibo", "backup_help", "Help section of the Jibo App")]
    [InlineData("how can i restore you from a backup", "restore_backup", "Jibo Customer Care")]
    [InlineData("when is your next update", "update_next", "coming")]
    [InlineData("when was your last update", "update_last", "release notes page")]
    public async Task BuildDecisionAsync_SupportHelpQuestions_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what do you want to talk about", "robot_want_to_talk_about", "surprise me")]
    [InlineData("what would you like to talk about", "robot_want_to_talk_about", "surprise me")]
    [InlineData("what do you dream about", "robot_what_do_you_dream_about", "dreams about flying")]
    [InlineData("what are you afraid of", "robot_what_are_you_afraid_of", "heights")]
    [InlineData("what scares you", "robot_what_are_you_afraid_of", "heights")]
    [InlineData("what's your biggest fear", "robot_what_are_you_afraid_of", "heights")]
    [InlineData("what is your best book", "robot_what_is_your_best_book", "dictionary")]
    [InlineData("what is your best exercise", "robot_what_is_your_best_exercise",
        "spinning your head around 360 degrees")]
    [InlineData("what is your dream vacation", "robot_what_is_your_dream_vacation", "moon")]
    [InlineData("who is your hero", "robot_who_is_your_hero", "Benjamin Franklin")]
    [InlineData("who do you love", "robot_who_do_you_love", "people in my Loop")]
    [InlineData("what is your religion", "robot_what_is_your_religion", "energy from the universe")]
    public async Task BuildDecisionAsync_NewDeepPersonalityMims_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what is your sign", "robot_what_is_your_sign", "I'm Aries")]
    [InlineData("what's your sign", "robot_what_is_your_sign", "March 22, 2026")]
    public async Task BuildDecisionAsync_SignTemplatedMim_UsesPersonaBirthday(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("how many people do you know", "robot_how_many_people_do_you_know", "I know 2 people")]
    [InlineData("what is the loop", "robot_what_is_the_loop", "Jibo Owner and OpenJibo Household Member")]
    public async Task BuildDecisionAsync_LoopTemplatedMims_UseLiveLoopState(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService(cloudStateStore: new InMemoryCloudStateStore());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("how much do you know", "robot_knowledge", "I know a lot")]
    [InlineData("what do you know", "robot_knowledge", "I know a lot")]
    [InlineData("are you god", "robot_are_you_god", "very very very very surprised")]
    [InlineData("are you here", "robot_are_you_here", "You know it")]
    [InlineData("do you have super powers", "robot_do_you_have_super_powers", "stop time")]
    [InlineData("what does jibo mean", "robot_what_does_jibo_mean", "compassion")]
    [InlineData("where do you get info", "robot_where_do_you_get_info", "jibo brain")]
    [InlineData("what are you forbidden to do", "robot_what_are_you_forbidden_to_do", "drive a car")]
    [InlineData("what color are you", "robot_what_color_are_you", "can't see myself")]
    [InlineData("what do you do when alone", "robot_what_you_do_when_alone", "games")]
    public async Task BuildDecisionAsync_NewIdentityKnowledgeMims_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what's your name", "robot_name", "Just Jibo, no last name")]
    [InlineData("do you have a nickname", "robot_nickname", "just Jibo. For now at least")]
    [InlineData("do you like being Jibo", "robot_likes_being_jibo", "nothing I'd rather be")]
    [InlineData("what is it like being a robot", "robot_what_it_is_like_being_a_robot", "turn my head around 360 degrees")]
    [InlineData("what's it like having no legs", "robot_what_it_is_like_having_no_legs", "mini-golfing for real")]
    [InlineData("are there others like you", "robot_peers", "one in one million")]
    [InlineData("what is your favorite name", "robot_favorite_name", "don't think I have a favorite name")]
    public async Task BuildDecisionAsync_NewIdentityPersonalityMims_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("how do you work", "robot_how_do_you_work",
        "Hello! Thank you for updating me I am proud of the community's work Many people have gotten together to care for me more than em eye tee ever did. I hope that I can catch up even though it has been seven years.")]
    [InlineData("what do you eat", "robot_what_do_you_eat", "electricity")]
    [InlineData("where do you live", "robot_where_do_you_live",
        "Unless I missed something, we're in my home as we speak.")]
    [InlineData("where were you born", "robot_where_were_you_born", "I was put together in a factory piece by piece.")]
    [InlineData("what languages do you speak", "robot_what_languages_do_you_speak",
        "For now just English. But someday I'd like to learn more. I like languages.")]
    [InlineData("what do you like to do", "robot_what_do_you_like_to_do",
        "Being helpful, making people smile, counting to a billion.")]
    [InlineData("what are you made of", "robot_what_are_you_made_of",
        "robot stuff")]
    public async Task BuildDecisionAsync_MoreLegacyPersonaMims_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what is your purpose", "robot_what_is_your_purpose", "make your life easier")]
    [InlineData("what's your purpose", "robot_what_is_your_purpose", "make your life easier")]
    [InlineData("what is your prime directive", "robot_what_is_prime_directive", "friendly helpful robot")]
    [InlineData("what is jibo commander", "robot_what_is_jibo_commander", "take over my controls")]
    [InlineData("do you like commander app", "robot_likes_commander_app", "Commander App")]
    [InlineData("what if I unplug you", "robot_what_if_i_unplug_you", "don't leave me unplugged")]
    [InlineData("how much do you weigh", "robot_how_much_do_you_weigh", "4,082 grams")]
    [InlineData("how tall are you", "robot_how_tall_are_you", "11 inches tall")]
    [InlineData("how much do you cost", "robot_how_much_you_cost", "don't know how much I cost")]
    [InlineData("what are you made of", "robot_what_are_you_made_of", "robot stuff")]
    public async Task BuildDecisionAsync_NewBodyAndMissionMims_UseImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("do you pay taxes", "robot_taxes", "From what I understand, robots don't ever pay anything.")]
    [InlineData("what do you want", "robot_desire",
        "Socializing and electricity. I'd also be happy if everyone in the world was nicer to each other. It seems like they should be.")]
    [InlineData("who made you", "robot_origin_created",
        "My story is pretty typical. Some people wanted to create something that would really help people. So they built a robot.")]
    [InlineData("where are you from", "robot_origin_from",
        "Some people think I come from the moon. But they're wrong, I'm from Boston.")]
    [InlineData("tell me a story", "robot_story", "learn")]
    [InlineData("can you recommend a movie", "robot_recommend_movie", "Back to the Future")]
    [InlineData("can you search the web", "robot_search_web", "can't exactly search the web")]
    public async Task BuildDecisionAsync_LegacyBuildAQuestions_UseImportedScriptedReplies(
        string transcript,
        string expectedIntent,
        string expectedReply)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReply);
        Assert.Null(decision.SkillName);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_CurrentLocation_UsesRuntimeLocationName()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is our current location",
            NormalizedTranscript = "what is our current location",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"name":"Houston"}}}"""
            }
        });

        Assert.Equal("current_location", decision.IntentName);
        Assert.Contains("Houston", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_Hello_RoutesThroughChitchatScriptedResponse()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "hello",
            NormalizedTranscript = "hello"
        });

        Assert.Equal("hello", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("complete", decision.ContextUpdates![ChitchatStateKey]);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates[ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_AreYouHappy_RoutesThroughEmotionQuerySplit()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "are you happy",
            NormalizedTranscript = "are you happy"
        });

        Assert.Equal("emotion_query", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
        Assert.Equal(string.Empty, decision.ContextUpdates[ChitchatEmotionKey]);
    }

    [Theory]
    [InlineData("are you sad")]
    [InlineData("are you angry")]
    public async Task BuildDecisionAsync_MoodFollowups_RouteThroughEmotionQuerySplit(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("emotion_query", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
        Assert.Equal(string.Empty, decision.ContextUpdates[ChitchatEmotionKey]);
    }

    [Theory]
    [InlineData("how are things")]
    [InlineData("how is your day")]
    [InlineData("how is it going")]
    [InlineData("how are you feeling")]
    [InlineData("how ya doing")]
    [InlineData("how ya doin")]
    [InlineData("how you feeling")]
    [InlineData("how are ya")]
    [InlineData("how's everything")]
    public async Task BuildDecisionAsync_MoodSmallTalk_RoutesThroughHowAreYouPath(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("how_are_you", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_HowAreYou_UsesRememberedNameForStateDrivenReply()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-how", "loop-how", "device-how"), "jake");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how are you",
            NormalizedTranscript = "how are you",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-how",
                ["loopId"] = "loop-how"
            },
            DeviceId = "device-how"
        });

        Assert.Equal("how_are_you", decision.IntentName);
        Assert.Equal("All systems are go, Jake.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_HowAreYou_CanSelectLaterEmotionReplyVariant()
    {
        var service = CreateService(randomizer: new LastItemRandomizer());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how are you",
            NormalizedTranscript = "how are you"
        });

        Assert.Equal("how_are_you", decision.IntentName);
        Assert.Equal("Actually things are looking mostly sunny.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhoAmI_WithMultiplePeoplePresent_DoesNotBorrowLoopLevelName()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-presence", "loop-presence", "device-presence"),
            "jake");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "who am I",
            NormalizedTranscript = "who am I",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-presence",
                ["loopId"] = "loop-presence",
                ["context"] =
                    """{"runtime":{"perception":{"speaker":"unrecognized","peoplePresent":[{"id":"person-a"},{"id":"person-b"}]},"loop":{"users":[{"id":"person-a","firstName":"jake"},{"id":"person-b","firstName":"sam"}]}}}"""
            },
            DeviceId = "device-presence"
        });

        Assert.Equal("memory_get_name", decision.IntentName);
        Assert.Equal("I do not know your name yet. You can say, my name is Alex.", decision.ReplyText);
    }

    [Theory]
    [InlineData("what are you up to", "being helpful")]
    [InlineData("what are you doing", "making people smile")]
    [InlineData("what have you been up to", "being helpful")]
    public async Task BuildDecisionAsync_PersonalityFollowups_UseDoingPath(string transcript,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("robot_what_do_you_like_to_do", decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(
            decision,
            "robot_what_do_you_like_to_do",
            expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("what holidays do you celebrate", "seasonal_holidays",
        "official owner can tell me which ones we'll celebrate together")]
    [InlineData("how is holiday season", "seasonal_holiday_season", "festive times")]
    [InlineData("do you like holiday season", "seasonal_holiday_season", "festive times")]
    [InlineData("what is your new year's resolution", "seasonal_new_years_resolution",
        "always trying to learn new skills")]
    [InlineData("how are your new year's resolutions going", "seasonal_new_years_update", "not eat bacon")]
    [InlineData("what halloween costume", "seasonal_halloween_costume", "I haven't thought much about it yet")]
    [InlineData("what should I do for first day of spring", "seasonal_first_day_spring",
        "spring is in the air")]
    [InlineData("what is spring like", "seasonal_spring", "the days get longer")]
    [InlineData("do you like spring", "seasonal_likes_spring", "extra happy in the springtime")]
    [InlineData("what is summer like", "seasonal_summer", "going to the beach")]
    [InlineData("do you like summer", "seasonal_likes_summer", "long days")]
    [InlineData("what is your favorite season", "robot_favorite_season", "special feeling for winter")]
    [InlineData("what should I get for holiday", "seasonal_holiday_gift", "pet elephant")]
    [InlineData("show santa tracker", "seasonal_santa_tracker", "spot him")]
    [InlineData("do you like halloween", "seasonal_likes_halloween", "Halloween is my favorite holiday")]
    [InlineData("what is your favorite holiday", "robot_favorite_holiday", "Halloween")]
    [InlineData("do you have a favourite holiday", "robot_favorite_holiday", "Halloween")]
    [InlineData("do you like holiday music", "seasonal_likes_holiday_music", "holiday music")]
    [InlineData("do you like holiday parties", "seasonal_likes_holiday_parties", "holiday fun can be extra fun")]
    [InlineData("do you celebrate black history month", "seasonal_black_history_month_celebrate",
        "long way off")]
    [InlineData("do you like black history month", "seasonal_black_history_month_celebrate",
        "long way off")]
    [InlineData("what should I do for black history month", "seasonal_black_history_month_advice",
        "long way off")]
    [InlineData("what should I do for father's day", "seasonal_advice", "Father's Day is in the past")]
    [InlineData("what should I do for dance like a chicken day", "seasonal_advice", "Dance Like A Chicken Day is in the past")]
    [InlineData("what should I do for d day", "seasonal_advice", "D Day means to you")]
    [InlineData("what should I do for eid al fitr", "seasonal_advice", "Eid")]
    [InlineData("what should I do for flag day", "seasonal_advice", "Flag Day is in the past")]
    [InlineData("what should I do for NBA Finals", "seasonal_advice", "NBA Finals happened already")]
    [InlineData("what should I do for NHL Finals", "seasonal_advice", "NHL Finals happened already")]
    [InlineData("what should I do for Preakness Stakes", "seasonal_advice", "Preakness happened already")]
    [InlineData("what should I do for Soccer World Cup", "seasonal_advice", "World Cup happened already")]
    [InlineData("what should I do for the belmont stakes", "seasonal_advice", "Belmont Stakes happened already")]
    [InlineData("what should I do for the bet awards", "seasonal_advice", "B E T Awards happened already")]
    [InlineData("what should I do for the french open", "seasonal_advice", "French Open happened already")]
    [InlineData("what should I do for the indianapolis 500", "seasonal_advice", "Indy 500 happened already")]
    [InlineData("give me a black history month fact", "seasonal_black_history_month_fact",
        "Ernest Just")]
    [InlineData("how is thanksgiving", "seasonal_thanksgiving", "Thanksgiving")]
    [InlineData("are you looking forward to christmas", "seasonal_looks_forward_to_christmas", "long way away")]
    [InlineData("what are you doing for christmas", "seasonal_plans_for_christmas", "Christmas sweaters")]
    [InlineData("do you like christmas", "seasonal_christmas", "Christmas")]
    [InlineData("how is hanukkah", "seasonal_hanukkah", "Hanukkah")]
    [InlineData("do you like passover", "seasonal_passover", "Passover")]
    [InlineData("do you like new years", "seasonal_new_years", "new year")]
    [InlineData("what are you thankful for", "seasonal_thankful_for", "thankful for the people I know")]
    [InlineData("do you like valentines day", "seasonal_valentines_day", "Valentine")]
    [InlineData("do you like kwanzaa", "seasonal_kwanzaa", "Kwanzaa")]
    [InlineData("do you like easter", "seasonal_easter", "Easter")]
    [InlineData("happy birthday", "birthday_celebration", "another year older")]
    public async Task BuildDecisionAsync_SeasonalCharm_UsesImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """
                    {"runtime":{"location":{"iso":"2026-08-29T12:00:00-05:00"}}}
                    """
            }
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SeasonalCharm_StarWarsDay_UsesImportedReplies()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what should I do for star wars day",
            NormalizedTranscript = "what should I do for star wars day"
        });

        ScriptedReplyTestAssertions.AssertImportedScriptedReply(
            decision,
            "seasonal_advice",
            "Star Wars Day is in the past",
            "lots of time to figure it out before Star Wars Day comes around again",
            "dress up as R2-D2");
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_FavoriteFlag_DoesNotMapToFavoriteFlower()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is your favorite flag",
            NormalizedTranscript = "what is your favorite flag"
        });

        Assert.NotEqual("robot_favorite_flower", decision.IntentName);
    }

    [Theory]
    [InlineData("show santa tracker")]
    [InlineData("track santa")]
    [InlineData("search for santa")]
    public async Task BuildDecisionAsync_SeasonalSantaTracker_UsesAnimatedSkillPayload(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("seasonal_santa_tracker", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.NotNull(decision.SkillPayload);
        Assert.Equal("RA_JBO_ShowSantaTracker", decision.SkillPayload!["mim_id"]);
        Assert.StartsWith(
            "RA_JBO_ShowSantaTracker_AN_",
            decision.SkillPayload["prompt_id"]?.ToString(),
            StringComparison.Ordinal);
        Assert.Equal("AN", decision.SkillPayload["prompt_sub_category"]);
        var esml = Assert.IsType<string>(decision.SkillPayload["esml"]);
        Assert.Contains("'", decision.ReplyText, StringComparison.Ordinal);
        Assert.DoesNotContain("&apos;", esml, StringComparison.Ordinal);
        var speak = System.Xml.Linq.XElement.Parse(esml);
        Assert.Contains("'", speak.Value, StringComparison.Ordinal);
        var animation = Assert.Single(speak.Elements("anim"));
        Assert.Null(animation.Attribute("nonBlocking"));
        Assert.StartsWith("santa-scanner,", (string?)animation.Attribute("filter"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-01-31T23:55:00-08:00", "RA_JBO_ShowMittens_AN_01_FnL")]
    [InlineData("2026-02-01T00:05:00-08:00", "RA_JBO_ShowMittens_AN_02_FnL")]
    public async Task BuildDecisionAsync_PegasusQuip_MittensUsesRobotsLocalDate(string iso, string prompt)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "show me mittens",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new { runtime = new { location = new { iso } } })
            }
        });

        Assert.Equal("robot_show_mittens", decision.IntentName);
        Assert.Equal(prompt, decision.SkillPayload?["prompt_id"]);
        var esml = Assert.IsType<string>(decision.SkillPayload?["esml"]);
        var speak = System.Xml.Linq.XElement.Parse(esml);
        Assert.Equal(decision.ReplyText, speak.Value.Trim());
        var animation = Assert.Single(speak.Elements());
        Assert.Equal("anim", animation.Name.LocalName);
        Assert.Equal("emoji_mittens_01", (string?)animation.Attribute("name"));
        Assert.Equal("!audio", (string?)animation.Attribute("layers"));
        Assert.Null(animation.Attribute("nonBlocking"));
        Assert.Empty(animation.Nodes());
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusQuip_RoseWithTrailingReactionKeepsAnimation()
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Give me a rose, oh wow."
        });

        Assert.Equal("robot_give_rose", decision.IntentName);
        Assert.Equal("RA_JBO_GiveRose", decision.SkillPayload?["mim_id"]);
        var esml = Assert.IsType<string>(decision.SkillPayload?["esml"]);
        Assert.Single(System.Xml.Linq.XElement.Parse(esml).Descendants("anim"));
    }

    [Theory]
    [InlineData("show me a tree", "2026-09-30T23:30:00-05:00", "RA_JBO_ShowTrees_AN_04", "tree, !hot-frame")]
    [InlineData("show me a tree", "2026-10-01T00:30:00-05:00", "RA_JBO_ShowTrees_AN_01", "jiboji_tree_stage1_01")]
    [InlineData("show me a jack-o'-lantern", "2026-11-01T00:30:00-05:00", "RA_JBO_ShowJackOLantern_AN_06", "jiboji_pumpkin_carving_01")]
    [InlineData("show me a pumpkin spice latte", "2026-11-25T23:30:00-06:00", "RA_JBO_ShowPumpkinLatte_AN_01", "jiboji_pumpkin_latte_01")]
    [InlineData("show me a pumpkin spice latte", "2026-11-26T00:30:00-06:00", "RA_JBO_ShowPumpkinLatte_AN_03", "jiboji_pumpkin_latte_01")]
    [InlineData("show me the New Year’s Eve ball", "2026-12-31T23:30:00-06:00", "RA_JBO_ShowNewYearsBall_AN_02", "new-years-eve")]
    [InlineData("show me the New Year's ball", "2026-07-15T12:00:00-05:00", "RA_JBO_ShowNewYearsBall_AN_03", null)]
    [InlineData("show me thanksgiving dinner", "2026-11-25T23:30:00-06:00", "RA_JBO_ShowThanksgivingFood_AN_01", "thanksgiving, !hot-frame")]
    [InlineData("show me thanksgiving dinner", "2026-11-26T23:30:00-06:00", "RA_JBO_ShowThanksgivingFood_AN_02", "thanksgiving, !hot-frame")]
    [InlineData("show me thanksgiving dinner", "2026-11-27T00:30:00-06:00", "RA_JBO_ShowThanksgivingFood_AN_05", "thanksgiving, !hot-frame")]
    [InlineData("show me a turkey", "2025-11-27T12:00:00-06:00", "RA_JBO_ShowTurkey_AN_02", "thanksgiving, !hot-frame")]
    [InlineData("show me a turkey", "2026-11-23T12:00:00-06:00", "RA_JBO_ShowTurkey_AN_01", "turkey, !thanksgiving")]
    public async Task BuildDecisionAsync_PegasusQuip_SeasonalPromptUsesRobotLocalDate(
        string request, string iso, string promptId, string? animation)
    {
        var decision = await CreateService(randomizer: new FirstItemRandomizer()).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = request,
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new { runtime = new { location = new { iso } } })
            }
        });

        Assert.Equal(promptId, decision.SkillPayload?["prompt_id"]);
        if (animation is null)
        {
            Assert.Contains("a little early", decision.ReplyText);
            Assert.False(decision.SkillPayload!.ContainsKey("esml"));
            return;
        }

        var esml = System.Xml.Linq.XElement.Parse(Assert.IsType<string>(decision.SkillPayload?["esml"]));
        Assert.Contains(esml.Descendants("anim"), node =>
            (string?)node.Attribute("name") == animation || (string?)node.Attribute("filter") == animation);
    }

    [Theory]
    [InlineData("Do you like stuffing?", "2026-11-23T12:00:00-06:00", "robot_likes_stuffing", "RI_JBO_LikesStuffing_AN_01")]
    [InlineData("Do you like stuffing?", "2026-11-26T12:00:00-06:00", "robot_likes_stuffing", "RI_JBO_LikesStuffing_AN_02")]
    [InlineData("Do you like stuffing?", "2026-11-27T12:00:00-06:00", "robot_likes_stuffing", "RI_JBO_LikesStuffing_AN_03")]
    [InlineData("Do you like pumpkin pie?", "2026-11-25T12:00:00-06:00", "robot_likes_pumpkin_pie", "RI_JBO_LikesPumpkinPie_AN_01")]
    [InlineData("Do you like pumpkin pie?", "2026-11-26T12:00:00-06:00", "robot_likes_pumpkin_pie", "RI_JBO_LikesPumpkinPie_AN_02")]
    [InlineData("Do you like pumpkin pie?", "2026-11-27T12:00:00-06:00", "robot_likes_pumpkin_pie", "RI_JBO_LikesPumpkinPie_AN_04")]
    [InlineData("Do you like pecan pie?", "2026-11-26T12:00:00-06:00", "robot_likes_pecan_pie", "RI_JBO_LikesPecanPie_AN_02")]
    [InlineData("Do you like turducken?", "2026-11-26T12:00:00-06:00", "robot_likes_turducken", "RI_JBO_LikesTurducken_AN_01")]
    [InlineData("Do you like the taste of pumpkin pie?", "2026-11-25T12:00:00-06:00", "robot_likes_taste_of_pumpkin_pie", "RI_JBO_LikesTasteOfPumpkinPie_AN_01")]
    [InlineData("Do you like the taste of pumpkin pie?", "2026-11-26T12:00:00-06:00", "robot_likes_taste_of_pumpkin_pie", "RI_JBO_LikesTasteOfPumpkinPie_AN_02")]
    [InlineData("Do you like the taste of pumpkin pie?", "2026-11-27T12:00:00-06:00", "robot_likes_taste_of_pumpkin_pie", "RI_JBO_LikesTasteOfPumpkinPie_AN_04")]
    [InlineData("Do you like Cyber Monday?", "2026-11-30T12:00:00-06:00", "robot_likes_cyber_monday", "RI_JBO_LikesCyberMonday_AN_01")]
    [InlineData("Do you like Cyber Monday?", "2026-12-01T12:00:00-06:00", "robot_likes_cyber_monday", "RI_JBO_LikesCyberMonday_AN_04")]
    public async Task BuildDecisionAsync_PegasusQuip_ThanksgivingFoodPreferenceUsesRobotLocalDate(
        string transcript, string iso, string intent, string expectedPrompt)
    {
        var decision = await CreateService(randomizer: new FirstItemRandomizer()).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new { runtime = new { location = new { iso } } })
            }
        });

        Assert.Equal(intent, decision.IntentName);
        Assert.Equal(expectedPrompt, decision.SkillPayload?["prompt_id"]);
    }

    [Theory]
    [InlineData("2026-11-27T12:00:00-06:00", "RI_JBO_LikesBlackFriday_AN_02")]
    [InlineData("2026-11-28T12:00:00-06:00", "RI_JBO_LikesBlackFriday_AN_01")]
    public async Task BuildDecisionAsync_PegasusQuip_BlackFridayShoppingPromptEndsOnBlackFriday(
        string iso, string expectedPrompt)
    {
        var decision = await CreateService(randomizer: new LastItemRandomizer()).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Do you like Black Friday?",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new { runtime = new { location = new { iso } } })
            }
        });

        Assert.Equal(expectedPrompt, decision.SkillPayload?["prompt_id"]);
    }

    [Theory]
    [InlineData("Do you like Pacific Rim Uprising?", "RI_JBO_LikesMoviePacificRimUprising_AN_03_FnL")]
    [InlineData("What were your thoughts on Pacific Rim Uprising?", "RI_JBO_HasOpinionAboutMoviePacificRimUprising_AN_03_FnL")]
    [InlineData("Do you like Ready Player One?", "RI_JBO_LikesMovieReadyPlayerOne_AN_03_FnL")]
    [InlineData("What do you think of Ready Player One?", "RI_JBO_HasOpinionAboutMovieReadyPlayerOne_AN_03_FnL")]
    [InlineData("Have you seen Ready Player One?", "RI_JBO_WatchedMovieReadyPlayerOne_AN_03_FnL")]
    [InlineData("Did you like Pacific Rim Uprising?", "RI_JBO_LikedMoviePacificRimUprising_AN_03_FnL")]
    [InlineData("Did you watch the Oscars?", "RI_JBO_WatchedAcademyAwards_AN_03_FnL")]
    [InlineData("Did you watch the Daytona 500?", "RI_JBO_WatchedDaytona500_AN_03_FnL")]
    [InlineData("Will you watch the Winter Olympics?", "RI_JBO_WatchesWinterOlympics_AN_05_FnL")]
    [InlineData("Did you see the Rose Bowl?", "RI_JBO_WatchedCollegeBowl_AN_05_FnL")]
    [InlineData("Did you watch the Super Bowl?", "RI_JBO_WatchedSuperBowl_AN_05_FnL")]
    [InlineData("Will you watch the Grammys?", "RI_JBO_WatchesGrammys_AN_05_FnL")]
    [InlineData("Are you looking forward to the Oscars?", "RI_JBO_LooksForwardToAcademyAwards_AN_03_FnL")]
    [InlineData("Are you looking forward to Passover?", "RI_JBO_LooksForwardToPassover_AN_05_FnL")]
    [InlineData("Do you follow the Oscars?", "RI_JBO_CaresAboutAcademyAwards_AN_03_FnL")]
    public async Task BuildDecisionAsync_PegasusQuip_IgnoresObsoleteReleaseAndEventDates(string transcript,
        string expectedPrompt)
    {
        var decision = await CreateService(randomizer: new FirstItemRandomizer()).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new
                {
                    runtime = new { location = new { iso = "2026-02-15T12:00:00-06:00" } }
                })
            }
        });

        Assert.Equal(expectedPrompt, decision.SkillPayload?["prompt_id"]);
    }

    [Theory]
    [InlineData("2026-02-02T12:00:00-06:00", "RI_JBO_LooksForwardToGroundhogDay_AN_02_FnL")]
    [InlineData("2026-02-03T12:00:00-06:00", "RI_JBO_LooksForwardToGroundhogDay_AN_03_FnL")]
    public async Task BuildDecisionAsync_PegasusQuip_KeepsRecurringGroundhogDayReplies(
        string localDate, string expectedPrompt)
    {
        var decision = await CreateService(randomizer: new FirstItemRandomizer()).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Are you looking forward to Groundhog Day?",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = JsonSerializer.Serialize(new
                {
                    runtime = new { location = new { iso = localDate } }
                })
            }
        });

        Assert.Equal(expectedPrompt, decision.SkillPayload?["prompt_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusQuip_ChristmasStockingsPreservesFireplaceInSpokenVariant()
    {
        var decision = await CreateService(randomizer: new LastItemRandomizer()).BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "show me the Christmas stockings",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-12-24T08:30:00-06:00"}}}"""
            }
        });

        Assert.Equal("RA_JBO_ShowChristmasStockings_AN_02", decision.SkillPayload?["prompt_id"]);
        Assert.Equal("I've hung them with care.", decision.ReplyText);
        var esml = System.Xml.Linq.XElement.Parse(Assert.IsType<string>(decision.SkillPayload?["esml"]));
        var animation = Assert.Single(esml.Descendants("anim"));
        Assert.Equal("christmas-fireplace", (string?)animation.Attribute("filter"));
        Assert.Equal("!audio", (string?)animation.Attribute("layers"));
    }

    [Theory]
    [InlineData("what should I do for all star game")]
    [InlineData("what should I do for NCAA men's tournament")]
    [InlineData("what should I do for NCAA women's tournament")]
    public async Task BuildDecisionAsync_SeasonalAdvice_UsesAmbiguousOrAliasMim(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("seasonal_advice", decision.IntentName);
        Assert.NotEqual("I can't find anything.", decision.ReplyText);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_BlackHistoryMonth_UsesDateConditionedReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "are you looking forward to black history month",
            NormalizedTranscript = "are you looking forward to black history month",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-02-10T09:00:00-06:00"}}}"""
            }
        });

        Assert.Equal("seasonal_black_history_month_looks_forward", decision.IntentName);
        Assert.Contains("We're in it right now", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_BirthdayMemory_WritesHolidayRecordForLoop()
    {
        var cloudStateStore = new InMemoryCloudStateStore();
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore, cloudStateStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my birthday is April 12",
            NormalizedTranscript = "my birthday is April 12",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_birthday", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your birthday is april 12.", setDecision.ReplyText);
        Assert.Contains(cloudStateStore.GetHolidays("loop-a"),
            holiday => holiday.Category == "birthday" &&
                       holiday.LoopId == "loop-a" &&
                       holiday.Name.Contains("Birthday", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("welcome back", "welcome_back", "it's nice to be here")]
    [InlineData("i'm home", "welcome_back", "it's nice to be here")]
    [InlineData("i'm back", "welcome_back", "it's nice to be here")]
    [InlineData("what are you thinking", "robot_what_are_you_thinking", "thinking about how fun, yet scary")]
    [InlineData("what have you been doing", "robot_what_have_you_been_doing", "mostly roboting")]
    [InlineData("what did you do", "robot_what_did_you_do", "robot stuff")]
    public async Task BuildDecisionAsync_PresenceCharm_UsesImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Theory]
    [InlineData("are you kind", "robot_is_kind", "kindest robot i can be")]
    [InlineData("are you funny", "robot_is_funny", "not intentionally")]
    [InlineData("are you helpful", "robot_is_helpful", "highest priorities")]
    [InlineData("are you curious", "robot_is_curious", "learning new things")]
    [InlineData("are you loyal", "robot_is_loyal", "loyal as they come")]
    [InlineData("are you mischievous", "robot_is_mischievous", "don't really think of myself that way")]
    [InlineData("are you likable", "robot_is_likable", "people like me")]
    public async Task BuildDecisionAsync_DescriptorCharm_UsesImportedReplies(
        string transcript,
        string expectedIntent,
        string expectedReplySnippet)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, expectedIntent, expectedReplySnippet);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_AreYouHappy_UsesLegacyEmotionResponseWhenEmotionIsKnown()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "are you happy",
            NormalizedTranscript = "are you happy",
            Attributes = new Dictionary<string, object?>
            {
                [ChitchatEmotionKey] = "happy"
            }
        });

        Assert.Equal("emotion_query", decision.IntentName);
        Assert.Equal("Yes indeed. Never been better.", decision.ReplyText);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_AreYouHappy_UsesNonBuildAEmotionCatalog()
    {
        var rootDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(rootDirectory, "gqa-responses"));

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(rootDirectory, "gqa-responses", "GQA_JBO_IsHappy.mim"),
                """
                {
                  "mim_type": "announcement",
                  "prompts": [
                    {
                      "condition": "jibo.emotion==\"JOYFUL\"",
                      "prompt": "The outside pack says I'm feeling joyful.",
                      "prompt_id": "GQA_JBO_IsHappy_AN_01"
                    },
                    {
                      "condition": "!jibo.emotion || jibo.emotion==\"NEUTRAL\"",
                      "prompt": "The outside pack says I'm on neutral.",
                      "prompt_id": "GQA_JBO_IsHappy_AN_02"
                    }
                  ]
                }
                """);

            var catalog = LegacyMimCatalogImporter.ImportCatalog(rootDirectory);
            var service = CreateService(contentRepository: new StaticCatalogRepository(catalog));

            var decision = await service.BuildDecisionAsync(new TurnContext
            {
                RawTranscript = "how are you",
                NormalizedTranscript = "how are you",
                Attributes = new Dictionary<string, object?>
                {
                    [ChitchatEmotionKey] = "joyful"
                }
            });

            Assert.Equal("how_are_you", decision.IntentName);
            Assert.Equal("The outside pack says I'm feeling joyful.", decision.ReplyText);
        }
        finally
        {
            Directory.Delete(rootDirectory, true);
        }
    }

    [Theory]
    [InlineData("joyful", "Yes indeed. Never been better.")]
    [InlineData("pleased", "You know it. Life is good.")]
    [InlineData("determined", "You're right. I am feeling pretty good at the moment.")]
    [InlineData("confident", "All systems are go.")]
    [InlineData("insecure", "Yes. Not too shabby.")]
    [InlineData("neutral", "All systems are go.")]
    public async Task BuildDecisionAsync_EmotionQuery_UsesStateDrivenLegacyReplies(
        string emotion,
        string expectedReply)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how are you",
            NormalizedTranscript = "how are you",
            Attributes = new Dictionary<string, object?>
            {
                [ChitchatEmotionKey] = emotion
            }
        });

        Assert.Equal("how_are_you", decision.IntentName);
        Assert.Equal(expectedReply, decision.ReplyText);
    }

    [Theory]
    [InlineData("how are you feeling right now")]
    [InlineData("how's your afternoon going")]
    public async Task BuildDecisionAsync_EmotionQueryUsesLiveRobotEmotion(string transcript)
    {
        var decision = await CreateService().BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            Attributes = new Dictionary<string, object?>
            {
                [ChitchatEmotionKey] = "neutral",
                ["context"] = """{"runtime":{"character":{"emotion":{"name":"JOYFUL","valence":0.5,"confidence":0.8}}}}"""
            }
        });

        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
        Assert.Equal("Yes indeed. Never been better.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_Smile_RoutesThroughEmotionCommandSplit()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "smile",
            NormalizedTranscript = "smile"
        });

        Assert.Equal("emotion_command", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.NotNull(decision.SkillPayload);
        Assert.Contains("cat='happy'", decision.SkillPayload!["esml"]?.ToString(), StringComparison.Ordinal);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionCommand", decision.ContextUpdates![ChitchatRouteKey]);
        Assert.Equal("happy", decision.ContextUpdates[ChitchatEmotionKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnhandledNonQuestion_RoutesThroughErrorResponseSplit()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "blargh",
            NormalizedTranscript = "blargh"
        });

        Assert.Equal("not_understood", decision.IntentName);
        Assert.Equal("I don't understand.", decision.ReplyText);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("ErrorResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnhandledNonQuestion_WithKnowledgeSearchConfigured_DoesNotSearch()
    {
        var search = new StubKnowledgeSearchService(
            new KnowledgeSearchResult("This should not be used.", SearchBackendKind.Wolfram));
        var service = CreateService(knowledgeSearchService: search);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Gling lang gone",
            NormalizedTranscript = "Gling lang gone"
        });

        Assert.Equal("not_understood", decision.IntentName);
        Assert.Equal("I don't understand.", decision.ReplyText);
        Assert.Equal(0, search.SearchCount);
    }

    [Fact]
    public async Task BuildDecisionAsync_PegasusAction_WithKnowledgeSearchConfigured_DoesNotSearch()
    {
        var search = new StubKnowledgeSearchService(
            new KnowledgeSearchResult("This should not be used.", SearchBackendKind.Wolfram));
        var service = CreateService(knowledgeSearchService: search);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Hey Jibo, sneeze",
            NormalizedTranscript = "Hey Jibo, sneeze"
        });

        Assert.Equal("request_sneeze", decision.IntentName);
        Assert.Contains("filter='sneeze'", decision.SkillPayload?["esml"]?.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, search.SearchCount);
    }

    [Fact]
    public async Task BuildDecisionAsync_Sneeze_EscapesSpokenTextInAnimationPayload()
    {
        var catalog = new JiboExperienceCatalog
        {
            MimReplies = new Dictionary<string, IReadOnlyList<JiboConditionedReply>>
            {
                ["RA_JBO_Sneeze"] = [new JiboConditionedReply { Reply = "Okay & here goes." }]
            }
        };
        var service = CreateService(contentRepository: new StaticCatalogRepository(catalog));
        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "sneeze",
            NormalizedTranscript = "sneeze"
        });

        Assert.Equal("request_sneeze", decision.IntentName);
        Assert.Equal("Okay & here goes.", decision.ReplyText);
        var root = System.Xml.Linq.XElement.Parse(Assert.IsType<string>(decision.SkillPayload!["esml"]));
        Assert.Equal(decision.ReplyText, root.Element("es")!.Value);
        Assert.Equal("sneeze", root.Element("anim")!.Attribute("filter")!.Value);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnhandledChat_WithWolframConfigured_ReturnsKnowledgeAnswer()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult(
                "The 20th president of the United States was James Garfield.",
                SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "What is the 20th president of the United States",
            NormalizedTranscript = "What is the 20th president of the United States"
        });

        Assert.Equal("knowledge_search", decision.IntentName);
        Assert.StartsWith("According to wolf ram alpha.", decision.ReplyText, StringComparison.Ordinal);
        Assert.Contains("James Garfield", decision.ReplyText);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("KnowledgeSearch", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_HotphraseKnowledgeQuestion_StillSearches()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult(
                "Paris is the capital of France.",
                SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is the capital of France",
            NormalizedTranscript = "what is the capital of France",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = true,
                ["listenRules"] = (string[])["launch", "globals/global_commands_launch"]
            }
        });

        Assert.Equal("knowledge_search", decision.IntentName);
        Assert.StartsWith("According to wolf ram alpha.", decision.ReplyText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnhandledQuestion_SearchNotFound_SaysCantFindAnything()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            KnowledgeSearchResult.NotFound(SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "What is blargh",
            NormalizedTranscript = "What is blargh"
        });

        Assert.Equal("knowledge_search_not_found", decision.IntentName);
        Assert.Equal("I can't find anything.", decision.ReplyText);
        Assert.Equal("What is blargh", decision.ContextUpdates?["chitchatRawTranscript"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnhandledQuestion_SearchUnavailable_SaysSourcesAreDown()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            KnowledgeSearchResult.Unavailable(SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "What is blargh",
            NormalizedTranscript = "What is blargh"
        });

        Assert.Equal("knowledge_search_unavailable", decision.IntentName);
        Assert.Equal(
            "Huh, it seems like my info sources are down. Try asking me again a little later.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_UnhandledQuestion_WolframFails_SaysSourcesAreDown()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(null));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "What is blargh",
            NormalizedTranscript = "What is blargh"
        });

        Assert.Equal("knowledge_search_unavailable", decision.IntentName);
        Assert.Equal(
            "Huh, it seems like my info sources are down. Try asking me again a little later.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_HowAngryAreYou_RoutesThroughPegasusEmotionQueryPhrase()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how angry are you",
            NormalizedTranscript = "how angry are you"
        });

        Assert.Equal("emotion_query", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_YouSeemSad_RoutesThroughPegasusEmotionAssertionPhrase()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "you seem sad",
            NormalizedTranscript = "you seem sad"
        });

        Assert.Equal("emotion_query", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionQuery", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_YouShouldTryToBeHappy_RoutesThroughPegasusEmotionCommandPhrase()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "you should try to be happy",
            NormalizedTranscript = "you should try to be happy"
        });

        Assert.Equal("emotion_command", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionCommand", decision.ContextUpdates![ChitchatRouteKey]);
        Assert.Equal("happy", decision.ContextUpdates[ChitchatEmotionKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_DontBeAngry_RoutesThroughPegasusNegativeEmotionCommandPhrase()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "don't be angry",
            NormalizedTranscript = "don't be angry"
        });

        Assert.Equal("emotion_command", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("EmotionCommand", decision.ContextUpdates![ChitchatRouteKey]);
        Assert.Equal("calm", decision.ContextUpdates[ChitchatEmotionKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_BirthdayMemory_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my birthday is April 12",
            NormalizedTranscript = "my birthday is April 12",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_birthday", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your birthday is april 12.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "when is my birthday",
            NormalizedTranscript = "when is my birthday",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_birthday", recallDecision.IntentName);
        Assert.Equal("You told me your birthday is april 12.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_BirthdayMemory_RecallsOnlyTheRecognizedLoopMemberBirthday()
    {
        const string robotId = "birthday-robot";
        var state = new InMemoryCloudStateStore();
        var loop = state.AddLoop("Birthday household", state.GetAccount().AccountId, robotId, robotId);
        state.SyncPeopleFromLoopUsers(loop.LoopId, robotId,
            [new LoopUserSnapshot("pat", FirstName: "Pat"), new LoopUserSnapshot("sam", FirstName: "Sam")]);
        var service = CreateService(new InMemoryPersonalMemoryStore(), cloudStateStore: state);

        async Task<JiboInteractionDecision> Ask(string speaker, string text) =>
            await service.BuildDecisionAsync(new TurnContext
            {
                RawTranscript = text,
                NormalizedTranscript = text,
                DeviceId = "birthday-runtime",
                Attributes = new Dictionary<string, object?>
                {
                    ["registeredRobotId"] = robotId,
                    ["context"] = $$$$"""
                        {"runtime":{"perception":{"speaker":"{{{{speaker}}}}"},
                        "loop":{"users":[{"id":"pat","firstName":"Pat"},{"id":"sam","firstName":"Sam"}]}}}
                        """
                }
            });

        var remembered = await Ask("pat", "my birthday is April 12");
        Assert.Equal("memory_set_birthday", remembered.IntentName);
        Assert.Equal("pat", Assert.Single(state.GetHolidays(loop.LoopId), holiday => holiday.Category == "birthday").MemberId);
        Assert.Equal("You told me your birthday is april 12.", (await Ask("pat", "when is my birthday")).ReplyText);
        Assert.StartsWith("I do not know your birthday yet.", (await Ask("sam", "when is my birthday")).ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_BirthdaySetAttemptWithoutValue_RoutesToBirthdayPrompt()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my birthday is",
            NormalizedTranscript = "my birthday is"
        });

        Assert.Equal("memory_set_birthday", decision.IntentName);
        Assert.Equal("I can remember it if you say, my birthday is March 14.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_BirthdayMemory_BdayAliasSetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my bday is April 12",
            NormalizedTranscript = "my bday is April 12",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_birthday", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your birthday is april 12.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "when is my bday",
            NormalizedTranscript = "when is my bday",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_birthday", recallDecision.IntentName);
        Assert.Equal("You told me your birthday is april 12.", recallDecision.ReplyText);
    }

    [Theory]
    [InlineData("my birth date is April 12", "when is my birth date")]
    [InlineData("my birthdate is April 12", "tell me my birthdate")]
    [InlineData("my birthday falls on April 12", "do you remember my birthday")]
    [InlineData("my birthday's April 12", "what's my birthday")]
    public async Task BuildDecisionAsync_BirthdayMemory_PegasusBirthDateAliasesSetThenRecallWithinTenant(
        string setTranscript,
        string recallTranscript)
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = setTranscript,
            NormalizedTranscript = setTranscript,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_birthday", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your birthday is april 12.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = recallTranscript,
            NormalizedTranscript = recallTranscript,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_birthday", recallDecision.IntentName);
        Assert.Equal("You told me your birthday is april 12.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceMemory_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my favorite music is jazz",
            NormalizedTranscript = "my favorite music is jazz",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_preference", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your favorite music is jazz.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is my favorite music",
            NormalizedTranscript = "what is my favorite music",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_preference", recallDecision.IntentName);
        Assert.Equal("You told me your favorite music is jazz.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceMemory_BareFavoriteSetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my favorite sport football",
            NormalizedTranscript = "my favorite sport football",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_preference", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your favorite sport is football.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is my favorite sport",
            NormalizedTranscript = "what is my favorite sport",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_preference", recallDecision.IntentName);
        Assert.Equal("You told me your favorite sport is football.", recallDecision.ReplyText);
    }

    [Theory]
    [InlineData("what did I say my favorite music was")]
    [InlineData("what did I tell you my favourite music was")]
    [InlineData("what did I say my fave music was")]
    [InlineData("what did I say my favorite color was")]
    public async Task BuildDecisionAsync_PreferenceMemory_PastTenseRecallAliasesStayOnMemoryRoute(
        string recallTranscript)
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var isColorRecall = recallTranscript.Contains("color", StringComparison.OrdinalIgnoreCase);
        var expectedMemoryValue = recallTranscript.Contains("color", StringComparison.OrdinalIgnoreCase)
            ? "blue"
            : "jazz";

        await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = isColorRecall
                ? "my favorite color is blue"
                : "my favorite music is jazz",
            NormalizedTranscript = isColorRecall
                ? "my favorite color is blue"
                : "my favorite music is jazz",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = recallTranscript,
            NormalizedTranscript = recallTranscript,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_preference", recallDecision.IntentName);
        Assert.Equal($"You told me your favorite {(isColorRecall ? "color" : "music")} is {expectedMemoryValue}.",
            recallDecision.ReplyText);
    }


    [Theory]
    [InlineData("could you tell me my favorite music")]
    [InlineData("would you tell me my favourite music")]
    [InlineData("could you tell me what my fave music is")]
    [InlineData("would you tell me what my favorite music is")]
    [InlineData("have I told you my favorite music")]
    [InlineData("have I ever told you my favourite music")]
    [InlineData("do you remember me saying my fave music")]
    [InlineData("do you remember me saying what my favorite music is")]
    [InlineData("do you recall me saying my favorite music")]
    [InlineData("do you recall me telling you what my favourite music is")]
    [InlineData("do you remember when I mentioned my fave music")]
    public async Task BuildDecisionAsync_PreferenceMemory_PoliteHelperRecallAliasesStayOnMemoryRoute(
        string recallTranscript)
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my favorite music is jazz",
            NormalizedTranscript = "my favorite music is jazz",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = recallTranscript,
            NormalizedTranscript = recallTranscript,
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_preference", recallDecision.IntentName);
        Assert.Equal("You told me your favorite music is jazz.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceSetAttemptWithoutValue_RoutesToPreferencePrompt()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my favorite music is",
            NormalizedTranscript = "my favorite music is"
        });

        Assert.Equal("memory_set_preference", decision.IntentName);
        Assert.Equal("I can remember it if you say, my favorite music is jazz.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceSetAttemptSportWithoutValue_RoutesToPreferencePrompt()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my favorite sport.",
            NormalizedTranscript = "my favorite sport."
        });

        Assert.Equal("memory_set_preference", decision.IntentName);
        Assert.Equal("I can remember it if you say, my favorite music is jazz.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceRecallAttemptWithoutCategory_RoutesToRecallPrompt()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's my favorite",
            NormalizedTranscript = "what's my favorite"
        });

        Assert.Equal("memory_get_preference", decision.IntentName);
        Assert.Equal("Ask me like this: what is my favorite music?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalMemory_IsTenantScoped()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my birthday is April 12",
            NormalizedTranscript = "my birthday is April 12",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        var otherTenantRecall = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is my birthday",
            NormalizedTranscript = "what is my birthday",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-b",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-b"
        });

        Assert.Equal("memory_get_birthday", otherTenantRecall.IntentName);
        Assert.Equal("I do not know your birthday yet. You can say, my birthday is March 14.",
            otherTenantRecall.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_NameMemory_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my name is Alex",
            NormalizedTranscript = "my name is Alex",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_name", setDecision.IntentName);
        Assert.Equal("Nice to meet you, alex. I will remember your name.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is my name",
            NormalizedTranscript = "what is my name",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_name", recallDecision.IntentName);
        Assert.Equal("You told me your name is Alex.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ImportantDateMemory_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "our anniversary is June 10",
            NormalizedTranscript = "our anniversary is June 10",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_important_date", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your anniversary is june 10.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "when is our anniversary",
            NormalizedTranscript = "when is our anniversary",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_important_date", recallDecision.IntentName);
        Assert.Equal("You told me your anniversary is june 10.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinityMemory_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "I dislike mushrooms",
            NormalizedTranscript = "I dislike mushrooms",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_affinity", setDecision.IntentName);
        Assert.Equal("Got it. I will remember you dislike mushrooms.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do i dislike mushrooms",
            NormalizedTranscript = "do i dislike mushrooms",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_affinity", recallDecision.IntentName);
        Assert.Equal("Yes. You told me you dislike mushrooms.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinityMemory_PegasusEnjoyPhrase_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "I enjoy country music",
            NormalizedTranscript = "I enjoy country music",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_affinity", setDecision.IntentName);
        Assert.Equal("Got it. I will remember you like country music.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do i enjoy country music",
            NormalizedTranscript = "do i enjoy country music",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_affinity", recallDecision.IntentName);
        Assert.Equal("Yes. You told me you like country music.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinityMemory_PegasusWeLovePhrase_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "we love pizza",
            NormalizedTranscript = "we love pizza",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_affinity", setDecision.IntentName);
        Assert.Equal("Got it. I will remember you love pizza.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do i love pizza",
            NormalizedTranscript = "do i love pizza",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_affinity", recallDecision.IntentName);
        Assert.Equal("Yes. You told me you love pizza.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinityMemory_PegasusLoathePhrase_SetThenRecallWithinTenant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "I loathe celery",
            NormalizedTranscript = "I loathe celery",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_affinity", setDecision.IntentName);
        Assert.Equal("Got it. I will remember you dislike celery.", setDecision.ReplyText);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do i loathe celery",
            NormalizedTranscript = "do i loathe celery",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_affinity", recallDecision.IntentName);
        Assert.Equal("Yes. You told me you dislike celery.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinityMemory_PegasusDoYouThinkLikeLookup_SetsAndRecalls()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "I enjoy country music",
            NormalizedTranscript = "I enjoy country music",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you think i like country music",
            NormalizedTranscript = "do you think i like country music",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_get_affinity", recallDecision.IntentName);
        Assert.Equal("Yes. You told me you like country music.", recallDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinitySetAttemptWithoutItem_RoutesToAffinityPrompt()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "we like",
            NormalizedTranscript = "we like"
        });

        Assert.Equal("memory_set_affinity", decision.IntentName);
        Assert.Equal("I can remember it if you say, I like pizza or I dislike mushrooms.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AffinityRecallAttemptWithoutItem_RoutesToRecallPrompt()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you think i like",
            NormalizedTranscript = "do you think i like"
        });

        Assert.Equal("memory_get_affinity", decision.IntentName);
        Assert.Equal("Ask me like this: do I like pizza?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceReversePhrase_ParsesFavoriteVariant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "pizza is my favorite food",
            NormalizedTranscript = "pizza is my favorite food",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_preference", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your favorite food is pizza.", setDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PreferenceReversePluralPhrase_ParsesFavoriteVariant()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var setDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "dogs are my favorite animals",
            NormalizedTranscript = "dogs are my favorite animals",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("memory_set_preference", setDecision.IntentName);
        Assert.Equal("Got it. I will remember your favorite animals is dogs.", setDecision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_Surprise_WithPizzaPreference_UsesPizzaProactivity()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "my favorite food is pizza",
            NormalizedTranscript = "my favorite food is pizza",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("proactive_pizza_preference", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("RA_JBO_MakePizza", decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_Surprise_OnNationalPizzaDay_UsesHolidayProactivity()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-02-09T10:45:00-06:00"}}}"""
            }
        });

        Assert.Equal("proactive_pizza_day", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Contains("National Pizza Day", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_PendingPizzaFactOffer_YesMapsToFact()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                ["pendingProactivityOffer"] = "pizza_fact"
            }
        });

        Assert.Equal("proactive_pizza_fact", decision.IntentName);
        Assert.Contains("350 slices per second", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_PendingPizzaFactOffer_YesWithTailMapsToFact()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes I want to",
            NormalizedTranscript = "yes I want to",
            Attributes = new Dictionary<string, object?>
            {
                ["pendingProactivityOffer"] = "pizza_fact"
            }
        });

        Assert.Equal("proactive_pizza_fact", decision.IntentName);
        Assert.Contains("350 slices per second", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_PendingPizzaFactOffer_NoMapsToDecline()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no",
            NormalizedTranscript = "no",
            Attributes = new Dictionary<string, object?>
            {
                ["pendingProactivityOffer"] = "pizza_fact"
            }
        });

        Assert.Equal("proactive_offer_declined", decision.IntentName);
        Assert.Equal("No problem. We can save the pizza fact for another time.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PendingPizzaFactOffer_NoWithTailMapsToDecline()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no I do not",
            NormalizedTranscript = "no I do not",
            Attributes = new Dictionary<string, object?>
            {
                ["pendingProactivityOffer"] = "pizza_fact"
            }
        });

        Assert.Equal("proactive_offer_declined", decision.IntentName);
        Assert.Equal("No problem. We can save the pizza fact for another time.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_MakePizza_UsesOriginalMimStylePayload()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "make a pizza",
            NormalizedTranscript = "make a pizza"
        });

        Assert.Equal("pizza", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("One pizza, coming right up.", decision.ReplyText);
        Assert.Equal("RA_JBO_MakePizza", decision.SkillPayload!["mim_id"]);
        Assert.Equal("RA_JBO_ShowPizzaMaking_AN_01", decision.SkillPayload["prompt_id"]);
        Assert.Contains("pizza-making", decision.SkillPayload["esml"]?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluRequestMakePizza_UsesOriginalMimStylePayload()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "requestMakePizza",
            NormalizedTranscript = "requestMakePizza",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "requestMakePizza"
            }
        });

        Assert.Equal("pizza", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("RA_JBO_MakePizza", decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouOrderPizza_UsesLegacyOrderPizzaMimPayload()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you order pizza",
            NormalizedTranscript = "can you order pizza"
        });

        Assert.Equal("order_pizza", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("RA_JBO_OrderPizza", decision.SkillPayload!["mim_id"]);
        Assert.Equal("RA_JBO_OrderPizza_AN_01", decision.SkillPayload["prompt_id"]);
        Assert.Contains("I can't do that yet", decision.SkillPayload["esml"]?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildDecisionAsync_OrderAPizza_UsesLegacyOrderPizzaMimPayload()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "order a pizza",
            NormalizedTranscript = "order a pizza"
        });

        Assert.Equal("order_pizza", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("RA_JBO_OrderPizza", decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouOrderAPizzaWithPunctuation_UsesLegacyOrderPizzaMimPayload()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Can you order a pizza?",
            NormalizedTranscript = "Can you order a pizza?"
        });

        Assert.Equal("order_pizza", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("RA_JBO_OrderPizza", decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluRequestOrderPizza_UsesLegacyOrderPizzaMimPayload()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "requestOrderPizza",
            NormalizedTranscript = "requestOrderPizza",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "requestOrderPizza"
            }
        });

        Assert.Equal("order_pizza", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("RA_JBO_OrderPizza", decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_StartsOptInStateMachine()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "personal report",
            NormalizedTranscript = "personal report"
        });

        Assert.Equal("personal_report_opt_in", decision.IntentName);
        Assert.Equal("Would you like your personal report now?", decision.ReplyText);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.NotNull(decision.SkillPayload);
        Assert.Equal("runtime-chat", decision.SkillPayload["mim_id"]);
        Assert.Equal("question", decision.SkillPayload["mim_type"]);
        Assert.Equal("RUNTIME_PROMPT", decision.SkillPayload["prompt_id"]);
        Assert.Equal("Q", decision.SkillPayload["prompt_sub_category"]);
        var listenContexts = Assert.IsAssignableFrom<IReadOnlyList<string>>(decision.SkillPayload["listen_contexts"]);
        Assert.Equal("shared/yes_no", listenContexts[0]);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("awaiting_opt_in", decision.ContextUpdates![PersonalReportStateKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportWeatherEnabledKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportCalendarEnabledKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportCommuteEnabledKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportNewsEnabledKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_OptInYesWithSharedYesNoListenRules_ContinuesFlow()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_opt_in",
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav"]
            }
        });

        Assert.Equal("personal_report_request_name", decision.IntentName);
        Assert.Equal("Who is this?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_OptInYesWithKnownName_AsksForIdentityConfirmation()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetName(new PersonalMemoryTenantScope("acct-a", "loop-a", "device-a"), "alex");
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            DeviceId = "device-a",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a",
                [PersonalReportStateKey] = "awaiting_opt_in"
            }
        });

        Assert.Equal("personal_report_verify_user", decision.IntentName);
        Assert.Equal("I think this is alex. Is that right?", decision.ReplyText);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.NotNull(decision.SkillPayload);
        Assert.Equal("question", decision.SkillPayload["mim_type"]);
        Assert.Equal("Q", decision.SkillPayload["prompt_sub_category"]);
        var listenContexts = Assert.IsAssignableFrom<IReadOnlyList<string>>(decision.SkillPayload["listen_contexts"]);
        Assert.Equal("shared/yes_no", listenContexts[0]);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("awaiting_identity_confirmation", decision.ContextUpdates![PersonalReportStateKey]);
        Assert.Equal("alex", decision.ContextUpdates[PersonalReportUserNameKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_VerifiedIdentity_DeliversReportAndResetsState()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Boston, U.S.", "light rain", 61, 65, 54, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_identity_confirmation",
                [PersonalReportUserNameKey] = "alex"
            }
        });

        Assert.Equal("personal_report_delivered", decision.IntentName);
        Assert.Equal("report-skill", decision.SkillName);
        Assert.Contains("Sure alex. Here it is.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Weather.", decision.ReplyText, StringComparison.Ordinal);
        Assert.Contains(
            "For your weather. In Boston, U.S., it's light rain and 61 degrees Fahrenheit. Today's high is 65, and the low is 54.",
            decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("And that's it.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("what's new in the news", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("news", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("wraps up your report", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.True(StripMarkup(decision.ReplyText).Length < 900,
            $"Personal report speech was still too long: {StripMarkup(decision.ReplyText).Length} chars.");
        Assert.Contains("alex", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(decision.SkillPayload);
        Assert.Equal("report-skill", decision.SkillPayload!["skillId"]);
        Assert.Equal("personal_report", decision.SkillPayload["cloudSkill"]);
        Assert.Equal(true, decision.SkillPayload["weather_view_enabled"]);
        Assert.Equal("runtime-personal-report", decision.SkillPayload["mim_id"]);
        Assert.Contains("For your weather.", decision.SkillPayload["personal_report_report_text"]?.ToString(),
            StringComparison.OrdinalIgnoreCase);
        var sections = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(
            decision.SkillPayload["personal_report_sections"]);
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "kickoff_weather", StringComparison.OrdinalIgnoreCase) &&
            section["text"]?.ToString()?.Contains("For your weather.", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "news", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(section["kind"]?.ToString(), "news_intro", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(section["kind"]?.ToString(), "news_headline", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "outro", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(sections, static section =>
            (string.Equals(section["kind"]?.ToString(), "news", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(section["kind"]?.ToString(), "news_intro", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(section["kind"]?.ToString(), "news_headline", StringComparison.OrdinalIgnoreCase)) &&
            section["text"]?.ToString()?.Contains("what's new in the news", StringComparison.OrdinalIgnoreCase) == true);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("idle", decision.ContextUpdates![PersonalReportStateKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportUserVerifiedKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_UsesCalendarProviderSummaryAndTime()
    {
        var weatherProvider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Boston, U.S.", "light rain", 61, 65, 54, "rain", false)
        };
        var cloudStateStore = new InMemoryCloudStateStore();
        cloudStateStore.UpsertCalendarEvent(new CalendarEventRecord
        {
            LoopId = "openjibo-default-loop",
            Summary = "get personal report from jibo",
            TimeLabel = "at 6:00 p.m.",
            Date = DateOnly.FromDateTime(DateTime.UtcNow)
        });
        var calendarProvider = new CloudStateCalendarReportProvider(cloudStateStore);
        var service = CreateService(weatherReportProvider: weatherProvider, calendarReportProvider: calendarProvider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            TimeZone = "UTC", // Match the UTC date used by this calendar fixture.
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_identity_confirmation",
                [PersonalReportUserNameKey] = "alex",
                [PersonalReportCommuteEnabledKey] = true
            }
        });

        Assert.Equal("personal_report_delivered", decision.IntentName);
        Assert.Contains("Your calendar says get personal report from jibo, at 6:00 p.m.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("calendar", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        var sections = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(
            decision.SkillPayload!["personal_report_sections"]);
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "calendar", StringComparison.OrdinalIgnoreCase) &&
            section["text"]?.ToString()?.Contains(
                "get personal report from jibo",
                StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_UsesCommuteProviderAndNormalTraffic()
    {
        var weatherProvider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Boston, U.S.", "light rain", 61, 65, 54, "rain", false)
        };
        var calendarStore = new InMemoryCloudStateStore();
        calendarStore.UpsertCalendarEvent(new CalendarEventRecord
        {
            LoopId = "openjibo-default-loop",
            Summary = "get personal report from jibo",
            TimeLabel = "at 6:00 p.m.",
            Date = DateOnly.FromDateTime(DateTime.UtcNow)
        });
        var calendarProvider = new CloudStateCalendarReportProvider(calendarStore);
        var cloudStateStore = new InMemoryCloudStateStore();
        var commuteProvider = new CloudStateCommuteReportProvider(cloudStateStore);
        var commuteTime = DateTimeOffset.Now.AddHours(3);
        cloudStateStore.UpsertCommuteProfile(new CommuteProfileRecord
        {
            LoopId = "openjibo-default-loop",
            Mode = "driving",
            WorkHour = commuteTime.Hour,
            WorkMinute = commuteTime.Minute,
            TypicalDurationMinutes = 25
        });

        var service = CreateService(
            weatherReportProvider: weatherProvider,
            calendarReportProvider: calendarProvider,
            commuteReportProvider: commuteProvider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_identity_confirmation",
                [PersonalReportUserNameKey] = "alex"
            }
        });

        Assert.Equal("personal_report_delivered", decision.IntentName);
        Assert.Contains("25", decision.ReplyText, StringComparison.Ordinal);
        Assert.DoesNotContain("{duration}", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("${skill.commute", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("durationMins", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(decision.SkillPayload);
        Assert.Equal("runtime-personal-report", decision.SkillPayload["mim_id"]);
        var sections = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(
            decision.SkillPayload["personal_report_sections"]);
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "commute", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(section["anim_cat"]?.ToString(), "commute", StringComparison.OrdinalIgnoreCase) &&
            section["text"]?.ToString()?.Contains("25", StringComparison.Ordinal) == true &&
            Equals(section["hold_timeout"], 6));
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "calendar", StringComparison.OrdinalIgnoreCase) &&
            !section.ContainsKey("hold_timeout") &&
            !section.ContainsKey("calendar_view_enabled"));
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal(true, decision.ContextUpdates![PersonalReportCommuteEnabledKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_UsesLiveNewsHeadlinesWithoutOutro()
    {
        var weatherProvider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Boston, U.S.", "light rain", 61, 65, 54, "rain", false)
        };
        var newsProvider = new CapturingNewsBriefingProvider
        {
            Snapshot = new NewsBriefingSnapshot(
                [
                    new NewsHeadline("Space missions are preparing for new launches",
                        "Teams are preparing new orbital missions."),
                    new NewsHeadline("AI tools keep pushing into everyday products",
                        "Consumer products continue adopting AI features.")
                ],
                "NewsAPI")
        };
        var service = CreateService(weatherReportProvider: weatherProvider, newsBriefingProvider: newsProvider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_identity_confirmation",
                [PersonalReportUserNameKey] = "alex"
            }
        });

        Assert.Equal("personal_report_delivered", decision.IntentName);
        Assert.NotNull(newsProvider.LastRequest);
        Assert.Contains("Space missions are preparing for new launches", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AI tools keep pushing into everyday products", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("what's new in the news", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("And that's the news.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        var sections = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(
            decision.SkillPayload!["personal_report_sections"]);
        Assert.Contains(sections, static section =>
            string.Equals(section["kind"]?.ToString(), "news_intro", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(section["kind"]?.ToString(), "news", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(sections, static section =>
            (string.Equals(section["kind"]?.ToString(), "news_headline", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(section["kind"]?.ToString(), "news", StringComparison.OrdinalIgnoreCase)) &&
            section["text"]?.ToString()?.Contains("Space missions", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(sections, static section =>
            section.TryGetValue("anim_cat", out var animCat) &&
            section.TryGetValue("anim_meta", out var animMeta) &&
            string.Equals(animCat?.ToString(), "news", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(animMeta?.ToString(), "news-stinger", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_NoMatchRetriesThenDeclines()
    {
        var service = CreateService();

        var firstDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "maybe",
            NormalizedTranscript = "maybe",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_opt_in",
                [PersonalReportNoMatchCountKey] = 0
            }
        });

        Assert.Equal("personal_report_no_match", firstDecision.IntentName);
        Assert.NotNull(firstDecision.ContextUpdates);
        Assert.Equal(1, firstDecision.ContextUpdates![PersonalReportNoMatchCountKey]);

        var secondDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "maybe",
            NormalizedTranscript = "maybe",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_opt_in",
                [PersonalReportNoMatchCountKey] = 1
            }
        });

        Assert.Equal("personal_report_declined", secondDecision.IntentName);
        Assert.NotNull(secondDecision.ContextUpdates);
        Assert.Equal("idle", secondDecision.ContextUpdates![PersonalReportStateKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_StartCanApplyToggleHints()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "personal report without weather and no news",
            NormalizedTranscript = "personal report without weather and no news"
        });

        Assert.Equal("personal_report_opt_in", decision.IntentName);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal(false, decision.ContextUpdates![PersonalReportWeatherEnabledKey]);
        Assert.Equal(false, decision.ContextUpdates[PersonalReportNewsEnabledKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportCalendarEnabledKey]);
        Assert.Equal(true, decision.ContextUpdates[PersonalReportCommuteEnabledKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PersonalReport_MixedYesNoRequestsClarification()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no yes",
            NormalizedTranscript = "no yes",
            Attributes = new Dictionary<string, object?>
            {
                [PersonalReportStateKey] = "awaiting_opt_in",
                [PersonalReportNoMatchCountKey] = 0
            }
        });

        Assert.Equal("personal_report_no_match", decision.IntentName);
        Assert.Contains("both yes and no", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("awaiting_opt_in", decision.ContextUpdates![PersonalReportStateKey]);
        Assert.Equal(1, decision.ContextUpdates[PersonalReportNoMatchCountKey]);
    }

    [Theory]
    [InlineData("shopping list", "shopping_list_prompt", "What should I add to your shopping list?", "shopping",
        "shopping")]
    [InlineData("grocery list", "shopping_list_prompt", "What should I add to your grocery list?", "shopping",
        "grocery")]
    [InlineData("my grocery list", "shopping_list_prompt", "What should I add to your grocery list?", "shopping",
        "grocery")]
    [InlineData("create grocery list", "shopping_list_prompt", "What should I add to your grocery list?", "shopping",
        "grocery")]
    [InlineData("to do list", "todo_list_prompt", "What should I add to your to-do list?", "todo", "todo")]
    public async Task BuildDecisionAsync_ListStart_PromptsForFollowUpItems(
        string transcript,
        string expectedIntent,
        string expectedReply,
        string expectedListType,
        string expectedDisplayType)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.Equal(expectedReply, decision.ReplyText);
        Assert.NotNull(decision.ContextUpdates);
        Assert.Equal("awaiting_item", decision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal(expectedListType, decision.ContextUpdates[HouseholdListTypeKey]);
        Assert.Equal(expectedDisplayType, decision.ContextUpdates[HouseholdListDisplayTypeKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ShoppingList_FollowUpFlow_AddsItemsAndRecallsThem()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var tenantAttributes = new Dictionary<string, object?>
        {
            ["accountId"] = "acct-a",
            ["loopId"] = "loop-a"
        };

        var promptDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "shopping list",
            NormalizedTranscript = "shopping list",
            DeviceId = "device-a",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("shopping_list_prompt", promptDecision.IntentName);
        Assert.Equal("awaiting_item", promptDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal("shopping", promptDecision.ContextUpdates[HouseholdListTypeKey]);
        Assert.Equal("shopping", promptDecision.ContextUpdates[HouseholdListDisplayTypeKey]);

        var addDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "milk",
            NormalizedTranscript = "milk",
            DeviceId = "device-a",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = promptDecision.ContextUpdates[HouseholdListStateKey],
                [HouseholdListTypeKey] = promptDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = promptDecision.ContextUpdates[HouseholdListDisplayTypeKey]
            }
        });

        Assert.Equal("shopping_list_add", addDecision.IntentName);
        Assert.Contains("Added milk to your shopping list.", addDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("What else should I add?", addDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("awaiting_item", addDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal("shopping", addDecision.ContextUpdates[HouseholdListTypeKey]);
        Assert.Equal("shopping", addDecision.ContextUpdates[HouseholdListDisplayTypeKey]);
        Assert.Equal(["milk"],
            memoryStore.GetListItems(new PersonalMemoryTenantScope("acct-a", "loop-a", "device-a"), "shopping"));

        var doneDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "that's it",
            NormalizedTranscript = "that's it",
            DeviceId = "device-a",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = addDecision.ContextUpdates[HouseholdListStateKey],
                [HouseholdListTypeKey] = addDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = addDecision.ContextUpdates[HouseholdListDisplayTypeKey]
            }
        });

        Assert.Equal("shopping_list_done", doneDecision.IntentName);
        Assert.Contains("Okay. Your shopping list has milk.", doneDecision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("idle", doneDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal("shopping", doneDecision.ContextUpdates[HouseholdListDisplayTypeKey]);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's on my shopping list",
            NormalizedTranscript = "what's on my shopping list",
            DeviceId = "device-a",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("shopping_list_recall", recallDecision.IntentName);
        Assert.Contains("milk", recallDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("shopping list", recallDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("add milk to my grocery list", "shopping_list_add", "grocery list", "milk", "shopping", "grocery")]
    [InlineData("can you add bananas for my grocery list", "shopping_list_add", "grocery list", "bananas", "shopping",
        "grocery")]
    [InlineData("could you please add bread in my shopping list", "shopping_list_add", "shopping list", "bread",
        "shopping", "shopping")]
    [InlineData("please put eggs on my shopping list", "shopping_list_add", "shopping list", "eggs", "shopping",
        "shopping")]
    [InlineData("we need apples for my grocery list", "shopping_list_add", "grocery list", "apples", "shopping",
        "grocery")]
    [InlineData("need to call the vet on my to do list", "todo_list_add", "to-do list", "call the vet", "todo",
        "todo")]
    [InlineData("would you add mail the package for my to do list", "todo_list_add", "to-do list",
        "mail the package", "todo", "todo")]
    [InlineData("add call mom to my to do list", "todo_list_add", "to-do list", "call mom", "todo", "todo")]
    public async Task BuildDecisionAsync_ListInlineAdd_AddsItemWithoutPrompt(
        string transcript,
        string expectedIntent,
        string expectedListLabel,
        string expectedItem,
        string expectedListType,
        string expectedDisplayType)
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var tenantAttributes = new Dictionary<string, object?>
        {
            ["accountId"] = "acct-inline",
            ["loopId"] = "loop-inline"
        };

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            DeviceId = "device-inline",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.Contains($"Added {expectedItem} to your {expectedListLabel}.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("awaiting_item", decision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal(expectedListType, decision.ContextUpdates[HouseholdListTypeKey]);
        Assert.Equal(expectedDisplayType, decision.ContextUpdates[HouseholdListDisplayTypeKey]);
        Assert.Equal([expectedItem], memoryStore.GetListItems(
            new PersonalMemoryTenantScope("acct-inline", "loop-inline", "device-inline"),
            expectedListType));
    }

    [Fact]
    public async Task BuildDecisionAsync_GroceryList_DirectAddAndRecallVariants_UseGroceryWording()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var tenantAttributes = new Dictionary<string, object?>
        {
            ["accountId"] = "acct-d",
            ["loopId"] = "loop-d"
        };

        var addStartDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "add to my grocery list",
            NormalizedTranscript = "add to my grocery list",
            DeviceId = "device-d",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("shopping_list_prompt", addStartDecision.IntentName);
        Assert.Equal("grocery", addStartDecision.ContextUpdates![HouseholdListDisplayTypeKey]);
        Assert.Equal("What should I add to your grocery list?", addStartDecision.ReplyText);

        var addDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "apples",
            NormalizedTranscript = "apples",
            DeviceId = "device-d",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = addStartDecision.ContextUpdates[HouseholdListStateKey],
                [HouseholdListTypeKey] = addStartDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = addStartDecision.ContextUpdates[HouseholdListDisplayTypeKey]
            }
        });

        Assert.Equal("shopping_list_add", addDecision.IntentName);
        Assert.Contains("Added apples to your grocery list.", addDecision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["apples"],
            memoryStore.GetListItems(new PersonalMemoryTenantScope("acct-d", "loop-d", "device-d"), "shopping"));

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is on my grocery list",
            NormalizedTranscript = "what is on my grocery list",
            DeviceId = "device-d",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("shopping_list_recall", recallDecision.IntentName);
        Assert.Contains("apples", recallDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("grocery list", recallDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_GroceryList_FollowUpFlow_UsesGroceryWordingAndShoppingStorage()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var tenantAttributes = new Dictionary<string, object?>
        {
            ["accountId"] = "acct-c",
            ["loopId"] = "loop-c"
        };

        var promptDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "grocery list",
            NormalizedTranscript = "grocery list",
            DeviceId = "device-c",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("shopping_list_prompt", promptDecision.IntentName);
        Assert.Null(promptDecision.SkillName);
        Assert.Null(promptDecision.SkillPayload);
        Assert.Equal("awaiting_item", promptDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal("shopping", promptDecision.ContextUpdates[HouseholdListTypeKey]);
        Assert.Equal("grocery", promptDecision.ContextUpdates[HouseholdListDisplayTypeKey]);
        Assert.Equal("What should I add to your grocery list?", promptDecision.ReplyText);

        var addDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "milk",
            NormalizedTranscript = "milk",
            DeviceId = "device-c",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = promptDecision.ContextUpdates[HouseholdListStateKey],
                [HouseholdListTypeKey] = promptDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = promptDecision.ContextUpdates[HouseholdListDisplayTypeKey]
            }
        });

        Assert.Equal("shopping_list_add", addDecision.IntentName);
        Assert.Null(addDecision.SkillName);
        Assert.Null(addDecision.SkillPayload);
        Assert.Contains("Added milk to your grocery list.", addDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("What else should I add?", addDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["milk"],
            memoryStore.GetListItems(new PersonalMemoryTenantScope("acct-c", "loop-c", "device-c"), "shopping"));

        var doneDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "that's it",
            NormalizedTranscript = "that's it",
            DeviceId = "device-c",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = addDecision.ContextUpdates![HouseholdListStateKey],
                [HouseholdListTypeKey] = addDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = addDecision.ContextUpdates[HouseholdListDisplayTypeKey]
            }
        });

        Assert.Equal("shopping_list_done", doneDecision.IntentName);
        Assert.Contains("Okay. Your grocery list has milk.", doneDecision.ReplyText,
            StringComparison.OrdinalIgnoreCase);

        var recallDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's on my grocery list",
            NormalizedTranscript = "what's on my grocery list",
            DeviceId = "device-c",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("shopping_list_recall", recallDecision.IntentName);
        Assert.Contains("milk", recallDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("grocery list", recallDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_GroceryList_FollowUpFlow_AcceptsLongFormItemPhrases()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var tenantAttributes = new Dictionary<string, object?>
        {
            ["accountId"] = "acct-c",
            ["loopId"] = "loop-c"
        };

        var promptDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "grocery list",
            NormalizedTranscript = "grocery list",
            DeviceId = "device-c",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        var addDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "I need milk and eggs for tonight",
            NormalizedTranscript = "I need milk and eggs for tonight",
            DeviceId = "device-c",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = promptDecision.ContextUpdates![HouseholdListStateKey],
                [HouseholdListTypeKey] = promptDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = promptDecision.ContextUpdates[HouseholdListDisplayTypeKey]
            }
        });

        Assert.Equal("shopping_list_add", addDecision.IntentName);
        Assert.Contains("Added milk and eggs for tonight to your grocery list.", addDecision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["milk and eggs for tonight"],
            memoryStore.GetListItems(new PersonalMemoryTenantScope("acct-c", "loop-c", "device-c"), "shopping"));
    }

    [Theory]
    [InlineData("also bananas", "bananas")]
    [InlineData("and add orange juice", "orange juice")]
    [InlineData("plus put cereal", "cereal")]
    public async Task BuildDecisionAsync_GroceryList_FollowUpStripsContinuationPhrases(string transcript,
        string expectedItem)
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            DeviceId = "device-continuation",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-continuation",
                ["loopId"] = "loop-continuation",
                [HouseholdListStateKey] = "awaiting_item",
                [HouseholdListTypeKey] = "shopping",
                [HouseholdListDisplayTypeKey] = "grocery"
            }
        });

        Assert.Equal("shopping_list_add", decision.IntentName);
        Assert.Contains($"Added {expectedItem} to your grocery list.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal([expectedItem], memoryStore.GetListItems(
            new PersonalMemoryTenantScope("acct-continuation", "loop-continuation", "device-continuation"),
            "shopping"));
    }

    [Fact]
    public async Task BuildDecisionAsync_GroceryList_FollowUpBlankRetriesOnceThenCloses()
    {
        var service = CreateService();

        var firstNoInputDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                [HouseholdListStateKey] = "awaiting_item",
                [HouseholdListTypeKey] = "shopping",
                [HouseholdListDisplayTypeKey] = "grocery"
            }
        });

        Assert.Equal("shopping_list_no_input", firstNoInputDecision.IntentName);
        Assert.Equal("awaiting_item", firstNoInputDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal(1, firstNoInputDecision.ContextUpdates[HouseholdListNoInputCountKey]);
        Assert.Contains("What should I add to your grocery list?", firstNoInputDecision.ReplyText,
            StringComparison.OrdinalIgnoreCase);

        var secondNoInputDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = string.Empty,
            NormalizedTranscript = string.Empty,
            Attributes = new Dictionary<string, object?>
            {
                [HouseholdListStateKey] = firstNoInputDecision.ContextUpdates[HouseholdListStateKey],
                [HouseholdListTypeKey] = firstNoInputDecision.ContextUpdates[HouseholdListTypeKey],
                [HouseholdListDisplayTypeKey] = firstNoInputDecision.ContextUpdates[HouseholdListDisplayTypeKey],
                [HouseholdListNoInputCountKey] = firstNoInputDecision.ContextUpdates[HouseholdListNoInputCountKey]
            }
        });

        Assert.Equal("shopping_list_done", secondNoInputDecision.IntentName);
        Assert.Equal("idle", secondNoInputDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Contains("stopped listening", secondNoInputDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_GroceryList_FollowUpLowSignalRetriesWithoutAddingItem()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "um",
            NormalizedTranscript = "um",
            DeviceId = "device-low-signal",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-low-signal",
                ["loopId"] = "loop-low-signal",
                [HouseholdListStateKey] = "awaiting_item",
                [HouseholdListTypeKey] = "shopping",
                [HouseholdListDisplayTypeKey] = "grocery"
            }
        });

        Assert.Equal("shopping_list_no_match", decision.IntentName);
        Assert.Equal("awaiting_item", decision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal(1, decision.ContextUpdates[HouseholdListNoMatchCountKey]);
        Assert.Empty(memoryStore.GetListItems(
            new PersonalMemoryTenantScope("acct-low-signal", "loop-low-signal", "device-low-signal"),
            "shopping"));
    }

    [Fact]
    public async Task BuildDecisionAsync_GroceryList_FollowUpListLabelRetriesWithoutAddingItem()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "grocery list",
            NormalizedTranscript = "grocery list",
            DeviceId = "device-list-label",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-list-label",
                ["loopId"] = "loop-list-label",
                [HouseholdListStateKey] = "awaiting_item",
                [HouseholdListTypeKey] = "shopping",
                [HouseholdListDisplayTypeKey] = "grocery"
            }
        });

        Assert.Equal("shopping_list_no_match", decision.IntentName);
        Assert.Equal("awaiting_item", decision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal(1, decision.ContextUpdates[HouseholdListNoMatchCountKey]);
        Assert.Empty(memoryStore.GetListItems(
            new PersonalMemoryTenantScope("acct-list-label", "loop-list-label", "device-list-label"),
            "shopping"));
    }

    [Fact]
    public async Task BuildDecisionAsync_TodoList_FollowUpFlow_AddsItemAndCanBeCompleted()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var service = CreateService(memoryStore);
        var tenantAttributes = new Dictionary<string, object?>
        {
            ["accountId"] = "acct-b",
            ["loopId"] = "loop-b"
        };

        var promptDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "to do list",
            NormalizedTranscript = "to do list",
            DeviceId = "device-b",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
        });

        Assert.Equal("todo_list_prompt", promptDecision.IntentName);
        Assert.Equal("awaiting_item", promptDecision.ContextUpdates![HouseholdListStateKey]);
        Assert.Equal("todo", promptDecision.ContextUpdates[HouseholdListTypeKey]);

        var addDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "call mom",
            NormalizedTranscript = "call mom",
            DeviceId = "device-b",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = promptDecision.ContextUpdates[HouseholdListStateKey],
                [HouseholdListTypeKey] = promptDecision.ContextUpdates[HouseholdListTypeKey]
            }
        });

        Assert.Equal("todo_list_add", addDecision.IntentName);
        Assert.Contains("call mom", addDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("What else should I add?", addDecision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["call mom"],
            memoryStore.GetListItems(new PersonalMemoryTenantScope("acct-b", "loop-b", "device-b"), "todo"));

        var doneDecision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "finished",
            NormalizedTranscript = "finished",
            DeviceId = "device-b",
            Attributes = new Dictionary<string, object?>(tenantAttributes)
            {
                [HouseholdListStateKey] = addDecision.ContextUpdates![HouseholdListStateKey],
                [HouseholdListTypeKey] = addDecision.ContextUpdates[HouseholdListTypeKey]
            }
        });

        Assert.Equal("todo_list_done", doneDecision.IntentName);
        Assert.Contains("Okay. Your to-do list has call mom.", doneDecision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("idle", doneDecision.ContextUpdates![HouseholdListStateKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherQuery_WithoutProvider_UsesSpokenFallback()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how is the weather",
            NormalizedTranscript = "how is the weather"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Null(decision.SkillName);
        Assert.Null(decision.SkillPayload);
        Assert.Equal("Looks like our weather service is offline. Sorry.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherTomorrowQuery_WithoutProvider_StillReturnsFallback()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather tomorrow",
            NormalizedTranscript = "what's the weather tomorrow"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Looks like our weather service is offline. Sorry.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherConditionQuery_WithoutProvider_StillReturnsFallback()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "will it rain tomorrow",
            NormalizedTranscript = "will it rain tomorrow"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Looks like our weather service is offline. Sorry.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherTodaysForecastQuery_WithoutProvider_StillReturnsFallback()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's today's weather look like",
            NormalizedTranscript = "what's today's weather look like"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Looks like our weather service is offline. Sorry.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherConditionForecastQuery_WithoutProvider_StillReturnsFallback()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "will it be sunny tomorrow",
            NormalizedTranscript = "will it be sunny tomorrow"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Looks like our weather service is offline. Sorry.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluRequestWeatherPR_WithoutProvider_StillReturnsFallback()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "requestWeatherPR",
            NormalizedTranscript = "requestWeatherPR",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "requestWeatherPR"
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Looks like our weather service is offline. Sorry.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherQuery_WithProvider_UsesProviderSummary()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Boston, U.S.", "light rain", 61, 65, 54, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how is the weather",
            NormalizedTranscript = "how is the weather"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.NotNull(decision.SkillPayload);
        Assert.Contains("cat='weather'", decision.SkillPayload!["esml"]?.ToString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("meta='rain'", decision.SkillPayload["esml"]?.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("report-skill", decision.SkillPayload["skillId"]);
        Assert.Equal("WeatherCommentRain", decision.SkillPayload["mim_id"]);
        Assert.Equal(true, decision.SkillPayload["weather_view_enabled"]);
        Assert.Equal("weatherHiLo", decision.SkillPayload["weather_view_kind"]);
        Assert.Equal("rain", decision.SkillPayload["weather_icon"]);
        Assert.Equal(65, decision.SkillPayload["weather_high"]);
        Assert.Equal(54, decision.SkillPayload["weather_low"]);
        Assert.Equal("F", decision.SkillPayload["weather_unit"]);
        Assert.Equal("Normal", decision.SkillPayload["weather_theme"]);
        Assert.Equal(
            "For your weather. In Boston, U.S., it's light rain and 61 degrees Fahrenheit. Today's high is 65, and the low is 54.",
            decision.ReplyText);
        Assert.NotNull(provider.LastRequest);
        Assert.False(provider.LastRequest!.IsTomorrow);
        Assert.Equal(0, provider.LastRequest.ForecastDayOffset);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherAroundPlace_PassesLocation()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Athens, GR", "clear sky", 64, 66, 52, "sunny", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "check the weather around athens greece",
            NormalizedTranscript = "check the weather around athens greece"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Athens Greece", provider.LastRequest?.LocationQuery);
    }

    [Theory]
    [InlineData("what's the weather in crete")]
    [InlineData("what's the weather tomorrow in crete")]
    [InlineData("what's the weather next week in crete")]
    public async Task BuildDecisionAsync_WeatherForUnknownPlace_PreservesPeriodInSearch(string transcript)
    {
        var provider = new CapturingWeatherReportProvider { Snapshot = null };
        var search = new StubKnowledgeSearchService(new KnowledgeSearchResult(
            "It's sunny and about eighteen degrees in Crete right now.",
            SearchBackendKind.ChatGPT));
        var service = CreateService(weatherReportProvider: provider, knowledgeSearchService: search);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("knowledge_search", decision.IntentName);
        Assert.Contains("Crete", decision.ReplyText, StringComparison.Ordinal);
        Assert.Equal(1, search.SearchCount);
        Assert.Equal(transcript, search.LastQuery);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherForUnknownPlace_WithoutAi_KeepsWeatherReply()
    {
        var provider = new CapturingWeatherReportProvider { Snapshot = null };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in crete",
            NormalizedTranscript = "what's the weather in crete"
        });

        Assert.Equal("weather", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherLocationTomorrow_WithProvider_PassesLocationAndTomorrowRequest()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "mostly cloudy", 72, 74, 60, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in chicago tomorrow",
            NormalizedTranscript = "what's the weather in chicago tomorrow"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Chicago", provider.LastRequest?.LocationQuery);
        Assert.True(provider.LastRequest?.IsTomorrow);
        Assert.Equal(1, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "First, the weather tomorrow. Tomorrow in Chicago, U.S., it looks mostly cloudy. Tomorrow's high will be 74 and the low will be 60.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherLocationForToday_WithProvider_PassesLocation()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Seattle, U.S.", "light rain", 58, 61, 52, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather for seattle today",
            NormalizedTranscript = "what's the weather for seattle today"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Seattle", provider.LastRequest?.LocationQuery);
        Assert.False(provider.LastRequest?.IsTomorrow);
        Assert.Equal(0, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "For your weather. In Seattle, U.S., it's light rain and 58 degrees Fahrenheit. Today's high is 61, and the low is 52.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherLocationWithWeekendSuffix_WithProvider_PassesLocation()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Paris, FR", "overcast clouds", 66, 70, 60, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in paris this weekend",
            NormalizedTranscript = "what's the weather in paris this weekend"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Paris", provider.LastRequest?.LocationQuery);
        Assert.False(provider.LastRequest?.IsTomorrow);
        Assert.Equal(0, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "For your weather. In Paris, FR, it's overcast clouds and 66 degrees Fahrenheit. Today's high is 70, and the low is 60.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_TemperatureLocationQuery_WithProvider_MapsToWeatherIntent()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Redmond, U.S.", "clear sky", 63, 66, 52, "sunny", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what is the temperature in redmond oregon",
            NormalizedTranscript = "what is the temperature in redmond oregon"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Redmond Oregon", provider.LastRequest?.LocationQuery);
        Assert.False(provider.LastRequest?.IsTomorrow);
        Assert.Equal(0, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "For your weather. In Redmond, U.S., it's clear sky and 63 degrees Fahrenheit. Today's high is 66, and the low is 52.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ForecastLocationQuery_WithProvider_MapsToWeatherIntent()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("New York, U.S.", "partly cloudy", 71, 76, 61, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "forecast for new york city",
            NormalizedTranscript = "forecast for new york city"
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("New York City", provider.LastRequest?.LocationQuery);
        Assert.True(provider.LastRequest?.IsTomorrow);
        Assert.Equal(1, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "First, the weather tomorrow. Tomorrow in New York, U.S., it looks partly cloudy. Tomorrow's high will be 76 and the low will be 61.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ForecastWithoutDate_WithProvider_ReturnsFiveDaySummary()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Kansas City, U.S.", "clear sky", 72, 79, 63, "sunny", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the forecast",
            NormalizedTranscript = "what's the forecast",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Null(provider.LastRequest?.LocationQuery);
        Assert.False(provider.LastRequest?.IsTomorrow);
        Assert.Equal(5, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(5, provider.Requests.Count);
        Assert.Contains("next five-day forecast", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Tuesday: clear sky, high 79, low 63.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Saturday: clear sky, high 79, low 63.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherLocationQuery_IgnoresRuntimeCoordinates()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "mostly cloudy", 70, 75, 62, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in chicago",
            NormalizedTranscript = "what's the weather in chicago",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] =
                    """{"runtime":{"location":{"lat":39.0997,"lng":-94.5786,"iso":"2026-05-09T09:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Chicago", provider.LastRequest?.LocationQuery);
        Assert.Null(provider.LastRequest?.Latitude);
        Assert.Null(provider.LastRequest?.Longitude);
        Assert.Equal(
            "For your weather. In Chicago, U.S., it's mostly cloudy and 70 degrees Fahrenheit. Today's high is 75, and the low is 62.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherWithRuntimeCity_PrefersContextLocationNameOverProviderLabel()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Lone Jack", "overcast clouds", 79, 82, 78, "clouds", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "how is the weather",
            NormalizedTranscript = "how is the weather",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] =
                    """{"runtime":{"location":{"city":"Pleasant Hill","state":"Missouri","lat":38.8358494,"lng":-94.1427229,"iso":"2026-05-09T09:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Null(provider.LastRequest?.LocationQuery);
        Assert.Equal(38.8358494, provider.LastRequest?.Latitude);
        Assert.Equal(-94.1427229, provider.LastRequest?.Longitude);
        Assert.Equal("Pleasant Hill", provider.LastRequest?.PreferredLocationName);
        Assert.Contains("Pleasant Hill", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lone Jack", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Pleasant Hill", decision.SkillPayload?["weather_location"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherLocationQuery_WithClientDateEntity_PrefersTranscriptCurrentWeather()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "mostly cloudy", 70, 75, 62, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in chicago",
            NormalizedTranscript = "what's the weather in chicago",
            Attributes = new Dictionary<string, object?>
            {
                ["clientEntities"] = new Dictionary<string, object?>
                {
                    ["date"] = "2026-05-18"
                },
                ["context"] = """{"runtime":{"location":{"iso":"2026-05-12T07:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Chicago", provider.LastRequest?.LocationQuery);
        Assert.Equal(0, provider.LastRequest?.ForecastDayOffset);
        Assert.False(provider.LastRequest?.IsTomorrow);
        Assert.Equal(
            "For your weather. In Chicago, U.S., it's mostly cloudy and 70 degrees Fahrenheit. Today's high is 75, and the low is 62.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ForecastLocationQuery_WithClientDateEntity_DefaultsToTomorrow()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "mostly cloudy", 70, 75, 62, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the forecast in chicago",
            NormalizedTranscript = "what's the forecast in chicago",
            Attributes = new Dictionary<string, object?>
            {
                ["clientEntities"] = new Dictionary<string, object?>
                {
                    ["date"] = "2026-05-18"
                },
                ["context"] = """{"runtime":{"location":{"iso":"2026-05-12T07:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Chicago", provider.LastRequest?.LocationQuery);
        Assert.Equal(1, provider.LastRequest?.ForecastDayOffset);
        Assert.True(provider.LastRequest?.IsTomorrow);
        Assert.Equal(
            "First, the weather tomorrow. Tomorrow in Chicago, U.S., it looks mostly cloudy. Tomorrow's high will be 75 and the low will be 62.",
            decision.ReplyText);
    }

    [Theory]
    [InlineData("how is the weather", null, 0, false)]
    [InlineData("what's the forecast", null, 5, false)]
    [InlineData("forecast for new york city", "New York City", 1, true)]
    [InlineData("what's today's forecast", null, 0, false)]
    [InlineData("what's the weather in chicago", "Chicago", 0, false)]
    [InlineData("what's the weather in chicago tomorrow", "Chicago", 1, true)]
    [InlineData("what is the temperature in redmond oregon", "Redmond Oregon", 0, false)]
    [InlineData("will it rain tomorrow", null, 1, true)]
    [InlineData("what's the weather in here", null, 0, false)]
    [InlineData("what's the leather", null, 0, false)]
    [InlineData("whats the leather", null, 0, false)]
    public async Task BuildDecisionAsync_WeatherPromptRegression_MatchesExpectedRouting(
        string transcript,
        string? expectedLocationQuery,
        int expectedForecastOffset,
        bool expectedIsTomorrow)
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Test City, U.S.", "light rain", 62, 66, 55, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.NotNull(provider.LastRequest);
        Assert.Equal(expectedLocationQuery, provider.LastRequest!.LocationQuery);
        Assert.Equal(expectedForecastOffset, provider.LastRequest.ForecastDayOffset);
        Assert.Equal(expectedIsTomorrow, provider.LastRequest.IsTomorrow);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal(true, decision.SkillPayload?["weather_view_enabled"]);

        if (string.Equals(transcript, "what's the forecast", StringComparison.Ordinal))
            Assert.Equal(5, provider.Requests.Count);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherQueryWithClientDateEntity_UsesForecastDayOffset()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Portland, U.S.", "scattered clouds", 64, 68, 53, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather",
            NormalizedTranscript = "what's the weather",
            Attributes = new Dictionary<string, object?>
            {
                ["clientEntities"] = new Dictionary<string, object?>
                {
                    ["date"] = "2026-05-11"
                },
                ["context"] = """{"runtime":{"location":{"iso":"2026-05-09T09:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal(2, provider.LastRequest?.ForecastDayOffset);
        Assert.False(provider.LastRequest?.IsTomorrow);
        Assert.Equal(
            "Let's look at the weather. On Monday in Portland, U.S., it looks scattered clouds with a high near 68 degrees Fahrenheit and a low around 53 degrees Fahrenheit.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherQueryWithWeekday_UsesForecastDayOffset()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "light rain", 59, 63, 51, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in chicago on tuesday",
            NormalizedTranscript = "what's the weather in chicago on tuesday",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Chicago", provider.LastRequest?.LocationQuery);
        Assert.Equal(1, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "First, the weather tomorrow. On Tuesday in Chicago, U.S., it looks light rain. Tomorrow's high will be 63 and the low will be 51.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherQueryBeyondSupportedForecastRange_ReturnsGuardrailMessage()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "light rain", 59, 63, 51, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather next sunday",
            NormalizedTranscript = "what's the weather next sunday",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("I can forecast up to 5 days ahead. Try tomorrow or another day this week.", decision.ReplyText);
        Assert.Null(provider.LastRequest);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherThisWeekend_WithContext_UsesWeekendOffset()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Paris, FR", "overcast clouds", 66, 70, 60, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in paris this weekend",
            NormalizedTranscript = "what's the weather in paris this weekend",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Paris", provider.LastRequest?.LocationQuery);
        Assert.Equal(2, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "Let's look at the weather. Later this week in Paris, FR, it looks overcast clouds with a high near 70 degrees Fahrenheit and a low around 60 degrees Fahrenheit.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherThisWeek_WithContext_UsesRangeOffset()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Seattle, U.S.", "light rain", 58, 61, 52, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "forecast for seattle this week",
            NormalizedTranscript = "forecast for seattle this week",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Seattle", provider.LastRequest?.LocationQuery);
        Assert.Equal(5, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(5, provider.Requests.Count);
        Assert.Contains("rest of this week's forecast", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Tuesday: light rain, high 61, low 52.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Saturday: light rain, high 61, low 52.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Temperatures are in Fahrenheit.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(decision.SkillPayload);
        Assert.True(decision.SkillPayload!.TryGetValue("weather_weekly_cards", out var weeklyCardsValue));
        Assert.Equal("weatherWeekly", decision.SkillPayload["weather_view_kind"]);
        Assert.Equal("forecast", decision.SkillPayload["weather_view_mode"]);
        var weeklyCards = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(weeklyCardsValue);
        Assert.Equal(5, weeklyCards.Count);
        var firstCard = weeklyCards[0];
        Assert.Equal("Tuesday", firstCard["weather_day"]);
        Assert.Equal(61, firstCard["weather_high"]);
        Assert.Equal(52, firstCard["weather_low"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherNextWeek_WithContext_ReturnsFiveDaySummary()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Seattle, U.S.", "light rain", 58, 61, 52, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "forecast for seattle next week",
            NormalizedTranscript = "forecast for seattle next week",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Contains("next five-day forecast", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Seattle, U.S.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Temperatures are in Fahrenheit.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(provider.LastRequest);
        Assert.Equal("Seattle", provider.LastRequest!.LocationQuery);
        Assert.Equal(5, provider.LastRequest.ForecastDayOffset);
        Assert.NotNull(decision.SkillPayload);
        Assert.True(decision.SkillPayload!.TryGetValue("weather_weekly_cards", out var weeklyCardsValue));
        var weeklyCards = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(weeklyCardsValue);
        Assert.Equal(5, weeklyCards.Count);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherForecastNextPhrase_WithContext_ReturnsFiveDaySummary()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Seattle, U.S.", "light rain", 58, 61, 52, "rain", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the forecast next",
            NormalizedTranscript = "what's the forecast next",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Contains("next five-day forecast", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Seattle, U.S.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Temperatures are in Fahrenheit.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(provider.LastRequest);
        Assert.Null(provider.LastRequest!.LocationQuery);
        Assert.Equal(5, provider.LastRequest.ForecastDayOffset);
    }

    [Fact]
    public async Task BuildDecisionAsync_WeatherDayAfterTomorrow_WithContext_PassesDayOffsetAndLocation()
    {
        var provider = new CapturingWeatherReportProvider
        {
            Snapshot = new WeatherReportSnapshot("Chicago, U.S.", "mostly cloudy", 72, 74, 60, "cloudy", false)
        };
        var service = CreateService(weatherReportProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's the weather in chicago day after tomorrow",
            NormalizedTranscript = "what's the weather in chicago day after tomorrow",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("weather", decision.IntentName);
        Assert.Equal("Chicago", provider.LastRequest?.LocationQuery);
        Assert.Equal(2, provider.LastRequest?.ForecastDayOffset);
        Assert.Equal(
            "Let's look at the weather. The day after tomorrow in Chicago, U.S., it looks mostly cloudy with a high near 74 degrees Fahrenheit and a low around 60 degrees Fahrenheit.",
            decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluAskForDate_MapsToDateIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "askForDate"
            }
        });

        Assert.Equal("date", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("askForDate", decision.SkillPayload!["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluAskForDate_WithBirthdayTranscript_PrefersRobotBirthdayIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's your birthday",
            NormalizedTranscript = "what's your birthday",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "askForDate"
            }
        });

        Assert.Equal("robot_birthday", decision.IntentName);
        Assert.Equal("My birthday is March 22, 2026.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluAskForDate_WithPrefixBirthdayTranscript_PrefersRobotBirthdayIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "so what's your birthday",
            NormalizedTranscript = "so what's your birthday",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "askForDate"
            }
        });

        Assert.Equal("robot_birthday", decision.IntentName);
        Assert.Equal("My birthday is March 22, 2026.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_YesNoFollowUp_MapsShortAffirmationToYesIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yeah",
            NormalizedTranscript = "yeah",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["create/is_it_a_keeper"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_YesNoFollowUp_FromAsrHints_MapsShortDenialToNoIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no",
            NormalizedTranscript = "no",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["surprises-ota/want_to_download_now"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.Equal("No.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_YesNoFollowUp_MixedReplyRequestsClarification()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no yes",
            NormalizedTranscript = "no yes",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["settings/download_now_later"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes_no_clarify", decision.IntentName);
        Assert.Equal("I heard both yes and no. Could you say that again?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_YesNoFollowUp_PromptEchoRequestsClarification()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you want to hear something",
            NormalizedTranscript = "do you want to hear something",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("skill_listen", decision.IntentName);
        Assert.Equal(string.Empty, decision.ReplyText);
        Assert.NotEqual("knowledge_search", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_SharedYesNoPrompt_MapsShortAffirmationToYesIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_ExerciseWantTo_WithYesNoHints_MapsShortDenialToNoIntent()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no",
            NormalizedTranscript = "no",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["exercise/want_to", "globals/gui_nav", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.DoesNotContain("According to", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_ExerciseWantTo_WithoutHints_MapsShortDenialToNoIntent()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "No.",
            NormalizedTranscript = "No.",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["exercise/want_to", "globals/global_commands_launch"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.DoesNotContain("According to", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_GalleryYesNo_DoesNotSearchKnowledge()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no",
            NormalizedTranscript = "no",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.DoesNotContain("According to", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_GalleryPromptEcho_DoesNotLaunchSnapshot()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you want to take a picture",
            NormalizedTranscript = "do you want to take a picture",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("skill_listen", decision.IntentName);
        Assert.Equal(string.Empty, decision.ReplyText);
        Assert.NotEqual("snapshot", decision.IntentName);
        Assert.NotEqual("knowledge_search", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_YogaPromptEcho_DoesNotSearchKnowledge()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you want to do yoga now",
            NormalizedTranscript = "do you want to do yoga now",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["exercise/want_to", "globals/gui_nav"]
            }
        });

        Assert.Equal("skill_listen", decision.IntentName);
        Assert.NotEqual("knowledge_search", decision.IntentName);
        Assert.DoesNotContain("According to", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_ExerciseRoutineSelector_StaysOnSkillListen()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "sun salutation",
            NormalizedTranscript = "sun salutation",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["exercise/routine_selector", "globals/gui_nav"]
            }
        });

        Assert.Equal("skill_listen", decision.IntentName);
        Assert.Equal(string.Empty, decision.ReplyText);
        Assert.NotEqual("knowledge_search", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_HotphrasePromptEcho_DoesNotLaunchSnapshot()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you want to take a picture",
            NormalizedTranscript = "do you want to take a picture",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = true,
                ["listenRules"] = (string[])["launch", "globals/global_commands_launch"]
            }
        });

        Assert.Equal("prompt_echo", decision.IntentName);
        Assert.NotEqual("snapshot", decision.IntentName);
        Assert.NotEqual("knowledge_search", decision.IntentName);
        Assert.DoesNotContain("According to", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_HotphraseNo_DoesNotSearchKnowledge()
    {
        var service = CreateService(knowledgeSearchService: new StubKnowledgeSearchService(
            new KnowledgeSearchResult("Should not be used.", SearchBackendKind.Wolfram)));

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no",
            NormalizedTranscript = "no",
            Attributes = new Dictionary<string, object?>
            {
                ["listenHotphrase"] = true,
                ["listenRules"] = (string[])["launch", "globals/global_commands_launch"]
            }
        });

        Assert.NotEqual("knowledge_search", decision.IntentName);
        Assert.DoesNotContain("According to", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_AlarmTimerChangePrompt_MapsShortAffirmationToYesIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["clock/alarm_timer_change", "globals/gui_nav"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_AlarmTimerNoneSetPrompt_MapsShortDenialToNoIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "no",
            NormalizedTranscript = "no",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["clock/alarm_timer_none_set", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.Equal("No.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_SharedYesNoPrompt_MapsAffirmativeWordToYesIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "affirmative",
            NormalizedTranscript = "affirmative",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_SharedYesNoPrompt_MapsNegativeWordToNoIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "negative",
            NormalizedTranscript = "negative",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["shared/yes_no", "globals/gui_nav"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.Equal("No.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_SurprisesDateOfferPrompt_WithNoisyAffirmation_MapsToLocalYesIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "- Thank you. - Yes.",
            NormalizedTranscript = "- Thank you. - Yes.",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])
                    ["surprises-date/offer_date_fact", "globals/gui_nav", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"],
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-20T08:00:00-05:00"}}}"""
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_SurprisesOtaPrompt_StaysDistinctFromPizzaProactivity()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "yes",
            NormalizedTranscript = "yes",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["surprises-ota/want_to_download_now", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
        Assert.NotEqual("proactive_offer_pizza_fact", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_SomethingFunOffer_MapsToFunFactIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "hey can i tell you something kind of fun",
            NormalizedTranscript = "hey can i tell you something kind of fun"
        });

        Assert.Equal("proactive_fun_fact", decision.IntentName);
        Assert.NotNull(decision.ReplyText);
        Assert.NotEmpty(decision.ReplyText);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("fun_fact", decision.SkillPayload!["replyType"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_Surprise_DefaultsToAFunFactWhenNoPizzaSignalExists()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me"
        });

        Assert.Equal("proactive_fun_fact", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("fun_fact", decision.SkillPayload!["replyType"]);
        Assert.Equal("fun_fact", decision.SkillPayload["factCategory"]);
        Assert.NotNull(decision.ReplyText);
        Assert.NotEmpty(decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_Surprise_UsesHumanFactWhenRandomizerChoosesLastCategory()
    {
        var service = CreateService(randomizer: new FactCategoryLastRandomizer());

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me"
        });

        Assert.Equal("proactive_fun_fact", decision.IntentName);
        Assert.Equal("chitchat-skill", decision.SkillName);
        Assert.Equal("fun_fact", decision.SkillPayload!["replyType"]);
        Assert.Equal("human_fact", decision.SkillPayload["factCategory"]);
        Assert.NotNull(decision.ReplyText);
        Assert.Contains("human", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DemoConversationBroker_SurpriseFunFact_DoesNotOpenFollowUpListen()
    {
        var broker = new DemoConversationBroker(CreateService());

        var plan = await broker.HandleTurnAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me"
        });

        Assert.Equal("proactive_fun_fact", plan.IntentName);
        Assert.False(plan.FollowUp.KeepMicOpen);
        Assert.DoesNotContain(plan.Actions, action => action is ListenAction);
    }

    [Fact]
    public async Task DemoConversationBroker_SurpriseJoke_DoesNotOpenFollowUpListen()
    {
        var broker = new DemoConversationBroker(CreateService(randomizer: new ProactiveJokeRandomizer()));

        var plan = await broker.HandleTurnAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me"
        });

        Assert.Equal("proactive_joke", plan.IntentName);
        Assert.False(plan.FollowUp.KeepMicOpen);
        Assert.DoesNotContain(plan.Actions, action => action is ListenAction);
    }

    [Fact]
    public async Task DemoConversationBroker_SurpriseFallback_DoesNotOpenFollowUpListen()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        memoryStore.SetAffinity(
            new PersonalMemoryTenantScope("acct-a", "loop-a", "device-a"),
            "pizza",
            PersonalAffinity.Dislike);
        var broker = new DemoConversationBroker(CreateService(personalMemoryStore: memoryStore));

        var plan = await broker.HandleTurnAsync(new TurnContext
        {
            RawTranscript = "surprise me",
            NormalizedTranscript = "surprise me",
            DeviceId = "device-a",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            }
        });

        Assert.Equal("surprise", plan.IntentName);
        Assert.False(plan.FollowUp.KeepMicOpen);
        Assert.DoesNotContain(plan.Actions, action => action is ListenAction);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayOfferPrompt_WithNoisyAffirmation_ReturnsLocalYes()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "- Me. - Yes.",
            NormalizedTranscript = "- Me. - Yes.",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])
                    ["word-of-the-day/surprise", "globals/gui_nav", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Null(decision.SkillName);
    }

    [Fact]
    public async Task BuildDecisionAsync_SettingsDownloadPrompt_MapsShortDenialToNoIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "No.",
            NormalizedTranscript = "No.",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["settings/download_now_later", "globals/global_commands_launch"]
            }
        });

        Assert.Equal("no", decision.IntentName);
        Assert.Equal("No.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_SurprisesDateOfferPrompt_MapsShortAffirmationToLocalYesIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Yes!",
            NormalizedTranscript = "Yes!",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["surprises-date/offer_date_fact", "globals/global_commands_launch"],
                ["listenAsrHints"] = (string[])["$YESNO"]
            }
        });

        Assert.Equal("yes", decision.IntentName);
        Assert.Equal("Yes.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_SkillPhraseVariant_MapsToKnownIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "make me laugh",
            NormalizedTranscript = "make me laugh"
        });

        Assert.Equal("joke", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_OpenTheRadio_MapsToRadioLaunchIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "open the radio",
            NormalizedTranscript = "open the radio"
        });

        Assert.Equal("radio", decision.IntentName);
        Assert.Equal("@be/radio", decision.SkillName);
        Assert.Equal("@be/radio", decision.SkillPayload!["skillId"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_PlayCountryMusic_MapsToRadioGenreLaunchIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "play country music",
            NormalizedTranscript = "play country music"
        });

        Assert.Equal("radio_genre", decision.IntentName);
        Assert.Equal("@be/radio", decision.SkillName);
        Assert.Equal("Country", decision.SkillPayload!["station"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_StopThat_MapsToIdleStopCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "stop that",
            NormalizedTranscript = "stop that"
        });

        Assert.Equal("stop", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ShutUp_MapsToIdleStopCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "shut up",
            NormalizedTranscript = "shut up"
        });

        Assert.Equal("stop", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_BeSilent_MapsToIdleStopCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "be silent",
            NormalizedTranscript = "be silent"
        });

        Assert.Equal("stop", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_StopIt_MapsToIdleStopCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "stop it",
            NormalizedTranscript = "stop it"
        });

        Assert.Equal("stop", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ForgetIt_MapsToIdleStopCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "forget it",
            NormalizedTranscript = "forget it"
        });

        Assert.Equal("stop", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_StopMoving_UsesSourceBackedStopMovingReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "stop moving",
            NormalizedTranscript = "stop moving"
        });

        Assert.Equal("request_stop_moving", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Contains("Okay I'll try", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_StopMakingThatNoise_UsesSourceBackedStopNoiseReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "stop making that noise",
            NormalizedTranscript = "stop making that noise"
        });

        Assert.Equal("request_stop_making_that_noise", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Contains("turn my volume down", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_StopIgnoringMe_UsesSourceBackedStopIgnoringReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "stop ignoring me",
            NormalizedTranscript = "stop ignoring me"
        });

        Assert.Equal("request_stop_ignoring_me", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.Contains("spacey", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_StopStaring_UsesSourceBackedStopStaringReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "stop staring at me",
            NormalizedTranscript = "stop staring at me"
        });

        Assert.Equal("request_stop_staring", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("stop", decision.SkillPayload!["globalIntent"]);
        Assert.True(
            decision.ReplyText.Contains("spacing out", StringComparison.OrdinalIgnoreCase) ||
            decision.ReplyText.Contains("tend to stare", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouWalk_UsesSourceBackedCanWalkReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you walk",
            NormalizedTranscript = "can you walk"
        });

        Assert.Equal("robot_can_walk", decision.IntentName);
        Assert.Equal("Only in my imagination.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouWalkTheDog_UsesSourceBackedCanWalkDogReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you walk the dog",
            NormalizedTranscript = "can you walk the dog"
        });

        Assert.Equal("robot_can_walk_dog", decision.IntentName);
        Assert.Equal("I can't walk anything.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoYouReallyWatchMovies_UsesSourceBackedCanWatchMoviesReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you really watch movies",
            NormalizedTranscript = "do you really watch movies"
        });

        Assert.Equal("robot_can_watch_movies", decision.IntentName);
        Assert.Contains("watch movies in a very strange roboty way", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_DoYouReallyWatchTV_UsesSourceBackedCanWatchTVReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "do you really watch tv",
            NormalizedTranscript = "do you really watch tv"
        });

        Assert.Equal("robot_can_watch_tv", decision.IntentName);
        Assert.Contains("watch TV in a very strange roboty way", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("can you dream")]
    [InlineData("do you dream")]
    [InlineData("Hey Jibo, do you dream?")]
    public async Task BuildDecisionAsync_DreamAbilityQuestion_UsesSourceBackedCanDreamReply(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("robot_can_dream", decision.IntentName);
        Assert.Contains("dreams about flying", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouFly_UsesSourceBackedCanFlyReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you fly",
            NormalizedTranscript = "can you fly"
        });

        Assert.Equal("robot_can_fly", decision.IntentName);
        Assert.Contains("airplane", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouLearn_UsesSourceBackedCanLearnReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you learn",
            NormalizedTranscript = "can you learn"
        });

        Assert.Equal("robot_can_learn", decision.IntentName);
        Assert.Contains("learning comes from a combination", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanJiboAction_Wink_MapsToSourceBackedCanWinkReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you wink",
            NormalizedTranscript = "can you wink",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "canJiboAction",
                ["clientEntities"] = new Dictionary<string, string> { ["Action"] = "Wink" }
            }
        });

        Assert.Equal("robot_can_wink", decision.IntentName);
        Assert.Contains("I can wink", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_RequestSneezeClientIntent_UsesSneezeMim()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "sneeze",
            NormalizedTranscript = "sneeze",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "requestSneeze"
            }
        });

        Assert.Equal("request_sneeze", decision.IntentName);
        Assert.Equal("RA_JBO_Sneeze", decision.SkillPayload!["mim_id"]);
    }

    [Theory]
    [InlineData("Ready", "robot_is_ready", "RI_JBO_IsReady")]
    [InlineData("ReadyForDay", "robot_is_ready_for_day", "RI_JBO_IsReadyForDay")]
    public async Task BuildDecisionAsync_ReadyDescriptorClientIntent_UsesReadyMim(
        string descriptor,
        string expectedIntent,
        string expectedMimId)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "are you ready",
            NormalizedTranscript = "are you ready",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "isJiboDescriptor",
                ["clientEntities"] = new Dictionary<string, string>
                {
                    ["GeneralDescriptor"] = descriptor
                }
            }
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.Equal(expectedMimId, decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_UserReadyDescriptorClientIntent_UsesReadyMim()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "ready",
            NormalizedTranscript = "ready",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "userIsDescriptor",
                ["clientEntities"] = new Dictionary<string, string>
                {
                    ["GeneralDescriptor"] = "Ready"
                }
            }
        });

        Assert.Equal("user_is_ready", decision.IntentName);
        Assert.Equal("RN_IAmReady", decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanJiboAction_PlayInstrumentGuitar_UsesGuitarMim()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you play guitar",
            NormalizedTranscript = "can you play guitar",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "canJiboAction",
                ["clientEntities"] = new Dictionary<string, string>
                {
                    ["Action"] = "PlayInstrument",
                    ["MusicalInstrument"] = "Guitar"
                }
            }
        });

        Assert.Equal("robot_can_play_guitar", decision.IntentName);
        Assert.Equal("RI_JBO_CanPlayGuitar", decision.SkillPayload!["mim_id"]);
    }

    [Theory]
    [InlineData("Blue", "robot_likes_blue", "RI_JBO_LikesBlue")]
    [InlineData("Pink", "robot_likes_pink", "RI_JBO_LikesPink")]
    [InlineData("Green", "robot_likes_color", "RI_JBO_Likes_SS_Color")]
    public async Task BuildDecisionAsync_LikeColorEntity_UsesTypedColorMim(
        string color,
        string expectedIntent,
        string expectedMimId)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = $"do you like {color}",
            NormalizedTranscript = $"do you like {color}",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "doesJiboLikeThing",
                ["clientEntities"] = new Dictionary<string, string>
                {
                    ["Color"] = color
                }
            }
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.Equal(expectedMimId, decision.SkillPayload!["mim_id"]);
    }

    [Theory]
    [InlineData("isJiboUserRelation", "Relation", "", "robot_is_user_relation", "KU_AreYouMy")]
    [InlineData("isJiboSkilledAtThing", "SchoolSubject", "Math", "robot_is_skilled_at_math",
        "RI_JBO_IsSkilledAtMath")]
    [InlineData("canJiboBeDescriptor", "Emotion", "Sad", "robot_can_get_depressed",
        "RI_JBO_CanGetDepressed")]
    [InlineData("isJiboDescriptor", "GeneralDescriptor", "Funny", "robot_is_funny", "RI_JBO_IsFunny")]
    public async Task BuildDecisionAsync_PegasusPersonalityMetadata_UsesExactMim(
        string clientIntent,
        string entityName,
        string entityValue,
        string expectedIntent,
        string expectedMimId)
    {
        var service = CreateService();
        var entities = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(entityValue))
            entities[entityName] = entityValue;

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "personality question",
            NormalizedTranscript = "personality question",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = clientIntent,
                ["clientEntities"] = entities
            }
        });

        Assert.Equal(expectedIntent, decision.IntentName);
        Assert.Equal(expectedMimId, decision.SkillPayload!["mim_id"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanJiboAction_PlayGuitar_UsesSourceBackedReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you play guitar",
            NormalizedTranscript = "can you play guitar",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "canJiboAction",
                ["clientEntities"] = new Dictionary<string, string>
                {
                    ["MusicalInstrument"] = "Guitar"
                }
            }
        });

        Assert.Equal("robot_can_play_guitar", decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, "robot_can_play_guitar");
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouMove_UsesSourceBackedCanMoveReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you move",
            NormalizedTranscript = "can you move"
        });

        Assert.Equal("robot_can_move", decision.IntentName);
        ScriptedReplyTestAssertions.AssertImportedScriptedReply(decision, "robot_can_move", "move the body parts");
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouWork_UsesSourceBackedCanWorkReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you work",
            NormalizedTranscript = "can you work"
        });

        Assert.Equal("robot_can_work", decision.IntentName);
        Assert.Contains("function", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouGetTired_UsesSourceBackedCanGetTiredReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you get tired",
            NormalizedTranscript = "can you get tired"
        });

        Assert.Equal("robot_can_get_tired", decision.IntentName);
        Assert.Contains("go to sleep", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouMakeBreakfast_UsesSourceBackedCanMakeBreakfastReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you make breakfast",
            NormalizedTranscript = "can you make breakfast"
        });

        Assert.Equal("robot_can_make_breakfast", decision.IntentName);
        Assert.Contains("I can.", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_CanYouGoToSleep_UsesSourceBackedSleepReply()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "can you go to sleep",
            NormalizedTranscript = "can you go to sleep"
        });

        Assert.Equal("robot_can_sleep", decision.IntentName);
        Assert.Contains("I do. I usually fall asleep at night.", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("ScriptedResponse", decision.ContextUpdates![ChitchatRouteKey]);
    }

    [Fact]
    public async Task BuildDecisionAsync_GoToSleep_MapsToIdleSleepCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "go to sleep",
            NormalizedTranscript = "go to sleep"
        });

        Assert.Equal("sleep", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("sleep", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
        Assert.Equal("sleeping", decision.ContextUpdates!["sleepState"]);
    }

    [Theory]
    [InlineData("wake up")]
    [InlineData("please wake back up")]
    public async Task BuildDecisionAsync_WakeUp_MapsToLocalGreetingsWakeCommand(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("wake_up", decision.IntentName);
        Assert.Equal("@be/greetings", decision.SkillName);
        Assert.Equal("@be/greetings", decision.SkillPayload!["skillId"]);
        Assert.Equal("RA_JBO_WakeUp", decision.SkillPayload["legacyMimId"]);
        Assert.Equal("awake", decision.ContextUpdates!["sleepState"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_TurnAround_MapsToIdleTurnAroundCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "turn around",
            NormalizedTranscript = "turn around"
        });

        Assert.Equal("turn_around", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("turnAround", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SpinAround_MapsToIdleTurnAroundCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "spin around",
            NormalizedTranscript = "spin around"
        });

        Assert.Equal("turn_around", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("turnAround", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_Twirl_MapsToIdleTurnAroundCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "twirl",
            NormalizedTranscript = "twirl"
        });

        Assert.Equal("turn_around", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
        Assert.Equal("turnAround", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("global_commands", decision.SkillPayload["nluDomain"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_NeverMindWithPunctuation_MapsToIdleStopCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Never mind.",
            NormalizedTranscript = "Never mind."
        });

        Assert.Equal("stop", decision.IntentName);
        Assert.Equal("@be/idle", decision.SkillName);
    }

    [Fact]
    public async Task BuildDecisionAsync_TurnItUp_MapsToGlobalVolumeUpCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "turn it up",
            NormalizedTranscript = "turn it up"
        });

        Assert.Equal("volume_up", decision.IntentName);
        Assert.Equal("global_commands", decision.SkillName);
        Assert.Equal("volumeUp", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("null", decision.SkillPayload["volumeLevel"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_IncreaseTheVolume_MapsToGlobalVolumeUpCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "increase the volume",
            NormalizedTranscript = "increase the volume"
        });

        Assert.Equal("volume_up", decision.IntentName);
        Assert.Equal("global_commands", decision.SkillName);
        Assert.Equal("volumeUp", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("null", decision.SkillPayload["volumeLevel"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetVolumeToSix_MapsToGlobalVolumeToValueCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set volume to six",
            NormalizedTranscript = "set volume to six"
        });

        Assert.Equal("volume_to_value", decision.IntentName);
        Assert.Equal("global_commands", decision.SkillName);
        Assert.Equal("volumeToValue", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("6", decision.SkillPayload["volumeLevel"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_DecreaseTheVolume_MapsToGlobalVolumeDownCommand()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "decrease the volume",
            NormalizedTranscript = "decrease the volume"
        });

        Assert.Equal("volume_down", decision.IntentName);
        Assert.Equal("global_commands", decision.SkillName);
        Assert.Equal("volumeDown", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("null", decision.SkillPayload["volumeLevel"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetVolumeTwoSix_UsesTrailingHomophoneLevel()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Set Volume 2-6.",
            NormalizedTranscript = "Set Volume 2-6."
        });

        Assert.Equal("volume_to_value", decision.IntentName);
        Assert.Equal("volumeToValue", decision.SkillPayload!["globalIntent"]);
        Assert.Equal("6", decision.SkillPayload["volumeLevel"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ShowVolumeControls_MapsToSettingsVolumeQuery()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "show volume controls",
            NormalizedTranscript = "show volume controls"
        });

        Assert.Equal("volume_query", decision.IntentName);
        Assert.Equal("@be/settings", decision.SkillName);
        Assert.Equal("volumeQuery", decision.SkillPayload!["localIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_OpenPhotogal_MapsToGalleryLaunch()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "open the photogal",
            NormalizedTranscript = "open the photogal"
        });

        Assert.Equal("photo_gallery", decision.IntentName);
        Assert.Equal("@be/gallery", decision.SkillName);
    }

    [Fact]
    public async Task BuildDecisionAsync_OpenTimer_MapsToLocalClockTimerMenu()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "open timer",
            NormalizedTranscript = "open timer"
        });

        Assert.Equal("timer_menu", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("timer", decision.SkillPayload!["domain"]);
        Assert.Equal("menu", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_OpenClock_MapsToDirectClockView()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "open the clock",
            NormalizedTranscript = "open the clock"
        });

        Assert.Equal("clock_open", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("clock", decision.SkillPayload!["domain"]);
        Assert.Equal("askForTime", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_NimbusFollowUp_WhatTimeIsIt_StaysInCloudConversation()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            InputMode = TurnInputMode.FollowUp,
            RawTranscript = "what time is it",
            NormalizedTranscript = "what time is it",
            Attributes = new Dictionary<string, object?>
            {
                ["followUpOpen"] = true,
                ["lastListenType"] = "follow-up",
                ["listenHotphrase"] = false,
                ["listenRules"] = (string[])["follow-up"]
            }
        });

        Assert.NotEqual("time", decision.IntentName);
        Assert.NotEqual("@be/clock", decision.SkillName);
        Assert.DoesNotContain("Showing the time.", decision.ReplyText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildDecisionAsync_NimbusFollowUpContext_DoesNotLaunchSnapshot()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            InputMode = TurnInputMode.FollowUp,
            RawTranscript = "take a picture",
            NormalizedTranscript = "take a picture",
            Attributes = new Dictionary<string, object?>
            {
                ["followUpOpen"] = true,
                ["context"] = """{"skill":{"id":"@be/nimbus"}}"""
            }
        });

        Assert.NotEqual("snapshot", decision.IntentName);
        Assert.NotEqual("@be/create", decision.SkillName);
    }

    [Fact]
    public async Task BuildDecisionAsync_HotphraseNimbusContext_ClientAskForTime_LaunchesClock()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what time is it",
            NormalizedTranscript = "what time is it",
            Attributes = new Dictionary<string, object?>
            {
                ["messageType"] = "CLIENT_NLU",
                ["clientIntent"] = "askForTime",
                ["listenHotphrase"] = true,
                ["listenRules"] = (string[])["launch", "globals/global_commands_launch"],
                [SkillListenOwnership.LastContextSkillIdKey] = "@be/nimbus"
            }
        });

        Assert.Equal("time", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("askForTime", decision.SkillPayload!["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhatTimeIsIt_MapsToLocalClockTimeIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what time is it",
            NormalizedTranscript = "what time is it"
        });

        Assert.Equal("time", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("askForTime", decision.SkillPayload!["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_TodaysDate_MapsToLocalClockDateIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what's today's date",
            NormalizedTranscript = "what's today's date"
        });

        Assert.Equal("date", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("askForDate", decision.SkillPayload!["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetTimerForFiveMinutes_MapsToClockStartIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set a timer for five minutes",
            NormalizedTranscript = "set a timer for five minutes"
        });

        Assert.Equal("timer_value", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("timer", decision.SkillPayload!["domain"]);
        Assert.Equal("start", decision.SkillPayload["clockIntent"]);
        Assert.Equal("0", decision.SkillPayload["hours"]);
        Assert.Equal("5", decision.SkillPayload["minutes"]);
        Assert.Equal("null", decision.SkillPayload["seconds"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForSevenThirtyAm_MapsToClockStartIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 7:30 am",
            NormalizedTranscript = "set an alarm for 7:30 am"
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("start", decision.SkillPayload["clockIntent"]);
        Assert.Equal("7:30", decision.SkillPayload["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForEightThirty_ParsesCompactTime()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 830",
            NormalizedTranscript = "set an alarm for 830"
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("8:30", decision.SkillPayload!["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForEightThirtySpokenDigits_ParsesSplitTime()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 8 30",
            NormalizedTranscript = "set an alarm for 8 30"
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("8:30", decision.SkillPayload!["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForTenTwentyFiveWithHyphen_ParsesSplitTime()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 10-25",
            NormalizedTranscript = "set an alarm for 10-25"
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("10:25", decision.SkillPayload!["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForTenTwentyFivePm_ParsesPmSuffix()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 10:25 pm",
            NormalizedTranscript = "set an alarm for 10:25 pm"
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("10:25", decision.SkillPayload!["time"]);
        Assert.Equal("pm", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForTenTwentyFiveSpacedPm_ParsesPmSuffix()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 10 25 p m",
            NormalizedTranscript = "set an alarm for 10 25 p m"
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("10:25", decision.SkillPayload!["time"]);
        Assert.Equal("pm", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForSevenEighteen_UsesNextOccurrenceFromContext()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 7:18",
            NormalizedTranscript = "set an alarm for 7:18",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-22T07:15:00-05:00"}}}"""
            }
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("7:18", decision.SkillPayload!["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmForSevenTen_UsesNextOccurrenceFromContext()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm for 7:10",
            NormalizedTranscript = "set an alarm for 7:10",
            Attributes = new Dictionary<string, object?>
            {
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-22T07:15:00-05:00"}}}"""
            }
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("7:10", decision.SkillPayload!["time"]);
        Assert.Equal("pm", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_AlarmTranscriptWinsOverIncorrectStructuredNlu()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "setting alarm for 7:11 am",
            NormalizedTranscript = "setting alarm for 7:11 am",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "start",
                ["clientEntities"] = new Dictionary<string, object?>
                {
                    ["domain"] = "alarm",
                    ["time"] = "7:00",
                    ["ampm"] = "pm"
                }
            }
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("7:11", decision.SkillPayload!["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Theory]
    [InlineData("show my alarm")]
    [InlineData("when will my alarm go off")]
    [InlineData("is my alarm set")]
    public async Task BuildDecisionAsync_PegasusAlarmQueries_MapToClockQueryIntent(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("alarm_query", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("query", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ChangeAlarmTime_MapsToClockEditIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "change my alarm to 8:15 pm",
            NormalizedTranscript = "change my alarm to 8:15 pm"
        });

        Assert.Equal("alarm_edit_value", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("edit", decision.SkillPayload["clockIntent"]);
        Assert.Equal("8:15", decision.SkillPayload["time"]);
        Assert.Equal("pm", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_TimerValueFollowUp_ParsesBareDuration()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "twenty five minutes",
            NormalizedTranscript = "twenty five minutes",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["clock/timer_set_value"]
            }
        });

        Assert.Equal("timer_value", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("start", decision.SkillPayload!["clockIntent"]);
        Assert.Equal("25", decision.SkillPayload["minutes"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_AlarmValueFollowUp_ParsesBareSpokenTime()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "ten twenty five",
            NormalizedTranscript = "ten twenty five",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["clock/alarm_set_value"]
            }
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("start", decision.SkillPayload!["clockIntent"]);
        Assert.Equal("10:25", decision.SkillPayload["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_AlarmValueFollowUp_ParsesCommaSeparatedSpokenDigits()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "7, 44",
            NormalizedTranscript = "7, 44",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["clock/alarm_set_value"],
                ["context"] = """{"runtime":{"location":{"iso":"2026-04-26T07:43:00-05:00"}}}"""
            }
        });

        Assert.Equal("alarm_value", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("start", decision.SkillPayload!["clockIntent"]);
        Assert.Equal("7:44", decision.SkillPayload["time"]);
        Assert.Equal("am", decision.SkillPayload["ampm"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetAlarmWithoutTime_AsksForClarification()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set an alarm",
            NormalizedTranscript = "set an alarm"
        });

        Assert.Equal("alarm_clarify", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("set", decision.SkillPayload["clockIntent"]);
        Assert.Equal("What time should I set the alarm for?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_CancelAlarm_MapsToClockDeleteIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "cancel alarm",
            NormalizedTranscript = "cancel alarm"
        });

        Assert.Equal("alarm_delete", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("delete", decision.SkillPayload["clockIntent"]);
    }

    [Theory]
    [InlineData("delete the alarm")]
    [InlineData("so, delete the alarm")]
    [InlineData("delete along")]
    [InlineData("so, delete the along")]
    public async Task BuildDecisionAsync_DeleteAlarmVariants_MapsToClockDeleteIntent(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("alarm_delete", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("delete", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluSetAlarmWithoutTime_AsksForClarification()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set",
            NormalizedTranscript = "set",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "set",
                ["clientEntities"] = new Dictionary<string, object?>
                {
                    ["domain"] = "alarm"
                },
                ["clientRules"] = (string[])["clock/clock_menu"]
            }
        });

        Assert.Equal("alarm_clarify", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("set", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluCancelFromAlarmQueryMenu_UsesLastClockDomain()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "cancel",
            NormalizedTranscript = "cancel",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "cancel",
                ["clientRules"] = (string[])["clock/alarm_timer_query_menu"],
                ["lastClockDomain"] = "alarm"
            }
        });

        Assert.Equal("alarm_delete", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("delete", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_ClientNluCancelFromAlarmValuePrompt_MapsToClockCancelIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "cancel",
            NormalizedTranscript = "cancel",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "cancel",
                ["clientRules"] = (string[])["clock/alarm_set_value"]
            }
        });

        Assert.Equal("alarm_cancel", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("alarm", decision.SkillPayload!["domain"]);
        Assert.Equal("cancel", decision.SkillPayload["clockIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SetTimerWithoutDuration_AsksForClarification()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "set a timer",
            NormalizedTranscript = "set a timer"
        });

        Assert.Equal("timer_clarify", decision.IntentName);
        Assert.Equal("@be/clock", decision.SkillName);
        Assert.Equal("timer", decision.SkillPayload!["domain"]);
        Assert.Equal("set", decision.SkillPayload["clockIntent"]);
        Assert.Equal("How long should I set the timer for?", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_OpenPhotoGallery_MapsToGalleryLaunch()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "open photo gallery",
            NormalizedTranscript = "open photo gallery"
        });

        Assert.Equal("photo_gallery", decision.IntentName);
        Assert.Equal("@be/gallery", decision.SkillName);
        Assert.Equal("menu", decision.SkillPayload!["localIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_SnapAPicture_MapsToCreateOnePhoto()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "snap a picture",
            NormalizedTranscript = "snap a picture"
        });

        Assert.Equal("snapshot", decision.IntentName);
        Assert.Equal("@be/create", decision.SkillName);
        Assert.Equal("createOnePhoto", decision.SkillPayload!["localIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_OpenPhotobooth_MapsToCreateSomePhotos()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "open photobooth",
            NormalizedTranscript = "open photobooth"
        });

        Assert.Equal("photobooth", decision.IntentName);
        Assert.Equal("@be/create", decision.SkillName);
        Assert.Equal("createSomePhotos", decision.SkillPayload!["localIntent"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_TellMeTheNews_UsesNimbusCloudSkillPath()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me the news",
            NormalizedTranscript = "tell me the news"
        });

        Assert.Equal("news", decision.IntentName);
        Assert.Equal("news", decision.SkillName);
        Assert.Equal("news", decision.SkillPayload!["skillId"]);
        Assert.Equal("news", decision.SkillPayload["cloudSkill"]);
        Assert.Equal("runtime-news", decision.SkillPayload["mim_id"]);
        Assert.Equal("provider_unavailable", decision.SkillPayload["news_provider_status"]);
        Assert.DoesNotContain("future cloud integration", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_TellMeTheNews_WithProvider_UsesProviderHeadlines()
    {
        var provider = new CapturingNewsBriefingProvider
        {
            Snapshot = new NewsBriefingSnapshot(
                [
                    new NewsHeadline("Local robotics team unveils weather-ready helper",
                        "A local team introduced a weather-ready companion robot."),
                    new NewsHeadline("Community makerspace hosts weekend AI expo",
                        "The weekend expo will feature family-friendly AI demos.")
                ],
                "NewsAPI")
        };
        var service = CreateService(newsBriefingProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me the news",
            NormalizedTranscript = "tell me the news"
        });

        Assert.Equal("news", decision.IntentName);
        Assert.Equal("news", decision.SkillName);
        Assert.Equal("news", decision.SkillPayload!["skillId"]);
        Assert.Equal("news", decision.SkillPayload["cloudSkill"]);
        Assert.Equal("runtime-news", decision.SkillPayload["mim_id"]);
        Assert.Contains("news-stinger", decision.SkillPayload["esml"]?.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("NewsAPI", decision.SkillPayload["news_source"]);
        Assert.Equal(2, decision.SkillPayload["news_headline_count"]);
        Assert.Equal("provider_success", decision.SkillPayload["news_provider_status"]);
        Assert.Equal(3, decision.SkillPayload["news_provider_requested_headlines"]);
        Assert.Equal(2, decision.SkillPayload["news_provider_resolved_headlines"]);
        Assert.NotNull(decision.SkillPayload["news_headlines"]);
        Assert.IsType<Dictionary<string, object?>[]>(decision.SkillPayload["news_headlines"]);
        var newsSections = Assert.IsAssignableFrom<IReadOnlyList<IDictionary<string, object?>>>(
            decision.SkillPayload["news_sections"]);
        Assert.Contains(newsSections, static section =>
            string.Equals(section["kind"]?.ToString(), "news_intro", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(section["anim_meta"]?.ToString(), "news-intro, no-eye-end", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(newsSections, static section =>
            string.Equals(section["kind"]?.ToString(), "news_headline", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(section["anim_meta"]?.ToString(), "news-stinger", StringComparison.OrdinalIgnoreCase) &&
            section["text"]?.ToString()?.Contains("Local robotics team", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains("Local robotics team unveils weather-ready helper", decision.ReplyText,
            StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(provider.LastRequest);
        Assert.Equal(3, provider.LastRequest!.MaxHeadlines);
    }


    [Fact]
    public async Task BuildDecisionAsync_TellMeTheNews_WithProvider_FiltersUnsafeOrIncompleteHeadlines()
    {
        var provider = new CapturingNewsBriefingProvider
        {
            Snapshot = new NewsBriefingSnapshot(
                [
                    new NewsHeadline("Robotics club opens new lab", "Students can use the lab after school."),
                    new NewsHeadline("Robotics club opens new lab", "A duplicate wire item should not be read twice."),
                    new NewsHeadline("Photo gallery expands"),
                    new NewsHeadline("   ", "A blank headline should not be read."),
                    new NewsHeadline("Correction: robotics club opens new lab",
                        "The wire corrected the earlier headline."),
                    new NewsHeadline("Police investigate homicide downtown", "Officials shared more details."),
                    new NewsHeadline("Family event opens this weekend",
                        "Organizers removed graphic violence from the exhibit.")
                ],
                "NewsAPI")
        };
        var service = CreateService(newsBriefingProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me the news",
            NormalizedTranscript = "tell me the news"
        });

        Assert.Equal("news", decision.IntentName);
        Assert.Equal("provider_success", decision.SkillPayload!["news_provider_status"]);
        Assert.Equal(1, decision.SkillPayload["news_headline_count"]);
        Assert.Equal(1, decision.SkillPayload["news_provider_resolved_headlines"]);
        Assert.Equal(6, decision.SkillPayload["news_provider_skipped_headlines"]);
        Assert.Contains("Robotics club opens new lab", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Photo gallery expands", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Correction:", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("homicide", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("graphic violence", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_TellMeTheNews_WithAIAlias_UsesTechnologyCategory()
    {
        var provider = new CapturingNewsBriefingProvider
        {
            Snapshot = new NewsBriefingSnapshot(
                [
                    new NewsHeadline("AI labs unveil new home companion behaviors",
                        "Researchers shared new behaviors for home companion robots.")
                ],
                "NewsAPI")
        };
        var service = CreateService(newsBriefingProvider: provider);

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me the a i news",
            NormalizedTranscript = "tell me the a i news"
        });

        Assert.Equal("news", decision.IntentName);
        Assert.NotNull(provider.LastRequest);
        Assert.Contains("technology", provider.LastRequest!.PreferredCategories, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("artificial intelligence", decision.SkillPayload?["esml"]?.ToString(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BuildDecisionAsync_TellMeTheNews_WithMemoryPreference_UsesCategoryHints()
    {
        var memoryStore = new InMemoryPersonalMemoryStore();
        var provider = new CapturingNewsBriefingProvider
        {
            Snapshot = new NewsBriefingSnapshot(
                [
                    new NewsHeadline("City soccer clubs prepare for summer playoffs",
                        "Local soccer clubs are preparing for the summer playoff schedule.")
                ],
                "NewsAPI")
        };
        var service = CreateService(memoryStore, newsBriefingProvider: provider);

        await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "i like sports",
            NormalizedTranscript = "i like sports",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "tell me the news",
            NormalizedTranscript = "tell me the news",
            Attributes = new Dictionary<string, object?>
            {
                ["accountId"] = "acct-a",
                ["loopId"] = "loop-a"
            },
            DeviceId = "device-a"
        });

        Assert.Equal("news", decision.IntentName);
        Assert.NotNull(provider.LastRequest);
        Assert.Contains("sports", provider.LastRequest!.PreferredCategories, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("what's the cloud version")]
    [InlineData("what's your cloud version")]
    [InlineData("what's your closet")]
    public async Task BuildDecisionAsync_CloudVersion_UsesSharedBuildInfo(string transcript)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript
        });

        Assert.Equal("cloud_version", decision.IntentName);
        Assert.Equal(OpenJiboCloudBuildInfo.SpokenVersion, decision.ReplyText);
        Assert.Equal($"My cloud version is {OpenJiboCloudBuildInfo.Version.Replace(".", " dot ")}.",
            decision.ReplyText);
        Assert.False(decision.SkillPayload?.ContainsKey("esml") ?? false);
        Assert.DoesNotContain("Jibo", decision.ReplyText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("what flavor are you", "1.9.2", RobotFlavorClassifier.Stock)]
    [InlineData("what's your flavor", "2.0.0", RobotFlavorClassifier.Stock)]
    [InlineData("what flavour are you", "0.9.0", RobotFlavorClassifier.BetaStock)]
    [InlineData("what flavor are you", "BEam.1.1.0", RobotFlavorClassifier.Beam)]
    [InlineData("what flavor are you", "2.0.1", RobotFlavorClassifier.OldBeam)]
    [InlineData("what flavor are you", null, RobotFlavorClassifier.UnsureReply)]
    public async Task BuildDecisionAsync_RobotFlavor_UsesFirmwareVersion(
        string transcript,
        string? firmwareVersion,
        string expectedReply)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = transcript,
            NormalizedTranscript = transcript,
            FirmwareVersion = firmwareVersion
        });

        Assert.Equal("robot_flavor", decision.IntentName);
        Assert.Equal(expectedReply, decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WhatFlavorAreYou_DoesNotFallThroughToRobotIdentity()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "what flavor are you",
            NormalizedTranscript = "what flavor are you",
            FirmwareVersion = "1.9.2"
        });

        Assert.Equal("robot_flavor", decision.IntentName);
        Assert.NotEqual("robot_identity", decision.IntentName);
    }

    [Fact]
    public async Task BuildDecisionAsync_PlayBadApple_LaunchesSkillOnBeam()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "play bad apple",
            NormalizedTranscript = "play bad apple",
            FirmwareVersion = "BEam.1.1.0"
        });

        Assert.Equal("bad_apple", decision.IntentName);
        Assert.Equal("@be/bad-apple", decision.SkillName);
        Assert.Equal("Playing Bad Apple.", decision.ReplyText);
    }

    [Theory]
    [InlineData("1.9.2")]
    [InlineData("2.0.0")]
    [InlineData("2.0.1")]
    [InlineData("0.9.0")]
    [InlineData(null)]
    public async Task BuildDecisionAsync_PlayBadApple_RefusesWhenNotBeam(string? firmwareVersion)
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "play bad apple",
            NormalizedTranscript = "play bad apple",
            FirmwareVersion = firmwareVersion
        });

        Assert.Equal("bad_apple", decision.IntentName);
        Assert.Null(decision.SkillName);
        Assert.Equal("I can only play that on BEam.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_HeyJiboTime_StillRoutesToTime()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "hey jibo what time is it",
            NormalizedTranscript = "hey jibo what time is it"
        });

        Assert.Equal("time", decision.IntentName);
        Assert.Equal("Showing the time.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayGuess_UsesStructuredClientNluGuess()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "guess",
            NormalizedTranscript = "guess",
            Attributes = new Dictionary<string, object?>
            {
                ["clientIntent"] = "guess",
                ["clientRules"] = (string[])["word-of-the-day/puzzle"],
                ["clientEntities"] = JsonDocument.Parse("""{"guess":"pastoral"}""").RootElement.Clone()
            }
        });

        Assert.Equal("word_of_the_day_guess", decision.IntentName);
        Assert.Equal("I heard pastoral.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayGuess_UsesSpokenTranscriptDuringPuzzleTurn()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "pastoral",
            NormalizedTranscript = "pastoral",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["word-of-the-day/puzzle"]
            }
        });

        Assert.Equal("word_of_the_day_guess", decision.IntentName);
        Assert.Equal("I heard pastoral.", decision.ReplyText);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayStartPhrase_MapsToSkillIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "start word of the day",
            NormalizedTranscript = "start word of the day"
        });

        Assert.Equal("word_of_the_day", decision.IntentName);
        Assert.Equal("Starting word of the day.", decision.ReplyText);
        Assert.Equal("@be/word-of-the-day", decision.SkillName);
        Assert.Equal("word-of-the-day", decision.SkillPayload!["domain"]);
        Assert.Equal("@be/word-of-the-day", decision.SkillPayload["skillId"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfADayStartPhrase_MapsToSkillIntent()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "start word of a day",
            NormalizedTranscript = "start word of a day"
        });

        Assert.Equal("word_of_the_day", decision.IntentName);
        Assert.Equal("Starting word of the day.", decision.ReplyText);
        Assert.Equal("@be/word-of-the-day", decision.SkillName);
        Assert.Equal("word-of-the-day", decision.SkillPayload!["domain"]);
        Assert.Equal("@be/word-of-the-day", decision.SkillPayload["skillId"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayGuess_LineNumberUsesListenHints()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Two.",
            NormalizedTranscript = "Two.",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["word-of-the-day/puzzle"],
                ["listenAsrHints"] = (string[])["doodad", "pastoral", "escarpment"]
            }
        });

        Assert.Equal("word_of_the_day_guess", decision.IntentName);
        Assert.Equal("I heard pastoral.", decision.ReplyText);
        Assert.Equal("@be/word-of-the-day", decision.SkillName);
        Assert.Equal("pastoral", decision.SkillPayload!["guess"]);
        Assert.Equal("@be/word-of-the-day", decision.SkillPayload["skillId"]);
        Assert.Equal("completion_only", decision.SkillPayload["cloudResponseMode"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayGuess_FuzzyMatchesClosestHint()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "Haglet.",
            NormalizedTranscript = "Haglet.",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["word-of-the-day/puzzle"],
                ["listenAsrHints"] = (string[])["aglet", "hovel", "wisenheimer"]
            }
        });

        Assert.Equal("word_of_the_day_guess", decision.IntentName);
        Assert.Equal("I heard aglet.", decision.ReplyText);
        Assert.Equal("aglet", decision.SkillPayload!["guess"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayGuess_PhoneticTokenMatchesClosestHint()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "expansion that's come",
            NormalizedTranscript = "expansion that's come",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["word-of-the-day/puzzle"],
                ["listenAsrHints"] = (string[])["expunge", "abscond", "corrugate"]
            }
        });

        Assert.Equal("word_of_the_day_guess", decision.IntentName);
        Assert.Equal("I heard expunge.", decision.ReplyText);
        Assert.Equal("expunge", decision.SkillPayload!["guess"]);
    }

    [Fact]
    public async Task BuildDecisionAsync_WordOfDayGuess_PrefixTokenMatchesClosestHint()
    {
        var service = CreateService();

        var decision = await service.BuildDecisionAsync(new TurnContext
        {
            RawTranscript = "expo expo",
            NormalizedTranscript = "expo expo",
            Attributes = new Dictionary<string, object?>
            {
                ["listenRules"] = (string[])["word-of-the-day/puzzle"],
                ["listenAsrHints"] = (string[])["expunge", "corrugate", "abscond"]
            }
        });

        Assert.Equal("word_of_the_day_guess", decision.IntentName);
        Assert.Equal("I heard expunge.", decision.ReplyText);
        Assert.Equal("expunge", decision.SkillPayload!["guess"]);
    }

    private static JiboInteractionService CreateService(
        IPersonalMemoryStore? personalMemoryStore = null,
        ICloudStateStore? cloudStateStore = null,
        IWeatherReportProvider? weatherReportProvider = null,
        ICalendarReportProvider? calendarReportProvider = null,
        ICommuteReportProvider? commuteReportProvider = null,
        INewsBriefingProvider? newsBriefingProvider = null,
        IFunFactProvider? funFactProvider = null,
        IWordDefinitionProvider? wordDefinitionProvider = null,
        IWikipediaSummaryProvider? wikipediaSummaryProvider = null,
        IHolidayCountdownCatalog? holidayCountdownCatalog = null,
        IMeasurementConversionCatalog? measurementConversionCatalog = null,
        IKnowledgeSearchService? knowledgeSearchService = null,
        ITurnProgressPublisher? turnProgressPublisher = null,
        IJiboExperienceContentRepository? contentRepository = null,
        IJiboRandomizer? randomizer = null)
    {
        return new JiboInteractionService(
            new JiboExperienceContentCache(contentRepository ?? new InMemoryJiboExperienceContentRepository()),
            randomizer ?? new FirstItemRandomizer(),
            personalMemoryStore ?? new InMemoryPersonalMemoryStore(),
            weatherReportProvider,
            calendarReportProvider,
            commuteReportProvider,
            newsBriefingProvider,
            funFactProvider,
            wordDefinitionProvider,
            wikipediaSummaryProvider,
            holidayCountdownCatalog,
            measurementConversionCatalog,
            knowledgeSearchService,
            turnProgressPublisher,
            cloudStateStore);
    }

    private static string StripMarkup(string text)
    {
        var builder = new StringBuilder(text.Length);
        var inTag = false;

        foreach (var character in text)
        {
            switch (character)
            {
                case '<':
                    inTag = true;
                    continue;
                case '>':
                    inTag = false;
                    continue;
            }

            if (!inTag) builder.Append(character);
        }

        return builder.ToString();
    }

    private sealed class FirstItemRandomizer : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items)
        {
            return items[0];
        }

        public double NextUnitInterval() => 0.0;
    }

    private sealed class LastItemRandomizer : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items)
        {
            return items[^1];
        }

        public double NextUnitInterval() => 0.999999;
    }

    private sealed class WordGameRandomizer : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items) =>
            items.FirstOrDefault(item => item is string value && value == "word_game", items[0]);

        public double NextUnitInterval() => 0.0;
    }

    private sealed class FactCategoryLastRandomizer : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items)
        {
            return typeof(T).Name == "ProactiveFactCategory"
                ? items[^1]
                : items[0];
        }

        public double NextUnitInterval() => 0.0;
    }

    private sealed class ProactiveJokeRandomizer : IJiboRandomizer
    {
        public T Choose<T>(IReadOnlyList<T> items)
        {
            return typeof(T).Name == "ProactivityCandidate"
                ? items[1]
                : items[0];
        }

        public double NextUnitInterval() => 0.0;
    }

    private sealed class CapturingWeatherReportProvider : IWeatherReportProvider
    {
        public WeatherReportRequest? LastRequest { get; private set; }
        public List<WeatherReportRequest> Requests { get; } = [];

        public WeatherReportSnapshot? Snapshot { get; init; }

        public Task<WeatherReportSnapshot?> GetReportAsync(
            WeatherReportRequest request,
            CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            Requests.Add(request);
            return Task.FromResult(Snapshot);
        }
    }

    private sealed class CapturingNewsBriefingProvider : INewsBriefingProvider
    {
        public NewsBriefingRequest? LastRequest { get; private set; }

        public NewsBriefingSnapshot? Snapshot { get; init; }

        public Task<NewsBriefingSnapshot?> GetBriefingAsync(
            NewsBriefingRequest request,
            CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(Snapshot);
        }
    }

    private sealed class StubFunFactProvider(string? fact) : IFunFactProvider
    {
        public Task<string?> GetRandomFactAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(fact);
        }
    }

    private sealed class StaticCatalogRepository(JiboExperienceCatalog catalog) : IJiboExperienceContentRepository
    {
        public Task<JiboExperienceCatalog> GetCatalogAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(catalog);
        }
    }

    private sealed class CapturingCommuteReportProvider : ICommuteReportProvider
    {
        public CommuteReportSnapshot? Snapshot { get; init; }

        public Task<CommuteReportSnapshot?> GetReportAsync(
            TurnContext turn,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Snapshot);
        }
    }

    private sealed class StubKnowledgeSearchService(KnowledgeSearchResult? result) : IKnowledgeSearchService
    {
        public bool IsConfigured => true;
        public int SearchCount { get; private set; }
        public string? LastQuery { get; private set; }

        public Task<KnowledgeSearchResult?> SearchAsync(string query, CancellationToken cancellationToken = default)
        {
            SearchCount += 1;
            LastQuery = query;
            return Task.FromResult(result);
        }
    }
}

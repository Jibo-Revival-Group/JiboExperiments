using Jibo.Cloud.Application.Abstractions;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private static readonly string[] PizzaPreferenceCategories =
    [
        "food",
        "meal",
        "dish",
        "dinner",
        "lunch",
        "snack"
    ];

    private static readonly string[] RobotTriggeredSurpriseKinds = ["fact", "joke"];
    private const string ScriptedSurprise = "proactive_scripted_surprise";
    private const string ShuffleMim = "RA_JBO_Shuffle";
    private static readonly HashSet<string> ShufflePromptIds =
    [
        "RA_JBO_Shuffle_AN_01", "RA_JBO_Shuffle_AN_03", "RA_JBO_Shuffle_AN_08",
        "RA_JBO_Shuffle_AN_10", "RA_JBO_Shuffle_AN_13", "RA_JBO_Shuffle_AN_14",
        "RA_JBO_Shuffle_AN_15", "RA_JBO_Shuffle_AN_16", "RA_JBO_Shuffle_AN_17",
        "RA_JBO_Shuffle_AN_19", "RA_JBO_Shuffle_AN_20", "RA_JBO_Shuffle_AN_21",
        "RA_JBO_Shuffle_AN_22", "RA_JBO_Shuffle_AN_24", "RA_JBO_Shuffle_AN_26",
        "RA_JBO_Shuffle_AN_27", "RA_JBO_Shuffle_AN_28", "RA_JBO_Shuffle_AN_29",
        "RA_JBO_Shuffle_AN_30", "RA_JBO_Shuffle_AN_31", "RA_JBO_Shuffle_AN_32",
        "RA_JBO_Shuffle_AN_39", "RA_JBO_Shuffle_AN_40", "RA_JBO_Shuffle_AN_42",
        "RA_JBO_Shuffle_AN_43", "RA_JBO_Shuffle_AN_44", "RA_JBO_Shuffle_AN_45",
        "RA_JBO_Shuffle_AN_49", "RA_JBO_Shuffle_AN_50", "RA_JBO_Shuffle_AN_51",
        "RA_JBO_Shuffle_AN_53", "RA_JBO_Shuffle_AN_54", "RA_JBO_Shuffle_AN_57",
        "RA_JBO_Shuffle_AN_58", "RA_JBO_Shuffle_AN_61", "RA_JBO_Shuffle_AN_64",
        "RA_JBO_Shuffle_AN_66", "RA_JBO_Shuffle_AN_67", "RA_JBO_Shuffle_AN_68",
        "RA_JBO_Shuffle_AN_69", "RA_JBO_Shuffle_AN_72", "RA_JBO_Shuffle_AN_73",
        "RA_JBO_Shuffle_AN_74", "RA_JBO_Shuffle_AN_78", "RA_JBO_Shuffle_AN_80",
        "RA_JBO_Shuffle_AN_81", "RA_JBO_Shuffle_AN_83", "RA_JBO_Shuffle_AN_87",
        "RA_JBO_Shuffle_AN_89", "RA_JBO_Shuffle_AN_93", "RA_JBO_Shuffle_AN_94",
        "RA_JBO_Shuffle_AN_96", "RA_JBO_Shuffle_AN_98", "RA_JBO_Shuffle_AN_100",
        "RA_JBO_Shuffle_AN_101", "RA_JBO_Shuffle_AN_103", "RA_JBO_Shuffle_AN_105",
        "RA_JBO_Shuffle_AN_106", "RA_JBO_Shuffle_AN_107", "RA_JBO_Shuffle_AN_108",
        "RA_JBO_Shuffle_AN_111", "RA_JBO_Shuffle_AN_112", "RA_JBO_Shuffle_AN_113",
        "RA_JBO_Shuffle_AN_114", "RA_JBO_Shuffle_AN_115", "RA_JBO_Shuffle_AN_118",
        "RA_JBO_Shuffle_AN_119", "RA_JBO_Shuffle_AN_120", "RA_JBO_Shuffle_AN_121",
        "RA_JBO_Shuffle_AN_122"
    ];
    private static readonly string[] DaytimeRobotTriggeredSurpriseKinds = ["fact", "word_game", ScriptedSurprise, "joke"];
    private static readonly string[] DaytimeScriptedSurpriseIntents =
        ["robot_tell_haiku", "robot_tell_palindrome", "robot_tell_weird_word"];
    private static readonly string[] ScriptedSurpriseIntents =
    [
        "robot_tell_haiku",
        "robot_tell_palindrome",
        "robot_tell_weird_word",
        "robot_tell_fortune",
        "robot_tell_deep_thought",
        "robot_words_of_wisdom",
        "robot_tell_poem",
        "robot_tell_dream",
        ShuffleMim
    ];

    private JiboInteractionDecision BuildRobotTriggeredSurpriseDecision(JiboExperienceCatalog catalog,
        DateTimeOffset? referenceLocalTime)
    {
        var candidates = referenceLocalTime?.Hour is >= 8 and < 18
            ? DaytimeRobotTriggeredSurpriseKinds
            : RobotTriggeredSurpriseKinds;
        return randomizer.Choose(candidates) switch
        {
            "word_game" => new JiboInteractionDecision("proactive_word_game_suggestion",
                "For a quick word game, ask me to play Word of the Day."),
            ScriptedSurprise => BuildScriptedSurpriseDecision(catalog, DaytimeScriptedSurpriseIntents, referenceLocalTime),
            "joke" when catalog.Jokes.Count > 0 => BuildProactiveJokeDecision(catalog, referenceLocalTime)
                with { SkillName = "chitchat-skill" },
            _ => BuildProactiveFunFactDecision(catalog, referenceLocalTime)
        };
    }

    private JiboInteractionDecision BuildSurpriseDecision(
        JiboExperienceCatalog catalog,
        TurnContext turn,
        DateTimeOffset? referenceLocalTime)
    {
        var tenantScope = ResolveTenantScope(turn);
        var candidates = BuildProactivityCandidates(tenantScope, referenceLocalTime);
        if (candidates.Count == 0)
            return new JiboInteractionDecision("surprise", randomizer.Choose(catalog.SurpriseReplies));

        var highestWeight = candidates.Max(static candidate => candidate.Weight);
        var topCandidates = candidates
            .Where(candidate => candidate.Weight == highestWeight)
            .ToArray();
        var selected = topCandidates.Length == 1
            ? topCandidates[0]
            : randomizer.Choose(topCandidates);

        return selected.IntentName switch
        {
            "proactive_pizza_day" => BuildProactivePizzaDayDecision(referenceLocalTime),
            "proactive_pizza_preference" => BuildProactivePizzaPreferenceDecision(),
            "proactive_offer_pizza_fact" => BuildProactivePizzaFactOfferDecision(),
            "proactive_fun_fact" => BuildProactiveFunFactDecision(catalog, referenceLocalTime),
            "proactive_joke" => BuildProactiveJokeDecision(catalog, referenceLocalTime),
            ScriptedSurprise => BuildScriptedSurpriseDecision(catalog, ScriptedSurpriseIntents, referenceLocalTime),
            _ => new JiboInteractionDecision("surprise", randomizer.Choose(catalog.SurpriseReplies))
        };
    }

    private JiboInteractionDecision BuildScriptedSurpriseDecision(
        JiboExperienceCatalog catalog, IReadOnlyList<string> quipIntents, DateTimeOffset? referenceLocalTime)
    {
        var shuffleReplies = quipIntents.Contains(ShuffleMim) && catalog.MimReplies.TryGetValue(ShuffleMim, out var replies)
            ? replies.Where(reply => reply.PromptId is { } id && ShufflePromptIds.Contains(id)).ToArray()
            : [];
        var available = quipIntents
            .Where(intent => intent == ShuffleMim
                ? shuffleReplies.Length > 0
                : LegacyMimIntentResolver.TryResolveReplies(
                    catalog, intent, PegasusQuipRoutes.GetMimId(intent)) is { Count: > 0 })
            .ToArray();
        if (available.Length == 0) return BuildProactiveFunFactDecision(catalog, referenceLocalTime);

        var intent = randomizer.Choose(available);
        if (intent == ShuffleMim)
        {
            var selected = LegacyMimReplySelector.Select(shuffleReplies, randomizer,
                LegacyMimScriptedReplyBuilder.BuildScriptedContext(referenceLocalTime), null, shuffleReplies[0].Reply, ShuffleMim);
            return new JiboInteractionDecision(ScriptedSurprise, selected.ReplyText, "chitchat-skill",
                LegacyMimDecisionMetadata.BuildSkillPayload(selected),
                ScriptedResponseDecisionBuilder.BuildScriptedResponseContextUpdates());
        }

        return BuildPerformanceDecision(catalog, intent, "I don't have that one ready right now.",
            PegasusQuipRoutes.GetMimId(intent), referenceLocalTime)
            with { IntentName = ScriptedSurprise, SkillName = "chitchat-skill" };
    }

    private List<ProactivityCandidate> BuildProactivityCandidates(
        PersonalMemoryTenantScope tenantScope,
        DateTimeOffset? referenceLocalTime)
    {
        var candidates = new List<ProactivityCandidate>();
        var referenceDate = (referenceLocalTime ?? DateTimeOffset.UtcNow).Date;

        var pizzaSignal = ResolvePizzaSignal(tenantScope);
        if (pizzaSignal.Affinity == PersonalAffinity.Dislike) return candidates;

        if (referenceDate is { Month: 2, Day: 9 })
        {
            var holidayWeight = pizzaSignal.Affinity switch
            {
                PersonalAffinity.Love => 170,
                PersonalAffinity.Like => 160,
                _ => 150
            };
            candidates.Add(new ProactivityCandidate("proactive_pizza_day", holidayWeight));
        }

        if (pizzaSignal.Affinity is PersonalAffinity.Love or PersonalAffinity.Like)
        {
            var preferenceWeight = pizzaSignal.Affinity == PersonalAffinity.Love ? 140 : 120;
            candidates.Add(new ProactivityCandidate("proactive_pizza_preference", preferenceWeight));
            candidates.Add(new ProactivityCandidate("proactive_offer_pizza_fact", preferenceWeight - 5));
            return candidates;
        }

        candidates.Add(new ProactivityCandidate("proactive_fun_fact", 90));
        candidates.Add(new ProactivityCandidate("proactive_joke", 90));
        candidates.Add(new ProactivityCandidate(ScriptedSurprise, 90));
        candidates.Add(new ProactivityCandidate("proactive_offer_pizza_fact", 90));
        return candidates;
    }

    private PizzaSignal ResolvePizzaSignal(PersonalMemoryTenantScope tenantScope)
    {
        var pizzaAffinity = personalMemoryStore.GetAffinity(tenantScope, "pizza");
        if (pizzaAffinity is not null) return new PizzaSignal(pizzaAffinity);

        var affinityMatch = personalMemoryStore.GetAffinities(tenantScope)
            .Where(pair => pair.Key.Contains("pizza", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(static pair =>
                pair.Value switch
                {
                    PersonalAffinity.Love => 2,
                    PersonalAffinity.Like => 1,
                    _ => 0
                })
            .FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(affinityMatch.Key)) return new PizzaSignal(affinityMatch.Value);

        return PizzaPreferenceCategories.Select(category => personalMemoryStore.GetPreference(tenantScope, category))
            .Any(preference => !string.IsNullOrWhiteSpace(preference) &&
                               preference.Contains("pizza", StringComparison.OrdinalIgnoreCase))
            ? new PizzaSignal(PersonalAffinity.Like)
            : new PizzaSignal(null);
    }
}

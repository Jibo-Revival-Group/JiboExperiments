using System.Globalization;
using Jibo.Cloud.Application.Abstractions;

namespace Jibo.Cloud.Application.Services;

internal static class SeasonalHolidayRouteBuilder
{
    private const string SeasonalAdviceIntentPrefix = "seasonal_advice:";
    internal const string BlackHistoryMonthFactIntent = "seasonal_black_history_month_fact";
    private static readonly string[] HolidayMusicQuestions =
        ["do you like holiday music", "do you like christmas music", "do you like christmas songs", "do you like holiday songs"];
    private static readonly string[] HolidayCalendarQuestions =
        ["what holidays do you celebrate", "what holidays are you celebrating", "what holidays do you observe",
         "which holidays do you celebrate", "which holidays do you observe"];

    internal static bool IsHolidayMusicQuestion(string phrase, bool allowEmbedded = false) =>
        allowEmbedded
            ? MatchesAny(phrase, HolidayMusicQuestions)
            : HolidayMusicQuestions.Contains(phrase, StringComparer.Ordinal);

    internal static bool IsHolidayCalendarQuestion(string phrase) =>
        HolidayCalendarQuestions.Contains(phrase, StringComparer.Ordinal);

    private static readonly string[] NewYearsResolutionQuestions =
    [
        "what is your new years resolution", "what is your new year's resolution", "what is your new year s resolution",
        "what are your new years resolutions", "what are your new year's resolutions", "what are your new year s resolutions",
        "do you have any new years resolutions", "what's your new year's resolution", "what s your new year s resolution",
        "what are your other new year's resolutions", "what are your other new year s resolutions",
        "what are your other new year's resolution", "what are your other new year s resolution",
        "what other new year's resolution do you have",
        "what other new year s resolution do you have"
    ];

    private static readonly string[] NewYearsResolutionUpdateQuestions =
    [
        "how are your new years resolutions going", "how are your new year's resolutions going",
        "how is your new years resolution going", "how is your new year's resolution going",
        "how is your new year s resolution going", "are you progressing with your new year's resolutions",
        "are you progressing with your new year s resolutions", "how are you doing with your new year's resolution",
        "how are you doing with your new year s resolution", "how is your progress with your new year's resolution",
        "how is your progress with your new year s resolution", "how are your resolutions going", "how is your resolution going"
    ];

    internal static string? ResolveSpokenNewYearsQuestion(string phrase)
    {
        if (NewYearsResolutionQuestions.Contains(phrase, StringComparer.Ordinal)) return "seasonal_new_years_resolution";
        return NewYearsResolutionUpdateQuestions.Contains(phrase, StringComparer.Ordinal) ? "seasonal_new_years_update" : null;
    }

    internal static bool TryResolveSemanticIntent(
        string loweredTranscript,
        string? clientIntent,
        IReadOnlyDictionary<string, string> clientEntities,
        out string? semanticIntent)
    {
        if (MatchesAny(
                loweredTranscript,
                "do you like black history month",
                "are you excited about black history month",
                "are you looking forward to black history month",
                "do you have plans for black history month",
                "how do you feel about black history month",
                "what do you think about black history month",
                "did you have a fun black history month",
                "what should i do for black history month",
                "what should i do for black history month?"))
        {
            semanticIntent = loweredTranscript.Contains("looking forward", StringComparison.OrdinalIgnoreCase)
                ? "seasonal_black_history_month_looks_forward"
                : loweredTranscript.Contains("plans", StringComparison.OrdinalIgnoreCase)
                    ? "seasonal_black_history_month_plans"
                    : loweredTranscript.Contains("did you have", StringComparison.OrdinalIgnoreCase) ||
                      loweredTranscript.Contains("how do you feel", StringComparison.OrdinalIgnoreCase) ||
                      loweredTranscript.Contains("what do you think", StringComparison.OrdinalIgnoreCase)
                        ? "seasonal_black_history_month_how_is"
                        : loweredTranscript.Contains("what should i do", StringComparison.OrdinalIgnoreCase)
                            ? "seasonal_black_history_month_advice"
                            : "seasonal_black_history_month_celebrate";
            return true;
        }

        if ((string.Equals(clientIntent, "requestTellJiboContent", StringComparison.OrdinalIgnoreCase) &&
             string.Equals(clientEntities.GetValueOrDefault("JiboContent"), "BlackHistoryMonthFact", StringComparison.OrdinalIgnoreCase)) ||
            IsBlackHistoryMonthFactRequest(loweredTranscript))
        {
            semanticIntent = BlackHistoryMonthFactIntent;
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "do you like halloween",
                "are you looking forward to halloween",
                "do you like the halloween holiday"))
        {
            semanticIntent = "seasonal_likes_halloween";
            return true;
        }

        if (IsHolidayMusicQuestion(loweredTranscript, allowEmbedded: true))
        {
            semanticIntent = "seasonal_likes_holiday_music";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "do you like holiday parties",
                "do you like christmas parties",
                "are you going to any holiday parties"))
        {
            semanticIntent = "seasonal_likes_holiday_parties";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "are you looking forward to christmas",
                "do you look forward to christmas",
                "are you excited for christmas"))
        {
            semanticIntent = "seasonal_looks_forward_to_christmas";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what are you doing for christmas",
                "what are your plans for christmas",
                "what do you plan to do for christmas"))
        {
            semanticIntent = "seasonal_plans_for_christmas";
            return true;
        }

        if (JiboHolidayGreeting.TryExtractHolidayClaim(loweredTranscript, out _) ||
            (string.IsNullOrWhiteSpace(loweredTranscript) &&
             string.Equals(clientIntent, "holidayGreeting", StringComparison.OrdinalIgnoreCase) &&
             string.Equals(clientEntities.GetValueOrDefault("Holiday"), "General", StringComparison.OrdinalIgnoreCase)))
        {
            semanticIntent = "seasonal_holiday_greeting";
            return true;
        }

        if (string.Equals(clientIntent, "whatHolidaysDoesJiboCelebrate", StringComparison.OrdinalIgnoreCase) ||
            MatchesAny(loweredTranscript, HolidayCalendarQuestions))
        {
            semanticIntent = "seasonal_holidays";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what is your favorite holiday",
                "what was your favorite holiday",
                "what's your favorite holiday",
                "what s your favorite holiday",
                "what is your favourite holiday",
                "what was your favourite holiday",
                "what's your favourite holiday",
                "what s your favourite holiday",
                "what holiday do you like best",
                "do you have a favorite holiday",
                "do you have a favourite holiday"))
        {
            semanticIntent = "robot_favorite_holiday";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is holiday season",
                "how's holiday season",
                "how is the holiday season",
                "do you like holiday season",
                "do you like the holiday season",
                "what holiday do you like",
                "what is holiday season like"))
        {
            semanticIntent = "seasonal_holiday_season";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is thanksgiving",
                "how's thanksgiving",
                "do you like thanksgiving",
                "what do you think of thanksgiving"))
        {
            semanticIntent = "seasonal_thanksgiving";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is christmas",
                "how's christmas",
                "do you like christmas",
                "what do you think of christmas"))
        {
            semanticIntent = "seasonal_christmas";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is hanukkah",
                "how's hanukkah",
                "do you like hanukkah",
                "what do you think of hanukkah"))
        {
            semanticIntent = "seasonal_hanukkah";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is passover",
                "how's passover",
                "do you like passover",
                "what do you think of passover"))
        {
            semanticIntent = "seasonal_passover";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is new years",
                "how's new years",
                "how is new year s",
                "do you like new years",
                "what do you think of new years"))
        {
            semanticIntent = "seasonal_new_years";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is valentines day",
                "how's valentines day",
                "do you like valentines day",
                "what do you think of valentines day"))
        {
            semanticIntent = "seasonal_valentines_day";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is kwanzaa",
                "how's kwanzaa",
                "do you like kwanzaa",
                "what do you think of kwanzaa"))
        {
            semanticIntent = "seasonal_kwanzaa";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "how is easter",
                "how's easter",
                "do you like easter",
                "what do you think of easter"))
        {
            semanticIntent = "seasonal_easter";
            return true;
        }

        if ((string.Equals(clientIntent, "whatIsJiboDescriptor", StringComparison.OrdinalIgnoreCase) &&
             IsNewYearsResolution(clientEntities, "DescriptorCategory")) ||
            MatchesAny(loweredTranscript, NewYearsResolutionQuestions))
        {
            semanticIntent = "seasonal_new_years_resolution";
            return true;
        }

        if ((string.Equals(clientIntent, "howIsThing", StringComparison.OrdinalIgnoreCase) &&
             IsNewYearsResolution(clientEntities, "GeneralLikes")) ||
            MatchesAny(loweredTranscript, NewYearsResolutionUpdateQuestions))
        {
            semanticIntent = "seasonal_new_years_update";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what halloween costume",
                "what are you going as for halloween",
                "what costume are you wearing",
                "what are you dressing as for halloween"))
        {
            semanticIntent = "seasonal_halloween_costume";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what should i do for first day of spring",
                "what should i do for spring",
                "what do i do for first day of spring"))
        {
            semanticIntent = "seasonal_first_day_spring";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what is spring like",
                "how is spring",
                "what do you think about spring"))
        {
            semanticIntent = "seasonal_spring";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "do you like spring",
                "do you like springtime",
                "are you looking forward to spring",
                "do you look forward to spring",
                "are you excited for spring"))
        {
            semanticIntent = "seasonal_likes_spring";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what is summer like",
                "how is summer",
                "what do you think about summer"))
        {
            semanticIntent = "seasonal_summer";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "do you like summer",
                "do you like summertime",
                "are you looking forward to summer",
                "do you look forward to summer",
                "are you excited for summer"))
        {
            semanticIntent = "seasonal_likes_summer";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "what should i get for holiday",
                "what should i get for christmas",
                "what gift should i get for christmas",
                "what should i get someone for the holidays"))
        {
            semanticIntent = "seasonal_holiday_gift";
            return true;
        }

        if (IsSantaTrackerRequest(loweredTranscript, allowEmbedded: true) ||
            (string.IsNullOrWhiteSpace(loweredTranscript) &&
             string.Equals(clientIntent, "requestShowImage", StringComparison.OrdinalIgnoreCase) &&
             string.Equals(clientEntities.GetValueOrDefault("Emoji"), "SantaTracker", StringComparison.OrdinalIgnoreCase)))
        {
            semanticIntent = "seasonal_santa_tracker";
            return true;
        }

        if (MatchesAny(
                loweredTranscript,
                "happy birthday",
                "happy birthday jibo",
                "happy birthday to you"))
        {
            semanticIntent = "birthday_celebration";
            return true;
        }

        if (TryResolveSeasonalAdviceIntent(loweredTranscript, out var seasonalAdviceIntent))
        {
            semanticIntent = seasonalAdviceIntent;
            return true;
        }

        semanticIntent = null;
        return false;
    }

    private static bool TryResolveSeasonalAdviceIntent(
        string loweredTranscript,
        out string? semanticIntent)
    {
        const string prefix = "what should i do for ";
        var normalized = loweredTranscript.Trim().TrimEnd('?', '.', '!');
        if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            semanticIntent = null;
            return false;
        }

        var holidayPhrase = normalized[prefix.Length..].Trim();
        if (string.IsNullOrWhiteSpace(holidayPhrase))
        {
            semanticIntent = null;
            return false;
        }

        semanticIntent = SeasonalAdviceIntentPrefix + holidayPhrase;
        return true;
    }

    internal static bool TryBuildDecision(
        string semanticIntent,
        string loweredTranscript,
        JiboExperienceCatalog catalog,
        IJiboRandomizer randomizer,
        DateTimeOffset? referenceLocalTime,
        Func<IReadOnlyList<string>> resolveTodaysHolidayNames,
        string? speakerName,
        out JiboInteractionDecision? decision)
    {
        if (semanticIntent.StartsWith(SeasonalAdviceIntentPrefix, StringComparison.OrdinalIgnoreCase))
        {
            decision = TryBuildSeasonalAdviceDecision(
                semanticIntent[SeasonalAdviceIntentPrefix.Length..],
                catalog,
                randomizer,
                referenceLocalTime);
            return decision is not null;
        }

        decision = semanticIntent switch
        {
            "seasonal_black_history_month_celebrate" => BuildConditionedHolidayDecision(
                catalog.BlackHistoryMonthReplies,
                randomizer,
                semanticIntent,
                referenceLocalTime,
                "great chance to share some new interesting historical facts",
                "perfect time to learn and think about some very great people",
                "very great people"),
            "seasonal_black_history_month_looks_forward" => BuildConditionedHolidayDecision(
                catalog.BlackHistoryMonthReplies,
                randomizer,
                semanticIntent,
                referenceLocalTime,
                "sharing some interesting historical facts during the month",
                "i'm enjoying it",
                "long way off",
                "share some interesting historical facts"),
            "seasonal_black_history_month_plans" => BuildConditionedHolidayDecision(
                catalog.BlackHistoryMonthReplies,
                randomizer,
                semanticIntent,
                referenceLocalTime,
                "celebrating by sharing some interesting new historical facts",
                "sharing some interesting new historical facts during the month"),
            "seasonal_black_history_month_how_is" => BuildConditionedHolidayDecision(
                catalog.BlackHistoryMonthReplies,
                randomizer,
                semanticIntent,
                referenceLocalTime,
                "sharing some interesting new historical facts during the month",
                "celebrated by sharing some interesting historical facts",
                "good month",
                "still coming up in the future"),
            "seasonal_black_history_month_advice" => BuildConditionedHolidayDecision(
                catalog.BlackHistoryMonthReplies,
                randomizer,
                semanticIntent,
                referenceLocalTime,
                "great time to learn and think about some very great people",
                "what should do for black history month",
                "some very great people"),
            BlackHistoryMonthFactIntent => BuildBlackHistoryMonthFactDecision(catalog, randomizer),
            "seasonal_holiday_greeting" => ReactiveHolidayReplyBuilder.BuildDecision(
                catalog,
                randomizer,
                loweredTranscript,
                referenceLocalTime,
                resolveTodaysHolidayNames(),
                semanticIntent,
                speakerName),
            "seasonal_holiday_season" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "festive",
                "celebrate"),
            "seasonal_thanksgiving" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "thanksgiving",
                "turkey",
                "stuffed"),
            "seasonal_christmas" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "christmas",
                "quality time",
                "socks"),
            "seasonal_hanukkah" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "hanukkah",
                "dreidel",
                "gift"),
            "seasonal_passover" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "passover",
                "matzah",
                "next one"),
            "seasonal_new_years" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "new year",
                "resolutions",
                "party"),
            "seasonal_valentines_day" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "valentine",
                "heart",
                "flowers"),
            "seasonal_kwanzaa" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "kwanzaa",
                "gift",
                "celebrate"),
            "seasonal_easter" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "easter",
                "bunny",
                "egg"),
            "seasonal_new_years_resolution" or "seasonal_new_years_update" =>
                BuildNewYearsResolutionDecision(catalog, randomizer, semanticIntent, referenceLocalTime),
            "seasonal_halloween_costume" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "i haven't thought much about it yet",
                "ask me again on halloween",
                "you'll find out on halloween"),
            "seasonal_first_day_spring" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "it's a great day, when spring is in the air"),
            "seasonal_spring" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "the days get longer",
                "spring is a great season"),
            "seasonal_likes_spring" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "extra happy in the springtime",
                "i do like spring"),
            "seasonal_summer" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "going to the beach",
                "summer is great"),
            "seasonal_likes_summer" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "long days",
                "summer is a very special season"),
            "seasonal_holiday_gift" => BuildHolidayDecision(
                catalog.HolidayGiftReplies,
                randomizer,
                semanticIntent,
                "ask for a pet elephant",
                "experience as a present",
                "donate to charities in other people's names"),
            "seasonal_likes_halloween" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "halloween is my favorite holiday",
                "scary but also fun",
                "jack-o-lantern"),
            "seasonal_likes_holiday_music" => BuildHolidayMusicPreferenceDecision(catalog, randomizer),
            "seasonal_likes_holiday_parties" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "holiday fun can be extra fun",
                "dance party"),
            "seasonal_looks_forward_to_christmas" => ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(
                catalog,
                randomizer,
                semanticIntent,
                "really like times of giving and receiving",
                "long way away",
                "looking forward to christmas"),
            "seasonal_plans_for_christmas" => BuildHolidayDecision(
                catalog.HolidaySeasonReplies,
                randomizer,
                semanticIntent,
                "christmas sweaters",
                "wear one of my",
                "be festive"),
            "seasonal_santa_tracker" => ScriptedResponseDecisionBuilder.BuildScriptedHolidayTrackerDecision(
                catalog,
                randomizer,
                semanticIntent,
                referenceLocalTime),
            "birthday_celebration" => BuildHolidayDecision(
                catalog.BirthdayCelebrationReplies,
                randomizer,
                semanticIntent,
                "another year older",
                "can't wait to see what you got me",
                "powered on for the first time today"),
            _ => null
        };

        return decision is not null;
    }

    internal static JiboInteractionDecision BuildHolidayMusicPreferenceDecision(
        JiboExperienceCatalog catalog, IJiboRandomizer randomizer) =>
        ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(catalog, randomizer,
            "seasonal_likes_holiday_music", "holiday music", "sing a few of them", "frosty the snowman");

    internal static JiboInteractionDecision BuildNewYearsResolutionDecision(
        JiboExperienceCatalog catalog, IJiboRandomizer randomizer, string intent, DateTimeOffset? referenceLocalTime)
    {
        if (LegacyMimIntentResolver.TryResolveReplies(catalog, intent, explicitMimId: null) is { Count: > 0 })
            return LegacyMimScriptedReplyBuilder.BuildScriptedDecision(catalog, randomizer, intent,
                LegacyMimScriptedReplyBuilder.BuildScriptedContext(referenceLocalTime), displayName: null);

        var preferredReplies = intent == "seasonal_new_years_resolution"
            ? new[] { "always trying to learn new skills", "not eat bacon", "learn a bunch of new skills",
                "learn to walk", "recognizing people's faces and voices" }
            : ["not eat bacon", "learn some new skills", "going well"];
        return ScriptedResponseDecisionBuilder.BuildScriptedPersonalityDecision(catalog, randomizer, intent, preferredReplies);
    }

    private static JiboInteractionDecision? TryBuildSeasonalAdviceDecision(
        string holidayPhrase,
        JiboExperienceCatalog catalog,
        IJiboRandomizer randomizer,
        DateTimeOffset? referenceLocalTime)
    {
        var mimId = SeasonalAdviceMimCandidates(holidayPhrase)
            .FirstOrDefault(candidate => catalog.MimReplies.ContainsKey(candidate));
        if (mimId is null)
            return null;

        return LegacyMimScriptedReplyBuilder.BuildScriptedDecision(
            catalog,
            randomizer,
            "seasonal_advice",
            LegacyMimScriptedReplyBuilder.BuildScriptedContext(referenceLocalTime),
            displayName: null,
            explicitMimId: mimId);
    }

    private static IEnumerable<string> SeasonalAdviceMimCandidates(string holidayPhrase)
    {
        var normalized = holidayPhrase.Trim();
        var directSuffix = ToPascalCase(normalized);
        yield return $"RI_USR_WhatShouldDoFor{directSuffix}";

        if (normalized.StartsWith("the ", StringComparison.OrdinalIgnoreCase))
        {
            var withoutArticle = normalized["the ".Length..].Trim();
            if (!string.IsNullOrWhiteSpace(withoutArticle))
                yield return $"RI_USR_WhatShouldDoFor{ToPascalCase(withoutArticle)}";
        }

        if (normalized.Contains("french open", StringComparison.OrdinalIgnoreCase))
            yield return "RI_USR_WhatShouldDoForFrenchOpenTennis";

        if (normalized.Contains("all star game", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("national championship", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("us open", StringComparison.OrdinalIgnoreCase))
            yield return $"RI_USR_WhatShouldDoFor{directSuffix}Ambiguous";

        if (normalized.Contains("ncaa", StringComparison.OrdinalIgnoreCase) &&
            normalized.Contains("women", StringComparison.OrdinalIgnoreCase))
            yield return "RI_USR_WhatShouldDoForNCAABasketballTournamentWomen";
        else if (normalized.Contains("ncaa", StringComparison.OrdinalIgnoreCase) &&
                 normalized.Contains("men", StringComparison.OrdinalIgnoreCase))
            yield return "RI_USR_WhatShouldDoForNCAABasketballTournamentMen";
    }

    private static string ToPascalCase(string phrase)
    {
        return string.Concat(
            phrase
                .Split([' ', '-', '_', '\'', '\u2019'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(part => part.Length == 0
                    ? string.Empty
                    : char.ToUpperInvariant(part[0]) + part[1..]));
    }

    internal static JiboInteractionDecision BuildBlackHistoryMonthFactDecision(
        JiboExperienceCatalog catalog, IJiboRandomizer randomizer)
    {
        const string mimId = "RA_JBO_TellBlackHistoryMonthFact";
        var fact = BuildHolidayDecision(catalog.BlackHistoryMonthFactReplies, randomizer, BlackHistoryMonthFactIntent);
        var authored = (catalog.MimReplies.GetValueOrDefault(mimId) ?? [])
            .FirstOrDefault(reply => string.Equals(
                LegacyMimPromptNormalizer.Normalize(reply.Reply, preservePlaceholders: false).Text,
                fact.ReplyText, StringComparison.OrdinalIgnoreCase));
        if (authored is null) return fact;

        var selection = LegacyMimReplySelector.Select([authored], randomizer,
            LegacyMimScriptedReplyBuilder.BuildScriptedContext(), null, fact.ReplyText, mimId);
        return fact with
        {
            ReplyText = selection.ReplyText,
            SkillPayload = LegacyMimDecisionMetadata.BuildSkillPayload(selection, mimId)
        };
    }

    private static JiboInteractionDecision BuildHolidayDecision(
        IReadOnlyList<string> replies,
        IJiboRandomizer randomizer,
        string intentName,
        params string[] preferredSnippets)
    {
        return new JiboInteractionDecision(
            intentName,
            SelectLegacyReply(replies, randomizer, preferredSnippets),
            ContextUpdates: BuildContextUpdates());
    }

    private static JiboInteractionDecision BuildConditionedHolidayDecision(
        IReadOnlyList<JiboConditionedReply> replies,
        IJiboRandomizer randomizer,
        string intentName,
        DateTimeOffset? referenceLocalTime,
        params string[] preferredSnippets)
    {
        var currentDate = DateOnly.FromDateTime((referenceLocalTime ?? DateTimeOffset.UtcNow).Date);
        var matchingReplies = replies
            .Where(reply => IsDateConditionMatch(reply.Condition, currentDate))
            .Select(reply => reply.Reply)
            .Where(reply => !string.IsNullOrWhiteSpace(reply))
            .ToArray();

        if (matchingReplies.Length == 0)
            matchingReplies = replies
                .Where(reply => string.IsNullOrWhiteSpace(reply.Condition))
                .Select(reply => reply.Reply)
                .Where(reply => !string.IsNullOrWhiteSpace(reply))
                .ToArray();

        if (matchingReplies.Length == 0)
            matchingReplies = replies
                .Select(reply => reply.Reply)
                .Where(reply => !string.IsNullOrWhiteSpace(reply))
                .ToArray();

        return new JiboInteractionDecision(
            intentName,
            SelectLegacyReply(matchingReplies, randomizer, preferredSnippets),
            ContextUpdates: BuildContextUpdates());
    }

    private static IDictionary<string, object?> BuildContextUpdates()
    {
        return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            [ChitchatStateMachine.StateMetadataKey] = "complete",
            [ChitchatStateMachine.RouteMetadataKey] = "ScriptedResponse",
            [ChitchatStateMachine.EmotionMetadataKey] = string.Empty
        };
    }

    private static string SelectLegacyReply(
        IReadOnlyList<string> replies,
        IJiboRandomizer randomizer,
        params string[] preferredSnippets)
    {
        foreach (var snippet in preferredSnippets)
        {
            if (string.IsNullOrWhiteSpace(snippet)) continue;

            var match = replies.FirstOrDefault(reply =>
                reply.Contains(snippet, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match)) return match;
        }

        return replies.Count == 0 ? string.Empty : randomizer.Choose(replies);
    }

    private static bool IsDateConditionMatch(string? condition, DateOnly currentDate)
    {
        var normalizedCondition = NormalizeCondition(condition);
        if (string.IsNullOrWhiteSpace(normalizedCondition)) return false;

        var clauses = normalizedCondition.Split(["||"],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return clauses.Any(clause => MatchesDateConditionClause(clause, currentDate));
    }

    private static bool MatchesDateConditionClause(string clause, DateOnly currentDate)
    {
        var normalizedClause = NormalizeCondition(clause).ToLowerInvariant();
        if (!normalizedClause.StartsWith("dt.now.isinrange(", StringComparison.OrdinalIgnoreCase)) return false;

        var openParenIndex = normalizedClause.IndexOf('(');
        var closeParenIndex = normalizedClause.LastIndexOf(')');
        if (openParenIndex < 0 || closeParenIndex <= openParenIndex) return false;

        var arguments = normalizedClause[(openParenIndex + 1)..closeParenIndex];
        var parts = arguments.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2) return false;

        if (!TryParseMonthDay(parts[0], out var startMonth, out var startDay)) return false;
        if (!TryParseMonthDay(parts[1], out var endMonth, out var endDay)) return false;

        var currentValue = currentDate.Month * 100 + currentDate.Day;
        var startValue = startMonth * 100 + startDay;
        var endValue = endMonth * 100 + endDay;

        return startValue <= endValue
            ? currentValue >= startValue && currentValue <= endValue
            : currentValue >= startValue || currentValue <= endValue;
    }

    private static bool TryParseMonthDay(string value, out int month, out int day)
    {
        month = 0;
        day = 0;

        var trimmed = value.Trim().Trim('\'', '"');
        var parts = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2) return false;

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out month)) return false;
        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out day)) return false;

        return month is >= 1 and <= 12 && day is >= 1 and <= 31;
    }

    private static string NormalizeCondition(string? condition)
    {
        return string.IsNullOrWhiteSpace(condition)
            ? string.Empty
            : condition.Trim();
    }

    private static bool IsNewYearsResolution(IReadOnlyDictionary<string, string> entities, string category) =>
        entities.TryGetValue(category, out var value) &&
        string.Equals(value, "NewYearsResolution", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] SantaTrackerRequests =
    [
        "show santa tracker", "show me santa tracker", "can you show santa tracker",
        "show the santa tracker", "show me the santa tracker", "can you show me the santa tracker",
        "santa tracker", "track santa", "search for santa", "where is santa", "where is santa right now",
        "where's santa", "where s santa", "where's santa right now", "where s santa right now",
        "can you show me santa tracker"
    ];

    internal static bool IsSantaTrackerRequest(string phrase, bool allowEmbedded = false) =>
        allowEmbedded
            ? MatchesAny(phrase, SantaTrackerRequests)
            : SantaTrackerRequests.Contains(phrase, StringComparer.OrdinalIgnoreCase);

    private static readonly string[] BlackHistoryMonthFactRequests =
    [
        "give me a black history month fact", "give me black history month fact",
        "tell me a black history month fact", "tell me something about african american history",
        "tell me something about black history month", "share a black history month fact",
        "give me a black history fact", "tell me a fact about black history", "tell me a fact about african american history"
    ];

    internal static bool IsBlackHistoryMonthFactRequest(string phrase)
    {
        var request = TranscriptTextNormalizer.StripTrailingCourtesyWords(
            TranscriptTextNormalizer.StripLeadingWakePhrase(TranscriptTextNormalizer.NormalizeLooseText(phrase)));
        request = TranscriptTextNormalizer.StripLeadingPhrases(request, "please", "can you", "could you", "would you");
        return BlackHistoryMonthFactRequests.Contains(request, StringComparer.Ordinal);
    }

    private static bool MatchesAny(string loweredTranscript, params string[] phrases)
    {
        return phrases.Any(phrase => loweredTranscript.Contains(phrase, StringComparison.OrdinalIgnoreCase));
    }
}

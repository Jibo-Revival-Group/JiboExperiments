using System.Globalization;
using System.Security;
using System.Xml.Linq;
using Jibo.Cloud.Application.Abstractions;

namespace Jibo.Cloud.Application.Services;

internal sealed class LegacyMimSelection
{
    public required string ReplyText { get; init; }
    public string? Esml { get; init; }
    public string? MimId { get; init; }
    public string? PromptId { get; init; }
    public string? Emotion { get; init; }
}

internal static class LegacyMimReplySelector
{
    internal static LegacyMimSelection Select(
        IReadOnlyList<JiboConditionedReply> replies,
        IJiboRandomizer randomizer,
        LegacyMimConditionEvaluator.Context context,
        string? displayName,
        string fallbackReply,
        string? fallbackMimId = null,
        params string[] legacySnippets)
    {
        var matchingReplies = FilterMatchingReplies(replies, context);

        var pool = legacySnippets.Length > 0
            ? FilterByLegacySnippets(matchingReplies, legacySnippets)
            : matchingReplies;
        if (pool.Length == 0 && matchingReplies.Length > 0) pool = matchingReplies;

        if (pool.Length == 0)
        {
            return new LegacyMimSelection
            {
                ReplyText = LegacyMimTemplateRenderer.Render(fallbackReply, displayName),
                Esml = LegacyMimTemplateRenderer.RenderEsml(fallbackReply, displayName),
                MimId = fallbackMimId
            };
        }

        // Keep rare authored variants eligible for replies that use relative prompt weights.
        var chosen = ChooseWeighted(randomizer, pool,
            preferHighestWeight: context.CoinFace is null && context.Dice is null &&
                                 !(pool[0].MimId == "RA_JBO_ShowJackOLantern" && context.CurrentDate.Month == 10) &&
                                 !(pool[0].MimId is ("RI_JBO_WhatGiftWantsChristmas" or "RI_JBO_WantsEggNog") &&
                                   pool.Any(reply => reply.Condition.Contains("!!speaker", StringComparison.Ordinal))) &&
                                 pool[0].MimId is not ("RN_HappyHolidays" or "RI_JBO_HowCanLearn" or
                                     "CCMeaningOfLife" or "CCWhatDoYouDreamAbout" or "JF_WhatIsLove" or "JBO_HowOldAreYou" or
                                     "JBO_WhatAreYouAfraidOf" or "RA_JBO_Beatbox" or "RA_JBO_DrawPicture" or
                                     "RA_JBO_ShootMinigolfBall" or "RA_JBO_ShootSoccerBall" or
                                     "RA_JBO_ShowFootball" or "RA_JBO_ShowNecktie" or "RA_JBO_ShowPretzel" or "RA_JBO_Rap" or
                                     "RI_JBO_WhatSeesThroughTelescope" or "JF_GuessWhat" or
                                     "RA_JBO_SingChristmasSongUnknown" or "RA_JBO_TellFortune" or
                                     "JF_TrickOrTreat" or "JF_BeMyValentine" or "OI_USR_LikesNewYears" or "OI_USR_LikesValentinesDay" or
                                     "JBO_WhoWillWinWorldSeries" or "JBO_WhoSupportForWorldSeries" or "RI_JBO_CanGetTired") &&
                                 pool[0].MimId?.StartsWith("WeatherComment", StringComparison.Ordinal) != true);
        var isSantaTracker = string.Equals(chosen.MimId, "RA_JBO_ShowSantaTracker", StringComparison.OrdinalIgnoreCase);
        var isMittens = string.Equals(chosen.MimId, "RA_JBO_ShowMittens", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(chosen.MimId, "RI_JBO_WantsClothesWinterArms", StringComparison.OrdinalIgnoreCase);
        var reply = context.RobotBirthdate is { } birthdate
            ? JiboInteractionService.RenderAgeTemplate(chosen.Reply,
                context.ReferenceMoment ?? new DateTimeOffset(context.CurrentDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                birthdate)
            : chosen.Reply;
        if (context.CoinFace is { } face)
            reply = reply.Replace("${coin.a}", face, StringComparison.Ordinal);
        if (context.SpeakerBirthdate is { } speakerBirthdate)
        {
            reply = reply.Replace("${speaker.birthday}", speakerBirthdate.ToString("MMMM d", CultureInfo.InvariantCulture),
                StringComparison.Ordinal);
            if (chosen.MimId is "USR_HowOldAmI" or "USR_HowOldAmIMinutes" or "USR_HowOldAmISeconds")
            {
                var years = JiboInteractionService.ComputeAgeYears(context.CurrentDate, speakerBirthdate);
                var days = context.CurrentDate.DayNumber - speakerBirthdate.DayNumber;
                reply = reply
                    .Replace("${speaker.age.supplemented}", JiboInteractionService.FormatAgeUnit(years, "year"), StringComparison.Ordinal)
                    .Replace("${speaker.age.supplemented.days}", JiboInteractionService.FormatAgeUnit(days, "day"), StringComparison.Ordinal)
                    .Replace("${speaker.age.days.value - 1}", Math.Max(0, days - 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("${speaker.age.days}", days.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("${speaker.age.minutes.supplemented}", JiboInteractionService.FormatAgeUnit(1440L * days, "minute"), StringComparison.Ordinal)
                    .Replace("${speaker.age.seconds}", JiboInteractionService.FormatAgeUnit(86400L * days, "second"), StringComparison.Ordinal)
                    .Replace("${speaker.age}", years.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            }
        }
        if (context.ReferentBirthdate is { } referentBirthdate &&
            chosen.MimId is "USR_HowOldAmI" or "USR_HowOldAmIMinutes" or "USR_HowOldAmISeconds")
        {
            var years = JiboInteractionService.ComputeAgeYears(context.CurrentDate, referentBirthdate);
            var days = context.CurrentDate.DayNumber - referentBirthdate.DayNumber;
            reply = reply
                .Replace("${referent.age.supplemented}", JiboInteractionService.FormatAgeUnit(years, "year"), StringComparison.Ordinal)
                .Replace("${referent.age.minutes.supplemented}", JiboInteractionService.FormatAgeUnit(days * 1440L, "minute"), StringComparison.Ordinal)
                .Replace("${referent.age.seconds}", JiboInteractionService.FormatAgeUnit(days * 86400L, "second"), StringComparison.Ordinal);
        }
        if (context.Dice is { } dice)
        {
            reply = reply.Replace("${dice.a}", dice.First.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            if (dice.Second is { } second)
                reply = reply
                    .Replace("${dice.b}", second.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("${dice.a + dice.b}", (dice.First + second).ToString(CultureInfo.InvariantCulture),
                        StringComparison.Ordinal);
        }

        if (context.HasLocalDate && reply.Contains("${dt.", StringComparison.Ordinal))
        {
            var date = context.CurrentDate;
            var culture = CultureInfo.InvariantCulture;
            reply = reply.Replace("${dt.day}", date.ToString("dddd", culture), StringComparison.Ordinal)
                .Replace("${dt.dayOfYear}", FormatOrdinal(date.DayOfYear), StringComparison.Ordinal)
                .Replace("${dt.nextYear}", (date.Year + 1).ToString(culture), StringComparison.Ordinal)
                .Replace("${dt.date}", $"{date.ToString("MMMM", culture)} {FormatOrdinal(date.Day)}",
                    StringComparison.Ordinal);
        }

        var replyText = LegacyMimTemplateRenderer.Render(reply, displayName, context.ReferentName);
        var esml = isMittens
            ? BuildMittensPlayback(replyText)
            : LegacyMimTemplateRenderer.RenderEsml(reply, displayName, context.ReferentName,
                preserveAnimation: isSantaTracker || PegasusQuipRoutes.PreservesAnimation(chosen.MimId),
                preservePitch: isSantaTracker || PegasusQuipRoutes.PreservesPitch(chosen.MimId),
                wrapInExpressiveSpeech: !isSantaTracker);
        if (context.LoopMemberList is { } loopMemberList)
        {
            replyText = replyText.Replace("${loop.list}", loopMemberList, StringComparison.Ordinal);
            esml = esml?.Replace("${loop.list}", SecurityElement.Escape(loopMemberList), StringComparison.Ordinal);
        }

        if (context.LocationCity is { } city)
        {
            replyText = replyText.Replace("${location.city}", city, StringComparison.Ordinal);
            esml = esml?.Replace("${location.city}", SecurityElement.Escape(city), StringComparison.Ordinal);
        }

        return new LegacyMimSelection
        {
            ReplyText = replyText,
            Esml = esml,
            MimId = chosen.MimId,
            PromptId = chosen.PromptId,
            Emotion = chosen.Emotion
        };
    }

    private static string FormatOrdinal(int number)
    {
        var suffix = number % 100 is 11 or 12 or 13 ? "th" : (number % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th"
        };
        return number.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    private static string BuildMittensPlayback(string replyText)
    {
        // The full-length clip cannot be shortened to fit the TTS word timings.
        return new XElement("speak", replyText, " ",
            new XElement("anim", new XAttribute("name", "emoji_mittens_01"), new XAttribute("layers", "!audio")))
            .ToString(SaveOptions.DisableFormatting);
    }

    internal static string SelectReplyText(
        IReadOnlyList<JiboConditionedReply> replies,
        IJiboRandomizer randomizer,
        LegacyMimConditionEvaluator.Context context,
        string? displayName,
        string fallbackReply,
        params string[] legacySnippets)
    {
        return Select(replies, randomizer, context, displayName, fallbackReply, null, legacySnippets).ReplyText;
    }

    private static JiboConditionedReply[] FilterByLegacySnippets(
        IReadOnlyList<JiboConditionedReply> replies,
        params string[] legacySnippets)
    {
        if (legacySnippets.Length == 0) return replies.ToArray();

        foreach (var snippet in legacySnippets)
        {
            if (string.IsNullOrWhiteSpace(snippet)) continue;

            var matches = replies
                .Where(reply => reply.Reply.Contains(snippet, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (matches.Length > 0) return matches;
        }

        return [];
    }

    internal static JiboConditionedReply[] FilterMatchingReplies(
        IReadOnlyList<JiboConditionedReply> replies,
        LegacyMimConditionEvaluator.Context context,
        params string[] legacySnippets)
    {
        var matchingReplies = replies
            .Where(reply => LegacyMimConditionEvaluator.Matches(reply.Condition, context))
            .Where(reply => MatchesSpeakerRequirement(reply.Condition, context.HasSpeaker))
            .Where(reply => !string.IsNullOrWhiteSpace(context.LocationCity) ||
                            !reply.Reply.Contains("${location.city}", StringComparison.Ordinal))
            .ToArray();

        return matchingReplies.Length == 0 || legacySnippets.Length == 0
            ? matchingReplies
            : FilterByLegacySnippets(matchingReplies, legacySnippets);
    }

    private static bool MatchesSpeakerRequirement(string? condition, bool hasSpeaker)
    {
        var normalized = condition?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalized)) return true;

        if (string.Equals(normalized, "loopMember", StringComparison.OrdinalIgnoreCase)) return hasSpeaker;

        if (normalized.Contains("!!speaker", StringComparison.OrdinalIgnoreCase)) return hasSpeaker;

        if (normalized.Contains("!loopMember", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("!speaker", StringComparison.OrdinalIgnoreCase))
            return !hasSpeaker;

        return true;
    }

    private static JiboConditionedReply ChooseWeighted(
        IJiboRandomizer randomizer,
        IReadOnlyList<JiboConditionedReply> replies,
        bool preferHighestWeight)
    {
        if (replies.Count == 1) return replies[0];

        var maxWeight = replies.Max(reply => EffectiveWeight(reply.Weight));
        var minWeight = replies.Min(reply => EffectiveWeight(reply.Weight));
        var topTier = !preferHighestWeight || Math.Abs(maxWeight - minWeight) < 0.001
            ? replies
            : replies
                .Where(reply => Math.Abs(EffectiveWeight(reply.Weight) - maxWeight) < 0.001)
                .ToArray();
        var pool = topTier.Count > 0 ? topTier : replies.ToArray();

        if (pool.Count == 1) return pool[0];

        var totalWeight = pool.Sum(reply => EffectiveWeight(reply.Weight));
        var roll = randomizer.NextUnitInterval() * totalWeight;
        var cumulative = 0.0;

        foreach (var reply in pool)
        {
            cumulative += EffectiveWeight(reply.Weight);
            if (roll < cumulative) return reply;
        }

        return pool[^1];
    }

    private static double EffectiveWeight(double weight) => weight <= 0 ? 0.1 : weight;
}

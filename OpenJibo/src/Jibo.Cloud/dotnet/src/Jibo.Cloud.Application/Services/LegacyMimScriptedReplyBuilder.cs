using Jibo.Cloud.Application.Abstractions;

namespace Jibo.Cloud.Application.Services;

internal static class LegacyMimScriptedReplyBuilder
{
    private static readonly int[] DieFaces = [1, 2, 3, 4, 5, 6];

    internal static JiboInteractionDecision BuildScriptedDecision(
        JiboExperienceCatalog catalog,
        IJiboRandomizer randomizer,
        string intentName,
        LegacyMimConditionEvaluator.Context context,
        string? displayName,
        string? explicitMimId = null,
        params string[] legacySnippets) =>
        BuildScriptedDecision(catalog, randomizer, intentName, context, displayName, explicitMimId,
            legacySnippets, preferSnippets: false);

    internal static JiboInteractionDecision BuildScriptedDecision(
        JiboExperienceCatalog catalog,
        IJiboRandomizer randomizer,
        string intentName,
        LegacyMimConditionEvaluator.Context context,
        string? displayName,
        string? explicitMimId,
        string[] legacySnippets,
        bool preferSnippets)
    {
        if (TrySelectMimReply(
                catalog,
                randomizer,
                intentName,
                context,
                displayName,
                explicitMimId,
                legacySnippets,
                out var selection,
                preferSnippets))
        {
            return new JiboInteractionDecision(
                intentName,
                selection!.ReplyText,
                SkillPayload: LegacyMimDecisionMetadata.BuildSkillPayload(selection, explicitMimId ?? intentName),
                ContextUpdates: LegacyMimDecisionMetadata.ApplyEmotion(
                    ScriptedResponseDecisionBuilder.BuildScriptedResponseContextUpdates(),
                    selection.Emotion));
        }

        return new JiboInteractionDecision(
            intentName,
            ScriptedResponseDecisionBuilder.SelectLegacyReplyFromStrings(
                catalog.PersonalityReplies,
                randomizer,
                legacySnippets),
            ContextUpdates: ScriptedResponseDecisionBuilder.BuildScriptedResponseContextUpdates());
    }

    internal static string SelectFromBucketOrMim(
        JiboExperienceCatalog catalog,
        IJiboRandomizer randomizer,
        string intentName,
        IReadOnlyList<string> legacyReplies,
        LegacyMimConditionEvaluator.Context context,
        string? displayName,
        string? explicitMimId = null,
        params string[] legacySnippets)
    {
        if (TrySelectMimReply(
                catalog,
                randomizer,
                intentName,
                context,
                displayName,
                explicitMimId,
                legacySnippets,
                out var selection))
            return selection!.ReplyText;

        return ScriptedResponseDecisionBuilder.SelectLegacyReplyFromStrings(legacyReplies, randomizer, legacySnippets);
    }

    internal static bool TrySelectMimReply(
        JiboExperienceCatalog catalog,
        IJiboRandomizer randomizer,
        string intentName,
        LegacyMimConditionEvaluator.Context context,
        string? displayName,
        string? explicitMimId,
        string[] legacySnippets,
        out LegacyMimSelection? selection,
        bool preferSnippets = false)
    {
        selection = null;
        var mimReplies = LegacyMimIntentResolver.TryResolveReplies(catalog, intentName, explicitMimId);
        if (mimReplies is not { Count: > 0 }) return false;

        context = explicitMimId switch
        {
            "RA_JBO_FlipCoin" => context with { CoinFace = randomizer.Choose<string>(["heads", "tails"]) },
            "RA_JBO_RollOneDie" => context with { Dice = (randomizer.Choose(DieFaces), null) },
            "RA_JBO_RollTwoDice" or "RI_JBO_LikesRollingDice" => context with
            {
                Dice = (randomizer.Choose(DieFaces), randomizer.Choose(DieFaces))
            },
            _ => context
        };

        var conditionedMatches = LegacyMimReplySelector.FilterMatchingReplies(mimReplies, context);
        if (conditionedMatches.Length == 0) return false;

        if (legacySnippets.Length > 0)
        {
            var primarySnippet = legacySnippets.FirstOrDefault(snippet => !string.IsNullOrWhiteSpace(snippet));
            if (!string.IsNullOrWhiteSpace(primarySnippet))
            {
                var primaryMatches = LegacyMimReplySelector.FilterMatchingReplies(
                    mimReplies,
                    context,
                    primarySnippet);
                if (primaryMatches.Length == 0) return false;
                if (preferSnippets) conditionedMatches = primaryMatches;
            }
        }

        var fallback = legacySnippets.FirstOrDefault(snippet => !string.IsNullOrWhiteSpace(snippet)) ??
                       conditionedMatches[0].Reply ??
                       mimReplies[0].Reply;

        selection = LegacyMimReplySelector.Select(
            conditionedMatches,
            randomizer,
            context,
            displayName,
            fallback,
            explicitMimId ?? mimReplies[0].MimId ?? intentName);

        return true;
    }

    internal static LegacyMimConditionEvaluator.Context BuildScriptedContext(DateTimeOffset? referenceLocalTime = null)
    {
        var localTime = referenceLocalTime ?? DateTimeOffset.UtcNow;
        return new LegacyMimConditionEvaluator.Context(
            HolidayClaim: null,
            Holiday: null,
            CurrentDate: DateOnly.FromDateTime(localTime.DateTime),
            HasLocalDate: referenceLocalTime.HasValue,
            ReferenceMoment: localTime);
    }
}

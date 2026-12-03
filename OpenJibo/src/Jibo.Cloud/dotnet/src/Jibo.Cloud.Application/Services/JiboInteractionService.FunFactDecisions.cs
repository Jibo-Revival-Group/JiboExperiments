using Jibo.Cloud.Application.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private async Task<JiboInteractionDecision> BuildFunFactDecisionAsync(
        JiboExperienceCatalog catalog,
        DateTimeOffset? referenceLocalTime,
        CancellationToken cancellationToken)
    {
        string? fact = null;
        if (funFactProvider is not null)
        {
            try
            {
                fact = await funFactProvider.GetRandomFactAsync(cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Fall back to local facts when the provider throws unexpectedly.
            }
        }

        return string.IsNullOrWhiteSpace(fact)
            ? BuildLocalFunFactDecision(catalog, referenceLocalTime)
            : BuildFunFactReply(fact);
    }

    private JiboInteractionDecision BuildLocalFunFactDecision(
        JiboExperienceCatalog catalog, DateTimeOffset? referenceLocalTime)
    {
        const string mimId = "RA_JBO_TellFunFact";
        if (catalog.MimReplies.TryGetValue(mimId, out var replies))
        {
            var context = LegacyMimScriptedReplyBuilder.BuildScriptedContext(referenceLocalTime);
            // Use only verified facts. Some archived lines describe old records or overstate the claim.
            var verified = replies.Where(reply => reply.PromptId is
                "RA_JBO_TellFunFact_AN_01" or "RA_JBO_TellFunFact_AN_10" or "RA_JBO_TellFunFact_AN_27").ToArray();
            if (LegacyMimReplySelector.FilterMatchingReplies(verified, context).Length > 0)
            {
                var selection = LegacyMimReplySelector.Select(
                    verified, randomizer, context, displayName: null, fallbackReply: string.Empty, fallbackMimId: mimId);
                return BuildFunFactReply(selection.ReplyText, LegacyMimDecisionMetadata.BuildSkillPayload(selection, mimId));
            }
        }

        return BuildFunFactReply(randomizer.Choose(catalog.FunFactFallbacks));
    }

    private static JiboInteractionDecision BuildFunFactReply(
        string fact, IDictionary<string, object?>? payload = null)
    {
        payload ??= new Dictionary<string, object?>
        {
            ["mim_id"] = "runtime-fun-fact",
            ["mim_type"] = "announcement",
            ["prompt_id"] = "RUNTIME_FUN_FACT"
        };
        payload["replyType"] = "fun_fact";
        payload["factCategory"] = "fun_fact";
        return new JiboInteractionDecision("fun_fact", fact, "chitchat-skill", payload);
    }
}

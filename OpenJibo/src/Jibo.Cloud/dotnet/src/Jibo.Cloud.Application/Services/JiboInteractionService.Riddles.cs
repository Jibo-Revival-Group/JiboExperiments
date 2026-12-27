using Jibo.Cloud.Application.Abstractions;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private const string RiddleIntent = "robot_tell_riddle";
    private const string RiddleMim = "RA_JBO_TellRiddle";
    private readonly RiddleRotation riddleRotation = new(capacity: 4096);

    private JiboInteractionDecision BuildRiddleDecision(
        TurnContext turn, JiboExperienceCatalog catalog, DateTimeOffset? referenceLocalTime)
    {
        var context = LegacyMimScriptedReplyBuilder.BuildScriptedContext(referenceLocalTime);
        var replies = LegacyMimReplySelector.FilterMatchingReplies(
            catalog.MimReplies.GetValueOrDefault(RiddleMim) ?? [], context);
        var updates = ScriptedResponseDecisionBuilder.BuildScriptedResponseContextUpdates();
        if (replies.Length == 0)
            return new JiboInteractionDecision(RiddleIntent, "I don't have that one ready right now.", ContextUpdates: updates);

        var selected = PickRiddle(turn, replies);
        var reply = LegacyMimReplySelector.Select([selected], randomizer, context, null, selected.Reply, RiddleMim);
        return new JiboInteractionDecision(RiddleIntent, reply.ReplyText,
            SkillPayload: LegacyMimDecisionMetadata.BuildSkillPayload(reply),
            ContextUpdates: LegacyMimDecisionMetadata.ApplyEmotion(updates, reply.Emotion));
    }

    private JiboConditionedReply PickRiddle(TurnContext turn, JiboConditionedReply[] replies)
    {
        var deviceId = JiboIdentityResolver.ResolveExplicitDeviceId(turn, cloudStateStore);
        var hasDevice = !string.IsNullOrWhiteSpace(deviceId);
        var id = hasDevice ? deviceId!.Trim().ToUpperInvariant() : turn.SessionId;
        if (string.IsNullOrWhiteSpace(id) || replies.Length == 1) return randomizer.Choose(replies);

        return riddleRotation.Pick((hasDevice, id), replies, randomizer);
    }
}

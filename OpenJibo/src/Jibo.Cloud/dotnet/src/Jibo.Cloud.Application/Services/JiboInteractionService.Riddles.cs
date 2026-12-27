using Jibo.Cloud.Application.Abstractions;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private const string RiddleIntent = "robot_tell_riddle";
    private const string RiddleMim = "RA_JBO_TellRiddle";
    private const int MaxRiddleHistories = 4096;
    private readonly Dictionary<(bool HasDevice, string Id), RiddleHistory> riddleHistories = new();

    private sealed class RiddleHistory
    {
        public HashSet<string> Told { get; } = new(StringComparer.Ordinal);
        public string? Last { get; set; }
    }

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

        lock (riddleHistories)
        {
            var key = (hasDevice, id);
            if (!riddleHistories.TryGetValue(key, out var history))
            {
                if (riddleHistories.Count >= MaxRiddleHistories)
                    riddleHistories.Remove(riddleHistories.Keys.First());
                riddleHistories[key] = history = new RiddleHistory();
            }

            var choices = replies.Where(reply => !history.Told.Contains(RiddleKey(reply))).ToArray();
            if (choices.Length == 0)
            {
                history.Told.Clear();
                choices = replies.Where(reply => RiddleKey(reply) != history.Last).ToArray();
                if (choices.Length == 0) choices = replies;
            }

            var selected = randomizer.Choose(choices);
            history.Last = RiddleKey(selected);
            history.Told.Add(history.Last);
            return selected;
        }
    }

    private static string RiddleKey(JiboConditionedReply reply) => reply.PromptId ?? reply.Reply;
}

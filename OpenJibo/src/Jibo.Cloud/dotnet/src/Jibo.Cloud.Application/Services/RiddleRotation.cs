using Jibo.Cloud.Application.Abstractions;

namespace Jibo.Cloud.Application.Services;

internal sealed class RiddleRotation
{
    private readonly int capacity;
    private readonly Dictionary<(bool HasDevice, string Id), LinkedListNode<History>> histories = new();
    private readonly LinkedList<History> useOrder = new();

    internal RiddleRotation(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        this.capacity = capacity;
    }

    internal JiboConditionedReply Pick(
        (bool HasDevice, string Id) key, JiboConditionedReply[] replies, IJiboRandomizer randomizer)
    {
        lock (histories)
        {
            if (histories.TryGetValue(key, out var node))
            {
                useOrder.Remove(node);
                useOrder.AddLast(node);
            }
            else
            {
                if (histories.Count == capacity)
                {
                    histories.Remove(useOrder.First!.Value.Key);
                    useOrder.RemoveFirst();
                }

                node = useOrder.AddLast(new History(key));
                histories.Add(key, node);
            }

            var history = node.Value;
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

    private sealed class History((bool HasDevice, string Id) key)
    {
        public (bool HasDevice, string Id) Key { get; } = key;
        public HashSet<string> Told { get; } = new(StringComparer.Ordinal);
        public string? Last { get; set; }
    }
}

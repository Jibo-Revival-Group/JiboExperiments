using Jibo.Cloud.Domain.Models;
using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private DeviceRegistration? FindRegisteredTurnDevice(TurnContext turn)
    {
        var deviceId = ReadTenantAttribute(turn, "registeredDeviceId");
        var registeredId = deviceId ?? ReadTenantAttribute(turn, "registeredRobotId");
        if (string.IsNullOrWhiteSpace(registeredId)) return null;

        var device = cloudStateStore?.FindDeviceByFriendlyId(registeredId);
        return device is { IsActive: true, IsHidden: false, ArchivedUtc: null } &&
               (string.Equals(device.DeviceId, registeredId, StringComparison.OrdinalIgnoreCase) ||
                deviceId is null && string.Equals(device.RobotId, registeredId, StringComparison.OrdinalIgnoreCase))
            ? device : null;
    }

    private JiboInteractionDecision ApplySavedSpeechStyle(TurnContext turn, JiboInteractionDecision decision)
    {
        if (decision.IntentName != "knowledge_search" || decision.SkillPayload is not { } payload ||
            payload.ContainsKey("esml") || FindRegisteredTurnDevice(turn) is not { } device)
            return decision;

        var style = RobotSpeechStylePreference.Read(personalMemoryStore,
            cloudStateStore?.GetUserDeviceLink(device.DeviceId));
        if (style == RobotSpeechStylePreference.Default) return decision;

        return decision with
        {
            SkillPayload = new Dictionary<string, object?>(payload, StringComparer.OrdinalIgnoreCase)
            {
                ["speechStyle"] = style
            }
        };
    }

    private static JiboInteractionDecision? TryBuildVoiceStylePreview(string command)
    {
        var style = TranscriptTextNormalizer.StripTrailingCourtesyWords(command) switch
        {
            "preview your normal voice" or "preview your neutral voice" => "neutral",
            "preview your enthusiastic voice" => "enthusiastic",
            "preview your sheepish voice" => "sheepish",
            _ => null
        };
        if (style is null) return null;

        const string sample = "I am glad we get to spend time together today.";
        return new JiboInteractionDecision("voice_style_preview", sample, "chitchat-skill",
            new Dictionary<string, object?>
            {
                ["esml"] = $"<speak><style set='{style}'>{sample}</style></speak>",
                ["mim_id"] = "runtime-voice-style-preview",
                ["prompt_id"] = $"voice-style-preview-{style}"
            });
    }
}

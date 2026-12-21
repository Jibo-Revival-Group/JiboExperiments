namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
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

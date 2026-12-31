using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed class DemoConversationBroker(JiboInteractionService interactionService) : IConversationBroker
{
    private readonly TimeSpan _followUpTimeout = TimeSpan.FromSeconds(6);

    public async Task<ResponsePlan> HandleTurnAsync(TurnContext turn, CancellationToken cancellationToken = default)
    {
        var decision = await interactionService.BuildDecisionAsync(turn, cancellationToken);
        var keepMicOpen = ShouldKeepMicOpen(decision.IntentName);

        var plan = new ResponsePlan
        {
            SessionId = turn.SessionId,
            Status = ResponseStatus.Succeeded,
            IntentName = decision.IntentName,
            Topic = "conversation",
            DeviceId = turn.DeviceId,
            TargetHost = turn.HostName,
            DebugRoute = "demo-broker",
            Actions =
            {
                new SpeakAction
                {
                    Sequence = 0,
                    Text = decision.ReplyText,
                    Voice = "griffin"
                }
            },
            FollowUp = keepMicOpen
                ? new FollowUpPolicy
                {
                    KeepMicOpen = true,
                    Timeout = _followUpTimeout,
                    ExpectedTopic = "conversation"
                }
                : FollowUpPolicy.None,
            ContextUpdates = decision.ContextUpdates is not null
                ? new Dictionary<string, object?>(decision.ContextUpdates, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, object?>(),
            ProtocolMetadata = new Dictionary<string, object?>
            {
                ["host"] = turn.HostName,
                ["service"] = turn.ProtocolService,
                ["operation"] = turn.ProtocolOperation
            }
        };

        if (keepMicOpen)
            plan.Actions.Add(new ListenAction
            {
                Sequence = 1,
                Timeout = _followUpTimeout,
                Mode = "follow-up"
            });

        if (!string.IsNullOrWhiteSpace(decision.SkillName) ||
            (decision.SkillPayload is { Count: > 0 }))
            plan.Actions.Add(new InvokeNativeSkillAction
            {
                Sequence = 2,
                SkillName = string.IsNullOrWhiteSpace(decision.SkillName) ? "chitchat-skill" : decision.SkillName,
                Payload = decision.SkillPayload ?? new Dictionary<string, object?>()
            });

        return plan;
    }

    private static bool ShouldKeepMicOpen(string? intentName)
    {
        return intentName switch
        {
            "cloud_version" => false,
            "voice_style_preview" => false,
            "robot_flavor" => false,
            "memory_set_name" => false,
            "memory_get_name" => false,
            "memory_set_birthday" => false,
            "memory_get_birthday" => false,
            "memory_set_important_date" => false,
            "memory_get_important_date" => false,
            "memory_set_preference" => false,
            "memory_get_preference" => false,
            "memory_set_affinity" => false,
            "memory_get_affinity" => false,
            "word_of_the_day" => false,
            "word_of_the_day_guess" => false,
            WordOfDayOffer.TutorialIntent => false,
            "radio" => false,
            "radio_genre" => false,
            "bad_apple" => false,
            "stop" => false,
            "robot_partial_nevermind" => false,
            "volume_up" => false,
            "volume_down" => false,
            "volume_to_value" => false,
            "volume_query" => false,
            "time" => false,
            "date" => false,
            "day" => false,
            "clock_open" => false,
            "clock_menu" => false,
            "timer_menu" => false,
            "alarm_menu" => false,
            "timer_delete" => false,
            "alarm_delete" => false,
            "timer_cancel" => false,
            "alarm_cancel" => false,
            "timer_value" => false,
            "alarm_value" => false,
            "photo_gallery" => false,
            "snapshot" => false,
            "photobooth" => false,
            "news" => false,
            "trigger_ignored" => false,
            "skill_listen" => false,
            "prompt_echo" => false,
            "robot_knock_knock_reply" => false,
            "proactive_greeting" => false,
            "proactive_birthday_greeting" => false,
            "proactive_pizza_day" => false,
            "proactive_pizza_preference" => false,
            "proactive_pizza_fact" => false,
            "proactive_fun_fact" => false,
            "proactive_joke" => false,
            "proactive_word_game_suggestion" => false,
            "proactive_scripted_surprise" => false,
            "proactive_offer_declined" => false,
            "surprise" => false,
            "ha_lights_off" => false,
            "ha_lights_on" => false,
            "ha_climate_set_temp" => true,
            "ha_climate_cool_down" => true,
            "ha_climate_warm_up" => true,
            "ha_climate_get_temp" => true,
            "ha_climate_clarify" => true,
            _ => true
        };
    }
}

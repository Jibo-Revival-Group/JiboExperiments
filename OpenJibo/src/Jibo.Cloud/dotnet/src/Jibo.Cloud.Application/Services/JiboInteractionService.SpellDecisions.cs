using Jibo.Cloud.Application.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private JiboInteractionDecision BuildSpellDecision(
        JiboExperienceCatalog catalog, string transcript, GreetingPresenceProfile presence)
    {
        SpellCommandParser.TryParse(transcript, out var word);
        var reply = SpellSpokenReplyFormatter.Format(word);
        if (word is not null) return new JiboInteractionDecision("spell_word", reply);

        var speakerName = presence.SpeakerId is { } speakerId
            ? presence.LoopUserFirstNames.GetValueOrDefault(speakerId)
            : null;
        return BuildPerformanceDecision(catalog, "spell_word", reply, "JBO_HowDoYouSpell", speakerName: speakerName);
    }
}

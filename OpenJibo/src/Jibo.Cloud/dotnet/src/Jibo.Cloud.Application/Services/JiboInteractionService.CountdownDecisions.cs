using Jibo.Runtime.Abstractions;

namespace Jibo.Cloud.Application.Services;

public sealed partial class JiboInteractionService
{
    private JiboInteractionDecision BuildCountdownDecision(TurnContext turn, string transcript, DateTimeOffset? referenceLocalTime)
    {
        HowLongUntilCommandParser.TryParse(transcript, out var targetPhrase);
        return BuildCountdownForTarget(turn, targetPhrase, referenceLocalTime);
    }

    private JiboInteractionDecision BuildCountdownForTarget(TurnContext turn, string? targetPhrase, DateTimeOffset? referenceLocalTime)
    {
        var referenceDate = DateOnly.FromDateTime(referenceLocalTime?.DateTime ?? DateTime.UtcNow);
        if (holidayCountdownCatalog is not null &&
            new CountdownTargetResolver(holidayCountdownCatalog).TryResolve(targetPhrase, out var target))
        {
            var nextOccurrence = target.ResolveNextOccurrence(referenceDate);
            return new JiboInteractionDecision("countdown", CountdownSpokenReplyFormatter.Format(
                target.Label, HolidayDateCalculator.CountDaysUntil(referenceDate, nextOccurrence)));
        }

        if (targetPhrase is not null && FindUpcomingLoopHoliday(turn, referenceDate, targetPhrase) is { } holiday)
        {
            var name = holiday.Name.Trim();
            var daysUntil = HolidayDateCalculator.CountDaysUntil(referenceDate, holiday.Date);
            return new JiboInteractionDecision("countdown", daysUntil < 0
                ? $"{name} is happening now."
                : CountdownSpokenReplyFormatter.Format(name, daysUntil));
        }

        return new JiboInteractionDecision("countdown", CountdownSpokenReplyFormatter.FormatUnresolvedTarget());
    }
}

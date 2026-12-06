namespace Jibo.Cloud.Application.Services;

internal static class LegacyMimConditionEvaluator
{
    internal readonly record struct Context(
        string? HolidayClaim,
        string? Holiday,
        DateOnly CurrentDate,
        string? PodClaim = null,
        string? Pod = null,
        bool HasSpeaker = false,
        string? Emotion = null,
        DateOnly? RobotBirthdate = null,
        string? CoinFace = null,
        (int First, int? Second)? Dice = null,
        DateOnly? SpeakerBirthdate = null,
        bool? HasReferent = null,
        string? HomeCountryCode = null,
        string? ReferentName = null,
        DateOnly? ReferentBirthdate = null,
        double? EmotionValence = null,
        string? RobotColor = null,
        string? LocationCity = null,
        bool? SpeakerIsLoopOwner = null,
        int? DaysFromHanukkahStart = null,
        bool HasLocalDate = false,
        string? LoopMemberList = null,
        bool IsSongPerformance = false,
        int? LocalHour = null,
        IReadOnlyList<string>? ActiveHolidays = null,
        int? LoopMemberCount = null,
        string? ReferentGender = null,
        DateTimeOffset? ReferenceMoment = null);

    internal static bool Matches(string? condition, Context context)
    {
        var normalized = Normalize(condition);
        if (string.IsNullOrWhiteSpace(normalized)) return true;

        return SplitTopLevel(normalized, "||")
            .Any(clause => MatchesAndClause(clause, context));
    }

    private static bool MatchesAndClause(string clause, Context context)
    {
        foreach (var part in SplitTopLevel(clause, "&&"))
        {
            if (!MatchesAtomic(part.Trim(), context)) return false;
        }

        return true;
    }

    private static bool MatchesAtomic(string atom, Context context)
    {
        if (string.IsNullOrWhiteSpace(atom)) return true;

        if (atom.StartsWith('(') && atom.EndsWith(')'))
            return Matches(atom[1..^1].Trim(), context);

        if (string.Equals(atom, "loopMember", StringComparison.OrdinalIgnoreCase))
            return context.HasSpeaker;

        if (string.Equals(atom, "!speaker", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(atom, "!loopMember", StringComparison.OrdinalIgnoreCase))
            return !context.HasSpeaker;

        if (string.Equals(atom, "!!speaker", StringComparison.OrdinalIgnoreCase))
            return context.HasSpeaker;

        if (atom == "songPerformance") return context.IsSongPerformance;
        if (atom == "!songPerformance") return !context.IsSongPerformance;

        if (atom == "!!loop.list") return !string.IsNullOrWhiteSpace(context.LoopMemberList);
        if (atom.StartsWith("loop.count", StringComparison.Ordinal))
            return atom["loop.count".Length..].Replace(" ", "", StringComparison.Ordinal) switch
            {
                "==1" => context.LoopMemberCount == 1,
                "==2" => context.LoopMemberCount == 2,
                ">1" => context.LoopMemberCount is > 1,
                ">2" => context.LoopMemberCount is > 2,
                _ => false
            };
        if (atom == "!!loop.owner") return context.SpeakerIsLoopOwner.HasValue;
        if (atom == "loop.owner === speaker") return context.HasSpeaker && context.SpeakerIsLoopOwner == true;

        const string hanukkahRange = "hanukkah.daysFromStart(";
        if (atom.StartsWith(hanukkahRange, StringComparison.Ordinal) && atom.EndsWith(')'))
            return context.DaysFromHanukkahStart is { } day &&
                   atom[hanukkahRange.Length..^1].Split(',') is [var first, var last] &&
                   int.TryParse(first, out var start) && int.TryParse(last, out var end) &&
                   day >= start && day <= end;

        switch (atom)
        {
            case "_now.getLocalTime().hour >= 21": return context.LocalHour is >= 21;
            case "dt.now.getLocalTime().hour >= 16": return context.LocalHour is >= 16;
            case "dt.now.getLocalTime().hour <= 15": return context.LocalHour is <= 15;
            case "dt.now.getLocalTime().hour >= 0": return context.LocalHour is >= 0;
            case "dt.now.getLocalTime().hour <= 4": return context.LocalHour is <= 4;
            case "dt.now.getLocalTime().hour >4": return context.LocalHour is > 4;
        }

        const string activeHolidays = "activeHolidays.has(";
        if (atom.StartsWith(activeHolidays, StringComparison.Ordinal) && atom.EndsWith(')'))
            return context.ActiveHolidays is { } names &&
                   JiboHolidayGreeting.IsClaimedHolidayToday(Unquote(atom[activeHolidays.Length..^1]), names);

        if (atom is "!!dt.day" or "!!dt.dayOfYear" or "!!dt.date")
            return context.HasLocalDate;

        if (atom == "!!location.city")
            return !string.IsNullOrWhiteSpace(context.LocationCity);

        // The original Dog-year scripts were authored for 2018. The zodiac repeats every 12 years.
        if (string.Equals(atom, "lunarNewYearOfDog", StringComparison.OrdinalIgnoreCase))
            return (context.CurrentDate.Year - 2018) % 12 == 0;

        if (context.HasReferent is { } hasReferent)
        {
            if (atom == "!!referent") return hasReferent;
            if (atom == "!referent") return !hasReferent;
        }

        if (context.ReferentBirthdate is { } referentBirthdate)
        {
            var isBirthday = context.CurrentDate.Month == referentBirthdate.Month &&
                             context.CurrentDate.Day == referentBirthdate.Day;
            if (atom == "referent.isBirthday") return isBirthday;
            if (atom == "!referent.isBirthday") return !isBirthday;
        }

        if (context.SpeakerBirthdate is { } speakerBirthdate)
        {
            var isBirthday = context.CurrentDate.Month == speakerBirthdate.Month &&
                             context.CurrentDate.Day == speakerBirthdate.Day;
            if (atom == "speaker.isBirthday") return isBirthday;
            if (atom == "!speaker.isBirthday") return !isBirthday;
        }

        if (string.Equals(atom, "!jibo.emotion", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(context.Emotion) && context.EmotionValence is null;

        if (context.EmotionValence is { } valence)
        {
            switch (atom.Replace(" ", "", StringComparison.Ordinal))
            {
                case "jibo.emotion.valence==0": return valence == 0;
                case "jibo.emotion.valence<0": return valence < 0;
                case "jibo.emotion.valence>0": return valence > 0;
            }
        }

        if (context.CoinFace is { } face &&
            TryMatchEquality(atom.Replace(" ", "", StringComparison.Ordinal), "coin.a", out var expectedFace))
            return StringEquals(expectedFace, face);

        if (context.Dice is { } dice)
        {
            var expression = atom.Replace(" ", "", StringComparison.Ordinal);
            if (TryMatchEquality(expression, "dice.a", out var first) && int.TryParse(first, out var a))
                return dice.First == a;
            if (dice.Second is { } second)
            {
                if (expression == "dice.a!==dice.b") return dice.First != second;
                if (TryMatchEquality(expression, "dice.b", out var expectedSecond) && int.TryParse(expectedSecond, out var b))
                    return second == b;
                if (TryMatchEquality(expression, "(dice.a+dice.b)", out var sum) && int.TryParse(sum, out var total))
                    return dice.First + second == total;
            }
        }

        if (context.RobotBirthdate is { } birthdate)
        {
            var isBirthday = context.CurrentDate.Month == birthdate.Month && context.CurrentDate.Day == birthdate.Day;
            switch (atom.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant())
            {
                case "!!jibo": return true;
                case "jibo.isbirthday": return isBirthday;
                case "!jibo.isbirthday": return !isBirthday;
                case "jibo.age.days.value>1": return context.CurrentDate.DayNumber - birthdate.DayNumber > 1;
                case "jibo.age.value==0": return context.CurrentDate == birthdate;
                case "jibo.age.value>=1": return JiboInteractionService.ComputeAgeYears(context.CurrentDate, birthdate) >= 1;
            }
        }

        if (TryMatchEquality(atom, "jibo.color", out var colorExpected))
            return StringEquals(colorExpected, context.RobotColor);

        if (TryMatchEquality(atom, "referent.gender", out var genderExpected))
            return StringEquals(genderExpected, context.ReferentGender);

        if (TryMatchEquality(atom, "holidayclaim", out var holidayClaimExpected))
            return StringEquals(holidayClaimExpected, context.HolidayClaim);

        if (TryMatchEquality(atom, "holiday", out var holidayExpected))
        {
            var holiday = context.Holiday ?? context.HolidayClaim;
            return StringEquals(holidayExpected, holiday);
        }

        if (TryMatchEquality(atom, "podclaim", out var podClaimExpected))
            return StringEquals(podClaimExpected, context.PodClaim);

        if (TryMatchEquality(atom, "pod", out var podExpected))
        {
            var pod = context.PodClaim ?? context.Pod;
            return StringEquals(podExpected, pod);
        }

        if (TryMatchEquality(atom, "jibo.emotion", out var emotionExpected))
        {
            var actual = string.IsNullOrWhiteSpace(context.Emotion) ? "NEUTRAL" : context.Emotion;
            return StringEquals(emotionExpected, actual);
        }

        if (atom.Contains("isinrange(", StringComparison.OrdinalIgnoreCase))
            return JiboLegacyDateRange.MatchesDateRangeCondition(atom, context.CurrentDate);

        const string homeRegionCall = "location.home.isInRegion(";
        if (atom.StartsWith(homeRegionCall, StringComparison.OrdinalIgnoreCase) && atom.EndsWith(')'))
            return StringEquals(Unquote(atom[homeRegionCall.Length..^1]), context.HomeCountryCode);

        return false;
    }

    private static bool TryMatchEquality(string atom, string key, out string expected)
    {
        expected = string.Empty;
        if (!atom.StartsWith(key, StringComparison.OrdinalIgnoreCase)) return false;

        var comparison = atom[key.Length..].TrimStart();
        foreach (var op in new[] { "===", "==" })
        {
            if (!comparison.StartsWith(op, StringComparison.Ordinal)) continue;

            expected = Unquote(comparison[op.Length..]);
            return true;
        }

        return false;
    }

    private static IEnumerable<string> SplitTopLevel(string text, string delimiter)
    {
        var depth = 0;
        var start = 0;

        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
            }

            if (depth != 0 || index + delimiter.Length > text.Length) continue;

            if (!text.AsSpan(index, delimiter.Length).Equals(delimiter, StringComparison.Ordinal)) continue;

            yield return text[start..index].Trim();
            index += delimiter.Length - 1;
            start = index + 1;
        }

        yield return text[start..].Trim();
    }

    private static string Unquote(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed.StartsWith('"') && trimmed.EndsWith('"')) ||
             (trimmed.StartsWith('\'') && trimmed.EndsWith('\''))))
            return trimmed[1..^1];

        return trimmed;
    }

    private static bool StringEquals(string left, string? right)
    {
        return !string.IsNullOrWhiteSpace(right) &&
               string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string? condition) =>
        string.IsNullOrWhiteSpace(condition)
            ? string.Empty
            : condition.Trim()
                .Replace(" && ", "&&", StringComparison.Ordinal)
                .Replace(" || ", "||", StringComparison.Ordinal);
}

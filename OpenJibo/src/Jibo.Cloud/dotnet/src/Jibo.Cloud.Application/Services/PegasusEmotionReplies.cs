namespace Jibo.Cloud.Application.Services;

public static class PegasusEmotionReplies
{
    internal const string HowJiboFeelsMim = "RN_WhatAreYouFeeling";
    internal const string HappyEncouragementMim = "OI_JBO_ShouldBeHappy";

    private static readonly (string Emotion, string[] Phrases)[] Questions =
    [
        ("Afraid", ["are you afraid", "are you terrified", "do you feel scared"]),
        ("Amused", ["are you amused", "are you entertained", "do you feel amused"]),
        ("Angry", ["are you angry", "are you enraged", "do you feel bitter", "how angry are you"]),
        ("Annoyed", ["are you annoyed", "are you cranky", "do you feel frustrated"]),
        ("Anxious", ["are you anxious", "are you agitated", "are you uncomfortable"]),
        ("Confident", ["are you confident", "do you feel self assured"]),
        ("Confused", ["are you confused", "are you lost", "are you unsure", "do you feel lost"]),
        ("Embarrassed", ["are you ashamed", "are you embarrassed"]),
        ("Happy", ["are you happy", "are you jovial", "are you overjoyed", "are you pleased",
            "do you feel ecstatic", "do you feel jovial"]),
        ("Jealous", ["are you envious", "are you jealous", "do you feel envious", "do you feel jealous", "how jealous are you"]),
        ("Lonely", ["are you alone", "are you lonely", "are you lonesome", "do you feel alone"]),
        ("Proud", ["are you honored", "are you proud", "do you feel honored", "do you feel proud"]),
        ("Sad", ["are you sad", "are you depressed", "are you feeling blue", "do you feel gloomy", "how sad are you"]),
    ];

    private static readonly IReadOnlyDictionary<string, string> ByEmotion = Questions.ToDictionary(
        question => question.Emotion, question => "RI_JBO_Is" + question.Emotion, StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, string> ByPhrase = Questions
        .SelectMany(question => question.Phrases.Select(phrase => (phrase, question.Emotion)))
        .ToDictionary(question => question.phrase, question => ByEmotion[question.Emotion], StringComparer.Ordinal);

    private static readonly (string Emotion, string[] Words)[] ObservationWords =
    [
        ("Afraid", ["afraid", "scared", "bugging out", "freaked out", "freaking out", "frightened", "spooked"]),
        ("Amused", ["amused", "entertained", "giggly"]),
        ("Angry", ["angry", "bitter", "fuming", "furious", "incensed", "infuriated", "irate", "mad", "outraged"]),
        ("Annoyed", ["annoyed", "cranky", "frustrated", "irked", "irritable", "perturbed", "sulky"]),
        ("Anxious", ["anxious", "agitated", "concerned", "high strung", "jumpy", "nervous", "restless",
            "uncomfortable", "uneasy", "worried"]),
        ("Confident", ["confident", "secure", "self assured", "self confident"]),
        ("Confused", ["baffled", "bewildered", "clueless", "confused", "stumped", "thrown off", "uncertain", "unclear", "unsure"]),
        ("Embarrassed", ["apologetic", "blushing", "embarrassed", "insecure", "mortified", "regretful", "shamed", "sheepish"]),
        ("Happy", ["carefree", "chipper", "content", "delighted", "enthusiastic", "giddy", "glad", "happy", "joyous",
            "pleased", "thrilled"]),
        ("Jealous", ["envious", "jealous", "possessive"]),
        ("Lonely", ["alone", "lonely", "lonesome"]),
        ("Proud", ["honored", "proud"]),
        ("Sad", ["sad", "desperate", "disappointed", "distressed", "downcast", "feeling down", "heartbroken",
            "heartsick", "miserable", "somber", "upset"]),
    ];

    private static readonly IReadOnlyDictionary<string, string> EmotionByObservationWord = ObservationWords
        .SelectMany(group => group.Words.Select(word => (word, group.Emotion)))
        .ToDictionary(entry => entry.word, entry => entry.Emotion, StringComparer.Ordinal);

    private static readonly string[] ObservationLeadIns = ["i feel like ", "i think ", "in my opinion "];

    private static readonly (string Lead, string MimPrefix)[] ObservationLeads =
    [
        ("you aren't ", "OI_JBO_IsNot"),
        ("you aren t ", "OI_JBO_IsNot"),
        ("you are not ", "OI_JBO_IsNot"),
        ("you're not ", "OI_JBO_IsNot"),
        ("you re not ", "OI_JBO_IsNot"),
        ("you seem ", "OI_JBO_Seems"),
        ("you look ", "OI_JBO_Seems"),
        ("you are acting ", "OI_JBO_Is"),
        ("you're acting ", "OI_JBO_Is"),
        ("you re acting ", "OI_JBO_Is"),
        ("you are ", "OI_JBO_Is"),
        ("you're ", "OI_JBO_Is"),
        ("you re ", "OI_JBO_Is"),
    ];

    private static readonly HashSet<string> MimIds = new(ByEmotion.Values.Concat(
        ObservationWords.SelectMany(group => new[] { "OI_JBO_Is", "OI_JBO_IsNot", "OI_JBO_Seems" }
            .Select(prefix => prefix + group.Emotion))), StringComparer.Ordinal);

    public static bool HasAuthoredReply(string mimId) =>
        mimId is HowJiboFeelsMim or HappyEncouragementMim || MimIds.Contains(mimId);

    public static bool HasAuthoredAnimation(string? mimId) => mimId is HowJiboFeelsMim or HappyEncouragementMim;

    internal static string? ResolvePhrase(string transcript)
    {
        var phrase = TranscriptTextNormalizer.StripTrailingCourtesyWords(
            TranscriptTextNormalizer.StripLeadingWakePhrase(transcript));
        const string rightNow = " right now";
        if (phrase.EndsWith(rightNow, StringComparison.Ordinal)) phrase = phrase[..^rightNow.Length];
        if (phrase is "what are you feeling" or "how do you feel today") return HowJiboFeelsMim;
        if (phrase is "be content" or "be giddy" or "you should be chipper" or "you should be on cloud nine" or "you should be happy")
            return HappyEncouragementMim;
        if (ByPhrase.TryGetValue(phrase, out var question)) return question;

        phrase = TranscriptTextNormalizer.StripLeadingPhrases(phrase, ObservationLeadIns);
        foreach (var (lead, mimPrefix) in ObservationLeads)
        {
            if (!phrase.StartsWith(lead, StringComparison.Ordinal)) continue;
            return EmotionByObservationWord.TryGetValue(phrase[lead.Length..], out var emotion)
                ? mimPrefix + emotion
                : null;
        }
        return null;
    }

    internal static string? ResolveStructured(string? clientIntent, string? emotion)
    {
        if (string.Equals(clientIntent, "emotionQuery", StringComparison.OrdinalIgnoreCase)) return HowJiboFeelsMim;
        if (emotion is null || !ByEmotion.TryGetValue(emotion.Trim(), out var question)) return null;

        if (string.Equals(clientIntent, "jiboShouldBeDescriptor", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(emotion.Trim(), "Happy", StringComparison.OrdinalIgnoreCase)) return HappyEncouragementMim;
        if (string.Equals(clientIntent, "isJiboDescriptor", StringComparison.OrdinalIgnoreCase)) return question;
        var suffix = question["RI_JBO_Is".Length..];
        if (string.Equals(clientIntent, "jiboIsDescriptor", StringComparison.OrdinalIgnoreCase)) return "OI_JBO_Is" + suffix;
        if (string.Equals(clientIntent, "jiboIsNotDescriptor", StringComparison.OrdinalIgnoreCase)) return "OI_JBO_IsNot" + suffix;
        return null;
    }
}

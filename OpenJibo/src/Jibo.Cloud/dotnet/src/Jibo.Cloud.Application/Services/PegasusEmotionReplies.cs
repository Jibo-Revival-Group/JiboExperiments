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
        ("Afraid", ["afraid", "scared", "bugged out", "bugging out", "fearful", "freaked out", "freaking out",
            "frightened", "spooked", "terrified"]),
        ("Amused", ["amused", "entertained", "giggly"]),
        ("Angry", ["angry", "bitter", "enraged", "fuming", "furious", "incensed", "infuriated", "irate",
            "mad", "offended", "outraged"]),
        ("Annoyed", ["aggravated", "annoyed", "cranky", "frustrated", "grumpy", "irked", "irritable", "irritated",
            "perturbed", "sulking", "sulky", "testy"]),
        ("Anxious", ["a wreck", "agitated", "antsy", "anxious", "concerned", "disturbed", "edgy", "fidgety",
            "high strung", "jumpy", "nervous", "neurotic", "restless", "stressed", "tense", "uncomfortable",
            "uneasy", "uptight", "worried"]),
        ("Confident", ["confident", "secure", "self assured", "self confident"]),
        ("Confused", ["at a loss", "baffled", "bewildered", "clueless", "confused", "flustered", "lost",
            "mixed up", "perplexed", "puzzled", "stumped", "thrown off", "uncertain", "unclear", "unsure"]),
        ("Embarrassed", ["apologetic", "ashamed", "blushing", "embarrassed", "humbled", "humiliated", "insecure",
            "mortified", "regretful", "remorseful", "self conscious", "shamed", "sheepish"]),
        ("Happy", ["carefree", "cheerful", "chipper", "content", "delighted", "ecstatic", "elated",
            "enthusiastic", "giddy", "glad", "happy", "inspired", "jolly", "jovial", "joyful", "joyous",
            "on cloud nine", "overjoyed", "perky", "pleased", "thrilled", "upbeat"]),
        ("Jealous", ["envious", "jealous", "possessive"]),
        ("Lonely", ["alone", "lonely", "lonesome"]),
        ("Proud", ["honored", "proud"]),
        ("Sad", ["brokenhearted", "bummed", "bummed out", "dejected", "depressed", "desperate", "devastated",
            "disappointed", "distressed", "downcast", "downhearted", "feeling blue", "feeling down", "gloomy",
            "heartbroken", "heartsick", "in a bad mood", "in a funk", "miserable", "moody", "mournful",
            "out of sorts", "sad", "somber", "sorrowful", "sullen", "troubled", "unhappy", "upset"]),
    ];

    private static readonly IReadOnlyDictionary<string, string> EmotionByObservationWord = ObservationWords
        .SelectMany(group => group.Words.Select(word => (word, group.Emotion)))
        .ToDictionary(entry => entry.word, entry => entry.Emotion, StringComparer.Ordinal);

    private static readonly string[] ObservationLeadIns =
        ["i feel like", "i feel as though", "i think", "i believe", "i assume", "in my opinion", "so"];

    private static readonly string[] EmotionQualifiers =
        ["actually", "absolutely", "all that", "also", "extremely", "incredibly", "kind of", "kinda", "pretty",
            "really", "so", "sort of", "sorta", "too", "very"];

    private static readonly string[] TimeSuffixes = [" right now", " at the moment", " today", " now"];
    private static readonly string[] DegreeQuestionEndings = [" are you feeling", " are you", " do you feel"];

    private static readonly (string Lead, string MimPrefix)[] DescriptorLeads =
    [
        ("are you feeling ", "RI_JBO_Is"),
        ("are you ", "RI_JBO_Is"),
        ("do you feel ", "RI_JBO_Is"),
        ("do you think you re ", "RI_JBO_Is"),
        ("do you think you are ", "RI_JBO_Is"),
        ("you aren t feeling ", "OI_JBO_IsNot"),
        ("you aren t ", "OI_JBO_IsNot"),
        ("you are not feeling ", "OI_JBO_IsNot"),
        ("you are not ", "OI_JBO_IsNot"),
        ("you re not feeling ", "OI_JBO_IsNot"),
        ("you re not ", "OI_JBO_IsNot"),
        ("you don t feel ", "OI_JBO_IsNot"),
        ("you do not feel ", "OI_JBO_IsNot"),
        ("you never feel ", "OI_JBO_IsNot"),
        ("you don t seem to be ", "OI_JBO_IsNot"),
        ("you do not seem to be ", "OI_JBO_IsNot"),
        ("you don t seem ", "OI_JBO_IsNot"),
        ("you do not seem ", "OI_JBO_IsNot"),
        ("you don t look ", "OI_JBO_IsNot"),
        ("you do not look ", "OI_JBO_IsNot"),
        ("you don t sound ", "OI_JBO_IsNot"),
        ("you do not sound ", "OI_JBO_IsNot"),
        ("you seem to be ", "OI_JBO_Seems"),
        ("you seem ", "OI_JBO_Seems"),
        ("you look like you are ", "OI_JBO_Seems"),
        ("you look like you re ", "OI_JBO_Seems"),
        ("you look ", "OI_JBO_Seems"),
        ("you sound like you are ", "OI_JBO_Seems"),
        ("you sound like you re ", "OI_JBO_Seems"),
        ("you sound ", "OI_JBO_Seems"),
        ("you appear to be ", "OI_JBO_Seems"),
        ("you appear ", "OI_JBO_Seems"),
        ("you are feeling ", "OI_JBO_Is"),
        ("you re feeling ", "OI_JBO_Is"),
        ("you are acting ", "OI_JBO_Is"),
        ("you re acting ", "OI_JBO_Is"),
        ("you feel ", "OI_JBO_Is"),
        ("you are ", "OI_JBO_Is"),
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
            TranscriptTextNormalizer.StripLeadingWakePhrase(transcript.Replace('\'', ' ')));
        if (TimeSuffixes.FirstOrDefault(suffix => phrase.EndsWith(suffix, StringComparison.Ordinal)) is { } timeSuffix)
            phrase = phrase[..^timeSuffix.Length];
        if (phrase is "what are you feeling" or "how do you feel" or "how are you feeling" or
            "how re you feeling" or "how you feeling" or "how ya feeling" or
            "how are you doing" or "how are you doin" or "how are ya doing" or "how are ya doin" or
            "how ya doing" or "how ya doin" or "how you doing" or "how you doin" or
            "how is it going" or "how s it going" or "how is your mood" or "how s your mood")
            return HowJiboFeelsMim;
        if (phrase is "be content" or "be giddy" or "you should be chipper" or "you should be on cloud nine" or "you should be happy")
            return HappyEncouragementMim;
        if (ByPhrase.TryGetValue(phrase, out var question)) return question;

        if (phrase.StartsWith("how ", StringComparison.Ordinal) &&
            DegreeQuestionEndings.FirstOrDefault(ending => phrase.EndsWith(ending, StringComparison.Ordinal)) is { } degreeEnding &&
            phrase.Length > "how ".Length + degreeEnding.Length)
        {
            var descriptor = TranscriptTextNormalizer.StripLeadingPhrases(phrase["how ".Length..^degreeEnding.Length], EmotionQualifiers);
            if (EmotionByObservationWord.TryGetValue(descriptor, out var emotion)) return ByEmotion[emotion];
        }

        phrase = TranscriptTextNormalizer.StripLeadingPhrases(phrase, ObservationLeadIns);
        foreach (var (lead, mimPrefix) in DescriptorLeads)
        {
            if (!phrase.StartsWith(lead, StringComparison.Ordinal)) continue;
            var descriptor = TranscriptTextNormalizer.StripLeadingPhrases(phrase[lead.Length..], EmotionQualifiers);
            if (mimPrefix is "OI_JBO_Seems" or "OI_JBO_Is" &&
                descriptor.StartsWith("not ", StringComparison.Ordinal))
            {
                var positiveDescriptor = TranscriptTextNormalizer.StripLeadingPhrases(descriptor[4..], EmotionQualifiers);
                if (EmotionByObservationWord.TryGetValue(positiveDescriptor, out var negatedEmotion))
                    return "OI_JBO_IsNot" + negatedEmotion;
            }

            if (EmotionByObservationWord.TryGetValue(descriptor, out var emotion))
                return mimPrefix + emotion;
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

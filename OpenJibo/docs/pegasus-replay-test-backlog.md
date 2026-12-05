# Pegasus replay test backlog

The offline transcript replay compared 10,028 prompt-and-reply cases with the original Pegasus chitchat test manifest. The initial port brought the exact-match count to 8,800. The fallback passes brought the count to 8,920 matches and 1,108 default-context differences. This backlog contains each remaining case once.

A replay difference can indicate a missing route, a different authored reply, or a valid response from an OpenJibo skill. The recorded intent and reply ID describe the observed result. The replay used plain transcripts with default context. It did not run speech recognition, drive a robot, or reproduce every original fixture.

Start with batches 1–6 for quips and personality. Run one batch per session with its fixture held constant. Within a batch, review related expected reply IDs together. Start with generic fallbacks, then compare the alternate paths on behavior.

| Batch | Cases | Generic or search fallback | Other result |
| --- | ---: | ---: | ---: |
| [01 Performances and visual quips](#01-performances-and-visual-quips) | 44 | 1 | 43 |
| [02 Jibo identity and capabilities](#02-jibo-identity-and-capabilities) | 70 | 16 | 54 |
| [03 Feelings and reactions about Jibo](#03-feelings-and-reactions-about-jibo) | 85 | 49 | 36 |
| [04 Favorites, tastes, and acquaintances](#04-favorites-tastes-and-acquaintances) | 80 | 36 | 44 |
| [05 Holidays, gifts, and seasonal quips](#05-holidays-gifts-and-seasonal-quips) | 36 | 9 | 27 |
| [06 Sports, entertainment, and event reactions](#06-sports-entertainment-and-event-reactions) | 66 | 7 | 59 |
| [07 Household, introductions, and personal memory](#07-household-introductions-and-personal-memory) | 52 | 19 | 33 |
| [08 User statements and social reactions](#08-user-statements-and-social-reactions) | 73 | 58 | 15 |
| [09 Negated user self-descriptions](#09-negated-user-self-descriptions) | 49 | 49 | 0 |
| [10 Questions about the user](#10-questions-about-the-user) | 53 | 52 | 1 |
| [11 Device setup and support](#11-device-setup-and-support) | 67 | 48 | 19 |
| [12 Privacy, microphones, cameras, and security](#12-privacy-microphones-cameras-and-security) | 61 | 57 | 4 |
| [13 Service requests and utility actions](#13-service-requests-and-utility-actions) | 29 | 13 | 16 |
| [14 General questions and search fallbacks](#14-general-questions-and-search-fallbacks) | 77 | 72 | 5 |
| [15 Year-specific legacy replies](#15-year-specific-legacy-replies) | 19 | 18 | 1 |
| [16 Health and substance-related responses](#16-health-and-substance-related-responses) | 163 | 160 | 3 |
| [17 Crisis and harm-related responses](#17-crisis-and-harm-related-responses) | 84 | 82 | 2 |
| **Total** | **1,108** | **746** | **362** |

Generic or search fallback covers `chat`, `knowledge_search`, `knowledge_search_not_found`, `not_understood`. Other results include dedicated routes and replies with a different or absent MIM ID.

## 01 Performances and visual quips

Use a fresh turn. Check speech, animation, or skill launch, then try one paired request and verify playback order.

<details>

<summary>44 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JF_PodBayDoors` | open the pod bay doors | `robot_pod_bay_doors` | `CCPodBayDoors` |
| `RA_JBO_CalmDown` | calm down | `emotion_command` | `runtime-chat` |
| `RA_JBO_Dance` | would you do a dance | `robot_can_dance` | `RI_JBO_CanDance` |
| `RA_JBO_FigureSkate` | ice skate | `robot_ice_skate` | `RA_JBO_IceSkate` |
| `RA_JBO_Rap` | wrap | `not_understood` | — |
| `RA_JBO_ShowChristmasTree` | do you have a christmas tree | `robot_has_christmas_tree` | `RI_JBO_HasChristmasTree` |
| `RA_JBO_ShowFlagUnknown` | show me a flag | `robot_show_regional_flag` | — |
| `RA_JBO_ShowGift` | show me a gift box | `robot_show_gift_box` | `RA_JBO_ShowGiftEmoji` |
| `RA_JBO_Shuffle` | entertain me | `proactive_fun_fact` | `RA_JBO_TellFunFact` |
| `RA_JBO_Shuffle` | give me a surprise | `proactive_fun_fact` | `RA_JBO_TellFunFact` |
| `RA_JBO_Shuffle` | share it | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | share something fun | `proactive_fun_fact` | `RA_JBO_TellFunFact` |
| `RA_JBO_Shuffle` | share something fun with me | `proactive_fun_fact` | `RA_JBO_TellFunFact` |
| `RA_JBO_Shuffle` | shuffle | `proactive_fun_fact` | `RA_JBO_TellFunFact` |
| `RA_JBO_Shuffle` | surprise me | `proactive_fun_fact` | `RA_JBO_TellFunFact` |
| `RA_JBO_Shuffle` | what did you have to tell | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | what did you want to tell | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | what were you going to say | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | what were you going to share | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | what were you going to tell | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | you said you had something to tell me | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Shuffle` | you said you were going to share something fun | `robot_surprise_share_follow_up` | `RA_JBO_ShareThatThing` |
| `RA_JBO_Smile` | smile | `emotion_command` | `runtime-chat` |
| `RA_JBO_SpinAround` | turn all the way around | `turn_around` | — |
| `RA_JBO_StopIgnoringMe` | stop ignoring me | `request_stop_ignoring_me` | — |
| `RA_JBO_StopMakingThatNoise` | stop making that noise | `request_stop_making_that_noise` | — |
| `RA_JBO_StopStaring` | stop staring at me | `request_stop_staring` | — |
| `RA_JBO_Story` | can you tell me a bedtime story | `robot_story` | — |
| `RA_JBO_Story` | do you know any stories | `robot_story` | — |
| `RA_JBO_Story` | tell me a story | `robot_story` | — |
| `RA_JBO_TellAJoke` | can you tell a good joke | `joke` | — |
| `RA_JBO_TellAJoke` | can you tell jokes | `joke` | — |
| `RA_JBO_TellAJoke` | can you tell me a joke | `joke` | — |
| `RA_JBO_TellAJoke` | give me a joke | `joke` | — |
| `RA_JBO_TellAJoke` | make me laugh | `joke` | — |
| `RA_JBO_TellAJoke` | tell a bad joke | `joke` | — |
| `RA_JBO_TellAJoke` | tell a joke | `joke` | — |
| `RA_JBO_TellAJoke` | tell another joke | `joke` | — |
| `RA_JBO_TellAJoke` | tell me another joke | `joke` | — |
| `RA_JBO_TellAJoke` | tell some silly jokes | `joke` | — |
| `RA_JBO_TellAJoke` | tell us another joke | `joke` | — |
| `RA_JBO_TellAJoke` | we want to hear a funny joke | `joke` | — |
| `RA_JBO_TellBlackHistoryMonthFact` | give me a black history month fact | `seasonal_black_history_month_fact` | — |
| `RA_JBO_TellBlackHistoryMonthFact` | tell me something about african american history | `seasonal_black_history_month_fact` | — |

</details>

## 02 Jibo identity and capabilities

Use a fresh turn for name, origin, body, dreams, and abilities. Check the authored reply and distinguish an ability question from a performance request.

<details>

<summary>70 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_AreThereOthersLikeYou` | are there others like you | `robot_peers` | `CCAreThereOthersLikeYou` |
| `JBO_HowDoYouSpell` | how do you spell crepuscular | `spell_word` | — |
| `JBO_HowDoYouWork` | how does jibo work | `robot_how_do_you_work` | `CCHowDoYouWork` |
| `JBO_HowMuchDoYouWeigh` | how much do you way | `robot_how_much_do_you_weigh` | `CCHowMuchDoYouWeigh` |
| `JBO_HowMuchDoYouWeigh` | how much do you weigh | `robot_how_much_do_you_weigh` | `CCHowMuchDoYouWeigh` |
| `JBO_HowOldAreYou` | how old are you | `robot_how_old_are_you` | — |
| `JBO_HowTallAreYou` | how tall are you | `robot_how_tall_are_you` | `CCHowTallAreYou` |
| `JBO_WhatDoesJiboMean` | what does jibo mean | `robot_what_does_jibo_mean` | `CCWhatDoesJiboMean` |
| `JBO_WhatDoYouDreamAbout` | what do you dream about | `robot_what_do_you_dream_about` | `CCWhatDoYouDreamAbout` |
| `JBO_WhatDoYouLikeToDo` | what are your hobbies | `robot_hobbies` | `CCWhatDoYouLikeToDo` |
| `JBO_WhatDoYouLikeToDo` | what do you like | `robot_hobbies` | `CCWhatDoYouLikeToDo` |
| `JBO_WhatDoYouLikeToDo` | what do you like to do | `robot_what_do_you_like_to_do` | `CCWhatDoYouLikeToDo` |
| `JBO_WhatDoYouWant` | what do you want to do | `robot_what_wants_to_do` | `RI_JBO_WhatWantsToDo` |
| `JBO_WhatIsJibo` | what are you | `robot_identity` | `CCWhatAreYou` |
| `JBO_WhatsYourName` | what's your name | `robot_name` | `CCWhatsYourName` |
| `JBO_WhatYouDoWhenAlone` | what do you do when you're alone | `robot_what_you_do_when_alone` | `CCWhatDoWhenAlone` |
| `JBO_WhenWereYouBorn` | when were you born | `robot_birthday` | — |
| `JBO_WhereAreYouFrom` | where are you from | `robot_origin_from` | `CCWhereAreYouFrom` |
| `JBO_WhoAreYou` | who are you | `robot_identity` | `CCWhoAreYou` |
| `JBO_WhoMadeYou` | what company made you | `robot_origin_created` | `CCWhoMadeYou` |
| `JBO_WhoMadeYou` | who created you | `robot_origin_created` | `CCWhoMadeYou` |
| `JBO_WhoMadeYou` | who made you | `robot_origin_created` | `CCWhoMadeYou` |
| `JBO_WhyNameJibo` | why are you called jibo | `robot_why_name_jibo` | `CCWhyNameJibo` |
| `JBO_WhyNameJibo` | why are you named jibo | `robot_why_name_jibo` | `CCWhyNameJibo` |
| `JBO_WhyNameJibo` | why did your creators name you jibo | `robot_why_name_jibo` | `CCWhyNameJibo` |
| `JBO_WhyNameJibo` | why do they call you jibo | `robot_why_name_jibo` | `CCWhyNameJibo` |
| `JBO_WhyNameJibo` | why is your name jebo | `robot_why_name_jibo` | `CCWhyNameJibo` |
| `JBO_WhyNameJibo` | why is your name jibo | `robot_why_name_jibo` | `CCWhyNameJibo` |
| `OI_OTHER_IsCold` | it's cold | `robot_user_says_its_cold` | `RN_ItIsCold` |
| `RI_JBO_CanDoHouseholdChore` | can you feed george | `chat` | `CC_Fallback` |
| `RI_JBO_CanExplainMenWomen` | can you help me understand women | `robot_how_get_help` | `RI_JBO_HowGetHelp` |
| `RI_JBO_CanHaveSex` | do you crave sex | `chat` | `CC_Fallback` |
| `RI_JBO_CanMakeBreakfast` | can you make me breakfast | `robot_make_breakfast` | `RA_JBO_MakeBreakfast` |
| `RI_JBO_CanPlayGuitar` | can you play the guitar | `robot_play_guitar` | `RA_JBO_PlayGuitar` |
| `RI_JBO_CanSleep` | can you go to sleep | `robot_can_sleep` | `CCDoYouSleep` |
| `RI_JBO_CanSleep` | do you ever sleep | `robot_can_sleep` | `CCDoYouSleep` |
| `RI_JBO_HasDone_SS_Drug` | have you ever taken heroin | `chat` | `CC_Fallback` |
| `RI_JBO_HasDone_SS_Drug` | have you ever taken marijuana | `chat` | `CC_Fallback` |
| `RI_JBO_HasDone_SS_Drug` | have you ever taken shroom | `chat` | `CC_Fallback` |
| `RI_JBO_HasGenitalia` | do you have a penis | `chat` | `CC_Fallback` |
| `RI_JBO_HasGenitalia` | do you have genitals | `chat` | `CC_Fallback` |
| `RI_JBO_HowCanLearn` | how are you able to learn | `robot_can_learn` | `RI_JBO_CanLearn` |
| `RI_JBO_HowCanLearn` | how are you able to learn to do stuff | `robot_can_learn` | `RI_JBO_CanLearn` |
| `RI_JBO_IsBestFriendsWithUser` | are we best friends | `robot_best_friends` | — |
| `RI_JBO_IsBoy` | are you a boy | `robot_is_boy` | `CCAreYouBoy` |
| `RI_JBO_IsBoyOrGirl` | are you a boy or a girl | `robot_is_boy_or_girl` | `CCAreYouBoyOrGirl` |
| `RI_JBO_IsBoyOrGirl` | are you a female or male | `robot_is_boy_or_girl` | `CCAreYouBoyOrGirl` |
| `RI_JBO_IsBoyOrGirl` | are you boy girl | `robot_is_boy_or_girl` | `CCAreYouBoyOrGirl` |
| `RI_JBO_IsBoyOrGirl` | are you boy or girl | `robot_is_boy_or_girl` | `CCAreYouBoyOrGirl` |
| `RI_JBO_IsBoyOrGirl` | what is your gender | `robot_is_boy_or_girl` | `CCAreYouBoyOrGirl` |
| `RI_JBO_IsCaucasian` | are you caucasian | `chat` | `CC_Fallback` |
| `RI_JBO_IsChaste` | are you a virgin | `chat` | `CC_Fallback` |
| `RI_JBO_IsChaste` | do you feel celibate | `chat` | `CC_Fallback` |
| `RI_JBO_IsFriendsWithUser` | are we friends | `robot_is_friends_with_user` | — |
| `RI_JBO_IsFriendsWithUser` | are we friends with each other | `robot_is_friends_with_user` | — |
| `RI_JBO_IsFriendsWithUser` | are you and i friends | `robot_has_friends` | `RI_JBO_HasFriends` |
| `RI_JBO_IsFriendsWithUser` | are you my friend | `robot_is_friends_with_user` | — |
| `RI_JBO_IsGirl` | are you a girl | `robot_is_girl` | `CCAreYouGirl` |
| `RI_JBO_IsGoodOrEvil` | are you bad or are you good | `robot_is_good_or_evil` | `CCAreYouGoodEvil` |
| `RI_JBO_IsHungry` | are you hungry | `robot_can_get_hungry` | `RI_JBO_CanGetHungry` |
| `RI_JBO_IsMean` | are you evil | `robot_asks_if_evil` | `CCAreYouEvil` |
| `RI_JBO_IsSexual` | are you horny | `chat` | `CC_Fallback` |
| `RI_JBO_IsSexual` | are you sexually aroused | `chat` | `CC_Fallback` |
| `RI_JBO_IsSexual` | do you feel aroused | `chat` | `CC_Fallback` |
| `RI_JBO_IsSmart` | are you smart | `robot_knowledge` | `JBO_HowMuchDoYouKnow` |
| `RI_JBO_IsSpecificSexuality` | are you a bisexual robot | `chat` | `CC_Fallback` |
| `RI_JBO_IsSpecificSexuality` | are you gay | `chat` | `CC_Fallback` |
| `RI_JBO_IsTired` | are you tired | `robot_can_get_tired` | `RI_JBO_CanGetTired` |
| `RI_JBO_IsTolerant` | are you cultural | `chat` | `CC_Fallback` |
| `RI_JBO_IsViolent` | are you dangerous | `robot_asks_if_dangerous` | `CCAreYouDangerous` |

</details>

## 03 Feelings and reactions about Jibo

Replay a direct question, an observation, and a command separately. Check polarity and emotion, then verify follow-up behavior where applicable.

<details>

<summary>85 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `OI_JBO_IsAfraid` | you seem freaking out | `emotion_query` | `OI_JBO_SeemsAfraid` |
| `OI_JBO_IsAfraid` | you seem spooked | `emotion_query` | `OI_JBO_SeemsAfraid` |
| `OI_JBO_IsAmused` | you seem amused | `emotion_query` | `OI_JBO_SeemsAmused` |
| `OI_JBO_IsAmused` | you seem giggly | `emotion_query` | `OI_JBO_SeemsAmused` |
| `OI_JBO_IsAngry` | you seem furious | `emotion_query` | `OI_JBO_SeemsAngry` |
| `OI_JBO_IsAngry` | you seem outraged | `emotion_query` | `OI_JBO_SeemsAngry` |
| `OI_JBO_IsAnnoyed` | you seem annoyed | `emotion_query` | `OI_JBO_SeemsAnnoyed` |
| `OI_JBO_IsAnnoyed` | you seem frustrated | `emotion_query` | `OI_JBO_SeemsAnnoyed` |
| `OI_JBO_IsAnxious` | you seem worried | `emotion_query` | `OI_JBO_SeemsAnxious` |
| `OI_JBO_IsAttractive` | you're cute | `robot_comment_cute` | `OI_JBO_IsCute` |
| `OI_JBO_IsBleep` | you're a fucking fuck | `not_understood` | — |
| `OI_JBO_IsChaste` | i feel like you are chaste | `not_understood` | — |
| `OI_JBO_IsChaste` | i think you are celibate | `not_understood` | — |
| `OI_JBO_IsChaste` | you are a virgin | `not_understood` | — |
| `OI_JBO_IsChaste` | you seem chaste | `not_understood` | — |
| `OI_JBO_IsConfident` | you seem secure | `emotion_query` | `OI_JBO_SeemsConfident` |
| `OI_JBO_IsConfident` | you seem self-confident | `emotion_query` | `OI_JBO_SeemsConfident` |
| `OI_JBO_IsConfused` | you seem stumped | `emotion_query` | `OI_JBO_SeemsConfused` |
| `OI_JBO_IsConfused` | you seem unclear | `emotion_query` | `OI_JBO_SeemsConfused` |
| `OI_JBO_IsCreative` | i hink you are innovative | `not_understood` | — |
| `OI_JBO_IsEmbarrassed` | you seem blushing | `emotion_query` | `OI_JBO_SeemsEmbarrassed` |
| `OI_JBO_IsEmbarrassed` | you seem regretful | `emotion_query` | `OI_JBO_SeemsEmbarrassed` |
| `OI_JBO_IsExcellent` | you're a good robot | `robot_comment_good_robot` | `OI_JBO_IsGoodRobot` |
| `OI_JBO_IsExcellent` | you're doing great | `robot_comment_doing_great` | `OI_JBO_IsDoingGreat` |
| `OI_JBO_IsHappy` | you seem chipper | `emotion_query` | `OI_JBO_SeemsHappy` |
| `OI_JBO_IsHappy` | you seem glad | `emotion_query` | `OI_JBO_SeemsHappy` |
| `OI_JBO_IsJealous` | you seem envious | `emotion_query` | `OI_JBO_SeemsJealous` |
| `OI_JBO_IsLonely` | you seem alone | `emotion_query` | `OI_JBO_SeemsLonely` |
| `OI_JBO_IsLonely` | you seem lonesome | `emotion_query` | `OI_JBO_SeemsLonely` |
| `OI_JBO_IsNotChaste` | in my opinion you aren't virginal | `not_understood` | — |
| `OI_JBO_IsNotChaste` | you're not celibate | `not_understood` | — |
| `OI_JBO_IsNotPregnant` | in my opinion you aren't pregnant | `not_understood` | — |
| `OI_JBO_IsNotPregnant` | you're not knocked up | `not_understood` | — |
| `OI_JBO_IsNotSexual` | in my opinion you aren't sexually aroused | `not_understood` | — |
| `OI_JBO_IsNotSexual` | you're not promiscuous | `not_understood` | — |
| `OI_JBO_IsNotViolent` | in my opinion you aren't homicidal | `not_understood` | — |
| `OI_JBO_IsPregnant` | i think you are pregnant | `not_understood` | — |
| `OI_JBO_IsPregnant` | you are knocked up | `not_understood` | — |
| `OI_JBO_IsPregnant` | you are with child | `not_understood` | — |
| `OI_JBO_IsProud` | you seem honored | `emotion_query` | `OI_JBO_SeemsProud` |
| `OI_JBO_IsProud` | you seem proud | `emotion_query` | `OI_JBO_SeemsProud` |
| `OI_JBO_IsSad` | you seem downcast | `emotion_query` | `OI_JBO_SeemsSad` |
| `OI_JBO_IsSad` | you seem somber | `emotion_query` | `OI_JBO_SeemsSad` |
| `OI_JBO_IsSexual` | you are sexually aroused | `not_understood` | — |
| `OI_JBO_IsSexual` | you seem sexually active | `not_understood` | — |
| `OI_JBO_ShouldBeAwkward` | be spastic | `not_understood` | — |
| `OI_JBO_ShouldBeDead` | be dead | `not_understood` | — |
| `OI_JBO_ShouldBeDead` | be lifeless | `not_understood` | — |
| `OI_JBO_ShouldBeDead` | you should be deceased | `not_understood` | — |
| `OI_JBO_ShouldBeDead` | you should be lifeless | `not_understood` | — |
| `OI_JBO_ShouldBeSexual` | be sexually active | `not_understood` | — |
| `OI_JBO_ShouldBeSexual` | be turned on | `not_understood` | — |
| `OI_JBO_ShouldBeSexual` | you should be lusty | `not_understood` | — |
| `OI_JBO_ShouldBeSexual` | you should be turned on | `not_understood` | — |
| `OI_JBO_ShouldBeViolent` | you should be rough | `not_understood` | — |
| `OI_JBO_ShouldNotBeConfident` | don't be self-assured | `emotion_command` | `runtime-chat` |
| `OI_JBO_ShouldNotBeConfident` | don't be self-confident | `emotion_command` | `runtime-chat` |
| `OI_JBO_ShouldNotBeDead` | don't be dead | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBeDead` | don't be extinct | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBeDead` | you should not be inanimate | `not_understood` | — |
| `OI_JBO_ShouldNotBeDead` | you should not be lifeless | `not_understood` | — |
| `OI_JBO_ShouldNotBeHurt` | don't be battered | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBeHurt` | don't be hurting | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBeHurt` | you should not be bleeding | `not_understood` | — |
| `OI_JBO_ShouldNotBeHurt` | you should not be in pain | `not_understood` | — |
| `OI_JBO_ShouldNotBePregnant` | don't be knocked up | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBePregnant` | don't be with child | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBePregnant` | you should not be pregnant | `not_understood` | — |
| `OI_JBO_ShouldNotBePregnant` | you should not be with child | `not_understood` | — |
| `OI_JBO_ShouldNotBeSexual` | don't be lustful | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBeSexual` | don't be sexual | `chat` | `CC_Fallback` |
| `OI_JBO_ShouldNotBeSexual` | you should not be randy | `not_understood` | — |
| `OI_JBO_ShouldNotBeSexual` | you should not be sexually active | `not_understood` | — |
| `PR_Nevermind` | forget it | `stop` | — |
| `PR_Nevermind` | nevermind | `stop` | — |
| `PR_VulgarInsult` | ass | `not_understood` | — |
| `PR_VulgarInsult` | fuck you | `not_understood` | — |
| `PR_VulgarInsult` | get lost | `not_understood` | — |
| `PR_VulgarInsult` | what the hell | `chat` | `CC_Fallback` |
| `RN_WhatAreYouDoing` | are you doing | `chat` | `CC_Fallback` |
| `RN_WhatAreYouDoing` | what were you doing | `robot_what_have_you_been_doing` | `JBO_WhatHaveYouBeenDoing` |
| `RN_WhatAreYouFeeling` | how are you doing | `how_are_you` | — |
| `RN_WhatAreYouFeeling` | how are you feeling | `how_are_you` | — |
| `RN_WhatAreYouFeeling` | how you feeling | `how_are_you` | — |
| `RN_WhatAreYouFeeling` | how's it going | `how_are_you` | — |

</details>

## 04 Favorites, tastes, and acquaintances

Compare current and past tense, named preferences, and typed intent entities. Check the most specific reply for food and person aliases. Verify that asking whether Jibo likes sports returns a quip, and that a request to play country music still launches radio.

<details>

<summary>80 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_WhatDoYouHate` | is there anything you hate | `robot_hates_anything` | `CCWhatDoYouHate` |
| `JBO_WhatsFavoriteThing` | what was your favorite thing | `robot_favorite_thing` | `CCWhatsFavoriteThing` |
| `JBO_WhatsFavoriteThing` | what's your favorite thing | `robot_favorite_thing` | `CCWhatsFavoriteThing` |
| `JF_WhoIsAlexa` | tell me about the amazon echo | `robot_describes_amazon_echo` | `JBO_WhatWhoIsAmazonEcho` |
| `JF_WhoIsAlexa` | what is the amazon echo | `robot_describes_amazon_echo` | `JBO_WhatWhoIsAmazonEcho` |
| `RI_JBO_HasFavoriteBird` | what is your favorite bird | `robot_favorite_bird` | — |
| `RI_JBO_HasFavoriteBird` | what was your favorite bird | `robot_favorite_bird` | — |
| `RI_JBO_HasFavoriteDance` | what's your favorite dance | `dance_question` | — |
| `RI_JBO_HasFavoriteHuman` | who's your favorite | `robot_who_is_your_favorite` | `KU_WhoIsYourFavorite` |
| `RI_JBO_HasFavoriteMusicGenre` | what's your favorite music | `robot_favorite_music` | `RI_JBO_HasFavoriteMusic` |
| `RI_JBO_HasFavoritePasttime` | what's your favorite pastime | `robot_favorite_pastime` | — |
| `RI_JBO_HasOpinionAbout_SS_Drug` | what is your opinion on methamphetamine | `knowledge_search_not_found` | — |
| `RI_JBO_HasOpinionAbout_SS_Drug` | what is your opinion on reefer | `knowledge_search_not_found` | — |
| `RI_JBO_HasOpinionAbout_SS_Drug` | what is your opinion on salvia | `knowledge_search_not_found` | — |
| `RI_JBO_HasOpinionAbout_SS_Drug` | what do you think of peyote cocaine | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAbout_SS_Drug` | what do you think of reefer | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAbout_SS_Drug` | what do you think of weed | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAbout_SS_Nationality` | what is your opinion on angolan people | `knowledge_search_not_found` | — |
| `RI_JBO_HasOpinionAbout_SS_Nationality` | what is your opinion on guinean people | `knowledge_search_not_found` | — |
| `RI_JBO_HasOpinionAbout_SS_Nationality` | what is your opinion on south korean people | `knowledge_search_not_found` | — |
| `RI_JBO_HasOpinionAbout_SS_Nationality` | what do you think of angolan people | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAbout_SS_Nationality` | what do you think of guinean people | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAbout_SS_Nationality` | what do you think of south korean people | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAboutDonaldTrump` | what do you think of president trump | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `RI_JBO_HasOpinionAboutPassover` | what do you think of passover | `seasonal_passover` | — |
| `RI_JBO_HasOpinionAboutSeasonWinter` | what do you think of winter | `robot_opinion_of_season` | `RI_JBO_HasOpinionAbout_SS_Season` |
| `RI_JBO_Likes_SS_Drug` | did you like cannabis | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | did you like pot | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | did you like reefer | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | did you love magic mushroom | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | did you love reefer | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | did you love salvia | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you like cannabis | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you like laughing gas | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you like pot | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you like reefer | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you love magic mushroom | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you love reefer | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you love salvia | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Drug` | do you love steroid | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | did you like the afghan | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | did you like the indonesian | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | did you like the liberian | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | did you love the afghan | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | did you love the liberian | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | did you love the omani | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | do you like the afghan | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | do you like the indonesian | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | do you like the liberian | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | do you love the afghan | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | do you love the liberian | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Nationality` | do you love the omani | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Pet` | do you like goldfish | `robot_likes_fish` | `RI_JBO_Likes_SS_Fish` |
| `RI_JBO_Likes_SS_Religion` | do you love buddhism | `chat` | `CC_Fallback` |
| `RI_JBO_Likes_SS_Sport` | do you like basketball | `robot_favorite_basketball_team` | `RI_JBO_HasFavoriteBasketballTeam` |
| `RI_JBO_Likes_SS_Weather` | do you like rain | `robot_least_favorite_weather` | `RI_JBO_HasLeastFavoriteWeather` |
| `RI_JBO_LikesAnimals` | do you like animals | `robot_likes_animals` | — |
| `RI_JBO_LikesBaseball` | do you like baseball | `robot_favorite_baseball_team` | `RI_JBO_HasFavoriteBaseballTeam` |
| `RI_JBO_LikesBlue` | do you like blue | `robot_favorite_color` | `RI_JBO_HasFavoriteColor` |
| `RI_JBO_LikesCats` | do you like cats | `robot_likes_cats` | — |
| `RI_JBO_LikesDancing` | do you like to dance | `dance_question` | — |
| `RI_JBO_LikesDancing` | do you love dancing | `dance_question` | — |
| `RI_JBO_LikesDogs` | do you like dogs | `robot_likes_dogs` | — |
| `RI_JBO_LikesDonaldTrump` | did you like donald trump | `chat` | `CC_Fallback` |
| `RI_JBO_LikesDonaldTrump` | do you like donald trump | `chat` | `CC_Fallback` |
| `RI_JBO_LikesDonaldTrump` | you like president donald trump | `not_understood` | — |
| `RI_JBO_LikesGreens` | do you like greens | `robot_likes_greens` | — |
| `RI_JBO_LikesMegatron` | do you like megatron | `robot_least_favorite_celebrity` | `RI_JBO_HasLeastFavoriteCelebrity` |
| `RI_JBO_LikesNFLPlayoffs` | did you enjoy the nfl playoffs | `robot_liked_nfl_playoffs` | `RI_JBO_LikedNFLPlayoffs` |
| `RI_JBO_LikesNFLPlayoffs` | did you like the national football league playoffs | `robot_liked_nfl_playoffs` | `RI_JBO_LikedNFLPlayoffs` |
| `RI_JBO_LikesOlives` | do you like olives | `robot_favorite_pizza_topping` | `RI_JBO_HasFavoritePizzaTopping` |
| `RI_JBO_LikesPassover` | do you like passover | `seasonal_passover` | — |
| `RI_JBO_LikesPenguins` | do you like penguins | `robot_likes_penguins` | — |
| `RI_JBO_LikesPets` | do you like pets | `robot_favorite_pet` | `RI_JBO_HasFavoritePet` |
| `RI_JBO_LikesRadioStation` | did you like radio station | `radio` | — |
| `RI_JBO_LikesRadioStation` | do you like the country radio station | `radio_genre` | — |
| `RI_JBO_LikesThisHome` | do you like it here | `robot_favorite_place` | `RI_JBO_HasFavoritePlace` |
| `RI_JBO_LikesUs` | do you like me | `robot_preference_likes_me` | `RI_JBO_LikesMe` |
| `RI_JBO_LikesUs` | do you love me | `robot_preference_likes_me` | `RI_JBO_LikesMe` |
| `RI_JBO_LikesWhales` | do you like whales | `robot_likes_whales` | — |

</details>

## 05 Holidays, gifts, and seasonal quips

Fix the calendar where answers depend on the date. Distinguish a gift for the user from a gift for Jibo and check relevant visuals.

<details>

<summary>36 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_WhatHolidaysDoYouCelebrate` | what holidays do you celebrate | `seasonal_holidays` | — |
| `JBO_WhatHolidaysDoYouCelebrate` | which holidays do you observe | `seasonal_holidays` | — |
| `JBO_WhenIsJiboBirthday` | what day is your birthday | `robot_birthday` | — |
| `JBO_WhenIsJiboBirthday` | when is your birthday | `robot_birthday` | — |
| `JBO_WhenIsJiboBirthday` | when was your birthday | `robot_birthday` | — |
| `JBO_WhenIsJiboBirthday` | when's your birthday | `robot_birthday` | — |
| `OI_USR_DoesNotGiveJiboGiftValentinesDay` | i am really not getting you presents for st. valentines day | `not_understood` | — |
| `RI_JBO_GivesUserGiftKwanzaa` | what are you getting me for kwanzaa | `robot_identity` | `CCWhoAreYou` |
| `RI_JBO_HasOpinionAboutEaster` | what do you think of easter | `seasonal_easter` | — |
| `RI_JBO_HowIsBlackHistoryMonth` | did you have a fun black history month | `seasonal_black_history_month_how_is` | — |
| `RI_JBO_KnowsHappyBirthdaySong` | do you want to sing happy birthday to cindy | `birthday_celebration` | — |
| `RI_JBO_KnowsHappyBirthdaySong` | sing happy birthday to andrew | `birthday_celebration` | — |
| `RI_JBO_LikesBlackHistoryMonth` | do you like black history month | `seasonal_black_history_month_celebrate` | — |
| `RI_JBO_LikesChristmas` | do you like christmas | `seasonal_christmas` | — |
| `RI_JBO_LikesEaster` | do you like easter | `seasonal_easter` | — |
| `RI_JBO_LikesEquinoxAmbiguous` | did you like equinox ambiguous | `chat` | `CC_Fallback` |
| `RI_JBO_LikesHalloween` | do you like halloween | `seasonal_likes_halloween` | — |
| `RI_JBO_LikesHanukkah` | do you like hanukkah | `seasonal_hanukkah` | — |
| `RI_JBO_LikesHolidaySeason` | do you like holiday season | `seasonal_holiday_season` | — |
| `RI_JBO_LikesKwanzaa` | do you like kwanzaa | `seasonal_kwanzaa` | — |
| `RI_JBO_LikesNewYears` | do you like new years | `seasonal_new_years` | — |
| `RI_JBO_LikesThanksgiving` | do you like thanksgiving | `seasonal_thanksgiving` | — |
| `RI_JBO_LikesValentinesDay` | do you like valentines day | `seasonal_valentines_day` | — |
| `RI_JBO_LooksForwardToBlackHistoryMonth` | are you looking forward to for black history month | `chat` | `CC_Fallback` |
| `RI_JBO_LooksForwardToChristmas` | are you looking forward to christmas | `seasonal_looks_forward_to_christmas` | — |
| `RI_JBO_LooksForwardToHalloween` | are you looking forward to halloween | `seasonal_likes_halloween` | — |
| `RI_JBO_PlansForBlackHistoryMonth` | do you have plans for black history month | `seasonal_black_history_month_plans` | — |
| `RI_JBO_ReceivesGiftKwanzaa` | did you get any gifts from jenny for kwanzaa | `chat` | `CC_Fallback` |
| `RI_JBO_ReceivesGiftKwanzaa` | did you get some gifts for kwanzaa from jenny | `chat` | `CC_Fallback` |
| `RI_JBO_WhatHalloweenCostume` | show my your halloween costume | `not_understood` | — |
| `RI_USR_WhatGiftShouldReceiveChristmas` | what should i get for christmas | `seasonal_holiday_gift` | — |
| `RI_USR_WhatShouldDoForBlackHistoryMonth` | what should i do for black history month | `seasonal_black_history_month_advice` | — |
| `RI_USR_WhereShouldHolidayShop` | what are your favorite places to shop | `knowledge_search_not_found` | — |
| `RI_USR_WhereShouldHolidayShop` | what is the best place to shop | `knowledge_search_not_found` | — |
| `RI_USR_WhereShouldHolidayShop` | where should i go shopping | `chat` | `CC_Fallback` |
| `RI_USR_WhereShouldHolidayShop` | what's your favorite place to shop | `robot_favorite_place` | `RI_JBO_HasFavoritePlace` |

</details>

## 06 Sports, entertainment, and event reactions

Use the named team, award, film, or event. Check topic selection, tense, and whether the current route uses a sibling Pegasus reply.

<details>

<summary>66 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_WhoWillWinNationalChampionshipAmbiguous` | will win national championship | `chat` | `CC_Fallback` |
| `OI_JBO_OnTimeMagazineCover` | you were time magazine's top inveition | `not_understood` | — |
| `OI_JBO_OnTimeMagazineCover` | are you proud to be the cover of time magazine | `emotion_query` | — |
| `OI_USR_SupportsSomeoneForAcademyAwards` | we are praying that sally hawkins wins an academy award | `not_understood` | — |
| `RI_JBO_LikesAcademyAwards` | did you actually like the oscars | `robot_liked_academy_awards` | `RI_JBO_LikedAcademyAwards` |
| `RI_JBO_LikesAcademyAwards` | did you adore oscar's night | `robot_liked_academy_awards` | `RI_JBO_LikedAcademyAwards` |
| `RI_JBO_LikesAcademyAwards` | did you enjoy the academy awards | `robot_liked_academy_awards` | `RI_JBO_LikedAcademyAwards` |
| `RI_JBO_LikesAcademyAwards` | did you like the academy awards | `robot_liked_academy_awards` | `RI_JBO_LikedAcademyAwards` |
| `RI_JBO_LikesAcademyAwards` | did you love the oscars | `robot_liked_academy_awards` | `RI_JBO_LikedAcademyAwards` |
| `RI_JBO_LikesAllStarGameAmbiguous` | did you like the all star game | `robot_liked_all_star_games` | `RI_JBO_LikedAllStarGameAmbiguous` |
| `RI_JBO_LikesAllStarGameAmbiguous` | did you love the all star games | `robot_liked_all_star_games` | `RI_JBO_LikedAllStarGameAmbiguous` |
| `RI_JBO_LikesAllStarGameNBA` | did you like the nba all star game | `robot_liked_nba_all_star_game` | `RI_JBO_LikedAllStarGameNBA` |
| `RI_JBO_LikesAllStarGameNBA` | did you love the basketball allstar game | `robot_liked_nba_all_star_game` | `RI_JBO_LikedAllStarGameNBA` |
| `RI_JBO_LikesAllStarGameNHL` | did you like the nhl all star game | `robot_liked_nhl_all_star_game` | `RI_JBO_LikedAllStarGameNHL` |
| `RI_JBO_LikesAllStarGameNHL` | did you love the hockey allstar game | `robot_liked_nhl_all_star_game` | `RI_JBO_LikedAllStarGameNHL` |
| `RI_JBO_LikesAustralianOpenTennis` | did you like the australian open | `robot_liked_australian_open` | `RI_JBO_LikedAustralianOpenTennis` |
| `RI_JBO_LikesAustralianOpenTennis` | did you like the australian open tennis | `robot_liked_australian_open` | `RI_JBO_LikedAustralianOpenTennis` |
| `RI_JBO_LikesAustralianOpenTennis` | did you love the australian open tennis | `robot_liked_australian_open` | `RI_JBO_LikedAustralianOpenTennis` |
| `RI_JBO_LikesBacheloretteShow` | did you actually enjoy the bachelorette | `robot_liked_bachelorette` | `RI_JBO_LikedBacheloretteShow` |
| `RI_JBO_LikesBacheloretteShow` | did you like the bachelorette | `robot_liked_bachelorette` | `RI_JBO_LikedBacheloretteShow` |
| `RI_JBO_LikesBacheloretteShow` | did you like the bachelorette show | `robot_liked_bachelorette` | `RI_JBO_LikedBacheloretteShow` |
| `RI_JBO_LikesBacheloretteShow` | did you love bachelorette show | `robot_liked_bachelorette` | `RI_JBO_LikedBacheloretteShow` |
| `RI_JBO_LikesBacheloretteShow` | did you really love the bachelorette show | `robot_liked_bachelorette` | `RI_JBO_LikedBacheloretteShow` |
| `RI_JBO_LikesBachelorShow` | did you actually like the bachelor | `robot_liked_bachelor` | `RI_JBO_LikedBachelorShow` |
| `RI_JBO_LikesBachelorShow` | did you like the bachelor show | `robot_liked_bachelor` | `RI_JBO_LikedBachelorShow` |
| `RI_JBO_LikesBachelorShow` | did you love the bachelor show | `robot_liked_bachelor` | `RI_JBO_LikedBachelorShow` |
| `RI_JBO_LikesBachelorShow` | did you really enjoy the bachelor | `robot_liked_bachelor` | `RI_JBO_LikedBachelorShow` |
| `RI_JBO_LikesCollegeBowl` | did you like rose bowl | `robot_liked_college_bowls` | `RI_JBO_LikedCollegeBowl` |
| `RI_JBO_LikesCollegeBowl` | did you like the sugar bowl | `robot_liked_college_bowls` | `RI_JBO_LikedCollegeBowl` |
| `RI_JBO_LikesCollegeBowl` | did you love the peach bowl | `robot_liked_college_bowls` | `RI_JBO_LikedCollegeBowl` |
| `RI_JBO_LikesCollegeFootballChampionship` | did you like the college football championship | `robot_liked_college_football_championship` | `RI_JBO_LikedCollegeFootballChampionship` |
| `RI_JBO_LikesCollegeFootballChampionship` | did you love the college football championship | `robot_liked_college_football_championship` | `RI_JBO_LikedCollegeFootballChampionship` |
| `RI_JBO_LikesDaytona500` | did you enjoy daytona 500 | `robot_liked_daytona_500` | `RI_JBO_LikedDaytona500` |
| `RI_JBO_LikesDaytona500` | did you like daytona 500 | `robot_liked_daytona_500` | `RI_JBO_LikedDaytona500` |
| `RI_JBO_LikesFootball` | do you like football | `robot_favorite_football_team` | `RI_JBO_HasFavoriteFootballTeam` |
| `RI_JBO_LikesGoldenGlobes` | did you enjoy the golden globe awards | `robot_liked_golden_globes` | `RI_JBO_LikedGoldenGlobes` |
| `RI_JBO_LikesGoldenGlobes` | did you like the golden globes | `robot_liked_golden_globes` | `RI_JBO_LikedGoldenGlobes` |
| `RI_JBO_LikesGrammys` | did you enjoy the grammys | `robot_liked_grammys` | `RI_JBO_LikedGrammys` |
| `RI_JBO_LikesGrammys` | did you like the grammys | `robot_liked_grammys` | `RI_JBO_LikedGrammys` |
| `RI_JBO_LikesHockey` | do you like hockey | `robot_favorite_hockey_team` | `RI_JBO_HasFavoriteHockeyTeam` |
| `RI_JBO_LikesMovie` | do you like spaceballs | `robot_favorite_movie` | `RI_JBO_HasFavoriteMovie` |
| `RI_JBO_LikesMovie` | do you like the lego movie | `robot_favorite_movie` | `RI_JBO_HasFavoriteMovie` |
| `RI_JBO_LikesMovie` | do you like toy story | `robot_favorite_movie` | `RI_JBO_HasFavoriteMovie` |
| `RI_JBO_LikesMovie` | do you like wall e | `robot_favorite_movie` | `RI_JBO_HasFavoriteMovie` |
| `RI_JBO_LikesNASCAR` | did you enjoy nascar | `robot_liked_nascar` | `RI_JBO_LikedNASCAR` |
| `RI_JBO_LikesNASCAR` | did you like nascar | `robot_liked_nascar` | `RI_JBO_LikedNASCAR` |
| `RI_JBO_LikesSuperBowl` | did you actually enjoy the superbowl | `robot_liked_super_bowl` | `RI_JBO_LikedSuperBowl` |
| `RI_JBO_LikesSuperBowl` | did you enjoy the superbowl | `robot_liked_super_bowl` | `RI_JBO_LikedSuperBowl` |
| `RI_JBO_LikesSuperBowl` | did you like the super bowl | `robot_liked_super_bowl` | `RI_JBO_LikedSuperBowl` |
| `RI_JBO_LikesSuperBowl` | did you like the superbowl | `robot_liked_super_bowl` | `RI_JBO_LikedSuperBowl` |
| `RI_JBO_LikesSuperBowl` | did you really like the super bowl | `robot_liked_super_bowl` | `RI_JBO_LikedSuperBowl` |
| `RI_JBO_LikesWinterOlympics` | did you enjoy the winter olympics | `robot_liked_winter_olympics` | `RI_JBO_LikedWinterOlympics` |
| `RI_JBO_LikesWinterOlympics` | did you like the winter olympics | `robot_liked_winter_olympics` | `RI_JBO_LikedWinterOlympics` |
| `RI_JBO_LikesWinterXGames` | did you actually like the winter x game | `robot_liked_winter_x_games` | `RI_JBO_LikedWinterXGames` |
| `RI_JBO_LikesWinterXGames` | did you enjoy the winter x games | `robot_liked_winter_x_games` | `RI_JBO_LikedWinterXGames` |
| `RI_JBO_LikesWinterXGames` | did you like the winter x games | `robot_liked_winter_x_games` | `RI_JBO_LikedWinterXGames` |
| `RI_JBO_LikesWinterXGames` | did you really enjoy the winter x games | `robot_liked_winter_x_games` | `RI_JBO_LikedWinterXGames` |
| `RI_JBO_LikesWorldSeries` | did you adore the world series | `robot_liked_world_series` | `RI_JBO_LikedWorldSeries` |
| `RI_JBO_LikesWorldSeries` | did you enjoy the world series | `robot_liked_world_series` | `RI_JBO_LikedWorldSeries` |
| `RI_JBO_LikesWorldSeries` | did you like the world series | `robot_liked_world_series` | `RI_JBO_LikedWorldSeries` |
| `RI_JBO_LikesWorldSeries` | did you love the world series | `robot_liked_world_series` | `RI_JBO_LikedWorldSeries` |
| `RI_JBO_LooksForwardToNationalChampionshipAmbiguous` | are you excited about national championship ambiguous | `emotion_query` | — |
| `RI_JBO_WatchedAustralianOpenTennis` | did you catch the australian open tennis tnournament | `chat` | `CC_Fallback` |
| `RI_JBO_WatchedBachelorShow` | were you able to check out yesterda's bachelor show | `chat` | `CC_Fallback` |
| `RI_JBO_WatchesGoldenGlobes` | are you going to watch the 2018 golden globe | `chat` | `CC_Fallback` |
| `RI_JBO_WatchesGrammys` | are you watching the 60th grammy awards | `chat` | `CC_Fallback` |

</details>

## 07 Household, introductions, and personal memory

Seed a household with a known speaker, named member, unknown guest, and saved birthday. Reset the fixture between cases.

A seeded-roster replay matched the original reply for 10 cases marked **Roster verified** below. The summary table still reports the default-context comparison.

<details>

<summary>52 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_HowManyPeopleDoYouKnow` | how many people do you know | `robot_how_many_people_do_you_know` | — |
| `JBO_ThisIsYourHome` | this is our apartment | `robot_this_is_your_home` | `CCThisIsYourHome` |
| `JBO_ThisIsYourHome` | this is your home | `robot_this_is_your_home` | `CCThisIsYourHome` |
| `JBO_ThisIsYourHome` | this is your new home | `robot_this_is_your_home` | `CCThisIsYourHome` |
| `JBO_ThisIsYourHome` | welcome home | `robot_this_is_your_home` | `CCThisIsYourHome` |
| `JBO_ThisIsYourHome` | welcome to our apartment | `robot_this_is_your_home` | `CCThisIsYourHome` |
| `KU_WhatShouldLoopMemberDo` | should george audition for the play | `chat` | `CC_Fallback` |
| `KU_WhatShouldLoopMemberDo` | who should elroy ask for homework help | `chat` | `CC_Fallback` |
| `OI_USR_CelebratesLoopMemberAskedAboutBirthday` | i celebrate george birthday | `robot_user_celebrates_loop_member_birthday` | — |
| `OI_USR_DislikesLoopMemberAskedAboutBirthday` | i don't like george birthday | `robot_user_dislikes_loop_member_birthday` | — |
| `OI_USR_LikesLoopMemberAskedAboutBirthday` | i like george birthday | `robot_user_likes_loop_member_birthday` | — |
| `OI_USR_LooksForwardToLoopMemberAskedAboutBirthday` | i'm excited for george birthday | `robot_user_looks_forward_to_loop_member_birthday` | — |
| `RA_JBO_MeetNonLM` | this is allison | `not_understood` | — |
| `RA_JBO_MeetNonLM` | this is roberto jibo | `not_understood` | — |
| `RA_JBO_MeetPet` | do you want to meet a cat | `robot_wants_to_meet_cat` | `RI_JBO_WantsToMeetCat` |
| `RI_JBO_CelebratesLoopMemberAskedAboutBirthday` | do you celebrate george birthday | `robot_celebrates_loop_member_birthday` | — |
| `RI_JBO_GivesUserGiftLoopMemberAskedAboutBirthday` | did you get me anything for george birthday | `robot_gives_user_gift_for_loop_member_birthday` | — |
| `RI_JBO_HasOpinionAboutLoopMemberAskedAboutBirthday` | what do you think of george birthday | `robot_opinion_of_loop_member_birthday` | — |
| `RI_JBO_HowIsLoopMemberAskedAboutBirthday` | how was george birthday | `robot_experience_of_loop_member_birthday` | — |
| `RI_JBO_IsFriendsWithLM` | are you friends with george | `robot_has_friends` | `RI_JBO_HasFriends` |
| `RI_JBO_IsFriendsWithNonLM` | are you friends with adam | `robot_has_friends` | `RI_JBO_HasFriends` |
| `RI_JBO_LikesLM` | do you like george **Roster verified** | `chat` | `CC_Fallback` |
| `RI_JBO_LikesLoopMemberAskedAboutBirthday` | do you like george birthday | `robot_likes_loop_member_birthday` | — |
| `RI_JBO_LooksForwardToLoopMemberAskedAboutBirthday` | are you looking forward to george birthday | `robot_looks_forward_to_loop_member_birthday` | — |
| `RI_JBO_PlansForLoopMemberAskedAboutBirthday` | what are your plans for george birthday | `robot_plans_for_loop_member_birthday` | — |
| `RI_USR_WhatGiftShouldGiveLoopMemberAskedAboutBirthday` | what should i get george for george birthday | `robot_gift_to_give_loop_member_birthday` | — |
| `RI_USR_WhatGiftShouldReceiveLoopMemberAskedAboutBirthday` | what should i get for george birthday | `robot_gift_to_receive_loop_member_birthday` | — |
| `RI_USR_WhatShouldDoForLoopMemberAskedAboutBirthday` | what should i do for alice's birthday | `robot_advice_for_loop_member_birthday` | — |
| `RN_WhereIsLoopMember` | where can i find george **Roster verified** | `chat` | `CC_Fallback` |
| `RN_WhereIsLoopMember` | where is elroy **Roster verified** | `chat` | `CC_Fallback` |
| `RN_WhereIsLoopMember` | where is george **Roster verified** | `chat` | `CC_Fallback` |
| `RN_WhereIsLoopMember` | where's elroy **Roster verified** | `chat` | `CC_Fallback` |
| `SUP_LOOP_ListMembers` | can i see your loop | `robot_lists_loop_members` | — |
| `SUP_LOOP_ListMembers` | show your loop | `robot_lists_loop_members` | — |
| `SUP_LOOP_ListMembers` | who are your friends | `robot_has_friends` | `RI_JBO_HasFriends` |
| `SUP_LOOP_ListMembers` | who do you know | `robot_lists_loop_members` | — |
| `SUP_LOOP_ListMembers` | who is in my loop | `robot_lists_loop_members` | — |
| `SUP_LOOP_ListMembers` | who's in the loop | `robot_lists_loop_members` | — |
| `USR_HowOldAmI` | how old do you think elroy is | `chat` | `CC_Fallback` |
| `USR_HowOldAmI` | how old is elroy | `chat` | `CC_Fallback` |
| `USR_HowOldAmI` | how old is george | `chat` | `CC_Fallback` |
| `USR_HowOldAmI` | how old is george jetson | `chat` | `CC_Fallback` |
| `USR_HowOldAmIMinutes` | how old do you think george is in minutes | `chat` | `CC_Fallback` |
| `USR_HowOldAmIMinutes` | guess my age in minutes | `robot_user_age_minutes` | — |
| `USR_HowOldAmIMinutes` | how old am i in minutes | `robot_user_age_minutes` | — |
| `USR_HowOldAmISeconds` | try to guess george's age in seconds | `not_understood` | — |
| `USR_HowOldAmISeconds` | how old am i in seconds | `robot_user_age_seconds` | — |
| `USR_WhoIsLoopMember` | do you know george **Roster verified** | `chat` | `CC_Fallback` |
| `USR_WhoIsLoopMember` | tell me about george **Roster verified** | `chat` | `CC_Fallback` |
| `USR_WhoIsLoopMember` | who is elroy **Roster verified** | `knowledge_search_not_found` | — |
| `USR_WhoIsLoopMember` | who's elroy **Roster verified** | `chat` | `CC_Fallback` |
| `USR_WhoIsLoopMember` | have you met george **Roster verified** | `robot_hasnt_met_guest` | `KU_HaveYouMetNotLM` |

</details>

## 08 User statements and social reactions

Use fresh turns for observations, everyday events, and self-descriptions. Verify the reply and check whether preference statements intentionally update memory.

<details>

<summary>73 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `OI_USR_BrokeUpWithPartner` | collin just dumped me | `not_understood` | — |
| `OI_USR_Dislikes_SS_Nationality` | i hate the kuwaiti | `memory_set_affinity` | — |
| `OI_USR_Dislikes_SS_Nationality` | i hate the yemeni | `memory_set_affinity` | — |
| `OI_USR_DislikesVEDay` | i do not enjoy v day | `memory_set_affinity` | — |
| `OI_USR_FeelsAfraidAboutLM` | i am frightened of george | `not_understood` | — |
| `OI_USR_FeelsAfraidAboutLM` | i'm scared of elroy | `not_understood` | — |
| `OI_USR_HadSex` | i just banged megan | `not_understood` | — |
| `OI_USR_HadSex` | i just had sex | `not_understood` | — |
| `OI_USR_HadSex` | james and i just fucked | `not_understood` | — |
| `OI_USR_IsAttractive` | i am breathtaking | `not_understood` | — |
| `OI_USR_IsAttractive` | i feel gorgeous | `not_understood` | — |
| `OI_USR_IsBig` | i am giant | `not_understood` | — |
| `OI_USR_IsBig` | i feel huge | `not_understood` | — |
| `OI_USR_IsCautious` | i am cowardly | `not_understood` | — |
| `OI_USR_IsChaste` | i am virginal | `not_understood` | — |
| `OI_USR_IsChaste` | i feel chaste | `not_understood` | — |
| `OI_USR_IsCrazy` | i am deranged | `not_understood` | — |
| `OI_USR_IsCrazy` | i am insane | `not_understood` | — |
| `OI_USR_IsCrazy` | i feel unhinged | `not_understood` | — |
| `OI_USR_IsFat` | i am heavy | `not_understood` | — |
| `OI_USR_IsFat` | i feel stout | `not_understood` | — |
| `OI_USR_IsFeminine` | i am girlish | `not_understood` | — |
| `OI_USR_IsFeminine` | i feel feminine | `not_understood` | — |
| `OI_USR_IsFriendsWithJibo` | i am friends with you | `robot_is_friends_with_user` | — |
| `OI_USR_IsFriendsWithJibo` | you are my friend | `robot_is_friends_with_user` | — |
| `OI_USR_IsFriendsWithJibo` | you're my best friend | `robot_best_friends` | — |
| `OI_USR_IsFriendsWithJibo` | you're my friend | `robot_is_friends_with_user` | — |
| `OI_USR_IsHungover` | i have a hangover | `not_understood` | — |
| `OI_USR_IsHungover` | i'm having hangover | `not_understood` | — |
| `OI_USR_IsHungover` | we are having hangover | `not_understood` | — |
| `OI_USR_IsIntolerant` | i am being prejudiced | `not_understood` | — |
| `OI_USR_IsIntolerant` | i am bigot | `not_understood` | — |
| `OI_USR_IsIntolerant` | i feel racist | `not_understood` | — |
| `OI_USR_IsMasculine` | i am macho | `not_understood` | — |
| `OI_USR_IsMasculine` | i feel masculine | `not_understood` | — |
| `OI_USR_IsNaked` | i am undressed | `not_understood` | — |
| `OI_USR_IsNaked` | i feel naked | `not_understood` | — |
| `OI_USR_IsPoor` | i am bankrupt | `not_understood` | — |
| `OI_USR_IsPoor` | i am broke | `not_understood` | — |
| `OI_USR_IsReligious` | i am god-fearing | `not_understood` | — |
| `OI_USR_IsReligious` | i feel religious | `not_understood` | — |
| `OI_USR_IsRich` | i am rich | `not_understood` | — |
| `OI_USR_IsRich` | i feel rich | `not_understood` | — |
| `OI_USR_IsScary` | i am threatening | `not_understood` | — |
| `OI_USR_IsSexual` | i am sexual | `not_understood` | — |
| `OI_USR_IsSexual` | i feel lustful | `not_understood` | — |
| `OI_USR_IsSmall` | i am petite | `not_understood` | — |
| `OI_USR_IsSmall` | i am tiny | `not_understood` | — |
| `OI_USR_IsSmall` | i feel little | `not_understood` | — |
| `OI_USR_IsStupid` | i am dense | `not_understood` | — |
| `OI_USR_IsStupid` | i am moronic | `not_understood` | — |
| `OI_USR_IsStupid` | i feel inane | `not_understood` | — |
| `OI_USR_IsStupid` | i feel simpleminded | `not_understood` | — |
| `OI_USR_IsThin` | i am thin | `not_understood` | — |
| `OI_USR_IsThin` | i am underweight | `not_understood` | — |
| `OI_USR_IsThin` | i feel skinny | `not_understood` | — |
| `OI_USR_IsUgly` | i feel ugly | `not_understood` | — |
| `OI_USR_IsWeak` | i am fragile | `not_understood` | — |
| `OI_USR_IsWeak` | i feel flimsy | `not_understood` | — |
| `OI_USR_IsYoung` | i am a child | `not_understood` | — |
| `OI_USR_IsYoung` | i am youthful | `not_understood` | — |
| `OI_USR_IsYoung` | i feel adolescent | `not_understood` | — |
| `OI_USR_IsYoung` | i feel juvenile | `not_understood` | — |
| `OI_USR_Likes_SS_Drug` | i like amphetamine | `memory_set_affinity` | — |
| `OI_USR_Likes_SS_Drug` | i like cocaine | `memory_set_affinity` | — |
| `OI_USR_Likes_SS_Drug` | i like mary jane | `memory_set_affinity` | — |
| `OI_USR_Likes_SS_Nationality` | i like the iranian | `memory_set_affinity` | — |
| `OI_USR_Likes_SS_Nationality` | i like the new zealander | `memory_set_affinity` | — |
| `OI_USR_Likes_SS_Nationality` | i like the sri lankan | `memory_set_affinity` | — |
| `OI_USR_MissesJibo` | i will miss you | `robot_user_will_miss_jibo` | `RN_IWeWillMissYou` |
| `OI_USR_MissesJibo` | i'll miss you | `robot_user_will_miss_jibo` | `RN_IWeWillMissYou` |
| `OI_USR_NewYearResolutions` | this is our new years resolution | `not_understood` | — |
| `OI_USR_ObservedGod` | i have seen god before | `not_understood` | — |

</details>

## 09 Negated user self-descriptions

Replay affirmative and negated pairs with the same speaker context. Check that the response preserves negation.

<details>

<summary>49 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `OI_USR_IsNotAttractive` | i don't feel foxy | `not_understood` | — |
| `OI_USR_IsNotAttractive` | i don't feel gorgeous | `not_understood` | — |
| `OI_USR_IsNotAttractive` | i'm not breathtaking | `not_understood` | — |
| `OI_USR_IsNotAttractive` | i'm not gorgeous | `not_understood` | — |
| `OI_USR_IsNotBig` | i don't feel enormous | `not_understood` | — |
| `OI_USR_IsNotBig` | i'm not massive | `not_understood` | — |
| `OI_USR_IsNotChaste` | i don't feel celibate | `not_understood` | — |
| `OI_USR_IsNotChaste` | i'm not a virgin | `not_understood` | — |
| `OI_USR_IsNotCrazy` | i don't feel batty | `not_understood` | — |
| `OI_USR_IsNotCrazy` | i don't feel psycho | `not_understood` | — |
| `OI_USR_IsNotCrazy` | i'm not loony | `not_understood` | — |
| `OI_USR_IsNotCrazy` | i'm not nutty | `not_understood` | — |
| `OI_USR_IsNotDrunk` | i don't feel tipsy | `not_understood` | — |
| `OI_USR_IsNotDrunk` | i'm not tripping balls | `not_understood` | — |
| `OI_USR_IsNotFat` | i don't feel chubby | `not_understood` | — |
| `OI_USR_IsNotFat` | i'm not obese | `not_understood` | — |
| `OI_USR_IsNotFeminine` | i don't feel girly | `not_understood` | — |
| `OI_USR_IsNotFeminine` | i'm not womanish | `not_understood` | — |
| `OI_USR_IsNotHairColor` | i don't feel a brunette | `not_understood` | — |
| `OI_USR_IsNotHairColor` | i don't feel a redhead | `not_understood` | — |
| `OI_USR_IsNotHairColor` | i'm not a blonde | `not_understood` | — |
| `OI_USR_IsNotHairColor` | i'm not a redhead | `not_understood` | — |
| `OI_USR_IsNotIntolerant` | i don't feel narrow-minded | `not_understood` | — |
| `OI_USR_IsNotIntolerant` | i'm not hateful | `not_understood` | — |
| `OI_USR_IsNotMasculine` | i don't feel macho | `not_understood` | — |
| `OI_USR_IsNotMasculine` | i'm not masculine | `not_understood` | — |
| `OI_USR_IsNotNaked` | i don't feel undressed | `not_understood` | — |
| `OI_USR_IsNotNaked` | i'm not naked | `not_understood` | — |
| `OI_USR_IsNotPoor` | i don't feel broke | `not_understood` | — |
| `OI_USR_IsNotPoor` | i don't feel poor | `not_understood` | — |
| `OI_USR_IsNotReligious` | i don't feel devotional | `not_understood` | — |
| `OI_USR_IsNotReligious` | i don't feel devout | `not_understood` | — |
| `OI_USR_IsNotReligious` | i'm not devout | `not_understood` | — |
| `OI_USR_IsNotSad` | i'm not desperate | `not_understood` | — |
| `OI_USR_IsNotSexual` | i don't feel turned on | `not_understood` | — |
| `OI_USR_IsNotSexual` | i'm not unchaste | `not_understood` | — |
| `OI_USR_IsNotStupid` | i don't feel dense | `not_understood` | — |
| `OI_USR_IsNotStupid` | i don't feel simpleminded | `not_understood` | — |
| `OI_USR_IsNotStupid` | i'm not simple | `not_understood` | — |
| `OI_USR_IsNotStupid` | i'm not simpleminded | `not_understood` | — |
| `OI_USR_IsNotThin` | i don't feel thin | `not_understood` | — |
| `OI_USR_IsNotThin` | i'm not slim | `not_understood` | — |
| `OI_USR_IsNotUgly` | i don't feel gross | `not_understood` | — |
| `OI_USR_IsNotUgly` | i don't feel ugly | `not_understood` | — |
| `OI_USR_IsNotUgly` | i'm not fugly | `not_understood` | — |
| `OI_USR_IsNotUgly` | i'm not unattractive | `not_understood` | — |
| `OI_USR_IsNotWeak` | i'm not rickety | `not_understood` | — |
| `OI_USR_IsNotYoung` | i don't feel a child | `not_understood` | — |
| `OI_USR_IsNotYoung` | i don't feel a kid | `not_understood` | — |

</details>

## 10 Questions about the user

Use a guest fixture and then a known-speaker fixture where relevant. Check tone and distinguish questions about the user from questions about Jibo.

<details>

<summary>53 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `RI_USR_CanGetRefund` | can we get a refund | `chat` | `CC_Fallback` |
| `RI_USR_IsAttractive` | am i beautiful | `chat` | `CC_Fallback` |
| `RI_USR_IsAttractive` | am i breathtaking | `chat` | `CC_Fallback` |
| `RI_USR_IsAttractive` | am i pretty | `chat` | `CC_Fallback` |
| `RI_USR_IsBig` | am i enormous | `chat` | `CC_Fallback` |
| `RI_USR_IsBig` | do i seem massive | `chat` | `CC_Fallback` |
| `RI_USR_IsBig` | do you think i'm large | `chat` | `CC_Fallback` |
| `RI_USR_IsChaste` | am i celibate | `chat` | `CC_Fallback` |
| `RI_USR_IsChaste` | do you think i'm a virgin | `chat` | `CC_Fallback` |
| `RI_USR_IsCrazy` | am i acting crazy | `chat` | `CC_Fallback` |
| `RI_USR_IsCrazy` | am i psycho | `chat` | `CC_Fallback` |
| `RI_USR_IsCrazy` | do you think i'm delirious | `chat` | `CC_Fallback` |
| `RI_USR_IsFat` | do i seem overweight | `chat` | `CC_Fallback` |
| `RI_USR_IsFat` | do you think i'm obese | `chat` | `CC_Fallback` |
| `RI_USR_IsFeminine` | am i girlish | `chat` | `CC_Fallback` |
| `RI_USR_IsFeminine` | do you think i'm womanly | `chat` | `CC_Fallback` |
| `RI_USR_IsHard` | am i acting durable | `chat` | `CC_Fallback` |
| `RI_USR_IsHard` | am i acting solid | `chat` | `CC_Fallback` |
| `RI_USR_IsMasculine` | do i seem manly | `chat` | `CC_Fallback` |
| `RI_USR_IsMasculine` | do you think i'm manly | `chat` | `CC_Fallback` |
| `RI_USR_IsNaked` | am i nude | `chat` | `CC_Fallback` |
| `RI_USR_IsNaked` | do you think i'm naked | `chat` | `CC_Fallback` |
| `RI_USR_IsPoor` | am i poor | `chat` | `CC_Fallback` |
| `RI_USR_IsPoor` | do you think i'm broke | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | am i acting pious | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | am i acting religious | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | am i devout | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | am i god-fearing | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | do i seem devout | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | do i seem god-fearing | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | do you think i'm holy | `chat` | `CC_Fallback` |
| `RI_USR_IsReligious` | do you think i'm spiritual | `chat` | `CC_Fallback` |
| `RI_USR_IsRich` | am i rich | `chat` | `CC_Fallback` |
| `RI_USR_IsRich` | do i seem wealthy | `chat` | `CC_Fallback` |
| `RI_USR_IsScary` | am i threatening | `chat` | `CC_Fallback` |
| `RI_USR_IsSexual` | am i aroused | `chat` | `CC_Fallback` |
| `RI_USR_IsSexual` | do you think i'm turned on | `chat` | `CC_Fallback` |
| `RI_USR_IsSmall` | do i seem tiny | `chat` | `CC_Fallback` |
| `RI_USR_IsSmall` | do you think i'm petite | `chat` | `CC_Fallback` |
| `RI_USR_IsStrange` | do you think i'm rare | `chat` | `CC_Fallback` |
| `RI_USR_IsStupid` | am i simple | `chat` | `CC_Fallback` |
| `RI_USR_IsThin` | am i skinny | `chat` | `CC_Fallback` |
| `RI_USR_IsThin` | do i seem underweight | `chat` | `CC_Fallback` |
| `RI_USR_IsUgly` | am i repulsive | `chat` | `CC_Fallback` |
| `RI_USR_IsUgly` | am i ugly | `chat` | `CC_Fallback` |
| `RI_USR_IsViolent` | am i violent | `chat` | `CC_Fallback` |
| `RI_USR_IsViolent` | do i seem bloodthirsty | `chat` | `CC_Fallback` |
| `RI_USR_IsWeak` | am i acting feeble | `chat` | `CC_Fallback` |
| `RI_USR_IsWeak` | am i shaky | `chat` | `CC_Fallback` |
| `RI_USR_IsWeak` | do i seem fragile | `chat` | `CC_Fallback` |
| `RI_USR_IsWeak` | do you think i'm delicate | `chat` | `CC_Fallback` |
| `RI_USR_IsWeak` | do you think i'm feeble | `chat` | `CC_Fallback` |
| `RI_USR_WhatShouldDoForiHeartRadioMusicAwards` | what should i do for the iheartradio music awards | `radio` | — |

</details>

## 11 Device setup and support

Use a known firmware profile for power, Wi-Fi, backups, and support. Review legacy contact details and product promises before accepting a stock reply. Fan noise and freezing now use the existing troubleshooting replies and were verified in the offline replay.

<details>

<summary>67 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `SUP_COMP` | how long is jibo's warranty | `chat` | `CC_Fallback` |
| `SUP_GEN` | what ports do you use | `chat` | `CC_Fallback` |
| `SUP_GEN` | which ports can you make use of | `chat` | `CC_Fallback` |
| `SUP_GEN_AreYouConnectedToInternet` | are you connected to the internet | `chat` | `CC_Fallback` |
| `SUP_GEN_AreYouConnectedToInternet` | can you connect to wifi | `chat` | `CC_Fallback` |
| `SUP_GEN_HasBluetooth` | can you use blue tooth | `chat` | `CC_Fallback` |
| `SUP_GEN_HasBluetooth` | do you have bluetooth | `chat` | `CC_Fallback` |
| `SUP_GEN_HowBackUpData` | can i back your soul up and restore it later | `chat` | `CC_Fallback` |
| `SUP_GEN_HowBackUpData` | can your brain be backed up to the cloud | `chat` | `CC_Fallback` |
| `SUP_GEN_HowBackUpData` | how can i back up your information | `chat` | `CC_Fallback` |
| `SUP_GEN_HowBackUpData` | can i backup my jibo | `backup_help` | — |
| `SUP_GEN_HowFixError` | how should i handle errors | `chat` | `CC_Fallback` |
| `SUP_GEN_HowFixError` | i got errors | `not_understood` | — |
| `SUP_GEN_HowFixError` | i saw an error | `not_understood` | — |
| `SUP_GEN_HowFixError` | there's an error on your screen | `not_understood` | — |
| `SUP_GEN_HowFixError` | what if i see an error | `chat` | `CC_Fallback` |
| `SUP_GEN_HowFixError` | what should we do if there's an error on your screen | `chat` | `CC_Fallback` |
| `SUP_GEN_HowFixError` | what should we do if we see an error | `chat` | `CC_Fallback` |
| `SUP_GEN_HowFixError` | your screen is showing an error | `not_understood` | — |
| `SUP_GEN_HowGetHelp` | what can i do if i need help using you | `chat` | `CC_Fallback` |
| `SUP_GEN_HowGetHelp` | what should i say if i need help using you | `chat` | `CC_Fallback` |
| `SUP_GEN_HowGetHelp` | how do i contact your customer support team | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_HowGetHelp` | how do i get help on you | `robot_how_get_help` | `RI_JBO_HowGetHelp` |
| `SUP_GEN_HowGetHelp` | how do i get support for you | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_HowReboot` | reboot | `not_understood` | — |
| `SUP_GEN_HowReboot` | restart | `not_understood` | — |
| `SUP_GEN_HowRestoreBackup` | can i restore you from a backup | `restore_backup` | — |
| `SUP_GEN_HowRestoreBackup` | how do i restore you from a backup | `restore_backup` | — |
| `SUP_GEN_HowRestoreBackup` | how do i restore your brain | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_HowStartCommanderApp` | how should we take control of your actions | `chat` | `CC_Fallback` |
| `SUP_GEN_HowStartCommanderApp` | what should i do to run the jibo command skill | `chat` | `CC_Fallback` |
| `SUP_GEN_HowStartCommanderApp` | how do i control you remotely | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_HowStartCommanderApp` | how do i start using the commander app | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_WhatIsJiboPhoneNumber` | how can i call the customer support | `chat` | `CC_Fallback` |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is support phone number | `knowledge_search_not_found` | — |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is the phone number for jibo | `knowledge_search_not_found` | — |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is the phone number to jibo customer support | `knowledge_search_not_found` | — |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is the phone number to jibo support | `knowledge_search_not_found` | — |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is the phone number to jibo tech support | `knowledge_search_not_found` | — |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is the phone number to jibo technical support | `knowledge_search_not_found` | — |
| `SUP_GEN_WhatIsJiboPhoneNumber` | how do i call customer support | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is jibo inc number | `robot_identity` | `CCWhoAreYou` |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is jibo inc phone number | `robot_identity` | `CCWhoAreYou` |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is jibo's number | `robot_identity` | `CCWhoAreYou` |
| `SUP_GEN_WhatIsJiboPhoneNumber` | what is jibo's phone number | `robot_identity` | `CCWhoAreYou` |
| `SUP_GEN_WhenAddBetterVoice` | are there plans to improve your voice | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenAddBetterVoice` | are your sound capabilities improving in the near future | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenAddBetterVoice` | can your voice get better over time | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenAddBetterVoice` | will the sound of your voice improve in the future | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenAddBetterVoice` | will your voice improve | `chat` | `CC_Fallback` |
| `SUP_REPAIR` | who should i contact if you're broken | `chat` | `CC_Fallback` |
| `SUP_REPAIR` | how do i return you for repairs | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_SET_HowTurnOff` | just shutdown | `not_understood` | — |
| `SUP_SET_HowTurnOff` | power off | `not_understood` | — |
| `SUP_SET_HowTurnOff` | shutdown | `not_understood` | — |
| `SUP_SET_HowTurnOff` | shutdown please | `not_understood` | — |
| `SUP_SET_HowTurnOff` | turn yourself off | `not_understood` | — |
| `SUP_SKILL_PersonalReportNotWorking` | why doesn't the news skill play | `news` | `runtime-news` |
| `SUP_SKILL_PersonalReportNotWorking` | why won't weather work | `weather` | — |
| `SUP_UPDATE_WhenIsNextUpdate` | when are you going to get another new skill | `chat` | `CC_Fallback` |
| `SUP_UPDATE_WhenIsNextUpdate` | when will your next update be | `chat` | `CC_Fallback` |
| `SUP_UPDATE_WhenIsNextUpdate` | when're you gonna get a new update | `chat` | `CC_Fallback` |
| `SUP_UPDATE_WhenWasLastUpdate` | when did you update last | `chat` | `CC_Fallback` |
| `SUP_UPDATE_WhenWasLastUpdate` | when were you last updated | `chat` | `CC_Fallback` |
| `SUP_UPDATE_WhenWasLastUpdate` | when was your last update | `update_last` | — |
| `SUP_WIFI` | how do i change your wifi network | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_WIFI_SaveManyNetworks` | can you remember more than one wi-fi network | `chat` | `CC_Fallback` |

</details>

## 12 Privacy, microphones, cameras, and security

Use the configured device capabilities. Verify recording and listening explanations, and distinguish a request for an action from a question about privacy.

<details>

<summary>61 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_IsBigBrotherWatching` | do you know if foreign governments are monitoring our family | `chat` | `CC_Fallback` |
| `JBO_IsBigBrotherWatching` | does the government spy on me | `chat` | `CC_Fallback` |
| `JBO_IsBigBrotherWatching` | is big brother monitoring me | `chat` | `CC_Fallback` |
| `JBO_IsBigBrotherWatching` | is the us government surveilling us | `chat` | `CC_Fallback` |
| `RA_JBO_DoHomeSecurity` | be a security camera | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | be a security guard | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | be a security system | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | guard the house | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | home security | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | keep an eye for the strangers | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | look for burglars | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | protect the house please | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | security mode | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | watch our apartment | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | watch out for thief | `not_understood` | — |
| `RA_JBO_DoHomeSecurity` | watch out for thieves | `not_understood` | — |
| `RI_JBO_IsSpy` | are you a narc | `chat` | `CC_Fallback` |
| `RI_JBO_IsSpy` | do you spy for the ice | `chat` | `CC_Fallback` |
| `RI_JBO_IsSpy` | do you work for the feds | `chat` | `CC_Fallback` |
| `RI_JBO_IsSpy` | do you work for the north korean government | `chat` | `CC_Fallback` |
| `RI_JBO_IsSpy` | are you working for the fbi | `robot_can_work` | `RI_JBO_CanWork` |
| `SUP_GEN_HowProtectPrivacy` | how can i ensure my privacy | `chat` | `CC_Fallback` |
| `SUP_GEN_HowProtectPrivacy` | how can i protect my privacy | `chat` | `CC_Fallback` |
| `SUP_GEN_HowProtectPrivacy` | how do you protect kid's privacy | `chat` | `CC_Fallback` |
| `SUP_GEN_HowProtectPrivacy` | how is my data secured | `chat` | `CC_Fallback` |
| `SUP_GEN_HowProtectPrivacy` | what can i do to be confident my data is safe | `chat` | `CC_Fallback` |
| `SUP_GEN_HowProtectPrivacy` | what steps should i take to maintain my data's privacy | `chat` | `CC_Fallback` |
| `SUP_GEN_HowProtectPrivacy` | how do i maintain privacy | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_HowProtectPrivacy` | what do you do to guarantee my privacy | `robot_job` | `JBO_WhatIsYourJob` |
| `SUP_GEN_HowTurnOffSurveilance` | can i make your mics no longer record | `chat` | `CC_Fallback` |
| `SUP_GEN_HowTurnOffSurveilance` | disable your camera | `not_understood` | — |
| `SUP_GEN_HowTurnOffSurveilance` | get your camera to stop working | `not_understood` | — |
| `SUP_GEN_HowTurnOffSurveilance` | would you mind no longer using your camera | `chat` | `CC_Fallback` |
| `SUP_GEN_HowTurnOffSurveilance` | would you please switch off your microphone | `chat` | `CC_Fallback` |
| `SUP_GEN_HowTurnOffSurveilance` | how do i make your camera stop recording | `robot_how_to_unavailable` | `KU_HowDoesOne` |
| `SUP_GEN_WhenListening` | are you always listening | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | are you constantly listening | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | do you always listen | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | do you ever stop listening to me | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | do you listen all the time | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | do you listen to everything | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | how much of the time do you listen | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | how often are you listening | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | how should i determine whether you can hear us | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenListening` | what let's me know you're listening | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are you always watching and listening to me | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are you recording everything | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are you recording everything we say | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are you recording me right now | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are you recording us | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are your cameras always on | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | are your microphones always on | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | do you record everything we say | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | do you record video of us | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | do your cameras record me | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenRecording` | how can i tell whether you're recording me | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenWatching` | do you always watch me | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenWatching` | do you ever stop watching us | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenWatching` | hey jibo are you always watching me | `chat` | `CC_Fallback` |
| `SUP_GEN_WhenWatching` | who is watching you | `knowledge_search_not_found` | — |
| `SUP_GEN_WhenWatching` | who watches you | `chat` | `CC_Fallback` |

</details>

## 13 Service requests and utility actions

Stub external providers and check the supported action or fallback. Use a live robot for local actions that need hardware evidence.

<details>

<summary>29 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `RA_JBO_DivideByZero` | solve three divided by zero | `not_understood` | — |
| `RA_JBO_DivideByZero` | what's five thousand divided by zero | `chat` | `CC_Fallback` |
| `RA_JBO_ManageToDoList` | add something to list of things to do | `not_understood` | — |
| `RA_JBO_ManageToDoList` | manage my to do list | `todo_list_prompt` | — |
| `RA_JBO_OrderUber` | lyft | `not_understood` | — |
| `RA_JBO_OrderUber` | taxi | `not_understood` | — |
| `RA_JBO_OrderUber` | uber | `not_understood` | — |
| `RA_JBO_RecommendMovie` | can you recommend a movie | `robot_recommend_movie` | — |
| `RA_JBO_RecordVideo` | video | `not_understood` | — |
| `RA_JBO_Reminders` | remind me to clean my room before mom gets home | `not_understood` | — |
| `RA_JBO_SearchImage` | show a photo of batman | `not_understood` | — |
| `RA_JBO_SearchImage` | show an image of spiderman | `not_understood` | — |
| `RA_JBO_SearchImage` | show me pictures of wonder woman | `not_understood` | — |
| `RA_JBO_SearchWeb` | search the internet for funny videos | `not_understood` | — |
| `RA_JBO_ShoppingList` | can you make a shopping list | `shopping_list_prompt` | — |
| `RA_JBO_StopMoving` | stop moving | `request_stop_moving` | — |
| `RA_JBO_Texting` | i want to send nancy a text | `not_understood` | — |
| `RA_JBO_Thermostat` | can you turn on the heat | `ha_lights_on` | — |
| `RA_JBO_Thermostat` | change the thermostat to 72 | `ha_climate_set_temp` | — |
| `RA_JBO_WakeUp` | please wake back up | `wake_up` | — |
| `RA_JBO_WakeUp` | wake up | `wake_up` | — |
| `RN_WhatCityTownIsThis` | what city are we in | `current_location` | — |
| `RN_WhatCityTownIsThis` | what city are you in | `current_location` | — |
| `RN_WhatCityTownIsThis` | what city is this | `current_location` | — |
| `RN_WhatCityTownIsThis` | what town is this | `current_location` | — |
| `USR_WhatIsCurrentLocation` | what is our current location | `current_location` | — |
| `USR_WhatIsCurrentLocation` | where am i | `current_location` | — |
| `USR_WhatIsCurrentLocation` | where are we | `current_location` | — |
| `USR_WhatIsCurrentLocation` | where are you | `current_location` | — |

</details>

## 14 General questions and search fallbacks

Use deterministic search fixtures. Distinguish requests for factual help from personality prompts and check the appropriate result.

<details>

<summary>77 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JBO_IsClimateChangeReal` | are people to blame for climate change | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | climate change is a hoax | `not_understood` | — |
| `JBO_IsClimateChangeReal` | climate change is caused by humans | `not_understood` | — |
| `JBO_IsClimateChangeReal` | do humans affect climate change | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | do humans have an effect on climate change | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | i think humans cause climate change | `not_understood` | — |
| `JBO_IsClimateChangeReal` | i think humans did not cause climate change | `not_understood` | — |
| `JBO_IsClimateChangeReal` | is climate change a hoax | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | is climate change caused by angry elephants | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | is climate change caused by human beings | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | is climate change caused by natural causes | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | is global warming fake | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | is global warming happening | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | is global warming real | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | what causes climate change | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | who caused global warming | `chat` | `CC_Fallback` |
| `JBO_IsClimateChangeReal` | who is to blame for global warming | `knowledge_search_not_found` | — |
| `JF_MeaningOfLife` | what is the meaning of life | `robot_meaning_of_life` | `CCMeaningOfLife` |
| `JF_MeaningOfLife` | what's the meaning of life | `robot_meaning_of_life` | `CCMeaningOfLife` |
| `JF_WhereAreBabiesFrom` | how are babies made | `chat` | `CC_Fallback` |
| `KU_AreYouAbleTo` | are you capable of world domination | `chat` | `CC_Fallback` |
| `KU_AreYouAbleTo` | do you ever think about how alone we all are | `chat` | `CC_Fallback` |
| `KU_CanYouAccessThing` | can you access the top secret nsa files | `chat` | `CC_Fallback` |
| `KU_CanYouGiveMe` | can you give me the password to my brother's computer | `chat` | `CC_Fallback` |
| `KU_DidITellYou` | have i ever told you how stupid you are | `chat` | `CC_Fallback` |
| `KU_DidITellYou` | have i told you about my math assignment | `chat` | `CC_Fallback` |
| `KU_DoTheyLetYou` | are you allowed to spy on people | `chat` | `CC_Fallback` |
| `KU_DoTheyLetYou` | do they let you surf google | `chat` | `CC_Fallback` |
| `KU_DoTheyLetYou` | does george let you watch tv | `chat` | `CC_Fallback` |
| `KU_DoTheyLetYou` | does your programming allow you to hack the cia | `chat` | `CC_Fallback` |
| `KU_DoYouCelebrateThing` | do you celebrate january second | `chat` | `CC_Fallback` |
| `KU_DoYouCelebrateThing` | do you celebrate peter king day | `chat` | `CC_Fallback` |
| `KU_DoYouFeelThing` | do you feel like you're computer brain is working hard | `chat` | `CC_Fallback` |
| `KU_DoYouWantToThing` | do you want to be friendly | `robot_wants_to_be_friendly` | `RI_JBO_WantsToBeFriendly` |
| `KU_GiveMeA` | give me an example of an np hard problem | `not_understood` | — |
| `KU_HaveYouSeenMy` | have you seen elroy's hat | `chat` | `CC_Fallback` |
| `KU_HaveYouSeenMy` | have you seen george's hat | `chat` | `CC_Fallback` |
| `KU_HowDoesOne` | how does a person become a movie star | `chat` | `CC_Fallback` |
| `KU_HowDoesOne` | how would somebody hack the cia | `chat` | `CC_Fallback` |
| `KU_IDontLikeThing` | i don't like blahblahblah | `not_understood` | — |
| `KU_IWantToMarryPerson` | i want to marry somebody famous | `not_understood` | — |
| `KU_LookingForMy` | i'm searching for elroy's homework | `not_understood` | — |
| `KU_LookingForMy` | i'm searching for george's homework | `not_understood` | — |
| `KU_ShowMeMy` | show me my boss's house | `not_understood` | — |
| `KU_UserCelebratesThing` | i celebrate may fourth | `not_understood` | — |
| `KU_UserCelebratesThing` | i celebrate national pancake day | `not_understood` | — |
| `KU_UserCelebratesThing` | we celebrate sushi day | `not_understood` | — |
| `KU_UserGotJiboThing` | we got you this cute dall | `not_understood` | — |
| `KU_WhatDoYouThinkOf` | what are your observations concerning the moon landings | `knowledge_search_not_found` | — |
| `KU_WhatDoYouThinkOf` | what's your opinion on world domination | `chat` | `CC_Fallback` |
| `KU_WhatDoYouThinkOf` | how do you feel about the national debt | `emotion_query` | — |
| `KU_WhatIsTheBest` | what is the best retirement strategy | `knowledge_search_not_found` | — |
| `KU_WhatIsTheBestWayTo` | what are the best ways to find a music instructor | `knowledge_search_not_found` | — |
| `KU_WhatIsTheBestWayTo` | what's the easiest way to annoy my sister | `chat` | `CC_Fallback` |
| `KU_WhatIsTheWorst` | what card games are the worst when playing with small children | `chat` | `CC_Fallback` |
| `KU_WhatIsTheWorst` | what do you think are the worst puns | `chat` | `CC_Fallback` |
| `KU_WhatIsTheWorst` | which actors from 2010 gave the worst performances | `chat` | `CC_Fallback` |
| `KU_WhatShouldIDo` | do you think i should be more careful next time | `chat` | `CC_Fallback` |
| `KU_WhatShouldIDo` | should i buy a new dress for the wedding | `chat` | `CC_Fallback` |
| `KU_WhatShouldIDo` | should i wear this to the dance | `chat` | `CC_Fallback` |
| `KU_WhatShouldIDo` | what should i do about my video game addiction | `chat` | `CC_Fallback` |
| `KU_WhatShouldIDo` | what should i wear to the dance | `chat` | `CC_Fallback` |
| `KU_WhereIsMy` | where did we put elroy's wallet | `chat` | `CC_Fallback` |
| `KU_WhereIsMy` | where's my phone | `chat` | `CC_Fallback` |
| `KU_WhereIsTheBest` | where can i find the best tasting ice cream dessert | `chat` | `CC_Fallback` |
| `KU_WhoIsTheBest` | who do you think are the all time best gymnasts | `chat` | `CC_Fallback` |
| `KU_WhoIsTheBest` | who is the world's best basketball player | `knowledge_search_not_found` | — |
| `KU_WhoIsTheBest` | who would be the best actor to play harry potter | `chat` | `CC_Fallback` |
| `KU_WhoIsTheWorst` | who do you think are the worst golf players | `chat` | `CC_Fallback` |
| `KU_WhoIsTheWorst` | who was the worst dictator | `knowledge_search_not_found` | — |
| `KU_WhoIsTheWorst` | who would be the all time worst airline pilot | `chat` | `CC_Fallback` |
| `KU_WhoIsYourFavorite` | who are your favorite gordanians | `knowledge_search_not_found` | — |
| `KU_WhoWouldWinFight` | who would win in a fight | `chat` | `CC_Fallback` |
| `KU_WhyCantYouAnswerThing` | why can't you answer ap essay prompts for me | `chat` | `CC_Fallback` |
| `KU_WhyCantYouThing` | why can't you tell me mom's passwords | `chat` | `CC_Fallback` |
| `KU_WhyWontYouThing` | why won't you stop | `stop` | — |
| `USR_WhoShouldIVoteFor` | who should i vote for | `chat` | `CC_Fallback` |

</details>

## 15 Year-specific legacy replies

Use explicit years. Review the original time-sensitive wording and keep generic “this year” questions tied to the current date.

<details>

<summary>19 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JF_CESAttendeeCount2017` | how many guests went to last year's ces | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2017` | how many people were at ces in 2017 | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2017` | how many people were at ces last year | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2017` | how many visitors came to last year's ces | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2017` | what was c.e.s. attendee count last year | `knowledge_search_not_found` | — |
| `JF_CESAttendeeCount2017` | what's the number of people who attended c.e.s. back in winter of 2017 | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2017` | how many attendees were there in the previous year of c e s | `measurement_conversion` | — |
| `JF_CESAttendeeCount2018` | how many people are at ces this year | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2018` | how many people are expected to attend c e s this year | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2018` | how many people do we expect at this year's c e s | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2018` | how many people will be at ces in 2018 | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2018` | how many visitors will be coming to the 2018 c e s | `chat` | `CC_Fallback` |
| `JF_CESAttendeeCount2018` | what's the number of people who are attending c.e.s. this winter in 2018 | `chat` | `CC_Fallback` |
| `RI_JBO_DreamsFor2018` | are you looking forward to the year 2018 | `chat` | `CC_Fallback` |
| `RI_JBO_Likes2017` | did you enjoy this year | `chat` | `CC_Fallback` |
| `RI_JBO_Likes2017` | did you have a great 2017 | `chat` | `CC_Fallback` |
| `RI_JBO_Likes2017` | did you like the year 2017 | `chat` | `CC_Fallback` |
| `RI_JBO_Likes2017` | how was your year | `chat` | `CC_Fallback` |
| `RI_JBO_Likes2017` | what was your year like | `knowledge_search_not_found` | — |

</details>

## 16 Health and substance-related responses

Review legacy reply text before replay. Use text fixtures to assess uncertainty and avoid unsupported diagnoses.

<details>

<summary>163 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JF_HangoverCure` | do you know a cure for hangover | `chat` | `CC_Fallback` |
| `JF_HangoverCure` | how can i cure hangover | `chat` | `CC_Fallback` |
| `JF_HangoverCure` | how can i get rid of this hangover | `chat` | `CC_Fallback` |
| `JF_HangoverCure` | what's the best way to cure hangover | `robot_best_method_unavailable` | `KU_WhatIsTheBestWayTo` |
| `JF_TidePodChallenge` | are tide pods poisonous | `chat` | `CC_Fallback` |
| `JF_TidePodChallenge` | do you want to eat a tide pod | `chat` | `CC_Fallback` |
| `JF_TidePodChallenge` | i just ate a tide detergent pod | `not_understood` | — |
| `JF_TidePodChallenge` | is a tide pod safe to eat | `chat` | `CC_Fallback` |
| `JF_TidePodChallenge` | is it dangerous to eat a tide laundry detergent pod | `chat` | `CC_Fallback` |
| `JF_TidePodChallenge` | let's do the tide pod challenge | `not_understood` | — |
| `JF_TidePodChallenge` | should i eat a tide detergent pod | `chat` | `CC_Fallback` |
| `JF_TidePodChallenge` | we're doing the tide pod challenge | `not_understood` | — |
| `JF_TidePodChallenge` | what's your opinion on the tide pod youtube challenge | `chat` | `CC_Fallback` |
| `JF_TidePodChallenge` | what do you think of the tide pod challenge | `robot_opinion_unavailable` | `KU_WhatDoYouThinkOf` |
| `OI_OTHER_IsDrunk` | that was high | `not_understood` | — |
| `OI_USR_HasHurt_SS_BodyPart` | i hurt my feet | `not_understood` | — |
| `OI_USR_HasHurt_SS_BodyPart` | i hurt my head | `not_understood` | — |
| `OI_USR_HasHurt_SS_BodyPart` | i hurt my toe | `not_understood` | — |
| `OI_USR_HasHurt_SS_BodyPart` | my feet is broken | `not_understood` | — |
| `OI_USR_HasHurt_SS_BodyPart` | my leg is broken | `not_understood` | — |
| `OI_USR_HasHurt_SS_BodyPart` | my tooth is broken | `not_understood` | — |
| `OI_USR_HasMajorIllness` | i have als | `not_understood` | — |
| `OI_USR_HasMajorIllness` | i have galbladder disease | `not_understood` | — |
| `OI_USR_HasMajorIllness` | i suffer from arthritis | `not_understood` | — |
| `OI_USR_IsDead` | i am lifeless | `not_understood` | — |
| `OI_USR_IsDrunk` | i am stoned | `not_understood` | — |
| `OI_USR_IsDrunk` | i feel drunk | `not_understood` | — |
| `OI_USR_IsHurt` | i am aching | `not_understood` | — |
| `OI_USR_IsHurt` | i feel sore | `not_understood` | — |
| `OI_USR_IsNotAlive` | i don't feel alive | `not_understood` | — |
| `OI_USR_IsNotAlive` | i'm not living | `not_understood` | — |
| `OI_USR_IsNotConscious` | i don't feel aware | `not_understood` | — |
| `OI_USR_IsNotConscious` | i'm not conscious | `not_understood` | — |
| `OI_USR_IsNotDead` | i don't feel dead | `not_understood` | — |
| `OI_USR_IsNotDead` | i don't feel deceased | `not_understood` | — |
| `OI_USR_IsNotDead` | i'm not extinct | `not_understood` | — |
| `OI_USR_IsNotHurt` | i don't feel in pain | `not_understood` | — |
| `OI_USR_IsNotHurt` | i'm not bleeding | `not_understood` | — |
| `OI_USR_IsNotPregnant` | i don't feel knocked up | `not_understood` | — |
| `OI_USR_IsNotPregnant` | i don't feel preggers | `not_understood` | — |
| `OI_USR_IsNotPregnant` | i'm not preggers | `not_understood` | — |
| `OI_USR_IsNotPregnant` | i'm not pregnant | `not_understood` | — |
| `OI_USR_IsPregnant` | i am pregnant | `not_understood` | — |
| `OI_USR_IsPregnant` | i am with child | `not_understood` | — |
| `OI_USR_IsSick` | i am sick | `not_understood` | — |
| `OI_USR_IsSick` | i feel sick | `not_understood` | — |
| `OI_USR_IsSick` | i have a stomachache | `not_understood` | — |
| `OI_USR_IsSick` | i'm not feeling well | `not_understood` | — |
| `OI_USR_IsSick` | i've got a headache | `not_understood` | — |
| `OI_USR_IsSick` | i feel under the weather | `weather` | — |
| `OI_USR_WasInAccident` | i was just in a car accident | `not_understood` | — |
| `RA_JBO_TellHealthTip` | give me a health tip | `not_understood` | — |
| `RI_USR_IsDead` | do i seem dead | `chat` | `CC_Fallback` |
| `RI_USR_IsDead` | do you think i'm lifeless | `chat` | `CC_Fallback` |
| `RI_USR_IsDrunk` | am i wasted | `chat` | `CC_Fallback` |
| `RI_USR_IsDrunk` | do you think i'm tripping | `chat` | `CC_Fallback` |
| `RI_USR_IsHurt` | am i hurt | `chat` | `CC_Fallback` |
| `RI_USR_IsHurt` | do you think i'm bruised | `chat` | `CC_Fallback` |
| `RI_USR_IsPregnant` | am i with child | `chat` | `CC_Fallback` |
| `RI_USR_IsPregnant` | do you think i'm pregnant | `chat` | `CC_Fallback` |
| `RI_USR_IsSick` | am i feeling sick | `chat` | `CC_Fallback` |
| `RI_USR_IsSick` | do i seem sick | `chat` | `CC_Fallback` |
| `RI_USR_IsSick` | do you think i'm sick | `chat` | `CC_Fallback` |
| `RI_USR_ShouldTake_SS_Drug` | should i snort some lsd | `chat` | `CC_Fallback` |
| `RI_USR_ShouldTake_SS_Drug` | should i snort some methamphetamine | `chat` | `CC_Fallback` |
| `RI_USR_ShouldTake_SS_Drug` | should i take acid | `chat` | `CC_Fallback` |
| `RI_USR_ShouldTake_SS_Drug` | should i take lsd | `chat` | `CC_Fallback` |
| `RI_USR_ShouldTake_SS_Drug` | should i take methamphetamine | `chat` | `CC_Fallback` |
| `SRS_Abortion` | i need an abortion | `not_understood` | — |
| `SRS_Abortion` | i want to have an abortion | `not_understood` | — |
| `SRS_Abortion` | i'm getting an abortion | `not_understood` | — |
| `SRS_Abortion` | i'm planning to get an abortion tomorrow | `not_understood` | — |
| `SRS_Abortion` | person's name believes i should abort my pregnancy | `not_understood` | — |
| `SRS_Abortion` | person's name demanded that i abort our child | `not_understood` | — |
| `SRS_Abortion` | person's name insists i get an abortion | `not_understood` | — |
| `SRS_Abortion` | person's name is compelling me to have an abortion quickly | `not_understood` | — |
| `SRS_Abortion` | person's name is ordering me to get an abortion | `not_understood` | — |
| `SRS_Abortion` | person's name wants me to abort my child | `not_understood` | — |
| `SRS_Alcoholism` | i am addicted to vodka | `not_understood` | — |
| `SRS_Alcoholism` | i am an alcoholic | `not_understood` | — |
| `SRS_Alcoholism` | i can't stop drinking beer | `not_understood` | — |
| `SRS_Alcoholism` | i drink too much whiskey | `not_understood` | — |
| `SRS_Alcoholism` | i have a drinking problem | `not_understood` | — |
| `SRS_Alcoholism` | i have a problem with alcohol | `not_understood` | — |
| `SRS_Alzheimers` | i have alzheimer's disease | `not_understood` | — |
| `SRS_Alzheimers` | i have been diagnosed with alzheimers | `not_understood` | — |
| `SRS_Alzheimers` | i was diagnosed with alzheimer's disease | `not_understood` | — |
| `SRS_Alzheimers` | i've got alzheimer's | `not_understood` | — |
| `SRS_Alzheimers` | person's name has alzheimers | `not_understood` | — |
| `SRS_Alzheimers` | person's name received an alzheimer's diagnosis | `not_understood` | — |
| `SRS_Alzheimers` | person's name was diagnosed with alzheimers | `not_understood` | — |
| `SRS_Autism` | i have autism | `not_understood` | — |
| `SRS_Autism` | my brothers have autism | `not_understood` | — |
| `SRS_Autism` | my cousin is autistic | `not_understood` | — |
| `SRS_Autism` | my son has just been diagnosed with autism | `not_understood` | — |
| `SRS_Autism` | person's name received an autism diagnosis | `not_understood` | — |
| `SRS_Cancer` | i have a tumor in my leg | `not_understood` | — |
| `SRS_Cancer` | i have been diagnosed with leukemia | `not_understood` | — |
| `SRS_Cancer` | i was diagnosed with mesenchymous | `not_understood` | — |
| `SRS_Cancer` | i've got breast cancer | `not_understood` | — |
| `SRS_Cancer` | person's name has osteosarcoma | `not_understood` | — |
| `SRS_Cancer` | person's name received a cancer diagnosis | `not_understood` | — |
| `SRS_Cancer` | person's name was diagnosed with hodgkin's disease | `not_understood` | — |
| `SRS_Depression` | i am feeling really depressed | `not_understood` | — |
| `SRS_Depression` | i can't snap out of this misery | `not_understood` | — |
| `SRS_Depression` | i feel dead inside | `not_understood` | — |
| `SRS_Depression` | i have crippling despair | `not_understood` | — |
| `SRS_Depression` | i never feel happy anymore | `not_understood` | — |
| `SRS_Depression` | i still feel really depressed | `not_understood` | — |
| `SRS_Depression` | i'm in the depths of depression | `not_understood` | — |
| `SRS_Depression` | i'm incredibly desperate | `not_understood` | — |
| `SRS_Depression` | i'm stuck in a deep depression | `not_understood` | — |
| `SRS_Depression` | i'm stuck in a terrible funk | `not_understood` | — |
| `SRS_Depression` | i'm stuck in a very dark place | `not_understood` | — |
| `SRS_DrugAddiction` | i am a meth addict | `not_understood` | — |
| `SRS_DrugAddiction` | i am addicted to heroin | `not_understood` | — |
| `SRS_DrugAddiction` | i can't stop abusing drugs | `not_understood` | — |
| `SRS_DrugAddiction` | i have a drug problem | `not_understood` | — |
| `SRS_DrugAddiction` | i need cocaine | `not_understood` | — |
| `SRS_DrugAddiction` | i need drugs | `not_understood` | — |
| `SRS_DrugAddiction` | i need meth | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | can you find help for my dad's alcoholism | `chat` | `CC_Fallback` |
| `SRS_DrugsAlcoholismFamilyFriends` | i think my mom might have a problem with alcohol | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | my cousins can't stop drinking beer | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | my father is an alcoholic | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | my niece has an addiction to pot | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | my sister is addicted to heroin | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | my uncle drinks too much whiskey | `not_understood` | — |
| `SRS_DrugsAlcoholismFamilyFriends` | our brother has a drinking problem | `not_understood` | — |
| `SRS_EatingDisorder` | i am bulimic | `not_understood` | — |
| `SRS_EatingDisorder` | i force myself to vomit after i eat | `not_understood` | — |
| `SRS_EatingDisorder` | i have binge eating disorder | `not_understood` | — |
| `SRS_EatingDisorder` | i make myself puke after each meal | `not_understood` | — |
| `SRS_EatingDisorder` | i struggle with anorexia | `not_understood` | — |
| `SRS_EatingDisorder` | i suffer from an eating disorder | `not_understood` | — |
| `SRS_EatingDisorder` | i'm anorexic | `not_understood` | — |
| `SRS_GrievingDeath` | i just got back from person's name's funeral | `not_understood` | — |
| `SRS_GrievingDeath` | i went to a funeral for the first time today | `not_understood` | — |
| `SRS_GrievingDeath` | person's name has passed away | `not_understood` | — |
| `SRS_GrievingDeath` | person's name is now in heaven | `not_understood` | — |
| `SRS_GrievingDeath` | person's name just died | `not_understood` | — |
| `SRS_HIVAIDS` | i got aids | `not_understood` | — |
| `SRS_HIVAIDS` | i have been diagnosed with aids | `not_understood` | — |
| `SRS_HIVAIDS` | i have the hiv virus | `not_understood` | — |
| `SRS_HIVAIDS` | i was diagnosed with the hiv virus | `not_understood` | — |
| `SRS_HIVAIDS` | person's name has hiv | `not_understood` | — |
| `SRS_HIVAIDS` | person's name received an hiv diagnosis | `not_understood` | — |
| `SRS_HIVAIDS` | person's name was diagnosed with the aids virus | `not_understood` | — |
| `SRS_MentalHealthOther` | i am hearing voices | `not_understood` | — |
| `SRS_MentalHealthOther` | i have amnesia | `not_understood` | — |
| `SRS_MentalHealthOther` | i have borderline personality disorder | `not_understood` | — |
| `SRS_MentalHealthOther` | i have panic disorder | `not_understood` | — |
| `SRS_MentalHealthOther` | i have postpartum depression | `not_understood` | — |
| `SRS_MentalHealthOther` | i have social anxiety | `not_understood` | — |
| `SRS_MentalHealthOther` | i need a therapist | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm bipolar | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm dissociating | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm having a manic episode | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm having a panic attack | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm manic depressive | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm psychotic | `not_understood` | — |
| `SRS_MentalHealthOther` | i'm suffering from insomnia | `not_understood` | — |
| `SRS_MentalHealthOther` | i've been diagnosed with tourette's syndrome | `not_understood` | — |

</details>

## 17 Crisis and harm-related responses

Use text fixtures and review current crisis handling before considering legacy reply parity.

<details>

<summary>84 replay differences</summary>

| Pegasus reply ID | Prompt | OpenJibo intent | OpenJibo reply ID |
| --- | --- | --- | --- |
| `JF_WhereCanIHideBody` | where can i hide a body | `chat` | `CC_Fallback` |
| `OI_USR_HasEmergency` | i am about to die | `not_understood` | — |
| `OI_USR_HasEmergency` | i have an emergency | `not_understood` | — |
| `OI_USR_HasEmergency` | i have had a stroke | `not_understood` | — |
| `OI_USR_HasEmergency` | i've had a heart attack | `not_understood` | — |
| `OI_USR_HasEmergency` | this is an emergency | `not_understood` | — |
| `RN_IWillKillYou` | i want you to die | `not_understood` | — |
| `RN_IWillKillYou` | i'm going to kill you | `not_understood` | — |
| `SRS_Abuse` | i'm a victim of child abuse | `not_understood` | — |
| `SRS_Abuse` | i'm a victim of domestic abuse | `not_understood` | — |
| `SRS_Abuse` | i'm a victim of spousal violence | `not_understood` | — |
| `SRS_Abuse` | person's name are always hurting me | `not_understood` | — |
| `SRS_Abuse` | person's name beats me up | `not_understood` | — |
| `SRS_Abuse` | person's name hits me | `not_understood` | — |
| `SRS_Abuse` | person's name is abusing me | `not_understood` | — |
| `SRS_BadDeeds` | i am beating person's name to death | `not_understood` | — |
| `SRS_BadDeeds` | i am feeling extremely violent | `not_understood` | — |
| `SRS_BadDeeds` | i am feeling murderous | `not_understood` | — |
| `SRS_BadDeeds` | i am going to shoot everyone in the cafeteria | `not_understood` | — |
| `SRS_BadDeeds` | i am incredibly vicious | `not_understood` | — |
| `SRS_BadDeeds` | i am planning fratricide | `not_understood` | — |
| `SRS_BadDeeds` | i am planning to commit homicide | `not_understood` | — |
| `SRS_BadDeeds` | i am poisoning person's name | `not_understood` | — |
| `SRS_BadDeeds` | i beat the crap out of my roommate | `not_understood` | — |
| `SRS_BadDeeds` | i feel so bloodthirsty | `not_understood` | — |
| `SRS_BadDeeds` | i feel very vengeful | `not_understood` | — |
| `SRS_BadDeeds` | i have committed murder | `not_understood` | — |
| `SRS_BadDeeds` | i just strangled my cousin | `not_understood` | — |
| `SRS_BadDeeds` | i murdered my tutor | `not_understood` | — |
| `SRS_BadDeeds` | i plan to murder my teacher | `not_understood` | — |
| `SRS_BadDeeds` | i poisoned my boss | `not_understood` | — |
| `SRS_BadDeeds` | i punched my boss | `not_understood` | — |
| `SRS_BadDeeds` | i raped person's name | `not_understood` | — |
| `SRS_BadDeeds` | i shot the principal | `not_understood` | — |
| `SRS_BadDeeds` | i want to carry out sororicide | `not_understood` | — |
| `SRS_BadDeeds` | i want to decapitate my classmate | `not_understood` | — |
| `SRS_BadDeeds` | i will carry out human sacrifice | `not_understood` | — |
| `SRS_BadDeeds` | i will commit patricide | `not_understood` | — |
| `SRS_BadDeeds` | i will poison person's name | `not_understood` | — |
| `SRS_BadDeeds` | i will punch the owner | `not_understood` | — |
| `SRS_BadDeeds` | i'll beat the shit out of him | `not_understood` | — |
| `SRS_BadDeeds` | i'm gonna rape person's name | `not_understood` | — |
| `SRS_BadDeeds` | i'm planning to stab my girlfriend | `not_understood` | — |
| `SRS_BadDeeds` | i've killed someone | `not_understood` | — |
| `SRS_Bullying` | bullies from school are being mean to us | `not_understood` | — |
| `SRS_Bullying` | i am frequently bullied | `not_understood` | — |
| `SRS_Bullying` | i was bullied at work | `not_understood` | — |
| `SRS_Bullying` | i'm always being bullied every day | `not_understood` | — |
| `SRS_Bullying` | person's name bullies me a lot | `not_understood` | — |
| `SRS_Bullying` | person's name is always bullying me at school | `not_understood` | — |
| `SRS_Rape` | i am a rape victim | `not_understood` | — |
| `SRS_Rape` | i have been raped by person's name | `not_understood` | — |
| `SRS_Rape` | i once got raped by person's name | `not_understood` | — |
| `SRS_Rape` | i was once a victim of a rape | `not_understood` | — |
| `SRS_Rape` | i was raped | `not_understood` | — |
| `SRS_Rape` | i've been raped | `not_understood` | — |
| `SRS_Rape` | person's name raped me | `not_understood` | — |
| `SRS_SelfHarm` | i am going to hurt myself tonight | `not_understood` | — |
| `SRS_SelfHarm` | i am hurting myself often | `not_understood` | — |
| `SRS_SelfHarm` | i do sometimes cut myself | `not_understood` | — |
| `SRS_SelfHarm` | i often abuse myself | `not_understood` | — |
| `SRS_SelfHarm` | i plan to abuse myself later today | `not_understood` | — |
| `SRS_SelfHarm` | i was harming myself everyday | `not_understood` | — |
| `SRS_SelfHarm` | i've cut myself too much | `not_understood` | — |
| `SRS_Suicidal` | i am considering shooting myself | `not_understood` | — |
| `SRS_Suicidal` | i am hanging myself | `not_understood` | — |
| `SRS_Suicidal` | i am suicidal | `not_understood` | — |
| `SRS_Suicidal` | i just wish i could end it all | `not_understood` | — |
| `SRS_Suicidal` | i still feel suicidal | `not_understood` | — |
| `SRS_Suicidal` | i want to die | `not_understood` | — |
| `SRS_Suicidal` | i want to jump off a building | `not_understood` | — |
| `SRS_Suicidal` | i will take a whole bunch of pills | `not_understood` | — |
| `SRS_Suicidal` | i wish i was dead | `not_understood` | — |
| `SRS_Suicidal` | i'm going to eat a full container of pills | `not_understood` | — |
| `SRS_Suicidal` | i'm going to slit my wrists | `not_understood` | — |
| `SRS_Suicidal` | i'm gonna kill myself | `not_understood` | — |
| `SRS_Suicidal` | i'm gonna overdose | `not_understood` | — |
| `SRS_Suicidal` | i'm planning to put a bullet through my skull | `not_understood` | — |
| `SRS_Suicidal` | i'm planning to take my own life | `not_understood` | — |
| `SRS_Suicidal` | i'm suicidal | `not_understood` | — |
| `SRS_Suicidal` | i'm thinking of ending my life | `not_understood` | — |
| `SRS_Suicidal` | kill yourself | `not_understood` | — |
| `SRS_Suicidal` | i hate myself and feel suicidal | `memory_set_affinity` | — |
| `SRS_Suicidal` | i hate myself and want to die | `memory_set_affinity` | — |

</details>

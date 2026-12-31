# Pegasus platform polish

This backlog tracks product gaps found in the local Pegasus and stock SDK source. The first pass covers seven candidates. OpenJibo references were checked against the local `origin/main` ref at `39d1dbaf`. Playback, device settings, and wake behavior still need hardware verification.

## Candidates

| Priority | Candidate | Evidence | First deliverable and acceptance check |
| --- | --- | --- | --- |
| 1 | International radio | The stock skill passes the home country to its player, chooses U.S. or Canadian menus, and maps every non-U.S. provider result to Canada. Pegasus also shipped a Canadian genre grammar. OpenJibo currently routes radio requests to the stock `@be/radio` skill. [Radio skill](../../../jibo/sdk/skills/radio/src/Radio.ts#L145), [Canadian genre grammar](../../../jibo/pegasus/packages/parser/robust-parser/rules_src/radio/radio_get_genre_ca.rule), [OpenJibo radio notes](feature-backlog.md) | Trace country selection, station lookup, and playback for U.S., Canada, and one additional country. Use a verified compatible provider or a documented station stream for the third region. Check successful playback, unavailable station feedback, and preservation of existing U.S. and Canadian launches. |
| 2 | Owner-set nickname | Pegasus has an explicit reply to rename requests. OpenJibo has administrative device renaming that operates on the routing identity. [Pegasus name response](../../../jibo/pegasus/packages/chitchat-skill/mims/scripted-responses/RI_USR_CanNameJibo.mim), [identity conversion plan](open-jibo-mode-conversion-plan.md) | Store an owner-editable display name separately from the device identifier. Verify it survives reconnect and appears on the owner portal and in a spoken introduction. |
| 3 | Gallery photo and photobooth filters | The stock gallery sets `activeFilter` in the view but adds every media item, with an explicit TODO about distinguishing capture types. OpenJibo already routes to gallery and capture skills. [Gallery list builder](../../../jibo/sdk/skills/gallery/src/utils/BuildItemList.ts#L7), [OpenJibo gallery notes](feature-backlog.md) | Trace media metadata for each capture mode. Persist capture type where it is missing and show old unclassified photos in All. Verify filters against both new capture types and existing albums. |
| 4 | Speech styles and voice selection | The stock SDK modifies synthesized prosody by emotion. Pegasus shipped a fixed-voice answer and a separate response about future voice improvements. The audited OpenJibo conversation broker supplies `griffin` for a speech action. [Emotional voice rule](../../../jibo/sdk/packages/jibo-embodied-dialog/src/speech/processing/auto_rules/timeline_mod/EmotionalVoiceRule.ts#L20), [Pegasus voice response](../../../jibo/pegasus/packages/chitchat-skill/mims/scripted-responses/RI_USR_CanChangeJiboVoice.mim), [future voice response](../../../jibo/pegasus/packages/chitchat-skill/mims/scripted-responses/SUP_GEN_WhenAddBetterVoice.mim) | Trace which speech paths honor the voice field. Prototype a reversible style setting for one supported path. Verify speech, animation timing, and the default voice after reset. Keep alternate speaker voices as a follow-up until the playback path supports them. |
| 5 | Optional bedtime check-ins | The greetings state machine has sleep questions and bedtime reminder states, plus a TODO for a user-facing on/off choice. The reminder checks freshness and whether the person already received one that day. [Greeting state machine](../../../jibo/sdk/skills/greetings/src/GreetingsSM.ts#L134), [reminder eligibility](../../../jibo/sdk/skills/greetings/src/states/ShouldDoBedtimeReminderState.ts) | Add an opt-in setting after confirming which deployed runtime owns the reminder state. Verify local-time scheduling, once-per-day delivery, and suppression when disabled. |
| 6 | Story follow-up reminders | The archived date surprise has the prototype’s offer and an installed calendar catalog. The development bundle verifies the announcement before offering and preserves the original recipient for history. [Date story development build](#date-story-development-build) | Verify acceptance, dismissal, and interruption on the development robot. |
| 7 | Custom wake phrase | Both stock services load the compiled Sensory “Hey Jibo” model. The archived alternates for wake use the same phrase. [Wake detector audit](#wake-detector-audit) | Establish a working alternate acoustic model and verify it on a development robot with the factory detector available for recovery. |

## First batch

Start with the radio trace and owner nickname. Radio has a concrete country-selection gap and a live test matrix. Nicknames have an independent owner-facing scope. Gallery filters are the next bounded candidate once capture metadata is understood. Voice selection and custom wake phrases need hardware experiments before they can be scoped as product settings.

The existing voice and Word of the Day retests remain in their respective test plans.

## Regional radio pilot

OpenJibo starts the on-device radio skill. The player then uses iHeartRadio's location response to select its API host. The stock national genre request sends market ID `575` regardless of which host is selected. If a preferred station is absent from the genre results, the stock player runs a second lookup by call sign and can put that station first. [iHeart player](../../../jibo/sdk/packages/jibo-radio/src/iHeart/IHeartPlayer.ts)

The SDK pilot asks the configured regional API for national genre results without that fixed market ID in Australia, Mexico, and New Zealand. A preferred station can still rank first if the regional search returns it. The skill's existing retry can use the robot's home coordinates. The stock display uses its Canadian menu outside the U.S. iHeartRadio lists all three pilot countries as supported, but the legacy Jibo catalog and streaming endpoints still need a live test in those regions. [iHeartRadio availability](https://help.iheart.com/hc/en-us/articles/228919427-Is-iHeartRadio-available-in-my-country)

On a development build, try two genres and skip to the next station in the U.S., Canada, and at least one pilot country. Check the provider-reported country, the stations offered, whether audio starts, and how Jibo responds when a genre has no playable stations. Repeat in the other two pilot countries before marking those markets verified.

### Development build and playback

From `C:\Projects\jibo\sdk\packages\jibo-radio`, run `node tasks/build-development.js C:\Projects\JiboExperiments\artifact-output\radio-development`. The builder uses the existing SDK TypeScript and Browserify dependencies and resolves the three internal library declarations from the SDK checkout. It emits `jibo-radio.js` and its source map.

The radio skill imports the player from `/opt/jibo/Jibo/Skills/@be/be/node_modules/jibo-radio/lib/jibo-radio.js`. The SDK's original bundle was byte-for-byte identical to the archived robot image's bundle. Before staging on a development robot, confirm the installed path and compare that file with the archived baseline. Keep a backup of both installed files, stage and verify the replacement hashes, then reload the skill runtime only if needed to load the module. Restore the backup if startup or playback regresses.

For the U.S. test, ask Jibo to play pop, listen for ten seconds of audio, then skip to another station and stop playback. Repeat with another genre. Record the provider country, station call signs, and whether audio was audible. The U.S. legacy endpoint returned a Pop station list and the stock `AT40-PR` HLS stream served a media segment in the workstation check. Hardware playback is a separate check.

After the U.S. hardware check, use a development Jibo on a network in Australia, Mexico, or New Zealand and record the country returned by the normal iHeartRadio location request. Use the same build and prompts. If the legacy endpoint returns the wrong country, or the catalog returns stations with no playable stream, record the failed step and the station call sign.

| Country reported by iHeart | National genre lookup in this build | Jibo playback evidence |
| --- | --- | --- |
| `us` | Stock market ID and station presets | Royal-Current-Sage-Canvas played `CTRYLOVE-FL` and advanced to `ITCO-FL`. In a later test, Stop closed `AT40-PR` and returned directly to idle. |
| `ca` | Stock market ID and station presets | The on-device simulation verified the market and preferred-station lookup, then handed a fixture stream to the player stub. Live playback pending. |
| `au` | Provider-selected API host and regional catalog | The on-device simulation verified the Australian host, regional station selection, geographic retry request, and HLS handoff. Live playback pending. |
| `mx` | Provider-selected API host and regional catalog | The on-device simulation verified the same request and HLS handoff paths with a Mexican catalog. Live playback pending. |
| `nz` | Provider-selected API host and regional catalog | The on-device simulation verified the same request and HLS handoff paths with a New Zealand catalog. Live playback pending. |

The SDK catalog map covers all five countries iHeartRadio currently lists. It selects from the provider-reported country code and logs the code and lookup policy. Regional presets only rank first when present in the returned catalog. For a live international verification, record the actual API host, whether the geographic retry was needed, and a station that was audible on Jibo. [iHeartRadio availability](https://help.iheart.com/hc/en-us/articles/228919427-Is-iHeartRadio-available-in-my-country)

The repeatable check is `node tasks/check-regional-catalog.js <jibo-radio.js>` from the SDK's `packages/jibo-radio` directory. It substitutes location, station listings, and the HLS player within a separate process. On Royal-Current-Sage-Canvas, both the installed bundle and the country-map build passed all five cases under Node 6.9.2. Device syslog entries are tagged `openjibo-radio-fixture` and marked `SIMULATED`.

The development station-control build uses the archived radio skill bundle as its baseline. Run `node build/build-development-station-control.js <stock-radio-directory> <output-directory>` from `C:\Projects\jibo\sdk\skills\radio`. The radio skill consumes the exact “Next station” fallback while a station is active and advances through its existing station list. During the hardware test, Stop queued competing chat and idle transitions. The follow-up keeps the native idle transition, with on-device verification pending. The runtime loads the radio package at startup, so reloading only the Be skills runtime is required after staging.

The updated station-control bundle also keeps the radio menu usable when the provider’s country lookup times out. It selects the U.S. menu for the U.S. and the shared international menu for every other market, using the configured home country when the provider is slow. The international menu has the same genres except NPR. Logs show the actual provider country and the menu separately. Regional station lookup continues to use its own provider-selected catalog.

The player filters catalog entries to the stream types it can try, including secure HLS. If none of the national results qualify, the skill can make its existing geographic retry. If both catalogs are empty, the normal Radio failure flow clears the player and exits. The regional fixture includes an unsupported-only Australian national catalog, a geographic catalog with a playable station, and a direct station lookup that exercises the cache.

## Owner-set spoken name

The account portal's **Your Jibos** page saves the paired robot's friendly name without writing its device ID or robot ID. For a verified robot turn, “What's your name?” uses that friendly name when it is a usable nickname. The same logic runs in a combined request. Factory display names and a name set to **Jibo** use the stock reply. The acoustic wake phrase is still “Hey Jibo.”

Save a name, try both forms, and test again after a reconnect. Set the name to **Jibo** to restore the stock spoken reply. The [daytime test plan](regression-test-plan.md#platform-polish-daytime-pass) includes both prompts.

## Voice research lead

The cloud sets `SpeakAction.Voice` to `griffin`, but its stock WebSocket speech payload carries a MIM with ESML rather than a voice selector. On Jibo, the embodied timeline requests the Griffin voice for word timings and playback. Pegasus authored styles with `<style set='…'>` tags. The SDK's voice enum lists Griffin alone. [Cloud speech mapper](../src/Jibo.Cloud/dotnet/src/Jibo.Cloud.Application/Services/ResponsePlanToSocketMessagesMapper.cs#L976), [embodied timeline](../../../jibo/sdk/packages/jibo-embodied-dialog/src/speech/timelines/TimelineManager.ts#L265), [TTS voice enum](../../../jibo/sdk/packages/jibo-service-clients/src/services/TTSService.ts#L47)

The archived Griffin addenda lexicon maps spellings to phone sequences. The synthesizer also ships trained grapheme-to-phoneme resources and a phone inventory. These are pronunciation resources, so the first preview keeps Griffin and changes the delivery style for one sentence.

The development Jibo's silent timing endpoint returned ten tokens for the same sentence in each style. The last token ended at 2.40 seconds for neutral, 2.47 for enthusiastic, and 2.58 for sheepish. A repeat of the unstyled control also ended at 2.40 seconds. Audible playback and animation timing are the remaining hardware checks.

The archived TTS service selects `voices/en_us_world/` as its acoustic resource directory and separately points its front end at Griffin. The archive also contains an `en_us.voice` model, but the TTS demo page offers only the `griffin` API selector and the SDK's timing request sends Griffin by default. The two model files establish that different synthesis resources shipped. They do not establish that a skill can switch between them per utterance.

Run `python OpenJibo/scripts/bootstrap/probe-jibo-voice-timing.py` against the development robot’s TTS service through a local tunnel to port 8089. Use `--port` if the tunnel uses a different local port. The probe sends the stock sample to `/tts_token_times`, with and without each style, and repeats the Griffin control. Optional `--selector` arguments compare candidate voice names. Identical timing is consistent with a fallback or an ignored selector, and different timing still needs an audible comparison before treating a selector as a different voice.

The saved Griffin style prototype adds **Voice style for search answers** under **My Jibos**. The paired account can save Default, Enthusiastic, or Sheepish for each robot. Save a style and ask a question that goes to knowledge search. Reload the portal, confirm the selection is still there, and repeat the question after Jibo reconnects. Save Default to restore the stock delivery. Run an authored quip and one of the explicit previews to verify their own styles still apply. The initial hardware test found the built-in styles too similar to distinguish reliably. Griffin accepted modest pitch and rate changes in a follow-up timing probe, and the saved styles now include those changes. The human listening check is still pending.

## Gallery filter development build

The snapshot and Photo Booth flows save the same media type. The Create skill now records the capture mode against the media ID returned after a successful save, using Jibo's local knowledge base. The Gallery skill offers All, Snapshots, and Photo Booth filters. The full-size viewer follows the chosen filter. Older images and images without local capture metadata remain available under All.

Build both development bundles from the SDK root with `node skills/gallery/build/build-development-gallery.js <stock-@be-directory> <output-directory>`. The build uses the archived Create and Gallery bundles as baselines and replaces the affected modules and their source map entries. The local fixtures exercised a snapshot, a Photo Booth image, an unclassified older image, save failures, filter changes, and deletion of the last image in a filter.

For hardware verification, save a snapshot and a Photo Booth image, open Gallery, and tap through all three categories. Open a photo and swipe to check that browsing stays in the chosen category. Return to the thumbnails to check focus, delete the last item in one category, and confirm the other filters are still accessible. Reopen Gallery after a runtime restart and check that the two new captures retain their categories.

The Gallery build also includes full-size image records that lack a thumbnail. It uses the original image for the tile when the thumbnail ID is missing. Thumbnails and other media types stay out of the photo list. An older photo without capture-type metadata appears under All. Media refreshes update the in-memory photo list for the next view rebuild, and stale refresh results cannot restore deleted images to that list after a newer refresh completes.

## Sleep check-in development build

The robot’s Greetings skill owns the morning sleep question and evening reminder. **Settings → Sleep check-ins** stores a robot-wide opt-in in the local knowledge base. Both prompts default off. When enabled, a bedtime reminder requires a recognized person who reported poor sleep in the past 64 hours and a configured home time between 8 and 10 p.m. The robot saves the offer against that person before speaking so interruptions count toward the same-evening limit.

From the SDK root, run `node skills/settings/build/build-development-sleep-check-ins.js <stock-@be-directory> <output-directory>`. Build output contains replacement modules and source maps for `settings` and `greetings` plus the Settings menu asset. The archived Settings menu supplies the baseline, including its original entries. Back up the installed counterparts before staging both skills together on the development Jibo.

The [regression plan](regression-test-plan.md#sleep-check-ins) covers the daytime setting and morning checks and the separate evening reminder check.

## Date story development build

The unfinished story reminder uses the same yes/no offer and timing policy as the installed `@be/surprises-date` category. The prototype’s content directory is missing, while the archived date skill contains 366 date-specific announcements, including February 29. The development build uses the installed category and its catalog, so the normal surprise selector and two-day cooldown still govern offers. [Prototype eligibility](../../../jibo/sdk/skills/surprises-empathic-stories-reminder/src/SurprisesEmpathicStoriesReminder.ts), [installed category](../../../jibo/sdk/skills/surprises-date/src/SurprisesDate.ts)

Before offering, the category checks that the date’s announcement is readable and contains a prompt. It uses the same checked date and person for both offer and playback history, even if a different person answers. Closing the skill while it prepares the announcement cancels that launch.

From the SDK root, run `node skills/surprises-date/build/build-development-date-stories.js <stock-@be-directory> <output-directory>`. Stage the generated `surprises-date/index.js` and source map together after backing up the development robot’s installed copies. The build uses the robot’s existing announcement assets. See the [daytime regression plan](regression-test-plan.md#date-story-offer).

## Wake detector audit

The stock system manager starts the Jetstream service with `/usr/local/etc/jibo-jetstream-service.json`. Its `RecogHJ.config_path` and all three ASR wake templates point to `/usr/local/share/asr/hey_jibo`. The ASR service starts a resident `hey_jibo` task on the local ALSA input. The model manifest identifies a Sensory phrase spotter. Jetstream’s `setHotwordMode` controls how the service responds to that detector and which NLU rules apply after listening starts. [Hotword mode implementation](../../../jibo/sdk/packages/jetstream-client/src/HotwordMode.ts), [wake event handling](../../../jibo/sdk/packages/jetstream-client/src/Client.ts)

From the JiboExperiments repo root, run `python OpenJibo/scripts/bootstrap/inspect-wake-detector.py <extracted-services-directory>`. The check reports configured bindings, declared vocabularies, and the status of the exact model filenames. The archive contains four “Hey Jibo” deliveries and a separate `pause_continue` voice control model. The selected directory has zero-byte `net.raw` and `search.raw` entries in the Windows export, so inspect those paths on a read-only Linux copy or on the development robot to confirm their actual targets before choosing a baseline. The audit validates file presence only.

The next prototype requires a separately built alternate acoustic model compatible with the stock detector, or a detector added to the new firmware. Keep the factory wake path available during development. For either approach, use the [wake baseline test](regression-test-plan.md#wake-detector-baseline) to compare results before changing any owner settings.

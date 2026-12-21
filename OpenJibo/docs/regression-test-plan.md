# Regression Test Plan

## Purpose

This plan is the repeatable live regression checklist for OpenJibo Cloud releases.

Use [live-jibo-test-runbook.md](live-jibo-test-runbook.md) for the environment setup and capture mechanics. Use this file for what to test once the robot is connected and the hosted `.NET` cloud is running.

The goal is to reduce trial-and-error cycles: every live pass should prove the release theme, keep prior working paths warm, and produce enough evidence to separate payload bugs, local robot behavior, and STT quality issues.

## When To Run

Run this plan:

- after the last code change before calling a release complete
- after any fix that touches websocket turn finalization, local skill redirects, constrained yes/no, or STT
- before moving from `1.0.18` bug-fix closeout into `1.0.20` feature work
- after the Test 26 and Test 27 fixes, run at least the focused cloud-version, alarm/timer, photo/gallery, stop, volume, and blue-ring cleanup sections before deciding whether `1.0.18` is ready to freeze

For small feature slices, run the automated `.NET` tests plus the smoke checks and only the live sections that share the same machinery. Before release closeout, run the full current-release suite.

## Robot Proof Issue Loop

Use this loop whenever a backlog item or live quirk still needs robot-only proof before we can move on:

1. Pick exactly one issue to investigate and write down the phrase or behavior that triggered it.
2. Run the smallest live turn that reproduces the issue, then keep the transcript, active listen rule, menu state, and visible robot state together.
3. Save the websocket and HTTP captures in a named artifact folder such as `artifact-output/jibo-proof-<issue>-<date>`.
4. Run the capture summary and recognition-candidate tools against the saved captures:
   - `scripts/cloud/Get-WebSocketCaptureSummary.ps1`
   - `scripts/cloud/inspect-websocket-recognition-candidates.py`
   - `scripts/cloud/New-CaptureBundle.ps1`
5. Classify the result as one of three outcomes:
   - `proved`: the issue reproduces on the robot and the capture shows the failing path
   - `disproved`: the capture shows the robot or cloud behaved correctly and the symptom came from something else
   - `needs-pegasus`: the cloud evidence is not enough and the next check must come from the Pegasus/legacy source tree on the other machine
6. Record the classification in the backlog or release plan before moving to the next item so the queue stays honest.

Keep this loop narrow. It is meant to resolve one robot-proof issue at a time, not to replace the normal regression suite.

## Required Evidence

For each live pass, keep these artifacts together under a named test folder such as `artifact-output/jibo-test-N`:

- `.NET` console logs
- websocket captures and fixture exports
- HTTP captures when startup, update, backup, media, or upload paths are involved
- robot runtime logs pulled after the session
- operator notes with exact phrases attempted and visible robot/menu state

Record failures with the observed transcript, active listen rules, emitted websocket response shape, and whether the robot menu state agreed with the cloud response.

## Release Gates

A release is not ready until these are true or explicitly deferred in [development-plan.md](development-plan.md):

- focused `.NET` cloud tests pass
- running robot reports the expected cloud version by voice and `/health`
- `cloud version` uses `Cloud version ...` wording and settles without self-hotphrase interruption, a self-listened `Cloudford`, or a generic chat tail
- no current-release path emits obsolete OpenJibo-only websocket events such as synthetic pending/context/ack packets
- known working live paths still work: startup, simple chat, radio, basic news, constrained yes/no, alarm, and gallery/create
- any remaining failure is classified as cloud payload, local robot state, STT/audio quality, environment/routing, or deferred feature gap

## Automated Baseline

Run before the live session:

```powershell
dotnet test tests\Jibo.Cloud.Tests\Jibo.Cloud.Tests.csproj --no-restore --nologo -v minimal
```

Expected result for the current baseline: all tests pass.

## Live Smoke Checks

Run these first so obvious environment problems do not pollute feature results:

1. Start the `.NET` cloud using the live runbook.
2. Confirm `/health` reports the expected version.
3. Confirm the robot is not in a local connection-lost state; if logs show `Q4-Server_connection_lost` or a fresh `jibo-server-service` reconnect, wait for it to clear before scoring voice behavior.
4. Ask `cloud version`; confirm Jibo speaks the same version using `Cloud version ...` wording and does not stop itself, follow with `Cloudford`, `I heard...`, a local `@be/surprises` handoff, or another generic tail reply.
5. Run one simple chat turn.
6. Run one joke turn.
7. Confirm websocket capture is being written before continuing.

Stop and fix environment issues if startup, websocket connection, or capture output is not clean.

## Current `1.0.18` Regression Suite

### Radio

Goal: keep the local radio redirect path proven.

- Say `open the radio`.
- Say `play country music`.
- Expected: Jibo opens or resumes the radio locally, and the country phrase carries a `Country` station entity.
- Capture check: websocket output should be local `SKILL_REDIRECT` plus silent completion, not generic chat speech.

### News

Goal: keep the Nimbus-shaped cloud skill path proven.

- Say `tell me the news`.
- Expected: Jibo plays the current synthetic quick brief.
- Capture check: `LISTEN` match includes `cloudSkill = news`, followed by a `news` `SKILL_ACTION`.
- Current limitation: provider-backed and category-expanded headlines are deferred unless selected as the optional feature slice.

### Backup, OTA, And Share Yes/No

Goal: prove constrained yes/no prompts stay local and do not leak global launch rules.

- Trigger the update menu path when available and answer one short `yes` or `no` prompt.
- Exercise any available share/date/offer yes-no prompt and answer both `yes` and `no` across runs when practical.
- Observe backup-in-progress behavior separately from explicit voice commands.
- Do not treat a spoken `take a backup` failure as proof of the backup scheduler path; that command is not currently wired as a hosted-cloud voice feature.
- If the update menu reports backup-in-progress, record whether HTTP captures include any `Backup_*` targets; current evidence points to robot-local scheduler/status or log/upload load unless those calls appear.
- If Jibo announces backup-in-progress without update-menu interaction, note the local skill in robot logs; Tests 26 and 27 showed `@be/surprises-ota`, Test 28 showed the preceding `@be/surprises` router opening after Nimbus, and Test 30 showed gallery settling into `@be/surprises` -> `@be/surprises-ota`.
- Test 31 added a startup `Backup_20170222.List` request before the first voice turn, so if the warning returns, capture that startup backup-status traffic alongside the later surprise handoff.
- If the warning appears soon after startup or update, check for local `jibo-server-service` restart, notification reconnect, or `Q4-Server_connection_lost` before scoring it as a hosted backup defect.
- After cloud-version and generic Nimbus/chat turns, verify the outgoing `LISTEN` match includes `skipSurprises = true`.
- Expected: short `yes`/`no` replies map locally, empty replies no-input locally, and backup/download notifications are not repeatedly re-announced once acknowledged.
- Capture check: active rule remains the constrained rule such as `surprises-ota/want_to_download_now`, `settings/download_now_later`, `shared/yes_no`, or another stock prompt rule; ordinary Nimbus/cloud/local turns should not transition into `@be/surprises` after completion.

### Alarm

Goal: prove the clock skill behaves locally and menu state agrees after the `jibo test 24` fixes.

Start from a known state. If an alarm already exists, record it and clear it through the menu or a controlled voice delete before beginning.

Test these paths:

- explicit set: `set an alarm for 7:43 AM`, adjusted to a near-future time during the actual run
- compact set: `set alarm for 743`, adjusted to a near-future time during the actual run
- clarification: `set an alarm`, then answer the value prompt with a short time such as `7 44` or `7, 44`
- replacement: with an alarm already set, set a different alarm and answer the replacement prompt; verify whether the answer kept or replaced the old alarm
- value-prompt cancel: `set an alarm`, then say `cancel`
- voice delete: `delete my alarm` or `cancel alarm`
- voice delete variants from Test 26: `delete the alarm`, `delete alarm`, and, if ASR mishears it, record whether `delete along` maps to local clock delete
- repeat delete: after clearing an alarm, issue `delete alarm` again and verify the prompt/answer path if the robot asks whether to set one
- no-input cleanup: allow one value prompt to miss or time out when practical
- timer sanity: `set a timer for 10 seconds`, let it fire or record the exact remaining state, then verify a second timer request does not report a stale already-running timer
- STT sanity: if a short alarm time collapses to a shorter transcript such as `seven`, capture that as STT loss; Test 31's `7:11 AM` attempt collapsed to `7:00 PM`

Expected:

- successful set paths appear in the robot alarm menu and fire at the expected time
- replacement prompt answer changes or preserves the alarm consistently with the robot's question
- `cancel` inside the value prompt closes without scheduling
- voice delete clears the robot menu state
- local clock delete/cancel settles without generic chat speech, an open follow-up blue ring, or an unexpected `@be/surprises` handoff
- timer state agrees with what just happened on the robot; a reset gesture should not leave a phantom active timer in the next prompt
- empty value prompt turns complete locally instead of generic `I heard you` speech

Capture check:

- clock payloads use local `@be/clock` handoff with alarm entities when a value exists
- missing values stay in local clock clarification
- `CLIENT_NLU cancel` under `clock/alarm_set_value` or `clock/timer_set_value` maps to local clock `cancel`
- no-input under `clock/alarm_set_value` or `clock/timer_set_value` returns local `LISTEN`/`EOS` only
- value replies under `clock/alarm_set_value` or `clock/timer_set_value` also return local `LISTEN`/`EOS` only; a delayed `@be/clock` relaunch after the local clock skill consumes the reply is a regression
- after a delete/replacement `No`, the robot should not remain in a continuous listen loop or open `@be/surprises` unless the stock OS explicitly takes that route

### Photo Gallery And Create

Goal: prove gallery/create no longer leaves stale listening state after yes/no or preview prompts.

Test these paths:

- `open photo gallery`
- if gallery is empty, answer `yes` to the offer to take a picture
- if the robot hears `open photogal` or another close gallery alias, verify it still launches gallery
- take one photo and answer the keeper prompt with `yes`
- repeat a gallery empty prompt or create keeper prompt with a missed/empty answer when practical
- if using disposable test photos, test delete confirmation once with `no` and once with `yes`

Expected:

- empty gallery `yes` redirects to `@be/create`
- empty gallery `no` exits cleanly when tested
- keeper `yes` completes and Jibo settles without a stale blue ring
- after gallery settles, context-only tails do not produce delayed generic replies such as `that's` or `I didn't hear you`
- transcript-bearing `yes` under gallery `shared/yes_no` is consumed even when the robot reports `@be/gallery` context
- empty `shared/yes_no`, `create/is_it_a_keeper`, and `gallery/gallery_preview` turns no-input locally instead of generic `I heard you`
- delete confirmation only deletes on a positive `yes`

Capture check:

- gallery launch redirects to `@be/gallery`
- create photo redirects to `@be/create/createOnePhoto`
- local no-input replies keep the active constrained rule and strip unrelated global launch rules
- active `shared/yes_no` is not suppressed merely because the current context is `@be/gallery`
- post-gallery binary audio does not continue buffering unless a fresh `LISTEN` appears
- when gallery is empty and asks whether to take a picture, verify whether a local `shared/yes_no` or equivalent `LISTEN` appears and whether the blue ring visually opens for voice input

### Platform Polish Daytime Pass

Stage the spoken-nickname cloud patch and both development robot bundles before running the matching checks. Run the gallery checks with disposable pictures.

1. In the account portal, open **Your Jibos**, set **Name** for the paired Jibo, and save it. Ask “Hey Jibo, what's your name?” and “Hey Jibo, what are you and what's your name?” Confirm he uses the nickname in both replies.
2. Reconnect Jibo and ask his name again. Set the name back to **Jibo** and confirm he returns to the stock reply. The wake phrase stays “Hey Jibo” throughout.
3. Save one snapshot and one Photo Booth capture. Open Gallery and tap **All**, **Snapshots**, and **Photo Booth**. All should include both captures and any older photos. Each specific category should show its own new capture.
4. Open an image in a category and swipe. Confirm browsing stays in that category and returning to the thumbnails restores focus to the same position.
5. Delete the only disposable image in a category. Confirm the category opens empty and you can still switch to All. After a skills runtime restart, verify that the remaining new capture still appears in its category.
6. If the robot has an older or restored photo without a thumbnail, open **All** and confirm its tile and full-size view load. A photo with no capture-type metadata should appear under **All**.

See [development bundle and staging notes](pegasus-platform-polish.md#gallery-filter-development-build).

If the voice preview patch is staged, ask for “preview your normal voice,” “preview your enthusiastic voice,” and “preview your sheepish voice.” Compare the delivery of the same sentence, confirm each preview finishes without starting a follow-up listen, then ask “What’s your cloud version?” to check that ordinary speech still uses its normal delivery.

For a silent comparison first, use the [voice timing probe](pegasus-platform-polish.md#voice-research-lead) to record the Griffin control and the three styles.

#### Regional radio menu

On a development Jibo with the radio bundles staged, open Radio and then reopen the genre picker during playback. The U.S. menu should include NPR. The picker on a supported international network should offer News & Talk and omit NPR. The log should report the actual provider country even when Jibo uses the shared international menu. Play Pop, try Next station, and say Stop while music is still playing.

If a genre returns only unsupported station streams, check that the log shows the geographic retry. If that also finds no playable station, verify that Jibo clears the loading view and returns to idle after the failure response.

#### Sleep check-ins

1. On the development Jibo, open **Settings → Sleep check-ins**. A robot with no saved preference should show **Check-ins off**. Tap **Turn on**, reopen the panel, and confirm it shows **Check-ins on**. Verify the choice survives a skills-runtime restart.
2. During a morning greeting as a recognized Loop member, note whether Jibo asks how you slept and whether your answer ends the listen. Morning questions are subject to the usual greeting and offer gates. To exercise the evening reminder, answer that you slept poorly.
3. Between 8 and 10 p.m. in Jibo’s configured home time, greet Jibo as the same person. If offered, interrupt the first reminder and greet again. Verify the reminder appears at most once that evening.
4. Tap **Turn off**, reopen the panel to confirm, and check that ordinary greetings still work. Any eligible morning or evening greeting should skip its sleep prompt while the setting is off.

See the [sleep check-in development build](pegasus-platform-polish.md#sleep-check-in-development-build).

#### Date story offer

After 1 p.m. in Jibo’s configured home time, ask him the time and let the normal surprise selector run. Offers are subject to the existing cooldown and selection rules. When Jibo offers to share something, answer “yes.” Confirm he plays the corresponding calendar-day fact and then returns to idle.

On later eligible offers, try “no,” letting the question time out, and saying “stop” during the offer. Each should leave him ready for the next wake word. Check the development logs for the native `surprises-date/offer_date_fact` listen rule and confirm the offer does not repeat that day.

See the [date story development build](pegasus-platform-polish.md#date-story-development-build).

#### Wake detector baseline

1. From idle, say “Hey Jibo, what’s your cloud version?” once in quiet, once with ordinary background conversation, and once immediately after waking Jibo. Repeat any miss and record whether the robot detected the wake phrase and whether the command opened a listen.
2. In a separate offline check on the development robot, say “Hey Jibo” and watch for the local wake event or ring response. Cloud replies require connectivity. Restore connectivity and verify the next command works.
3. When an alternate acoustic model is available, run the same checks with both phrases. Include an idle interval with normal speech or TV playing and record false wakes. Verify the factory phrase and touchscreen remain usable after returning to the stock detector.

See the [wake detector audit](pegasus-platform-polish.md#wake-detector-audit).

### Word Of The Day

Goal: prove proactive prompts consume short yes/no answers cleanly instead of echoing them back as generic dialog.

- Let the robot proactively launch Word of the Day when it chooses to do so.
- Answer the proactive prompt with a short `yes` and, if available, a short `no`.
- If the robot echoes or mocks the answer instead of consuming it, record the exact transcript and the active rule.

Expected:

- proactive Word of the Day uses the constrained yes/no path and consumes short confirmation answers
- the robot does not stay in a stray listen state after the proactive prompt resolves

Capture check:

- proactive yes/no should present a constrained rule rather than a generic chat rule
- the answer should finalize cleanly without falling back to an unrelated surprise or mock response

### STT And Audio Quality

Goal: avoid misclassifying transcript failures as payload regressions.

For every failed voice turn, record:

- phrase attempted
- transcript observed in websocket capture
- active listen rule
- whether the transcript was empty, collapsed, or semantically wrong
- whether local `ffmpeg` or `whisper.cpp` logged an error

Expected:

- no `ffmpeg` failure should become the dominant failure mode for non-Opus buffered audio
- short replies such as `yes`, `no`, `cancel`, and short alarm times should either map correctly or be classified as STT misses with evidence
- when chasing a flaky `$YESNO` reply, look for the new turn telemetry categories `binary_audio_received`, `binary_audio_ignored`, `yes_no_turn_received`, `yes_no_turn_resolved`, and `yes_no_no_input`; the useful question is whether the short reply still had `AwaitingTurnCompletion = true`, active listen rules, and buffered audio when it hit the finalizer


## Current `1.0.20` Loop / Identity Recognition Probe

Goal: turn the promising websocket identity fields into repeatable evidence for the conversion demo without overstating what is live-recognition versus smoke-seeded.

Run this probe at least three times in the same live session, with exact UTC/local timestamps in the operator notes:

1. **Presence without speech**: stand where Jibo can see/hear you, create non-speech noise such as a clap or desk tap, and record whether Jibo turns to look at you. Do not speak until the visual response has settled.
2. **Voice chit-chat with identity context**: say `hey Jibo, how are you doing today?` or another short social turn and capture whether `data.runtime.perception.speaker` appears near the ASR/NLU turn.
3. **Personalized greeting probe**: say `hey Jibo, do you know who I am?` and then `hey Jibo, say hello to Jake`. The suggested demo greeting for the cloud path is: `Good to see you, Jake. I am awake, open, and still just Jibo.` Record whether the robot says `Jake`, `Erin`, no name, or a cloud-authored fallback.
4. **Owner-name carryover check**: if captures still expose the previous owner name (`Erin`) in `data.runtime.loop.users`, classify that as preserved robot-local loop state until we have a safe replacement path. Do not claim the cloud has rewritten the robot's enrolled owner unless a robot-local file/API write proves it.
5. **Face/presence field check**: inspect `data.runtime.perception.peoplePresent` and nearby `TRIGGER` payloads for member ids, `NOT_TRAINED`, confidence/score fields, or any comparable face/person identifier.

After each pass, run:

```bash
scripts/cloud/inspect-websocket-recognition-candidates.sh captures/websocket --max-examples 5
```

Expected scoring:

- A stable `data.runtime.perception.speaker` value that matches `data.runtime.loop.users[].id` is enough to record a voice/presence observation for the managed Azure conversion demo, as long as the video labels it as robot-reported speaker-to-loop-member evidence.
- A `peoplePresent` value such as `NOT_TRAINED` is useful evidence that the face/presence channel is alive, but it is not yet recognized-person evidence.
- If the only name in loop state is still `Erin`, use that as proof of preserved legacy robot state, and seed the portal demo with `Jake` from the Open Jibo account/loop record rather than implying the robot has renamed its local owner.

### Stop And Volume

Goal: prove the added lightweight device-control slice before closing `1.0.18`.

Test these phrases:

- `stop`
- `stop that`
- `never mind`
- `never mind.` or any punctuated transcript form observed in the capture
- `turn it up`
- `turn it down`
- `set volume to six`
- `set volume to 6`
- `show volume controls`

Expected:

- stop commands settle the robot locally without generic chat speech
- `turn it up` and `turn it down` adjust volume or at least produce the stock local volume event/log
- `set volume to six` sets or attempts to set the local volume level to `6`
- `show volume controls` opens the settings volume panel
- after `show volume controls`, the robot settles without a trailing `I heard you`

Capture check:

- stop emits `nlu.intent = stop`, `nlu.domain = global_commands`, then redirects to `@be/idle`
- punctuated `Never mind.` still maps to global stop, not generic chat
- relative volume emits `nlu.intent = volumeUp` or `volumeDown`, `nlu.domain = global_commands`, and `entities.volumeLevel = null`, with no `SKILL_ACTION` cloud speech
- absolute volume emits `nlu.intent = volumeToValue` and `entities.volumeLevel` matching the requested value, including the observed `Set Volume 2-6.` homophone shape, with no `SKILL_ACTION` cloud speech
- volume controls redirects to `@be/settings` with `nlu.intent = volumeQuery`
- passive `@be/settings` / `settings/volume_control` audio tails complete locally and do not reopen Nimbus fallback speech

### Blue-Ring Cleanup

Goal: catch the Test 26 no-`LISTEN` buffering regression, the Test 27 diagnostic speech-tail regression, and the Test 28 unsuppressed end-of-skill surprise handoff quickly.

- After any local skill redirect or generic chat reply, wait five to ten seconds before issuing the next phrase.
- If the blue ring remains open, record the active transID and whether the websocket capture shows a new `LISTEN`.
- After `cloud version`, wait five to ten seconds and confirm there is no fresh no-transcript hotphrase launch `LISTEN` that turns speech tail into generic chat.
- Confirm ordinary hosted replies and local redirects carry `match.skipSurprises = true`.
- Expected: binary audio for an existing transID is ignored until a fresh valid `LISTEN` appears; blank hotphrase turns clear instead of buffering indefinitely; diagnostic speech tails do not reopen launch listens; settled turns do not open `@be/surprises` / `@be/surprises-ota`.
- Expected: binary audio for an existing transID is ignored until a fresh valid `LISTEN` appears; blank hotphrase turns clear instead of buffering indefinitely; diagnostic speech tails do not reopen launch listens; settled turns do not open `@be/surprises` / `@be/surprises-ota`; a delete/replacement `No` should not strand the robot in a blue-ring listen loop.
- Expected: a proactive yes/no prompt such as Word of the Day should consume `yes`/`no` without echoing the answer back or leaving the robot listening.
- Capture check: long-running context-only transactions should not accumulate buffered audio chunks or stay `AwaitingTurnCompletion = true`; a late ignored diagnostic `LISTEN` may appear as cleanup telemetry but should not set `SawListen` or buffer audio; normal cloud/local completions should not be followed by a BE surprise router request.

### 1.0.20 Feature Pack

Goal: cover the newer `1.0.20` feature surfaces without turning the full regression into one giant unbounded pass.

Run these as a focused bundle when validating a release candidate:

#### Personality And Presence

- `how are you`
- `welcome back`
- `who am I`
- `what is your favorite flower`
- `what is your favorite animal`
- `what is your favorite bird`

Expected:

- `how are you` can select a richer reply when a remembered name exists
- `welcome back` stays on the presence-aware path
- `who am I` should not guess from the wrong loop person when multiple people are present
- favorite flower / animal / bird should stay on the richer source-backed reply families rather than collapsing to a short default

Capture check:

- presence-triggered greetings should record cooldown metadata and not re-open a generic chat tail
- loop name fallback should not leak to a second person in the same loop

#### Stop And Motion

- `stop`
- `stop that`
- `stop moving`
- `stop making that noise`
- `stop ignoring me`
- `stop staring`
- `stop talking`
- `be quiet`
- `be silent`
- `shut up`
- `quiet down`
- `go to sleep`
- `turn around`

Expected:

- the specific stop-style variants use the source-backed reply families
- the generic stop lane still settles the robot locally
- motion/sleep commands still redirect to the correct idle action and finish cleanly

Capture check:

- stop-style phrases should emit `global_commands` `stop` behavior with the idle redirect
- `go to sleep` should enter ASLEEP and stay visibly asleep until a wake event such as `dayStarts`, `headTouch`, or `hjHeard`; `turn around` should not no-op or fall through to generic chat

#### Circadian Sleep/Wake

- `go to sleep`
- wake the robot with the normal circadian trigger points when they happen naturally during the session
- `wake up`

Expected:

- `go to sleep` enters sleep once and does not visibly re-launch the sleep flow a second time
- the robot stays asleep until either a wake command or a natural circadian wake trigger occurs
- a wake trigger returns the robot to the awake state without leaving the session in a stale asleep mirror

Capture check:

- record whether the second sleep launch comes from a cloud replay, a robot-local retry, or a wake/sleep mismatch
- note the first wake source that ends sleep (`wake up`, `dayStarts`, `headTouch`, or `hjHeard`)
- keep the active `sleepState`, `ASLEEP`/`awake` phase, and visible robot posture together in the same artifact folder

#### Twerk And Command Boundary

- `twerk`
- `can you twerk`

Expected:

- the bare command should not fall back into a greeting-looking turn
- the polite question variant can still route through the source-backed response family

Capture check:

- compare the ASR transcript, intent choice, and spoken reply for both variants

#### Update And Grocery

- `update`
- `backup`
- `grocery list`
- `add to my grocery list milk`
- `what's on my grocery list`
- `twerk`
- `can you twerk`

Expected:

- update should only surface when the robot genuinely has update work to do
- backup/update menu state should stay aligned with the robot-local behavior
- grocery should keep the follow-up listen open long enough to accept a real item, and the websocket capture should show the follow-up listen directive on the prompt/add turn
- bare `twerk` should stay source-backed, and a capture that says `hello` instead points to robot-side STT or upstream transcript normalization

Capture check:

- verify the update path does not fabricate an update prompt
- verify the grocery flow keeps listening for the add-item phrase instead of going passive, and confirm the `LISTEN`/`SKILL_ACTION` shape carries the follow-up listen context

#### Short Proactivity

- allow the robot to offer `Word of the Day`
- answer the prompt with a short `yes`
- answer one run with a short `no`

Expected:

- short `yes` / `no` answers are heard and consumed
- the robot does not abandon the game after responding

Capture check:

- yes/no follow-up turns should stay in the constrained local rule
- the local STT path should not screen out valid short constrained answers

#### Personal Report

- `personal report`
- if possible, confirm the weather section still speaks a live current temperature and a separate daily hi/low
- if possible, confirm calendar and commute sections still appear in the report

Expected:

- report speech still completes cleanly
- weather, calendar, and commute sections still show up in the report shape

Capture check:

- provider-backed news/weather payloads should still carry the view metadata and structured headline data

#### Grocery

- `grocery list`
- `add to my grocery list milk`
- `what's on my grocery list`

Expected:

- grocery behaves like a first-class alias for the shared household list flow
- the display wording stays `grocery list`
- the list prompt should not treat the alias itself as an item to add

Capture check:

- the grocery alias should stay scoped to the user-facing label and not contaminate later shopping-list sessions

#### Holidays And Seasonal Personality

- `show santa tracker`
- `do you like black history month`
- `what should I do for black history month`
- `what are you thankful for`
- `do you like holiday music`

Expected:

- holiday extras remain source-backed
- `show santa tracker` should continue past the launch reply into the tracker presentation, including the winter/Santa visuals and the jingle-bell style audio described in the legacy video
- the cloud path now emits a tracker presentation payload for `show santa tracker`; keep the robot-side replay/visual verification on the regression list until the live capture matches
- black history month and other seasonal prompts stay on their Pegasus-shaped routes

Capture check:

- seasonal prompts should not fall back into generic personality chat when source-backed replies exist
- for Santa Tracker specifically, record whether the robot hands off to an animation or just speaks and stops

### Beatbox And Restored Pegasus Replies

Use the cloud build under test and confirm its deployed revision before starting. Use one wake word for each row and let Jibo finish before starting the next turn.

| Say | Expected result |
| --- | --- |
| “Can you beatbox?” | Jibo performs a beatbox routine with audible rhythm. |
| “Can you beatbox and tell me a riddle?” | The beatbox finishes before Jibo starts the riddle. |
| “Tell me a riddle, then do some beatboxing.” | The two replies play in the requested order. |
| “Can you beat-box and tell me … a riddle?” | After a short pause before “a riddle,” Jibo still plays both replies. Repeat once with low background conversation and record each outcome separately. |
| “Build a bee box and tell me a riddle.” | Jibo does not beatbox in response to “bee box.” |
| “Show me Christmas … stockings.” | After a short pause before “stockings,” Jibo still shows the stockings. |
| “Do you want to eat any turkey, then tell me a riddle?” | The original turkey reply plays first, then the riddle. A Thanksgiving variant can also show an animation. |
| “What should I do for Flag Day, then tell me a riddle?” | Jibo gives the date-appropriate Flag Day reply first, then the riddle. |

Record the local time, what you said, what Jibo spoke, and any motion or screen animation. For missed or clipped turns, match that time to the final transcript and routed intents in the cloud logs. If speech recognition diagnostics are available, note whether an alternate transcript was selected. This helps tell an incomplete transcription from a routing or playback issue.

## Deferred Full Regression Milestone

Use this checkpoint for the later all-up live regression pass once the build is ready.

Carry these items together in one named artifact folder:

- update menu, backup prompt, and restore proof
- phantom update false positive
- grocery list follow-up and add-item reliability
- bare `twerk` and `can you twerk`
- `go to sleep`
- `turn around`, `spin around`, and `twirl`
- `show santa tracker`
- favorite bird, favorite flower, and favorite animal
- personal report
- proactive yes/no prompts
- mixed yes/no phrases such as `no yes`
- stop command reply shape and the greeting-looking turn after stop
- short-utterance STT misses and filler stripping behavior
- any remaining motion, sleep, or follow-up listen boundary drift

For each item, record:

- phrase attempted
- transcript heard
- turn type and active listen rule
- whether the robot stayed listening or settled cleanly
- whether the reply matched stock Jibo behavior or the current OpenJibo parity target

## Optional Feature Slice Checks

When a new feature is added before a release closes:

- add two or three exact phrases to this section before live testing
- capture one successful path and one near-miss phrase if the feature is voice-routed
- keep the test narrow enough that a failure can be fixed or deferred without reopening the whole release

For the current candidate list, add cases here when implemented:

- robot age/persona: `how old are you`
- stop-style aliases: `stop moving`, `stop making that noise`, `stop ignoring me`, `stop staring`, `stop talking`, `be quiet`, `be silent`, `shut up`, `quiet down`
- presence-aware greetings: `welcome back`, `i'm home`, `i'm back`, `how are you`
- holiday/seasonal: `show santa tracker`, `what are you thankful for`, `do you like black history month`
- grocery aliasing: `grocery list`, `add to my grocery list milk`, `what's on my grocery list`
- proactivity/STT: short `yes` / `no` answers to constrained yes/no prompts and Word of the Day prompts

## After The Run

After each session:

1. Summarize pass/fail by section.
2. Mark each failure as cloud payload, local robot state, STT/audio, environment, or deferred gap.
3. Import any high-value websocket fixture.
4. Update [development-plan.md](development-plan.md) with latest live evidence.
5. Update [feature-backlog.md](feature-backlog.md) with what remains in the current release versus what moves to the next release.

# OOBE and repeat deployment laboratory plan

Use this plan to track first deployment and repeat deployment on the study
unit against its own recorded baseline. Keep firmware qualifications scoped
to the exact tested runtime and configuration.

| Role | Current status | Initial purpose |
| --- | --- | --- |
| Existing robot | Available; established user configuration | Preserve as regression control for current voice, games and normal operation |
| A (OOBE study unit) | Intake backup and checksum recorded privately; SSM 3.8.3 Welcome and Wi-Fi studies completed with rollback | Finish local setup acceptance before first provider provisioning |
| B (reserve reference) | Intake and test evidence pending | Preserve an independent baseline |

Use private lab labels for serial/identity associations. Public reports contain
only case IDs, release/source pins, redacted outcomes and evidence hashes. Do not
publish credential files, keys, Wi-Fi details, raw identity or personal captures.

## Intake before provisioning

For each incoming unit, record arrival, reported/observed condition, initial
screen/OOBE behavior and whatever release information is accessible without
changing state. Do not assume the two devices have identical images or untouched
provisioning merely because their seller descriptions match. Retain the first
baseline before network enrollment, conversion, updater use or reset testing.

Acquire and verify device-specific calibration/storage recovery evidence through
an admitted read-only path before any proposed device mutation. Associate hashes,
sizes, partition layout and release evidence privately with the correct unit.
Do not use A's calibration, credentials or recovery image as B's baseline. Unknown
layouts/features stop that profile's admission; do not guess GPT labels or mounts.

## Ordered acceptance cases

| Case | Platform/device | Evidence required |
| --- | --- | --- |
| HOST-01 | Fresh isolated server | Source/image/config pins, explicit Linux engine/CPU, secrets initialized once, database migration/health and selected endpoint observations |
| HOST-02 | Same server, repeat startup | Same encryption keys, data volumes and selected image; migration ledger and existing ownership/state survive; no duplicate records |
| HOST-03 | Separate restore rehearsal | Database and matching encryption material restored into a new isolated project; verify state and keep the original intact |
| OOBE-01 | A initial baseline | Observed installed release, mode, partition/filesystem mapping and device-specific recovery checks; no invented credential region |
| WELCOME-01 | A local welcome and Wi-Fi | Welcome once per boot across two boots; input at the actual touchscreen size; Cancel after address assignment and before the DHCP handoff; verify return to the Wi-Fi and boot baselines |
| OOBE-02 | A first provisioning | Owner/loop/robot association, issued credentials/tokens, selected API/Hub/DNS/TLS route, normal-mode transition and speech; exact logs/readback hashes |
| OOBE-02A | Offline prepared target binding | Prepare with an explicit server, then attempt setup with a different host and reconnect with a different hosting mode. Both return 409 before device or loop changes. The same token still works with the prepared target. |
| OOBE-02B | Offline first setup, restart recovery and reconnect | Use an explicit self-hosted fixture. Interrupt registration after loop creation, recreate the protocol service against the retained store, and prepare again. The pre-restart token is refused. Setup and reconnect retain the original device, loop, target, and recovery reference. A different device is refused, and connection proof requires a fresh simulated observation. |
| OOBE-02C | Detached study backup rehearsal | Pin the retained image and the helper ZIP used. Use the study's server-service and mode files, and record whether standard Jetstream and credential paths were absent. Apply a synthetic configuration, then verify complete baseline restoration, including absence of any files created by the rehearsal. With v3, verify `pendingStagedFiles: 0` after recovery. The synthetic suite passed. The study-backup receipt is pending. |
| OOBE-03 | A interrupted/retried provisioning | Bounded failure/retry behavior; no duplicate ownership/loop/robot, partial secrets or false completion; retain the incomplete attempt |
| REPEAT-01 | A same-target deployment repeat | Identity/ownership and calibration preserved, no unintended key rotation or duplicate enrollment; already-matching configuration treated explicitly |
| REGRESSION-01 | Existing robot | Current voice/socket/game behavior compared with its original baseline; track Word of the Day final blue-ring/no-input sound separately |
| OOBE-04 | B independent first deployment | Repeat the admitted first-deployment procedure from B's own baseline; verify the result without importing A's identity/recovery material |
| MULTI-01 | A/B/existing across selected instances | Issued-token client isolation, concurrent sockets, ownership boundaries and credential separation; tokenless one-client mode cannot qualify this case |
| RECOVERY-01 | A later dedicated recovery/reset window | Verified rollback/restore procedure and retained baseline first; explicitly scoped reset/write/readback evidence rather than assuming a deployment repeat means wipe |

Start with A and preserve B as a reference. Keep the existing robot's functioning
configuration as the control. Do not run a reset just to make a repeat-start test
look like OOBE. Server restart, same-target reconfiguration, version update,
provider switch, factory reset and recovery are different cases.

The earlier study verified Welcome on two boots, manual launch of the image
skill, and restoration of the Wi-Fi profile and address baseline. Record
the larger touch controls and keyboard responsiveness against the exact
Welcome package under test. Close WELCOME-01 with the redacted Cancel receipt
and rollback result. Track account setup, credential issuance and speech
under OOBE-02.

### Next attended session

| Order | Run | Keep |
| --- | --- | --- |
| 1 | On the study unit, identify the exact Welcome bundle and confirm the stock screen and independent management connection before staging. For the factory boot trial, also complete the detached image rehearsal and verify recovery without SSH before applying. | Bundle hash, SSM version, private baseline receipt, and the two separate recovery receipts for a factory boot. |
| 2 | Run WELCOME-01E and WELCOME-01F on the next Welcome version. Then run WELCOME-01C if the session includes the Wi-Fi rollback test. | Physical touch results for the picker and QR controls. For the Cancel case, retain the redacted trace and finish receipt. |
| 3 | Run WELCOME-01D if the Cancel trial restores its baseline. Complete the join, then roll back and confirm the stock screen. Repeat WELCOME-01A for the exact package if its two-boot result is still open. | Join and rollback receipts, screen result, and boot observations. |
| 4 | Portable `runtime-preview-41768412801` passed fresh install, API replacement and isolated restore on Windows Docker Desktop and an Ubuntu x86-64 runner. Verify other release and host combinations separately. | [Ubuntu workflow and redacted receipt](https://github.com/transcendentsoftware-jd/JiboExperiments/actions/runs/46829019659) and [Windows evidence](windows-portable-runtime-preview-20261103.md). |
| 5 | Rehearse first provisioning, reconnect and recovery on Ubuntu. Apply the hardware admission checks below before attempting OOBE-02 or OOBE-03 on A. | Rehearsal result and the hardware admission decision. |

The attended Welcome 0.2.5 run passed by operator report. The touchscreen
controls and keyboard worked without difficulty. The operator requested
slightly larger text in the Wi-Fi dropdown. The dropdown was skipped during
the Welcome 0.2.6 trial on November 30. Carry WELCOME-01E forward to the next
Welcome version. The dropdown trial does not exercise Connect or the DHCP
handoff.

If time is short, prioritize the dropdown retest and any Cancel evidence
still to be captured. Keep Wi-Fi details,
passwords, and the raw baseline private. If the rollback result is uncertain,
pause the session at that case. The first hardware OTA trial belongs in a
separate window after the [lab offer and recovery gates](robot-build-and-ota-plan.md#first-open-jibo-update-candidate).

### WELCOME-01 study cases

Run these on A in an attended window. Record the Welcome archive SHA-256,
SSM version, baseline receipt and the boot IDs before evaluating the results.
Use the trial's independent management connection for verification and
rollback. Keep the working and reserve robots out of this run.

| Case | Exercise | Pass condition |
| --- | --- | --- |
| WELCOME-01A | Follow normal boot through the stock waiting screen on two successive boots. Exercise unavailable SSM separately in the offline fixture. | Welcome renders once on each boot, with readable text and artwork. The fixture times out cleanly and dispatches no launch while SSM is unavailable. |
| WELCOME-01B | Use a fingertip to select a network and type, edit and reveal a test passphrase. Toggle Shift and Symbols in both directions, then correct an intentionally wrong passphrase. | Controls remain visible and usable. Each tap produces one intended action, both keyboard modes can be exited, and the password can be corrected without leaving setup. The password is masked by default and absent from exported evidence. |
| WELCOME-01C | Join the dedicated test network. Wait for the router to show a new lease for the study unit, then tap Cancel before publishing the DHCP ACK to the helper. | The trace shows Cancel, rollback, and completion. The test profile and its IPv4 address are removed, the original Wi-Fi baseline is restored, and the finish receipt confirms cleanup. A stale router lease alone cannot establish a fresh address. |
| WELCOME-01D | Retry with the same test network and complete the DHCP handoff. Then roll back the trial and check the stock screen. | Fresh association and DHCP evidence agree. The final receipt verifies the Wi-Fi baseline, registered skills and restored files. Reboot only at the point specified by the trial rollback. |
| WELCOME-01E | On the next pinned Welcome build, open the network picker with a fingertip. Swipe down to a later network, then swipe back. Tap a long SSID once and leave the screen idle for 20 seconds. | Swiping scrolls only the list and selects nothing. A single tap selects the intended row. The name is readable and stays selected. Connect is untouched and no join begins. |
| WELCOME-01F | Open Import Wi-Fi QR with the touch keyboard visible. Enter or edit a synthetic decoded WPA payload using the on-screen keys, then import it. Select another network. Tap Connect with the empty passphrase, then tap Shift and type two letters. | Keys edit the focused field. Import clears the QR field, masks the passphrase, and starts no join. Changing networks clears the passphrase and the QR confirmation. Empty Connect shows feedback. Shift capitalizes only the first letter. Record missed or duplicate taps, clipped controls, and the cleanup receipt. |
| WELCOME-01G | After a verified Wi-Fi join, open the enrollment checkpoint and check Wi-Fi again. In the offline fixture, withdraw and restore DHCP evidence, then cancel during a check. | The screen appears only after a verified join and reports enrollment as pending. Lost evidence prevents a readiness result. Rechecking succeeds when evidence returns. Cancel waits for the in-flight check, then restores the Wi-Fi baseline. |
| WELCOME-01H | Give the detached provisioning host a synthetic issued profile. Continue from Welcome after rechecking Wi-Fi, drop the Listen channel, then roll back. | Welcome shows ready, reconnecting, and ready again. Both tokens are reissued and all three channels reopen. The host restores the original mode and files before Welcome removes the Wi-Fi profile. A repeated checkpoint cannot start another session. |
| WELCOME-01I | In the offline VM preview, simulate a connection loss, then roll back. Retry after the simulated server rollback failure and retry again after the simulated Wi-Fi removal failure. | Welcome names the unfinished stage. Wi-Fi stays active until server restoration is verified. The last retry resumes Wi-Fi removal without repeating the completed server rollback and returns to the Wi-Fi form. |
| WELCOME-01J | In the detached lab, close and reopen Welcome while its route session is active. Reopen against the same private provisioning journal. | Startup recovery stops the old route session and restores the original provisioning files before clearing the temporary Wi-Fi profile. If the host cannot verify restoration, Welcome offers Retry recovery and blocks new joins. |
| WELCOME-01K | Stage the next Welcome payload with `apply --from-factory` in a private detached fixture. Start the staged controller with the detached provisioning host. Run hosted Cancel and self-hosted renderer restart after reconnect, then roll back the factory conversion twice. | Both scenarios restore the pre-enrollment files and conversion mode first. Conversion rollback then restores the original factory mode and files byte for byte. The second rollback verifies the clean baseline. An observer hash mismatch stops staging before any writes. |
| WELCOME-01L | Run the staged Welcome entry point under stock ARM Node with the native subprocess bridge, synthetic Wi-Fi and loopback TLS. Restart Welcome while the route session is active and hold the private journal lock for the first recovery attempt. | The bridge receives ready and reconnecting directly from the route session. A busy journal blocks another join and leaves the connected channels in place. Retry recovery closes all channels and restores the pre-enrollment files and conversion mode before Wi-Fi cleanup. Factory rollback then verifies the factory baseline. |
| WELCOME-01M | Run the staged Welcome page under stock ARM Electron and connect its provisioning bridge to the detached host over the private Unix socket. Test two synthetic issuer configurations, drop Listen to trigger reconnect, then restart Electron once during an active session. | Both issuers reconnect with fresh tokens. Recovery blocks a second join while either the socket or journal is unavailable. Retry closes all three channels and restores provisioning before Wi-Fi recovery. The factory rollback restores the hash-pinned mode and SSM files. |
| WELCOME-01N | Extract the pinned factory files read-only, stage Welcome in a disposable copy, and start stock SSM and System Manager with local monitor, ASR and display fixtures. Check the stock skill host’s page URL, then roll back the copy. | SSM starts the skill service, observes readiness and automatically dispatches Welcome. Stock Electron opens the staged Welcome page. Rollback restores the three factory input files byte for byte. |
| WELCOME-01O | Use the reviewed Welcome 0.2.10 RC1 factory-study kit on the admitted study Jibo. Qualify the verified image on Ubuntu and confirm recovery without SSH first. Run the picker, keyboard and QR checks on the first boot. Arm the missing-endpoint probe for the second boot, then restore factory mode. | Welcome starts on both boots. The touchscreen checks pass. The restart screen offers Retry recovery and keeps Connect disabled when the socket is unavailable. Rollback verifies the exact factory files before rebooting stock mode. |

If rollback remains pending, retain the redacted trace and recovery receipt
and resolve that attempt before starting another. Record network and screen
outcomes independently. A successful join does not close a touchscreen case.

### First provisioning, reconnect and recovery rehearsal on Ubuntu

For OOBE-02C, the [Ubuntu backup rehearsal runner](../robot/startup-launcher/rehearse-study-backup.sh)
accepts the backup image, its SHA-256, the v3 ZIP and its SHA-256, in that order.
It checks the study partition layout, copies the two confirmed baseline files
without mounting the image, and prepares synthetic credentials. It records the
input pins and the prepare, apply, rollback and final status receipts in the
private directory it prints. A successful apply is followed by rollback on exit.
Record the result from the detached copy independently of native firmware acceptance.

Run from the `OpenJibo` directory of the checkout containing the OOBE-02B test.
Use the repository's .NET SDK and keep the rehearsal independent of both robots.

```bash
dotnet test tests/Jibo.Cloud.Tests --filter 'FullyQualifiedName~OobeProvisioningRetryTests|FullyQualifiedName~OnboardingReplaySmokeTests' --logger 'console;verbosity=minimal'
```

OOBE-02B simulates a failure during first registration, replaces the protocol
service against the same retained store, and requires a fresh preparation token
before it completes setup and reconnects. Record this as offline evidence. The
fixture supplies the reported connection observation, so native routing and
credential installation remain hardware acceptance items.

Josh's Welcome 0.2.7 VM retest passed all five preview checks on firmware
1.9.2 with stock ARM Electron 1.4.3 and Chromium 53 at 1281 × 721, with
networking disabled. The picker rows measured 52 px and the scrollbar 24 px.
The QR panel and keyboard fit through y=674. Import by paste started no
join. Emulated touch scrolled the list, selected a long SSID, entered one
character per tap, and ignored slides off a key. The run also found that
the keyboard edited only the passphrase, the QR confirmation persisted after
a network change, and Shift stayed active after one letter. Welcome 0.2.8
addresses those three findings. WELCOME-01E and WELCOME-01F remain open for a
hash-pinned trial on the study touchscreen. Keep payloads and passphrases out
of the receipt.
Complete the Welcome rollback before attempting any provisioning test that would
change the study unit's baseline.

Welcome 0.2.7 passed the offline two-boot and timeout fixtures after the boot
observer's package hashes were updated. The detached converter accepts the
pinned factory OOBE baseline with explicit `apply --from-factory`. It saves the
original mode before staging Welcome and writes the conversion mode after
the SSM hook is in place. Rollback restores the original mode before removing
the hook and conversion files. Use the regular `rollback` command on the
same detached tree. The physical touchscreen and a native boot from the
factory baseline remain separate acceptance checks.

For the next build, use the same staged Welcome bytes in the boot observer
hashes and the detached provisioning fixture. Include the provisioning host's
`recover-welcome` action and the renderer's Retry recovery state in acceptance.
Keep the existing 0.2.8 VM ZIP pinned while Josh retests it. For the next
physical check, retain picker scrolling and long SSID selection, QR entry with
the keyboard open, and one character per key tap. The offline fixture uses
a simulated Wi-Fi adapter. The stock Electron bridge uses the staged Welcome
page and the real provisioning process, with private paths supplied to the
detached host. WELCOME-01M passed with both synthetic issuer configurations
and WELCOME-01N passed in the ARM user-space lab with hardware-facing services
simulated. The full hardware boot chain and touchscreen checks remain open.

#### Study image acceptance reported by Josh on December 21, 2026

For the Welcome 0.2.9 factory candidate, extend WELCOME-01F to test a QR draft before
import. Type part of a synthetic QR payload, select a different network,
then switch back. The draft and passphrase must stay empty, and neither
selection starts a join. Selecting the same network can keep the draft.
This regression applies to the next build. The pinned Welcome 0.2.8 kits
remain the reference for their existing trials. The exact 0.2.9 ZIP passed
this QR regression under stock ARM Electron 1.0.1 in the detached lab.
The test used scripted DOM clicks and synthetic Wi-Fi, so the physical
touchscreen check remains open.

On Welcome 0.2.10 RC1, type a synthetic
passphrase for the selected network. Open QR import and submit an incomplete
payload. Verify that the error leaves both drafts intact, remasks the
passphrase, and returns focus to the QR field. Correct the payload and import
it. Confirm the QR field clears, the imported passphrase stays masked, and no
Wi-Fi join starts until Connect is pressed.

- The OOBE route handoff test passed as written on an offline copy of the
  study image with synthetic enrollment. Initial connection, reconnect after
  a dropped channel, and rollback passed. Josh reported that rollback restored
  the starting state and that the receipt contained status fields only.
- The December 14 attended Startup 0.3.1 OTA test passed twice on a detached
  copy of the study image. Both runs applied and confirmed the update, then
  rolled back and cleaned up to stock. Screenshots show the stock waiting
  screen, the Startup candidate, and the return to the stock waiting screen.
  The second run also rejected reuse of an old approval.

These are offline passes. Keep WELCOME-01E, WELCOME-01F, and the physical
factory trial in WELCOME-01O open. Verify an independent recovery route that
works without SSH before the physical factory reboot. The managed pilot
remains paused. [Josh's Slack report](https://transcendent-software.slack.com/archives/D0CQ1Q3D3MY/p1797873427737939)

#### Welcome 0.2.10 RC1 acceptance queue

The same Wi-Fi form is packaged in the VM preview and the factory-study kit.
Chromium with emulated touch passed the invalid-QR correction, picker and
keyboard checks, simulated reconnect, and both rollback retries. Eight image
guard checks and seven synthetic conversion and rollback cases passed against
the factory kit on offline Linux. The packaged renderer also passed a Linux
Unix-socket regression: a missing socket and an unverified recovery kept
Connect disabled. A verified retry resumed Wi-Fi recovery and scanning.

The checksummed preview passed the QR correction case twice on stock ARM
Electron 1.0.1 in a private, loopback-only WSL namespace. Registering the ARM
interpreter in that namespace let Electron start its native renderer child and
resolved the prior launch failure. Scripted clicks verified that invalid QR text
remains editable, a corrected import stays masked, and importing starts no
Wi-Fi join. This receipt covers the QR case on the OOBE study runtime.

The same stock renderer passed the synthetic Welcome flow at 1281×721. The
23-row picker had 52-pixel rows. The QR field and keyboard fit together. One
explicit Connect advanced to the enrollment checkpoint, the simulated drop
reconnected, and both deliberate rollback failures recovered in order. The
fixture used scripted clicks and scrolling. Physical touch and a live Wi-Fi
and enrollment session remain separate acceptance cases.

The assembled factory Welcome payload also passed twice on stock ARM Electron
1.0.1 through its real Unix provisioning socket. Missing or unverified recovery
kept Connect disabled. A verified retry resumed Wi-Fi recovery and scanning.
After the synthetic DHCP checkpoint, the bridge received enrollment and
reconnect updates. Rollback restored the provisioning baseline before removing
the synthetic Wi-Fi profile and returning to the form. This fixture used the
factory kit's assembly logic with private mounts and synthetic Wi-Fi and issuer
responses. It did not execute a factory boot.

The renderer restart fixture destroyed Welcome during an active synthetic
provisioning session and reopened it with a different renderer process ID.
After the first recovery failed, Connect stayed disabled and the synthetic
Wi-Fi profile remained in place. A verified retry restored provisioning,
removed the profile, and then scanned. This exercises renderer restart under
stock Electron. Full robot reboot and independent recovery remain open.

All three retained study files matched the factory kit's input hashes. On a
detached copy, the kit staged Welcome and `int-developer` mode, then restored
the original bytes and the copy's file metadata. A second rollback was
idempotent. This used the three retained files without rereading the full eMMC
image. The full-image rehearsal and physical recovery gate below remain open.

The boot hook from that staged copy passed on stock ARM Electron 1.0.1 with a
synthetic waiting document, registry, and skill service. It left the loading
screen alone, then dispatched Welcome once after readiness, despite two hook
calls in the same boot. The accepted launch opened the packaged Welcome page
and loaded its artwork. A separate fixture with a changed stylesheet refused
the package before sending a launch request.

A separate detached native run used the retained study baseline and the factory
kit with the ARM service registry, System Manager, and stock Electron skill
host. Native SSM registered Welcome, acknowledged one launch, and opened the
staged page in the stock skill host. The isolated lab supplied ASR, body,
monitoring, and Wi-Fi control simulators. A repeat completed with clean fixture
teardown. This covers stock userspace startup in the lab. The physical factory
boot and recovery gates below remain open.

In a separate native startup with the kit's restart probe armed, the hook
created the private provisioning directory with no endpoint and launched
Welcome once. Scripted clicks in the stock skill host confirmed that Set up
Wi-Fi showed Retry recovery, and retry still left Connect disabled and the
network list empty. A sentinel verified that the Wi-Fi helper never ran.
This covers the missing-endpoint behavior in detached userspace.

The packaged stock-Node transaction also staged the exact retained factory
inputs before a native missing-endpoint run. After the native processes exited,
the same transaction restored the original main process and mode bytes with
their original copy metadata, kept the stock configuration hash, and removed
the staged skill, boot marker, restart probe, and empty endpoint directory.
Running rollback again verified the clean factory baseline. This rehearsal used
a stopped disposable overlay. Physical recovery without SSH remains an
independent requirement.

The Welcome 0.2.10 RC1 kit then passed two detached native userspace startups
on one disposable overlay with distinct simulated boot IDs. Stock Node
verified the first start, armed the restart probe, and verified the second
start. With the provisioning endpoint missing, Retry recovery kept Connect
disabled and never invoked the Wi-Fi helper. The packaged transaction
restored the stock files and metadata and passed a repeated rollback check.
Physical factory boot, touchscreen input, and recovery without SSH remain open.

The full-system ARM guest provides an additional repeatable check for
WELCOME-01M. Boot the generic QEMU guest with stock SSM 3.8.3 and Electron
1.0.1 from the detached study inputs. Open Welcome, verify the synthetic
DHCP checkpoint, and confirm the renderer gets readiness from the stock
Node route session over guest-only TLS. Drop Listen once, check that
Welcome displays reconnecting, and verify a fresh token pair and all three
WebSocket channels. Reload the renderer, confirm that a blocked recovery
leaves the trial files in place, then retry. Verify that rollback closes
every session channel, restores the detached files, removes the trial
Wi-Fi profile, and returns to the stock waiting screen with both registries
restored and the guest fixture disk hash unchanged.

This check uses disposable trust, synthetic credentials and DHCP evidence,
and a generic guest kernel. The physical touchscreen, actual Wi-Fi,
independent recovery without SSH, and signed 1.9.2 supervisor trial still
need their own receipts.

The same RC1 package passed a partial-install recovery test under stock ARM
Node. A lab-only bind mount blocked the final mode-file rename after the
Welcome skill and new SSM entry had been installed. Status reported that the
candidate was unarmed and the factory baseline was incomplete. A second apply
was refused. After the obstruction was removed, packaged rollback restored the
original mode and SSM bytes and metadata, removed the staged files, and passed
a second rollback. If apply fails during the attended trial, preserve the
status receipt and follow rollback before any reboot.

The reverse fault also passed. An interrupted rollback had already restored
stock SSM while developer mode and trial files were still present. Status
reported an incomplete restore and refused another apply. Retrying rollback
after removing the lab obstruction restored the original mode and cleared
the staged files and temporary mode file. Repeated rollback verified the
factory baseline again.

Under stock ARM Node, the packaged factory preflight admitted the exact
factory inputs. With the same stock SSM files and either the reviewed developer
mode or an unrecognized mode, preflight withheld admission and prepare refused.
Both refusals preserved the current mode and stock files and left no staged
trial files. This was a detached fixture check. Record the actual mode at
physical preflight before selecting the factory or developer trial.

If physical preflight reports the pinned developer baseline, the synthetic
Welcome touchscreen preview can be qualified separately without a reboot.
The detached ARM rehearsal registered and manually launched the preview in
SSM 3.8.3, then terminated it, removed the registration and files, and verified
the original mode and stock SSM files byte for byte. The stock waiting document
was available afterward. Keep the attended touchscreen check open. The preview
has no live Wi-Fi or provider enrollment and provides no factory boot evidence.
The attended Ubuntu kit now uses that same developer-only path over the pinned
study SSH connection. Its exact robot-side script passed launch, cleanup, and
repeated cleanup in the detached lab. A deliberately unexpected file made
cleanup refuse without deleting it. Keep the local preflight receipt and
confirm the waiting screen before launch and after cleanup on the study unit.
The detached rehearsal also discarded the host replies after stage, launch,
and cleanup. The next status check correctly reported a staged preview, an
active preview, and a clean baseline, respectively. Repeating stage or launch
while the preview was already staged or running was refused. This verifies
missing-reply recovery, without simulating a network interruption mid-write.

The detached native System Manager and stock Electron also passed the Welcome
provisioning socket recovery checks together. A missing socket, permissive
socket permissions and an unverified recovery reply each kept Connect disabled
and prevented calls to the Wi-Fi subprocess. After verified recovery through a
private socket, the packaged client called recovery and scan in that order and
displayed the synthetic network. No join or enrollment started. The packaged
transaction then restored the factory files and metadata and verified repeated
rollback. This run used a synthetic socket service and Wi-Fi subprocess.

The same native stack also exercised the full Welcome handoff with a synthetic
lease observer and provisioning endpoint. Welcome waited for DHCP evidence,
stayed out of enrollment until confirmation, and refused the handoff when the
lease evidence was removed before the recheck. With the evidence available
again, it accepted the checkpoint and displayed ready, reconnecting, and ready
from the socket. An unverified server rollback left the trial Wi-Fi profile
active. On retry, the fixture recorded server recovery before Wi-Fi removal,
and the original factory files and metadata passed repeated rollback.

Reloading the stock Welcome document with the synthetic enrollment and Wi-Fi
profile active closed the renderer's original provisioning socket. Opening
Wi-Fi after reload refused a new join while server recovery was unverified and
left the trial profile available for recovery. A verified retry restored server
setup, cleared the old Wi-Fi profile, and returned to the network picker
without enrolling again. Packaged factory rollback verified the original files
after both native services and the fixture stopped.

The stock Electron 1.0.1 lab also delivered emulated Chromium touch events to
the QR keyboard. A tap inserted one character in the focused QR field and a
drag inserted none. The test opened the QR panel and applied the sample with
scripted controls, then verified import left Wi-Fi idle. Keep the physical
picker, QR button, and keyboard checks open.

1. Repeat the checksummed QR preview on stock Electron 1.4.3 in the detached
   1.9.2 lab and retain the renderer version, input method, and redacted receipt.
2. Run the factory kit's offline rehearsal against the verified study eMMC image
   on Ubuntu. Retain its full-image verification and factory restore results.
3. Before a factory boot, confirm that the study still presents the expected
   factory mode and that recovery works without SSH. If the study presents a
   developer baseline, end the factory trial at preflight.
4. Run WELCOME-01E, WELCOME-01F and WELCOME-01O in the attended study window.
   Retain the touchscreen observations, both boot receipts, and stock restore
   result for the exact package under test.

#### Firmware 1.9.2 signed crash rollback

Status is pending. On the detached 1.9.2 image, verify the SSM 14.2.9
installer and the permissions between SSM and the limited skill account.
Enable `terminateStoppedStartup` in the private lab configuration and use a
fresh lab-only signed offer through the actual rollback supervisor.

1. Capture the stock waiting screen, then apply and confirm Startup.
2. End the candidate process and observe SSM reporting Startup stopped
   while the waiting screen remains absent. Let the supervisor recover it.
3. Capture a new waiting-screen image and a status receipt from that run.
   Verify the private JSONL against the signed sequence and the boot and
   launch IDs recorded before the crash. Keep the crash trace and the later
   waiting-window observation with the receipt. Verify that cleanup restored
   the original SSM files and registration and retired the trial state.

If manual intervention restores the screen, record where the supervisor
stopped and leave this case open. Keep the shared receipt free of credentials
and raw firmware. This case stays offline while the managed pilot is paused.
The local shared-dispatch review at `d204b0c3` passed all 27 attended and
supervisor fixtures in a loopback-only Linux namespace. With the lab opt-in,
it verified the original renderer exit, rechecked registration, and dispatched
termination once. A display that stayed hidden and a changed registration each
left rollback pending. The native trial must show
the screen returning through the 1.9.2 supervisor. [Receipt code and verifier](https://github.com/transcendentsoftware-jd/JiboExperiments/pull/356) ·
[Trial handoff](https://transcendent-software.slack.com/archives/D0CQ1Q3D3MY/p1798304625692539?thread_ts=1798042893.423389&cid=D0CQ1Q3D3MY)

#### Hardware admission for the provisioning trial

- Start from A's restored stock waiting screen and retained, verified recovery
  image. Keep the Ubuntu-to-A management link independent of the Wi-Fi or
  server connection being tested.
- Pin an isolated server with a disposable owner, explicit API and Hub routes,
  and a DNS/TLS configuration the study firmware can validate. Record the exact
  firmware, host, recovery reference, and write set privately. Rehearse restoration
  of the changed files and the server state against copies before applying.
- Admit native writes only when a versioned helper can install and remove the
  issued credentials, restore the original routing and mode, and verify the
  restored hashes or expected absence of each touched file. The current helpers
  cover local Welcome and a [detached-copy provisioning rehearsal](../robot/startup-launcher/OFFLINE-PROVISIONING.md).
  The offline helper verifies the restoration of credential, routing and mode
  files. Native first-boot credential enrollment and routing with verified
  rollback are still pending on this firmware.
- Once admitted, require a fresh connection from A and one robot-originated
  WebSocket turn before recording first provisioning. Reconnect to the same
  target and confirm the same device, loop and owner with no duplicate enrollment.
  For recovery, interrupt only the isolated server after preparation, restart
  with the same state, re-prepare, and verify a fresh connection. Restore the
  recorded robot baseline and verify it from the independent management link
  before retiring the disposable server state.

### Published preview setup cases

Use one exact release pin per run. Record the tool OS and CPU, Docker engine
OS and CPU, Compose version, selected guide, archive hash, and test outcome.
Then run HOST-01 through HOST-03 on each admitted host.

| Case | Exercise | Pass condition |
| --- | --- | --- |
| HOST-04 | Follow the public setup chooser on native Linux x86-64 and Windows x86-64 with a Linux Docker engine. | Each route opens its matching guide. The published-preview preflight and the chosen release agree on host and Compose prerequisites. A too-old Compose version is rejected before launch. |
| HOST-05 | Follow the macOS and ARM64 route and try the unsupported combinations in a preflight fixture. | The guide explains source-build and architecture limits. The published-preview preflight refuses unsupported hosts; it offers no silent emulation or device conversion. |
| HOST-06 | Follow the community help, community server, and managed preview links as a new visitor. | The links route to the stated destinations. The managed preview communicates closed signup. Neither the server guide nor the offline conversion demo asks the visitor to change a robot. |

## Current implementation gaps

The offline AutoMod v2 review requires a credential file containing a matching
region. Fresh OOBE may have missing/empty credentials. AutoMod's separate
`oobe_intake.py` source contract observes absent, empty, blank, partial and populated
fields without establishing factory/OOBE state. See its `Docs/oobe-storage-intake.md`;
the original preview.1 archive does not contain that newer tool. This is intake,
not provisioning: do not relax the credentialed validator, manufacture credentials
or default the region to `api`. Actual firmware/native routing must
determine any region/host policy. The source-documented paths are not a substitute
for the arriving robot's retained mount/release evidence.

The readiness packet observes Docker prerequisites and runtime configuration and
exports a selected isolated target. `/health/self-hosted` does not query the
database or certify migrations, persistence, image provenance or robot protocols.
The existing tokenless compatibility guard admits one client address only. Three
robots require issued-token acceptance or deliberately separate isolated servers.

## Server setup retry behavior

The server accepts explicit setup/reconnect tokens only when issued by
`PrepareRobot`. Legacy tokenless setup is a separate compatibility path; its
implicit state cannot be presented as a prepared token. A successful first setup
binds the completed token to that device. A first-setup planning alias remains
compatible; attempts to move a completed token to another device are rejected.

Verified serial conflicts are checked before registration or loop mutation.
Completion is recorded only after the synchronous registration operations succeed.
Existing state-store loop reuse is retained for fresh tokens and retries. OOBE
operations are serialized inside the service singleton, including status/proof
observations; this is not a cross-instance lock or database transaction. A storage
failure can leave partial registration/loop records even though the token remains
incomplete. Preserve the failed attempt, then reconcile/retry; do not call this an
atomic rollback or a completed provisioning result.

The first robot can replace the synthetic bootstrap primary. Onboarding another
robot preserves an established primary/profile/people graph and updates only the
selected registration. Prepared connection proof requires the exact device record;
it cannot borrow the primary or a matching friendly name. These server-state tests
use synthetic identities. They do not establish owner authorization, credential
issuance/isolation, physical identity, native OOBE compatibility or a working robot
connection. Tokens are in-memory and expire; server restart requires a new prepare.

PostgreSQL must persist the explicit primary selection made by `UpdateRobot`;
ordinary registration upserts preserve that selection. Automatic owner/robot
members use distinct member IDs for each new loop, while their `AccountId` fields
retain the owner/robot association. Account identity is not a globally reusable
loop-member ID. Database integration cases exercise first OOBE setup, additional
robots, repeat preparation and rehydration through independent state facades.
Existing partial loops from failed older attempts require inspection/reconciliation;
these changes do not silently repair historical records or add a transaction
covering all provisioning operations.

## Run records and promotion

For every attempt retain a unique case/attempt ID, robot role, source/image and
configuration pins, input/output hashes, start/finish times, expected/observed
state, failure point and recovery disposition. Preserve failed attempts. A retry
does not erase a failure; a pass on A does not qualify B or a different firmware.
Each result stays pending until its specific evidence exists.

No physical execution window is opened by this document or by purchasing the
devices. Arrival is not a scheduled task or permission to alter the current robot.
CI uses disposable synthetic state; its volume-destroying teardown is not a real
installation upgrade/rollback command. Never apply that teardown to the lab's
retained data. Only promote support claims for the exact host, runtime and robot
release combinations actually exercised with recovery evidence.

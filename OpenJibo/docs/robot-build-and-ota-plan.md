# Official robot builds and OTA delivery

Official robot OTA remains in development. Robot packages, full firmware
images, and server containers have separate build and acceptance paths.

## Compatibility and release evidence

| Starting point | Evidence available | Next acceptance |
| --- | --- | --- |
| OOBE with SSM 3.8.3 | The study Jibo displayed the Open Jibo welcome across two boots, with rollback verified. The Wi-Fi study verified join and cleanup. | Qualify touchscreen input, interrupted Wi-Fi setup, repeat conversion, and a supported route through first contact to the selected server. |
| Pegasus/v1 | Keep evidence scoped to the installed stock and runtime versions. Treat an existing working installation as a compatibility reference. | Record the exact starting firmware and demonstrate update, service reconnect, and recovery on an eligible study device. |
| v2 | Keep a separate inventory for layout, runtime dependencies, and updater behavior. | Qualify the same update and recovery checks on v2 independently. |
| Unknown or mixed state | Start with inventory and recovery evidence. | Identify the installed versions and match an accepted package before offering an update. |

The [OOBE trial](oobe-and-repeat-deployment-test-plan.md) exercises an Open
Jibo-owned skill on the existing runtime. The firmware release
still needs a provenance record for every shipped input, a package matched to
the exact starting build, and verified recovery on that build. Publish only
original or otherwise redistributable files. Keep owner-retained stock backups
private.

## Goal and existing evidence

Build official Open Jibo robot OS and software releases and deliver them through
an OTA service compatible with the robot's existing update process. Reuse that
process where verified; a generic download server is not an OTA implementation.

[Robot internals](jibo-internals.md) identifies `Update_20160301` metadata
operations (`ListUpdates`, `ListUpdatesFrom`, `GetUpdateFrom`), rootfs A/B slots
and `S72jibo-apply-update`. The [development plan](development-plan.md)
distinguishes hosted metadata from robot-local scheduler/update-menu state.
Existing handlers and proof endpoints do not prove signed, bootable updates or
working recovery. Confirm these findings for each supported OOBE, v1 and v2 build.

The [initial contract checkpoint](robot-ota-contract-checkpoint.md) records the
current metadata scaffolding and its dependency-preservation/public-write
boundary repairs. It is not a working OTA deployment or a release offer.

The subsequent [updater 1.3.10 source inspection](robot-ota-stock-1.3.10-evidence.md)
provides version-scoped package/download/apply evidence from an owner-supplied
image. In particular, its A/B implementation does not retain the previous root
through final service verification. Installation/recovery remains unproven.

The [scheduler and trust follow-up](robot-ota-scheduler-and-trust-evidence.md)
traces signed metadata requests and the handoff to native system manager;
native dependency ordering and effective runtime TLS configuration remain open.

## Architecture and ownership

The neutral runtime exposes the compatible robot-facing update API, backed by
a release catalog and immutable artifact storage. Build tooling produces robot
packages; isolated signing and promotion controls approve releases. The public
API server must neither build releases nor hold release-signing private keys.

JiboAutoMod handles owner-approved initial conversion, endpoint/trust setup and
rescue where stock OTA cannot safely bootstrap the robot. Routine updates then
use the verified OTA path. Version robot OS, services/skills, server runtime and
AutoMod independently with an explicit compatibility matrix. OpenJiboCloud can
display status but robot updates must not require its paid membership or identity
provider. Do not duplicate the robot protocol in the commercial application.

## Delivery milestones

1. **Trace the stock contract.** Inspect available source/dumps and collect
   controlled, redacted request traces: subsystem/from-version/filter rules,
   metadata, authorization, download/range/resume behavior, package format,
   digest/signature checks, trust roots, apply/reboot triggers and status reports.
   Replay scheduler/UI transitions too: absent/rejected updates must not cause
   phantom update or backup prompts. Create fixtures before offering packages.
2. **Establish reproducible build inputs.** Inventory source, toolchains,
   architecture/ABI, boot components, partitions and licenses. Separate OS images
   from services/skills packages. Identify what we can build/distribute versus
   owner-supplied proprietary dependencies; do not assume complete OS source,
   redistribution rights for stock dumps or access to Jibo, Inc. signing keys.
   Pin inputs and retain provenance, dependency/license information and SBOMs.
3. **Validate packages offline.** Record immutable version/digest/size, supported
   hardware, component dependencies, minimum source version, migration/storage
   requirements and recovery constraints. Check archive paths, permissions,
   partition bounds and integrity without flashing. Reject unsupported devices
   and unknown formats. Define protected signing, key rotation/revocation and
   anti-replay/downgrade policy. If a new trust anchor is necessary, bootstrap it
   explicitly and reversibly through AutoMod; do not disable stock verification
   as an undocumented shortcut.
4. **Implement a dormant OTA server.** Serve stock-compatible metadata and
   immutable downloads with tested resume behavior. Separate release admin from
   robot polling; authenticate promotion and control eligibility by device,
   subsystem and version. Default to no update; reject withdrawn/incompatible
   releases. Test signatures, metadata freshness and mirror verification—a
   checksum alone is not publisher identity. Support verified local delivery
   without turning self-hosting into an unsigned update path.
5. **Prove installation and recovery on lab hardware.** Confirm the actual boot
   selection/A/B recovery protocol before relying on it. Test corrupt or
   wrong-device payloads, invalid signatures, low disk space, interrupted
   downloads, power loss during write phases, failed first boot and network loss
   after reboot. Verify boot-health/commit semantics and an independent rescue
   path. Preserve calibration, credentials, personal data and memories; updates
   must not implicitly factory-reset the robot. VM tests cannot certify physical
   flashing or power-loss recovery.
6. **Promote through controlled rings.** Lab, explicitly opted-in canary, then
   broader stable availability only with retained acceptance evidence. Provide
   owner-visible changes, consent/scheduling, progress, safe deferral and redacted
   diagnostics. Define measured rollout-stop thresholds and release withdrawal.
   Withdrawal stops new offers; it cannot undo writes already underway. Rehearse
   authorized recovery separately from ordinary anti-downgrade enforcement.

## Factory OOBE conversion build

Stage the next Welcome candidate through the detached factory converter so
the readiness observer verifies the same payload used by the provisioning
fixture. Keep the factory mode backup through the Welcome trial. With a
synthetic hosted or self-hosted issuer, verify enrollment and reconnect, then
exercise Cancel and renderer restart. Provisioning recovery must stop the
previous route session and restore the conversion baseline before Wi-Fi
recovery. When restoration cannot be verified, block another join and offer
Retry recovery. Finally roll back the factory conversion and verify the
original mode and files. The detailed acceptance checks are WELCOME-01J and
WELCOME-01K in the [OOBE test plan](oobe-and-repeat-deployment-test-plan.md).

## Distribution boundaries

- Isolated owners can stage verified packages locally, including offline import
  with documented freshness limits. A managed Cloud account is not required.
- Hybrid/managed hosts may cache or relay official artifacts. Trusted-server
  admission does not confer release-signing authority.
- Mirrors preserve signed artifact identity and trust; fallback must not silently
  replace payloads, versions or trust roots.
- Publish robot builds separately from server containers on the neutral site,
  with exact supported starting firmware/hardware, known issues, installation
  path and recovery prerequisites.

## Exit gate and delivery order

An official robot release requires build/provenance evidence AND real-device
OTA/recovery results for its supported matrix. A metadata response, successful
download, synthetic version change or one successful boot is insufficient.
Retain CI/package tests, lab traces and recovery results with the release.

### First Open Jibo update candidate

Start with two versions of an Open Jibo-owned skill or service package. The
first gives a converted study robot a known installed version. The second
proves it can discover, verify, install and recover from an Open Jibo update.
Keep the lab catalog empty for all other devices during this trial. Scope
the first package to app files and keep root filesystem and bootloader
updates in their own qualification track.

The offline lab build uses Startup 0.3.0 as the baseline. It generates a 0.3.1
candidate with a version marker on the screen and the same runtime code and
artwork. From `OpenJibo`, run:

```sh
python3 scripts/bootstrap/build-startup-ota-lab.py startup-ota-lab.zip
```

The result is an unsigned bundle that contains both skill ZIPs and a per-file
source and payload inventory. Use the inventory to review the exact bytes,
including the artwork and license, before signing. The Startup sources are
still local, so repeatable package bytes do not yet establish a source revision
that another builder can check out.

The host-side lab verifier checks an Ed25519 signature over the exact offer
bytes, then checks the channel, profile, versions, opt-in, expiry, confirmed
sequence, package size, and SHA-256. Run its simulated acceptance and refusal
cases from `OpenJibo`:

```sh
node --test tests/Jibo.Cloud.JavaScript.Tests/verify-startup-ota-lab.test.mjs
```

The fixture builds the lab archive twice and checks that its bytes match. It
signs metadata for the generated candidate with a temporary key, rejects the
baseline ZIP and an incomplete candidate, then accepts the complete candidate
on retry. Run this suite with Node.js and Python installed.
The lab verifier also rejects duplicate fields in signed metadata, including
field names written with JSON escapes.
The verifier receives its trusted key and clock from the caller. The host-side
lab store uses SQLite to retain the baseline ZIP, stage the verified candidate
and record a boot attempt before selecting the candidate. On the next startup,
an unconfirmed attempt restores the baseline. A matching healthy boot commits
the sequence. Restoration preserves that sequence, and withdrawing a staged
offer prevents its replay after reopening the store. Expiry and eligibility
are checked again before a staged candidate can start.

The host fixture uses Node 22 or newer with `node:sqlite`, Python and
caller-supplied boot observations. Its installer unpacks only the five fixed
Startup files, verifies the skill manifest and file bytes, and atomically
publishes a selection inside a detached lab directory. An unconfirmed restart
restores the baseline selection. The host boot coordinator requires evidence
for the current boot and selected version and directory. The modeled SSM
must complete `initDone`, hide its waiting screen and show the skill renderer.
The installer reads back the installed bytes before confirming the sequence.
A missing display acknowledgement, stale or mismatched observation, or timeout
restores the baseline. Run one coordinator per lab directory.

A [read-only main-process observer](../robot/startup-launcher/ssm-startup-health-observer.js)
tests the native health signal against the selected window and exact document.
It produces a receipt only after IPC from that renderer and the matching
window visibility changes. A replacement, reload, crash or timeout invalidates
the observation. The test double exercises the observer without running stock
Electron.

The study client still needs a pinned window-creation and acknowledgement hook
that can attach the observer before IPC on the installed SSM build. It also
needs the qualified install and recovery procedure, trusted clock, key source
and withdrawal input. The host fixture serves no updates.

| Case | Pass condition |
| --- | --- |
| OTA-01 Build and contents | Both packages build reproducibly from pinned sources. The per-file inventory identifies provenance, redistribution permissions, and required notices or source obligations. Keep owner-retained stock files out of the package. |
| OTA-02 Update authority | The converted client accepts publisher-signed metadata for its explicit version and lab channel. A provider can mirror the same bytes. Unconverted, incompatible, and non-opted-in robots receive no candidate. |
| OTA-03 Offline refusal | Wrong-target packages, expired or stale metadata, invalid signatures, modified payloads, and interrupted downloads leave the installed component usable. An incomplete download can be retried safely. |
| OTA-04 Study install and recovery | On one study robot, verify the old version, install the candidate, reboot, and verify the new version and normal operation. Exercise a controlled failure and restore the prior package while preserving local configuration and calibration. |
| OTA-05 Withdrawal | Removing the lab offer prevents new installs. The prior package and recovery instructions remain available through the approved recovery path. |

After the lab gate, consider an attended, opt-in canary on the exact tested
firmware and hardware profile. Broader update offers need their own recovery
and compatibility evidence.

This lane complements the [official distribution plan](official-distribution-plan.md)
and AutoMod. Contract/source/trust discovery can proceed while the cloud preview
progresses. Hardware flashing, signing authority, proprietary redistribution,
public update offers and fleet rollout require separate explicit approval.
No live robot test is requested for this planning change.

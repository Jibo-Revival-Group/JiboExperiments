# Choose a hosting and conversion path

Status: November 2026. This page connects the existing tools and records the
remaining delivery work. The runtime is running on managed infrastructure;
public paid enrollment and complete automatic conversion are still gated.

## Start here

| Your goal | Starting point | What you operate |
| --- | --- | --- |
| Use managed hosting | [Managed service](https://cloud.openjibo.com), subject to its enrollment status | Your robot and account; the provider operates hosting |
| Find robot help or another provider | [Jibo Revival Project](https://www.jiborevival.com/) and [community server directory](https://servers.jiborevival.com/) | Follow the selected provider's compatibility and setup instructions |
| Host on your own computer or server | Host check below, then the [self-hosted runbook](self-hosted-runbook.md) | Runtime, database, secrets, backups, updates and network access |
| Convert or recover a robot | [Conversion and device preparation](#conversion-and-device-preparation) | A separate USB/device procedure, followed by a selected hosting target |
| Develop the runtime | [Local cloud quickstart](local-cloud-quickstart.md) | Source-built development services |

Self-hosting does not require buying managed membership. Hybrid owner-fleet and
multi-owner provider admission have separate trust and identity requirements;
starting a container does not enroll either. Choose the hosting target before
planning device changes.

## Host and architecture matrix

The operating system running the tools, the Docker engine's operating system
and CPU, and Jibo's installed software are separate compatibility dimensions.
Linux containers are required even when the computer runs Windows or macOS.

| Tool computer | Existing self-hosting entry point | Current evidence and limit |
| --- | --- | --- |
| Linux x86-64 | Bash Compose launcher; reviewed published-preview preparer/launcher | Portable and opt-in AVX2 have native install, account-boundary, replacement-container, restore and recorded-speech evidence for [the exact integration-transfer preview](integration-transfer-runtime-preview-20261103.md). Physical robot acceptance remains separate. |
| Windows x86-64 | PowerShell Compose source/digest launcher; current Python preview launcher with local Docker Desktop Linux engine | The exact portable preview passed fresh install, replacement-container persistence, separate-volume restore, account boundaries and recorded speech. See [Windows instructions and limits](windows-portable-runtime-preview-20261103.md). Windows AVX2, physical-robot acceptance and general version-pair upgrade/rollback remain unqualified. |
| macOS Intel | Bash Compose source/digest launcher with a Linux Docker engine | Script path exists; complete native host acceptance remains required. The published-preview Python launcher currently refuses this host. |
| Linux ARM64 | Bash Compose launcher from source; use the ARM64 preflight below | A [native Ubuntu ARM64 source rehearsal](self-hosted-runbook.md#3-build-and-start-the-stack) passed first install and repeat startup with both databases preserved. A [separate portable speech candidate](ffmpeg-audio-candidate.md#native-linux-arm64-source-rehearsal) passed synthetic speech and sockets. Physical Raspberry Pi, separate-volume restore and published ARM64 images remain open. |
| macOS Apple Silicon | Tooling can inspect the selected Docker engine | macOS Docker on Apple Silicon and emulation still require their own acceptance evidence. Current reviewed preview images are Linux/amd64. |

Portable and AVX2 are CPU build profiles, not operating systems. Portable is the
default preview; AVX2 requires checks on the actual engine host. A remote Docker
context may use a different OS or CPU from the computer where the command runs.
The [integration-transfer preview record](integration-transfer-runtime-preview-20261103.md)
binds the newer opt-in runtime to its exact source, image and archive hashes and
describes its test limits. The [older guarded-source preview record](guarded-source-preview-publication-20261011.md)
remains historical; older evidence does not certify a new image or operating system.

## Check prerequisites first

From a trusted source checkout's `OpenJibo` directory, use Python 3.9 or newer:

```powershell
# Windows
py -3 scripts/cloud/inspect-openjibo-host.py
```

```bash
# Linux or macOS
python3 scripts/cloud/inspect-openjibo-host.py
```

Add `--published-preview` when preparing a published preview on Windows or
Linux. It checks for an x86-64 tool computer, a Linux/amd64 Docker engine and
Compose 2.24.4 or newer. Use the default check for source-build prerequisites,
including the macOS source-build path. The preview launcher performs additional
checks on the chosen release, daemon memory, disk space and project name.

For the portable Linux ARM64 source candidate, run this explicit check from
`OpenJibo`:

```bash
python3 scripts/cloud/inspect-openjibo-host.py --native-arm64-source
```

This checks the Linux ARM64 host, the selected Linux ARM64 Docker engine and
Compose v2. For the tested build and speech configuration, follow the
[native ARM64 rehearsal](ffmpeg-audio-candidate.md#native-linux-arm64-source-rehearsal).

The checker queries `docker compose version --short` and `docker version` on
the selected Docker context, with a five-second deadline for each query. It
does not initialize `.env`, download images, build, start containers, migrate a
database or contact a robot. Docker itself may contact its configured engine.
It reports only allowlisted status and platform fields; it does not print
environment variables, daemon responses, paths or configuration secrets.

Exit `0` means these prerequisites passed. Exit `2` means follow the reported
next action and rerun the check. Neither exit certifies image trust, available
resources, AVX2, networking, installation, data recovery or conversion.
Use `--timeout 15` for a slow engine, up to 30 seconds per query. Use `--json`
for a redacted report that can accompany a support request.

## Start self-hosting

After starting the signed integration-transfer preview or a source build
containing the self-hosted profile endpoint, use
the [setup observation and target export flow](self-hosted-readiness.md). It
connects host checks and a redacted runtime configuration snapshot to an AutoMod
target, while retaining the unverified installation/robot gates. The
[OOBE/repeat deployment laboratory plan](oobe-and-repeat-deployment-test-plan.md)
tracks first and repeated deployment separately from real device acceptance.

Continue with the [self-hosted runbook](self-hosted-runbook.md) to initialize
per-install encryption values, set the database password, retain recovery
material and choose source or digest mode. The existing startup commands are:

```powershell
# Windows / PowerShell, from OpenJibo
.\scripts\cloud\Invoke-OpenJiboSelfHostedStack.ps1 -RunMigration
```

```bash
# Linux / macOS / Bash, from OpenJibo
bash scripts/cloud/invoke-openjibo-self-hosted-stack.sh --run-migration
```

These commands perform installation work: they may create `.env`, build images,
start services and run migrations. Configure the runbook's required values first.
Both launchers quietly validate Compose configuration before startup. Keep the
encryption keys with the database backup; an upgrade must preserve existing keys.

For a reviewed prebuilt image, the same launchers accept `-Image` or `--image`
with an exact `registry/repository@sha256:<64 lowercase hex>` reference; tags
are rejected. Use a release's verified identity and instructions rather than
guessing a current digest. Avoid `--skip-build` / `-SkipBuild` in digest mode.

The targeted [published-preview preparation and launch path](published-starter-provenance-20261006.md)
verifies reviewed release identities and provenance, prepares a new directory,
and requires an explicit start. Use the current trusted checkout and the
[`runtime-preview-41768412801` instructions](integration-transfer-runtime-preview-20261103.md)
for native Linux portable/AVX2 or [Windows portable](windows-portable-runtime-preview-20261103.md).
The fresh launcher refuses macOS and Windows AVX2. The
[download page](https://openjibo.com/downloads.html)
and automatic selectors retain their older selection; this newer preview must
be selected explicitly. Preparation and host checks do not certify an upgrade
or physical robot conversion.

For this newer runtime, a different portal account sets up calendar and Home
Assistant again; same-account re-pairing preserves settings. Review
[ownership boundaries](integration-ownership.md) and [backup/restore](self-hosted-recovery.md)
before upgrading. Updated source backup receipts flag configurations that need
separate integration retention; published archives keep their original scripts.

After startup, follow the runbook's health, database persistence, backup/restore,
network and device checks. Keep a known-working image and matching recovery
material before upgrading. HTTP isolated operation and tokenless compatibility
are separate choices described in the [single-robot guide](single-robot-http-self-hosting.md).

## Conversion and device preparation

To try the current interface without a robot, use the
[released offline conversion-review demo](offline-conversion-review-preview-20261104.md).
It includes the v3 backup-GPT/MBR review and separate blank-credential intake.
The guide gives exact release/hash and OS entry points, and explains why Apply
is unavailable. It performs no robot conversion.

JiboAutoMod owns USB/device mutation; this runtime repository owns server and
protocol configuration. Start from its [repository and current instructions](https://github.com/Jibo-Revival-Group/JiboAutoMod)
and this repository's [device bootstrap](device-bootstrap.md) and
[mode-conversion plan](open-jibo-mode-conversion-plan.md).
Use instructions for the actual selected branch and tool version: OS entry
points and recovery methods differ. The existence of Linux, macOS or Windows
code is not a completed hardware support claim.

The easy-button product must connect these stages in one guided flow:

1. Inspect host prerequisites and robot release/partition state without writes.
2. Select isolated self-hosting, hybrid owner-fleet or a named managed provider.
3. Create immutable device-specific recovery material and show the exact plan.
4. Apply the selected, confirmed profile through the proven bounded writer.
5. Read back changes, verify provider/identity, then exercise API, socket and speech paths.
6. Export redacted diagnostics and provide verified rollback or provider switching.

The firewall/access tool alone is not complete conversion. Do not silently
choose a paid provider, infer cloud ownership from legacy credentials or make
offline conversion depend on the managed service. Preserve personal and
calibration data. Unknown device layouts require an audit result, not guessed writes.

## Delivery checklist

| Milestone | Acceptance required before calling it delivered |
| --- | --- |
| Live managed platform | Verified public origin/sign-in, durable ownership assignment, runtime credential enforcement, recovery and support; metering/entitlement/subscription gates before paid enrollment |
| Windows self-hosting | Fresh Linux-engine install, startup, real device sockets/speech, restart persistence, isolated restore and update/rollback |
| macOS self-hosting | Same host acceptance; record Intel and Apple Silicon separately, including actual engine architecture |
| ARM64 | Reproducible native image, provenance, speech/model compatibility and complete host acceptance; emulation is a separately labeled experiment |
| Easy conversion | Host/robot compatibility matrix, audit/plan/export, immutable recovery, bounded apply/readback, provider handoff and hardware rollback evidence |
| Documentation | Versioned OS instructions, exact tested release identity, prerequisites, recovery, redacted support export and known issues linked from the main entry points |

Keep the full distribution queue in [official distribution](official-distribution-plan.md)
and robot build/OTA work in its [separate plan](robot-build-and-ota-plan.md).
Container updates, server installation and robot OS conversion require their
own tests and recovery procedures.

# Capture a fresh receipt for the signed 1.9.2 crash trial

Use the detached 1.9.2 lab and its reviewed signed supervisor trial configuration.
The attended runner must return `rollbackEvidence` in its final JSONL result.
Apply the shared supervisor receipt change to the lab branch if its 1.9.2 runner
does not yet return those fields.

<<<<<<< HEAD
The native same-boot crash trial is pending an instance-bound recovery path.
Use the [current detached 1.9.2 handoff](startup-1.9.2-maintenance-handoff.md)
for the guard check and cold-boot porting work.
Stock rollback verification neither terminates by name nor mutates the
registration. The legacy `terminateStoppedStartup` setting has no effect.
The supervisor retains the pending journal until the pinned renderer exits,
the Startup entry and alias are independently cleared under quiesced launch
admission, and the current waiting display is verified. Preserve the pending
receipt and display evidence for the next qualified lab trial.

The procedure below and its verifier document the previous receipt contract.
Use them to inspect retained evidence. A new native trial needs a reviewed
instance-bound recovery path and verification of the corresponding receipt.
=======
Use the reviewed 1.9.2 lab configuration with `terminateStoppedStartup` enabled.
The shared dispatch fixture now exercises this opt-in. It verifies the original
renderer exit and rechecks the stopped registration before sending one
termination request. A changed registration or a waiting display that stays
hidden leaves rollback pending. The native trial still needs its own receipt
from the 1.9.2 recovery path.

The stock ARM runtime probe also passed with Node 5.10.0 embedded in Electron
1.0.1. It used a disposable child process, synthetic SSM responses and a fixture
window. The receipt field `stoppedRendererBaselineRestored` confirms that this
older runtime executed the opt-in path. Record the native SSM 14.2.9 result
separately.
>>>>>>> 0690546c6edc75e58acff643e36cf0a41cb4a794

1. Use a fresh signed sequence. Start recording the display with stock SSM’s
   waiting screen visible. Save stdout from a single attended run to a new
   private JSONL file. Keep SSH prompts and diagnostics on stderr.
2. During the confirmed hold, observe Startup replacing the waiting screen.
   Record the pre-crash boot ID and confirmed launch ID independently of the
   final receipt. In a second lab terminal under the same owner, prepare this
   command with the reviewed stock Electron binary, installed attended module
   and private control directory. Run it once Startup is visible, before
   triggering the crash.

   ```sh
   (umask 077; set -o noclobber
    ELECTRON_RUN_AS_NODE=1 "$electron" "$attended_module" "$control_directory" launch-proof \
      > "$pre_crash_receipt")
   ```

   The response contains only `sequence`, `bootId` and `launchId`. Check the
   sequence against the reviewed signed offer. A baseline, unconfirmed or stale
   boot returns an error. Use a new output path if retrying the observation.
   Keep the pre-crash receipt and journal private. On an earlier runner,
   read the confirmed journal's `launch.bootId` and
   `launch.launchId` directly before the crash.
3. Exercise the controlled Startup renderer crash in the lab before the hold
   ends. Let the waiting supervisor finish rollback in the same boot. Preserve
   evidence that the crash occurred before recovery and that the stock waiting
   screen returned after it. The verifier requires
   `rendererExitVerifiedBeforeCleanupTerminate: true`, which the supervisor
   records after it observes the pinned renderer exit and rechecks the stopped
   registration before requesting cleanup. The crash trace establishes the
   cause of that exit. Keep the visual record with it.
4. From the repository root, check the private receipt against the IDs from step 2.

   ```sh
   python3 -B OpenJibo/scripts/bootstrap/verify-startup-crash-receipt.py "$receipt" \
     --sequence "$signed_sequence" --pre-crash-receipt "$pre_crash_receipt"
   ```

   For an earlier runner, replace `--pre-crash-receipt "$pre_crash_receipt"`
   with `--boot-id "$boot_id" --launch-id "$launch_id"` using the values
   recorded before the crash. The sequence must come from the signed offer.

   A passing verifier returns a small JSON record without boot or launch IDs.
   Retain the pre-crash receipt, original JSONL, crash trace and visual record
   together in the private lab evidence. After teardown, record the separate
   stock files and registration restoration checks. Keep incomplete attempts with
   their own evidence and sequence.

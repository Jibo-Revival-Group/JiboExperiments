# Opt-in streaming voice test on Royal

This development package keeps Griffin as the default. During an explicit test, Nimbus can stream a single cloud reply using Coral, Onyx, or Sage. The alternate player supports plain speech, the standard heard-question label, and the Christmas greeting with a native Santa animation. Other authored animations, questions, and reply sequences keep their existing paths. Alternate playback uses the native speaking attention mode and cuts off at the wake word. The existing [native Stop patch](README-be-native-stop.md) should also be installed so the Stop intent goes directly to idle.

## Install on the robot

Copy `install-royal-coral-nimbus.js`, `install-be-native-stop.js`, `patch-be-native-stop.js`, and `patch-royal-coral-nimbus.js` into one directory. As root on Royal, run:

```sh
node install-royal-coral-nimbus.js status
node install-royal-coral-nimbus.js apply
node install-royal-coral-nimbus.js status
```

The installer checks the stock Nimbus layout and preserves a local backup. To replace an earlier revision of this opt-in hook, use the matching earlier installer to roll it back, then apply the new installer. A bundle changed outside the installer requires review before rollback. After applying the patch, [reload the skills runtime while Royal is idle](README-be-native-stop.md#install). No startup or cloud deployment is required for the opt-in.

## Start one test

On a workstation with Node 22 or newer, configure an SSH alias such as `royal` that connects as root and already has a verified host key. [Voice configuration](royal-voice-config.json) defines the explicit test voices, their speeds, and the Griffin default. Load the dedicated OpenAI speech credential into the local `OPENAI_API_KEY` environment variable and run a test command from this directory:

```sh
node start-royal-voice-test.js royal coral
node start-royal-voice-test.js royal onyx
node start-royal-voice-test.js royal sage
node start-royal-voice-test.js royal griffin
```

Run one session at a time. The runner forwards a loopback port over SSH, installs the temporary player and session token under `/run`, and watches the relevant playback events. The API key stays on the workstation. During the session, eligible reply text is sent to the OpenAI Speech API. Limit testing to public questions and tell listeners that the alternate voice is AI-generated.

During the session, say “Hey Jibo, switch voice to Onyx.” The shorter “switch to Onyx” also works when Royal recognizes those exact words. Use Coral, Onyx, Sage, or Griffin as the target. Griffin speaks the confirmation. Subsequent eligible answers use the selected voice. Switching to Griffin keeps the temporary voice controls available and routes replies through the native speech service. Passing `griffin` explicitly starts that session with ordinary Griffin speech. Running the launcher without a voice leaves the current session alone.

The live test on Royal started in Griffin and switched by voice to Onyx, Sage, Coral, and back to Griffin. Each selection played the full Missouri answer in the requested voice. The switch accepts a single trailing `why`, `uh`, or `um` in an otherwise complete command. A separate question or second command stays with the normal conversation router.

Once the runner reports that the voice is enabled, ask “What is the capital of Missouri?” Then ask again and say “Hey Jibo, stop” while the answer is playing. The log should show playback followed by `wake-interrupted`. Royal should recognize Stop and return to idle. Close the session with Ctrl+C or let it expire after ten minutes. To disable the opt-in immediately, remove `/run/openjibo-coral/token` on Royal. To remove the Nimbus hook, run `node install-royal-coral-nimbus.js rollback` and reload the skills runtime.

Use “What color is red?” to check that a reply with the heard-question label can play in the selected voice. Royal played this reply through Coral, Onyx, and Sage. Onyx and Sage both cut off the Missouri answer at the wake word and recognized Stop. The Coral run also cut audio at the wake word, with an interrupted follow-up listen.

During the Christmas greeting, say “Hey Jibo, Merry Christmas” to test the selected voice alongside Santa. Royal can recognize this standalone greeting even when the cloud sends a generic prompt ID. It plays the silent Santa animation directly through AnimDB and completes the announcement without opening a follow-up listen. Check Santa on the face and listen for the alternate voice. Repeat and say “Hey Jibo, stop” as soon as Santa appears to check that both parts stop.

The relay uses [OpenAI's Speech API](https://developers.openai.com/api/reference/resources/audio/subresources/speech/methods/create), which OpenAI lists for retirement on January 6, 2027.

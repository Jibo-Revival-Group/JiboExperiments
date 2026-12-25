# Opt-in streaming voice test on Royal

This development package keeps Griffin as the default. During an explicit test, Nimbus can stream a single plain cloud reply using Coral or Onyx. It keeps authored animations, questions, and reply sequences on their existing paths. When Royal hears the wake word, it cancels the alternate reply so the next voice command can be heard. The existing [native Stop patch](README-be-native-stop.md) should also be installed so the Stop intent goes directly to idle.

## Install on the robot

Copy `install-royal-coral-nimbus.js`, `install-be-native-stop.js`, `patch-be-native-stop.js`, and `patch-royal-coral-nimbus.js` into one directory. As root on Royal, run:

```sh
node install-royal-coral-nimbus.js status
node install-royal-coral-nimbus.js apply
node install-royal-coral-nimbus.js status
```

The installer checks the stock Nimbus layout and preserves a local backup. A bundle changed after installation requires review before rollback. After applying the patch, [reload the skills runtime while Royal is idle](README-be-native-stop.md#install). No startup or cloud deployment is required for the opt-in.

## Start one test

On a workstation with Node 22 or newer, configure an SSH alias such as `royal` that connects as root and already has a verified host key. Load the dedicated OpenAI speech credential into the local `OPENAI_API_KEY` environment variable and run either command from this directory:

```sh
node start-royal-voice-test.js royal coral
node start-royal-voice-test.js royal onyx
```

Run one session at a time. The runner forwards a loopback port over SSH, installs the temporary player and session token under `/run`, and watches the relevant playback events. The API key stays on the workstation. During the session, eligible reply text is sent to the OpenAI Speech API. Limit testing to public questions and tell listeners that the alternate voice is AI-generated.

Once the runner reports that the voice is enabled, ask “What is the capital of Missouri?” Then ask again and say “Hey Jibo, stop” while the answer is playing. The log should show playback followed by `wake-interrupted`. Royal should recognize Stop and return to idle. Close the session with Ctrl+C or let it expire after ten minutes. To disable the opt-in immediately, remove `/run/openjibo-coral/token` on Royal. To remove the Nimbus hook, run `node install-royal-coral-nimbus.js rollback` and reload the skills runtime.

The relay uses [OpenAI's Speech API](https://developers.openai.com/api/reference/resources/audio/subresources/speech/methods/create), which OpenAI lists for retirement on January 6, 2027.

# Native Stop fix for OpenJibo robots

On the stock BE runtime, a global Stop can generate both an empty Nimbus relaunch and a native idle request. The empty relaunch can win and make Jibo wait eight seconds for a cloud reply. This patch ignores that empty relaunch and lets the native Stop request take Jibo to idle. It was verified on Royal with the stock 1.9.2 BE runtime and OpenJibo cloud 1.0.21.

## Install

Keep `install-be-native-stop.js` and `patch-be-native-stop.js` in the same directory. Copy them to the converted robot and run these commands in its root shell. The installer checks the installed BE bundle before saving its original beside it and applying the change.

```sh
node install-be-native-stop.js status
node install-be-native-stop.js apply
node install-be-native-stop.js status
```

`compatible-unpatched` means the expected BE handler was found. After applying, expect `installed`. If the installer reports an unfamiliar bundle, keep that robot on its existing build. Other runtimes need their own hardware check. Run the following while Jibo is idle to reload the change. The stock system manager restarts the skills service.

```sh
set -- $(pgrep -f '^/usr/bin/node /usr/local/bin/jibo-ssm/jibo-ssm.js$')
if [ "$#" -eq 1 ]; then kill -TERM "$1"; fi
```

Wait for the idle eye. Ask “Hey Jibo, who is Andrew Garfield?” and say “Hey Jibo, stop” while he speaks. He should stop and return to idle without the timeout.

## Roll back

Run `node install-be-native-stop.js rollback` and reload the skills service again. The installer restores only the original it saved for that robot. If another update changed the BE bundle, it reports the mismatch and leaves the current bundle in place. `installed-without-package-backup` means the patch was applied separately and should be rolled back through that installation’s own backup.

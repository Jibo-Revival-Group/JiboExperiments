# Development robot skill changes

`platform-polish.patch` applies from the root of the Jibo SDK checkout at `88c96500b36e2b3f871c3132d88b97b20f5cf94a`.

Run `git apply --check <path-to-platform-polish.patch>` and then `git apply <path-to-platform-polish.patch>`. The patch includes the source changes and development build scripts for Gallery, Radio, Sleep check-ins, and date stories. See the [build notes](../../docs/pegasus-platform-polish.md) for the stock runtime inputs and the [hardware test plan](../../docs/regression-test-plan.md#platform-polish-daytime-pass). The builders require a local copy of the matching stock robot files.

For a converted robot with a stock BE bundle, use the [native Stop installer](../../scripts/bootstrap/README-be-native-stop.md). It applies the fix to the robot’s own copy and keeps a rollback backup.

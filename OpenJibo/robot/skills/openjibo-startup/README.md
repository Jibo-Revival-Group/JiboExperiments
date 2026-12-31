# Open Jibo startup probe

This local skill marks the point where a skill renderer can display an Open Jibo
screen. Its Electron entry point completes the local Skill Service Manager
handshake before showing the renderer. The HTML also opens directly as a host preview.
The screen reports only that the startup skill loaded. It makes no claim about
network, enrollment or runtime readiness.

The payload is `package.json`, `index.html`, `startup.js` and `openjibo-hero.png`.
The PNG is a 460 × 460 export of the robot illustration in
[`OpenJibo.Site/index.html`](../../../src/OpenJibo.Site/index.html). The screen
reports whether the image decoded. A missing image leaves the display handshake
working and produces a visible error. There are no remote assets or runtime
dependencies. The repository MIT license covers the source.

From the `OpenJibo` directory, run the offline contract test with Node:

```sh
node --test tests/Jibo.Cloud.JavaScript.Tests/openjibo-startup.test.mjs
node --test tests/Jibo.Cloud.JavaScript.Tests/openjibo-startup-ssm-3.8.3.test.mjs
```

The first test checks the package entry, local page and initialization signal.
The second exercises an offline model of the SSM 3.8.3 startup path:

1. Native System Manager refreshes its list by scanning configured skill roots
   for package manifests. A record carries the package name and directory.
2. In single-skill mode, SSM resolves `SkillsService.startSkill` by exact name
   against the list and asks System Manager to launch the selected record.
3. Native launch uses `jibo.main` for the local page, with `index.html` as the
   fallback. The renderer gets the registry URL over Electron IPC, reads the
   loopback registry, and finds the port for `skills-service`.
4. The renderer sends `initDone` over the local WebSocket. SSM hides its waiting
   window and replies `show`. The renderer then sends `init-done` over Electron
   IPC to show the startup window.

The fixture uses the actual Open Jibo package and replaces System Manager and
Electron with in-process test doubles. It verifies the display transition order
and covers missing selection, both entry point choices, invalid registry records
and timeouts. An attended manual launch on SSM 3.8.3 confirmed the stock
Electron display handoff and artwork. The late launcher waits for local readiness
before sending the same manual launch request. Wi-Fi, provider enrollment,
and First Contact are separate components. The [OTA lab plan](../../../docs/robot-build-and-ota-plan.md)
covers package verification and detached recovery.

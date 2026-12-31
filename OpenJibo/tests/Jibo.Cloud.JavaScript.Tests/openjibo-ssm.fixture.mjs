import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { basename, join } from 'node:path';
import { startupRenderer } from './openjibo-startup-renderer.fixture.mjs';

// In-memory transport and local files stand in for the stock native manager.
// This models the observed happy path and refuses ambiguous fixture input.
export function systemManager(roots, {
    packageDirectories = () => roots.flatMap((root) => readdirSync(root, { withFileTypes: true })
        .filter((entry) => entry.isDirectory()).map((entry) => join(root, entry.name))),
    onInitDone = () => {}
} = {}) {
    const records = new Map();
    const calls = [];
    const windows = [];
    const display = { waiting: true, transitions: [] };
    let renderer;
    let activeSkill;

    function request(method, route, body) {
        calls.push(`${method} ${route}`);
        switch (`${method} ${route}`) {
            case 'POST /skill/refresh':
                records.clear();
                for (const path of packageDirectories()) {
                    const manifest = JSON.parse(readFileSync(join(path, 'package.json'), 'utf8'));
                    assert.equal(typeof manifest.name, 'string');
                    assert.equal(typeof manifest.version, 'string');
                    assert.ok(!records.has(manifest.name), 'duplicate names are outside this fixture');
                    records.set(manifest.name, {
                        name: manifest.name,
                        version: manifest.version,
                        path,
                        main: manifest.jibo?.main ?? 'index.html',
                    });
                }
                return;
            case 'GET /skill/list':
                return { skills: [...records.values()].map(({ name, path }) => ({ name, path })) };
            case 'POST /launch-dev': {
                assert.equal(activeSkill, undefined, 'the rehearsal starts from an idle manager');
                const selected = request('GET', '/skill/list').skills.find(({ name }) => name === body.command);
                assert.ok(selected, 'developer launch requires a registered skill');
                return request('POST', '/skill/launch', { name: selected.name, context: '{}' });
            }
            case 'POST /skill/launch': {
                assert.equal(body.context, '{}');
                const record = records.get(body.name);
                assert.ok(record, 'launch requires a registered skill');
                const html = readFileSync(join(record.path, record.main), 'utf8');
                const sourceName = html.match(/<script src="([^"]+)"><\/script>/)?.[1];
                assert.ok(sourceName && basename(sourceName) === sourceName);
                const window = { entry: record.main, visible: false, signals: [] };
                windows.push(window);
                activeSkill = { ...record, window };
                renderer = startupRenderer(readFileSync(join(record.path, sourceName), 'utf8'), (signal) => {
                    if (signal !== 'init-done') return;
                    window.signals.push(signal);
                    window.visible = true;
                    display.transitions.push('show-skill');
                    onInitDone(window);
                });
                return;
            }
            case 'POST /terminate':
                assert.equal(activeSkill?.name, body.command);
                activeSkill.window.visible = false;
                activeSkill = undefined;
                renderer = undefined;
                display.waiting = true;
                display.transitions.push('restore-waiting');
                return;
            default:
                assert.fail(`Unexpected fixture call: ${method} ${route}`);
        }
    }

    function openSkillSocket() {
        assert.deepEqual(renderer.signals, ['get-context']);
        renderer.context({ registryHost: 'http://127.0.0.1:8181/registry' });
        renderer.requests[0].respond(JSON.stringify({ records: [{ name: 'skills-service', port: 9001 }] }));
        const [socket] = renderer.sockets;
        socket.open();
        return socket;
    }

    function acceptInitDone(socket) {
        assert.deepEqual(socket.sent, [{ command: 'initDone' }]);
        // SSM hides its own window before answering the skill connection.
        display.waiting = false;
        display.transitions.push('hide-waiting');
        socket.receive('{"command":"show"}');
    }

    function observeSkill() {
        return activeSkill && {
            skillName: activeSkill.name,
            version: activeSkill.version,
            loadedDirectory: activeSkill.path,
            initDone: activeSkill.window.signals.includes('init-done'),
            rendererVisible: activeSkill.window.visible,
            waitingScreenHidden: display.waiting === false
        };
    }

    return { request, calls, windows, display, openSkillSocket, acceptInitDone, observeSkill };
}

export function selectStartup(service, options) {
    if (!options.startSkill) return false;
    assert.equal(options.singleSkill, true, 'only the observed single-skill path is modeled');
    const findSkill = () => service.request('GET', '/skill/list').skills
        .find(({ name }) => name === options.startSkill);
    const skill = findSkill();
    if (!skill) return false;
    const manifest = JSON.parse(readFileSync(join(skill.path, 'package.json'), 'utf8'));
    assert.equal(manifest.jibo?.launchRule, undefined, 'the probe has no voice launch rules');

    // The configured startup lookup and the launch lookup are separate operations.
    const selected = findSkill();
    assert.ok(selected);
    service.request('POST', '/skill/launch', { name: selected.name, context: '{}' });
    return true;
}


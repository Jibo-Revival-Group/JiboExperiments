import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { runInNewContext } from 'node:vm';
import { startupRenderer } from './openjibo-startup-renderer.fixture.mjs';

const skill = new URL('../../robot/skills/openjibo-startup/', import.meta.url);
const read = (name) => readFileSync(new URL(name, skill), 'utf8');
const manifest = JSON.parse(read('package.json'));
const page = read(manifest.jibo.main);
const scripts = [...page.matchAll(/<script\s+src="([^"]+)"\s*><\/script>/g)];
const source = read(manifest.main);

test('the startup manifest selects a self-contained local screen', () => {
    assert.equal(manifest.name, 'openjibo-startup');
    assert.equal(manifest.jibo.main, 'index.html');
    assert.equal(manifest.main, 'startup.js');
    assert.deepEqual(scripts.map((match) => match[1]), [manifest.main]);
    assert.match(page, /default-src 'none'/);
    assert.match(page, /img-src 'self' file:/);
    assert.match(page, /connect-src ws:\/\/127\.0\.0\.1:\*/);
    assert.match(page, /<h1>Open Jibo<\/h1>/);
    assert.match(page, /<p>Startup skill loaded<\/p>/);
});

test('the relative artwork reference identifies the packaged 460 × 460 RGBA PNG', () => {
    const imageName = page.match(/<img id="hero-art" src="([^"]+)"/)?.[1];
    assert.equal(imageName, 'openjibo-hero.png');
    const image = readFileSync(new URL(imageName, skill));
    assert.equal(image.subarray(0, 8).toString('hex'), '89504e470d0a1a0a');
    assert.equal(image.toString('ascii', 12, 16), 'IHDR');
    assert.deepEqual([image.readUInt32BE(16), image.readUInt32BE(20), image[24], image[25]], [460, 460, 8, 6]);
});

test('image status handles both cached decode and deferred image failure', () => {
    function run(complete, naturalWidth, naturalHeight) {
        const events = new Map();
        const artwork = { complete, naturalWidth, naturalHeight, addEventListener: (name, fn) => events.set(name, fn) };
        const status = { textContent: 'Checking image' };
        runInNewContext(source, { document: { getElementById: (id) => id === 'hero-art' ? artwork : status } });
        return { events, artwork, status };
    }
    const loaded = run(true, 460, 460);
    assert.equal(loaded.status.textContent, 'Image loaded · 460 × 460 PNG');
    const pending = run(false, 0, 0);
    assert.equal(pending.status.textContent, 'Checking image');
    pending.events.get('error')();
    assert.equal(pending.status.textContent, 'Image failed to load');
});

test('the renderer signals local readiness once, after the matching SSM acknowledgement', () => {
    const renderer = startupRenderer(source);
    assert.deepEqual(renderer.signals, ['get-context']);
    renderer.context({ registryHost: 'http://localhost:8181/registry' });
    assert.deepEqual(renderer.requests[0].options, { hostname: '127.0.0.1', port: 8181, path: '/registry' });
    renderer.requests[0].respond(JSON.stringify({ records: [{ name: 'skills-service', port: 9001 }] }));
    const [socket] = renderer.sockets;
    assert.equal(socket.url, 'ws://127.0.0.1:9001');
    socket.receive('{"command":"show"}');
    socket.open();
    socket.receive('not json');
    socket.receive('{"command":"other"}');
    assert.deepEqual(renderer.signals, ['get-context']);
    assert.deepEqual(socket.sent, [{ command: 'initDone' }]);
    socket.receive('{"command":"show"}');
    socket.receive('{"command":"show"}');
    assert.deepEqual(renderer.signals, ['get-context', 'init-done']);
});

test('a remote registry is refused before any request', () => {
    const renderer = startupRenderer(source);
    renderer.context({ registryHost: 'http://127.0.0.1.example.test:8181/registry' });
    assert.deepEqual(renderer.requests, []);
    assert.deepEqual(renderer.sockets, []);
    assert.deepEqual(renderer.signals, ['get-context']);
});

test('a missing or ambiguous skill-service record cannot open a socket', () => {
    for (const records of [[], [{ name: 'skills-service', port: 0 }],
        [{ name: 'skills-service', port: 1 }, { name: 'skills-service', port: 2 }]]) {
        const renderer = startupRenderer(source);
        renderer.context('http://127.0.0.1:8181/registry');
        renderer.requests[0].respond(JSON.stringify(records));
        assert.deepEqual(renderer.sockets, []);
        assert.deepEqual(renderer.signals, ['get-context']);
    }
});

test('a registry redirect or oversized reply aborts discovery', () => {
    for (const [body, statusCode] of [['', 302], ['x'.repeat(65537), 200]]) {
        const renderer = startupRenderer(source);
        renderer.context('http://127.0.0.1:8181/registry');
        const [request] = renderer.requests;
        request.respond(body, statusCode);
        assert.equal(request.aborted, true);
        assert.equal(renderer.requests.length, 1);
        assert.deepEqual(renderer.sockets, []);
    }
});

test('timeout closes the socket and a late acknowledgement cannot show the renderer', () => {
    const renderer = startupRenderer(source);
    renderer.context('http://127.0.0.1:8181/registry');
    renderer.requests[0].respond(JSON.stringify([{ name: 'skills-service', port: '9001' }]));
    const [socket] = renderer.sockets;
    socket.open();
    renderer.expire();
    assert.equal(socket.closed, true);
    socket.receive('{"command":"show"}');
    assert.deepEqual(renderer.signals, ['get-context']);
});

test('the local HTML preview works without an Electron loader', () => {
    assert.doesNotThrow(() => runInNewContext(source));
    runInNewContext(source, {
        process: { versions: { node: '6.9.2' } },
        require() {
            assert.fail('the preview must not load native modules');
        },
    });
});

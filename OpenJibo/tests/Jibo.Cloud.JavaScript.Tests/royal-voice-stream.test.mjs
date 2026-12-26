import assert from 'node:assert/strict';
import { EventEmitter, once } from 'node:events';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import createRelay from '../../scripts/bootstrap/royal-coral-relay.js';

const token = 'b'.repeat(64);

test('the selected voice sends its first PCM before upstream synthesis completes', async t => {
    let upstream;
    const relay = createRelay('fixture', token, async (_url, options) => {
        const request = JSON.parse(options.body);
        assert.equal(request.voice, 'onyx');
        assert.equal(request.speed, 1.1);
        return new Response(new ReadableStream({
            start(controller) {
                upstream = controller;
                upstream.enqueue(Uint8Array.of(1, 2));
            }
        }));
    }, 'onyx');
    t.after(() => {
        relay.closeAllConnections();
        relay.close();
    });
    relay.listen(0, '127.0.0.1');
    await once(relay, 'listening');
    const response = await fetch('http://127.0.0.1:' + relay.address().port + '/speech', {
        method: 'POST', headers: { Authorization: 'Bearer ' + token },
        body: JSON.stringify({ text: 'Fixture.' }), signal: AbortSignal.timeout(3000)
    });
    const audio = response.body.getReader();
    assert.deepEqual((await audio.read()).value, Uint8Array.of(1, 2));
    upstream.enqueue(Uint8Array.of(3, 4));
    upstream.close();
    assert.deepEqual((await audio.read()).value, Uint8Array.of(3, 4));
    assert.equal((await audio.read()).done, true);
    assert.equal(relay.keepAliveTimeout, 30000);
});

test('Royal carries the heard-question display and native speaking mode through a streamed reply', async () => {
    const source = readFileSync(new URL('../../scripts/bootstrap/royal-coral-playback.js', import.meta.url), 'utf8');
    const writes = [];
    let respond, aborted, killed, enabled, released = 0;
    const request = Object.assign(new EventEmitter(), { abort() { aborted = true; }, end() {} });
    const player = Object.assign(new EventEmitter(), { kill(signal) { killed = signal; } });
    player.stdin = Object.assign(new EventEmitter(), {
        write(chunk) { writes.push(chunk.length); return true; }
    });
    const dependencies = {
        fs: {
            statSync() { if (!enabled) throw new Error('Missing token'); return { mtime: new Date() }; },
            readFileSync() { return token; }
        },
        http: {
            Agent: class { destroy() {} },
            request(_options, callback) { respond = callback; return request; }
        },
        child_process: { spawn() { return player; } }
    };
    const module = {};
    vm.runInNewContext(source, { module, require: name => dependencies[name], Buffer, setTimeout, clearTimeout });
    const mim = { mim_id: 'runtime-chat', mim_type: 'announcement', prompts: [{
        media: 'TTS', prompt: "<speak><es cat='neutral' filter='test' endNeutral='true'>Fixture.</es></speak>"
    }], gui: { type: 'Javascript', pause: false, data: JSON.stringify({
        viewConfig: { type: 'View', id: 'global_not_matched_text' },
        componentConfigs: [{ type: 'Label', text: '"What color is red?"' }]
    }) } };
    const views = {
        createView(_type, config) { return config; },
        changeView(options, done) { this.currentView = options.addView; done(); },
        forceEyeView() { this.currentView = null; }
    };
    const runtime = {
        expression: {
            async getAttentionMode() { return 'RELAXED'; },
            async pushAttentionMode(mode) {
                assert.equal(mode, 'SPEAKING');
                return { release() { released++; } };
            }
        },
        face: { views }
    };
    const log = { info() {} };
    assert.equal(module.exports.start(mim, log, runtime), null);
    enabled = true;
    assert.equal(module.exports.getPlainSpeech({ ...mim, gui: { ...mim.gui, pause: true } }), null);
    assert.equal(module.exports.getPlainSpeech(mim), 'Fixture.');
    const playback = module.exports.start(mim, log, runtime);
    const response = Object.assign(new EventEmitter(), {
        statusCode: 200, headers: { 'content-type': 'application/octet-stream' },
        pause() {}, resume() {}
    });
    respond(response);
    response.emit('data', Buffer.alloc(8192));
    assert.deepEqual(writes, []);
    response.emit('data', Buffer.alloc(8192));
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(writes, [16384]);
    assert.equal(views.currentView.viewConfig.id, 'global_not_matched_text');
    playback.stop(true);
    response.emit('data', Buffer.alloc(8192));
    assert.equal(await playback.result, 'wake-interrupted');
    assert.deepEqual(writes, [16384]);
    assert.equal(killed, 'SIGKILL');
    assert.ok(aborted);
    assert.equal(released, 1);
    assert.equal(views.currentView, null);
});

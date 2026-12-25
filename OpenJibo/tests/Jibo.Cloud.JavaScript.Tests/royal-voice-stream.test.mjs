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

test('Royal buffers startup PCM and cancels the stream and player on wake', async () => {
    const source = readFileSync(new URL('../../scripts/bootstrap/royal-coral-playback.js', import.meta.url), 'utf8');
    const writes = [];
    let respond, aborted, killed, enabled;
    const request = Object.assign(new EventEmitter(), { abort() { aborted = true; }, end() {} });
    const player = Object.assign(new EventEmitter(), { kill() { killed = true; } });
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
    }] };
    const log = { info() {} };
    assert.equal(module.exports.start(mim, log), null);
    enabled = true;
    const playback = module.exports.start(mim, log);
    const response = Object.assign(new EventEmitter(), {
        statusCode: 200, headers: { 'content-type': 'application/octet-stream' }
    });
    respond(response);
    response.emit('data', Buffer.alloc(8192));
    assert.deepEqual(writes, []);
    response.emit('data', Buffer.alloc(8192));
    assert.deepEqual(writes, [16384]);
    playback.stop(true);
    response.emit('data', Buffer.alloc(8192));
    assert.equal(await playback.result, 'wake-interrupted');
    assert.deepEqual(writes, [16384]);
    assert.ok(aborted && killed);
});

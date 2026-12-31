import assert from 'node:assert/strict';
import { EventEmitter, once } from 'node:events';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import createRelay from '../../scripts/bootstrap/royal-coral-relay.js';
import playbackModule from '../../scripts/bootstrap/royal-coral-playback.js';

const token = 'b'.repeat(64);

test('voice commands select only a configured voice during an authenticated session', async t => {
    const voices = [];
    const relay = createRelay('fixture', token, async (_url, options) => {
        voices.push(JSON.parse(options.body).voice);
        return new Response(Uint8Array.of(1, 2));
    }, 'griffin');
    t.after(() => { relay.closeAllConnections(); relay.close(); });
    relay.listen(0, '127.0.0.1');
    await once(relay, 'listening');
    const post = (path, payload, key = token) => fetch(
        'http://127.0.0.1:' + relay.address().port + path, {
            method: 'POST', headers: { Authorization: 'Bearer ' + key },
            body: JSON.stringify(payload)
        });
    assert.equal((await post('/speech', { text: 'Fixture.' })).status, 204);
    assert.equal((await post('/voice', { voice: 'onyx' }, 'wrong')).status, 404);
    assert.equal((await post('/voice', { voice: 'unknown' })).status, 400);
    for (const voice of ['coral', 'onyx', 'sage']) {
        assert.equal((await post('/voice', { voice })).status, 204);
        const response = await post('/speech', { text: 'Fixture.' });
        assert.deepEqual(new Uint8Array(await response.arrayBuffer()), Uint8Array.of(1, 2));
    }
    assert.equal((await post('/voice', { voice: 'griffin' })).status, 204);
    assert.equal((await post('/speech', { text: 'Fixture.' })).status, 204);
    assert.deepEqual(voices, ['coral', 'onyx', 'sage']);
});

test('the robot accepts focused switch phrases and ignores incidental mentions', () => {
    const target = text => playbackModule.voiceSwitchTarget({ asr: { text } });
    assert.equal(target('Switch voice to Onyx.'), 'onyx');
    assert.equal(target('Switch to Sage'), 'sage');
    assert.equal(target('Change your voice to Griffin'), 'griffin');
    assert.equal(target('Do you know how to switch to Onyx?'), null);
    assert.equal(target('Switch voice to Onyx and play music'), null);
});

test('voice selection tolerates a single stray word and preserves a following command', () => {
    const target = text => playbackModule.voiceSwitchTarget({ asr: { text } });
    assert.equal(target('switch voice to coral why'), 'coral');
    assert.equal(target(' Switch  voice to Griffin why. '), 'griffin');
    assert.equal(target('switch voice to sage um'), 'sage');
    assert.equal(target('switch voice to Coral. Why?'), null);
    assert.equal(target('switch voice to Coral why?'), null);
    assert.equal(target('switch voice to Coral and why'), null);
    assert.equal(target('switch voice to Coral why is the sky blue'), null);
    assert.equal(target('switch voice to Coral why am I too'), null);
    assert.equal(target('switch voice to Coral um then stop'), null);
    assert.equal(target('switch voice to Coral and tell me a riddle'), null);
});

test('the authored Christmas reply streams its words and can stop the silent Santa animation', async () => {
    const mim = { mim_id: 'NotHoliday', mim_type: 'announcement', prompts: [{
        prompt_id: 'NotHoliday_AN_44', media: 'TTS',
        prompt: "<speak><es cat='neutral' filter='!ssa-only, !sfx-only' endNeutral='true'>Thank you, <anim cat='emoji' filter='santa, !hf' layers='!audio'>Merry Christmas to you too.<break size='3.0'/>.</anim></es></speak>"
    }] };
    assert.equal(playbackModule.getPlainSpeech(mim), 'Thank you, Merry Christmas to you too.');
    assert.equal(playbackModule.getPlainSpeech({ ...mim, prompts: [{
        ...mim.prompts[0], prompt_id: 'OtherRoutine'
    }] }), null);
    const runtimeMim = { ...mim, mim_id: undefined, prompts: [{
        ...mim.prompts[0], prompt_id: 'RUNTIME_PROMPT'
    }] };
    const greeting = { asr: { text: 'merry christmas' }, nlu: { intent: 'seasonal_holiday_greeting' } };
    assert.equal(playbackModule.getPlainSpeech(runtimeMim, greeting), 'Merry Christmas to you too!');
    assert.equal(playbackModule.getPlainSpeech(runtimeMim, {
        ...greeting, asr: { text: 'Merry Christmas and tell me a riddle' }
    }), null);
    assert.equal(playbackModule.getPlainSpeech(runtimeMim, {
        ...greeting, nlu: { intent: 'knowledge_search' }
    }), null);
    assert.equal(playbackModule.getPlainSpeech({ ...runtimeMim, mim_type: 'question' }, greeting), null);

    let respond, animationStopped, killed, speechRequest, completeAnimation;
    const request = Object.assign(new EventEmitter(), { abort() {}, end(body) { speechRequest = JSON.parse(body); } });
    const player = Object.assign(new EventEmitter(), { kill(signal) { killed = signal; } });
    player.stdin = Object.assign(new EventEmitter(), { write() { return true; } });
    const dependencies = {
        fs: { statSync() { return { mtime: new Date() }; }, readFileSync() { return token; } },
        http: {
            Agent: class { destroy() {} },
            request(_options, callback) { respond = callback; return request; }
        },
        child_process: { spawn() { return player; } }
    };
    const source = readFileSync(new URL('../../scripts/bootstrap/royal-coral-playback.js', import.meta.url), 'utf8');
    const module = {};
    vm.runInNewContext(source, { module, require: name => dependencies[name], Buffer, setTimeout, clearTimeout });
    const events = new EventEmitter();
    const jibo = {
        expression: { getAttentionMode: () => 'OFF' },
        face: { eye: { CACHE_ID: 'eye-cache' } },
        animDB: { getAnimByName(name) {
            assert.equal(name, 'Emoji_Santa');
            return {
                meta: { hasAudio: false, layers: { Pixi: true } },
                async createFromConfig(config) {
                    assert.equal(config.cache, 'eye-cache');
                    assert.equal(config.mutes.AUDIO, false);
                    let started;
                    return {
                        instance: { events: { started: { on(callback) { started = callback; } } } },
                        play() {
                            return new Promise(resolve => { completeAnimation = resolve; started(); });
                        },
                        stop() { animationStopped = true; completeAnimation('CANCELLED'); }
                    };
                }
            };
        } }
    };
    const playback = module.exports.start(runtimeMim, { info: message => events.emit(message) }, jibo, greeting);
    assert.deepEqual(speechRequest, { text: 'Merry Christmas to you too!' });
    const response = Object.assign(new EventEmitter(), {
        statusCode: 200, headers: { 'content-type': 'application/octet-stream' }, resume() {}, pause() {}
    });
    const started = once(events, 'Royal Coral test: Santa animation started');
    respond(response);
    response.emit('data', Buffer.alloc(16384));
    await started;
    const stopped = once(events, 'Royal Coral test: Santa animation stopped');
    playback.stop(true);
    assert.equal(await playback.result, 'wake-interrupted');
    await stopped;
    assert.equal(killed, 'SIGKILL');
    assert.equal(animationStopped, true);
});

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

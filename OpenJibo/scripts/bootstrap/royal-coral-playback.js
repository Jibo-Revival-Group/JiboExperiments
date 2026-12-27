'use strict';

// Nimbus runs on Node 6. The credential stays in the workstation relay.
var fs = require('fs');
var http = require('http');
var spawn = require('child_process').spawn;
var tokenFile = '/run/openjibo-coral/token';
var testDurationMs = 10 * 60 * 1000;
var maxPcmBytes = 28 * 24000 * 2;
var startupPcmBytes = 16384;
var entities = { amp: '&', lt: '<', gt: '>', apos: "'", quot: '"' };
var santaAnimation = 'Emoji_Santa';

function isChristmasGreeting(listenResult) {
    if (!listenResult || !listenResult.asr) return false;
    var transcript = listenResult.asr.text;
    var nlu = listenResult.nlu;
    return nlu && nlu.intent === 'seasonal_holiday_greeting' &&
        typeof transcript === 'string' && /^(?:merry|happy)\s+christmas[.!?]*$/i.test(transcript.trim());
}

function speechFrom(mim, listenResult) {
    if (!mim || mim.mim_type !== 'announcement' ||
        !Array.isArray(mim.prompts) || mim.prompts.length !== 1) return { reason: 'mim' };
    var prompt = mim.prompts[0];
    if (!prompt || prompt.media !== 'TTS' || typeof prompt.prompt !== 'string') return { reason: 'media' };
    // Some turns reach Nimbus with generic runtime metadata. Use the resolved intent
    // and exact greeting to keep this opt-in response a single, visual announcement.
    if (isChristmasGreeting(listenResult) &&
        (prompt.prompt_id === 'RUNTIME_PROMPT' || prompt.prompt_id === 'HolidayResponse_AN_45')) {
        return { text: 'Merry Christmas to you too!', animation: santaAnimation };
    }
    if (mim.rule_name) return { reason: 'mim' };
    var christmas = /^(?:NotHoliday_AN_4[4-7]|HolidayResponse_AN_0[3-6])$/.test(prompt.prompt_id);
    if (mim.mim_id !== 'runtime-chat' && !christmas) return { reason: 'mim' };
    if (christmas && mim.gui) return { reason: 'display' };
    var match = /^<speak><es cat='neutral' filter='[^']*' endNeutral='true'>([\s\S]+)<\/es><\/speak>$/.exec(prompt.prompt);
    if (!match) return { reason: 'markup' };
    // These two Griffin presets carry prosody only. Authored effects still use native speech.
    var voiceMarkup = /^<style set='(?:enthusiastic|sheepish)'><duration stretch='(?:0\.88|1\.12)'><pitch mult='(?:1\.12|0\.92)'>([^<>]+)<\/pitch><\/duration><\/style>$/.exec(match[1]);
    var text = voiceMarkup ? voiceMarkup[1] : match[1];
    if (christmas) {
        // Support only the reviewed greeting's visual tags. AnimDB plays Santa directly.
        text = text.replace(/<anim cat='emoji' filter='(?:santa, !hf|\?\(santa,christmas-lights,christmas-tree\), !hf)' layers='!audio'\s*>|<\/anim>/g, '')
            .replace(/<break size='(?:\d+(?:\.\d+)?|\.\d+)'\s*\/>/g, ' ')
            .replace(/([.!?])\s*\.+(?=\s|$)/g, '$1');
    }
    if (/[<>]/.test(text)) return { reason: 'markup' };
    text = text.replace(/&(amp|lt|gt|apos|quot);/g, function (_, name) { return entities[name]; }).trim();
    if (!text || text.length > 480) return { reason: 'text-length' };

    var view;
    if (mim.gui) {
        if (mim.gui.type !== 'Javascript' || mim.gui.pause !== false) return { reason: 'display' };
        try {
            view = typeof mim.gui.data === 'string' ? JSON.parse(mim.gui.data) : mim.gui.data;
        } catch (error) {
            return { reason: 'display' };
        }
        if (!view || !view.viewConfig || view.viewConfig.id !== 'global_not_matched_text' ||
            view.viewConfig.type !== 'View' || !Array.isArray(view.componentConfigs) ||
            view.componentConfigs.length !== 1 || view.componentConfigs[0].type !== 'Label') {
            return { reason: 'display' };
        }
    }
    return { text: text, view: view, animation: christmas ? santaAnimation : null };
}

function getPlainSpeech(mim, listenResult) {
    return speechFrom(mim, listenResult).text || null;
}

function voiceSwitchTarget(listenResult) {
    var transcript = listenResult && listenResult.asr && listenResult.asr.text;
    if (typeof transcript !== 'string') return null;
    // Allow one observed stray word or hesitation at the end of an otherwise complete command.
    // A clause boundary, question mark after the stray word, or any further words stay with Nimbus.
    var command = /^(?:switch|change)(?: (?:your |the )?voice)? to ([a-z]{1,16})(?:[.!?]?| (?:why|uh|um)[.!]?)$/.exec(
        transcript.trim().toLowerCase().replace(/\s+/g, ' '));
    return command ? command[1] : null;
}

function switchVoice(voice, token, mim, log) {
    var resolve;
    var finished = false;
    var result = new Promise(function (settle) { resolve = settle; });
    var body = JSON.stringify({ voice: voice });
    var request = http.request({
        hostname: '127.0.0.1', port: 18785, path: '/voice', method: 'POST',
        headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json',
            'Content-Length': Buffer.byteLength(body) }
    }, function (response) {
        response.resume();
        if (finished) return;
        if (response.statusCode === 204) {
            mim.gui = null;
            mim.prompts[0].prompt = '<speak><es cat="neutral">Voice set to ' +
                voice.charAt(0).toUpperCase() + voice.slice(1) + '.</es></speak>';
            log.info('Royal voice command selected ' + voice);
        }
        finish('fallback');
    });
    var timeout = setTimeout(function () {
        finish('fallback');
        request.abort();
    }, 2000);

    function finish(status) {
        if (finished) return;
        finished = true;
        clearTimeout(timeout);
        resolve(status);
    }

    request.on('error', function () { finish('fallback'); });
    request.end(body);
    return {
        result: result,
        stop: function (wakeWord) {
            finish(wakeWord ? 'wake-interrupted' : 'stopped');
            request.abort();
        }
    };
}

function playSanta(jibo, name, log) {
    var playback;
    var cancelled = false;
    var ready = Promise.resolve().then(function () {
        if (cancelled) return;
        var asset = jibo.animDB.getAnimByName(name);
        if (!asset || asset.meta.hasAudio !== false || !asset.meta.layers.Pixi) {
            throw new Error('Silent Santa screen animation unavailable');
        }
        return asset.createFromConfig({ cache: jibo.face.eye.CACHE_ID, mutes: { AUDIO: false } });
    });
    return {
        done: ready.then(function (instance) {
            playback = instance;
            if (cancelled || !playback) return;
            playback.instance.events.started.on(function () {
                if (!cancelled) log.info('Royal Coral test: Santa animation started');
            });
            return playback.play().then(function (state) {
                if (!cancelled && state !== 'STOPPED') throw new Error('Santa playback ended with ' + state);
            });
        }),
        stop: function () {
            cancelled = true;
            return ready.then(function (instance) {
                if (instance) return instance.stop();
            });
        }
    };
}

function start(mim, log, jibo, listenResult) {
    var token;
    try {
        if (Date.now() - fs.statSync(tokenFile).mtime.getTime() >= testDurationMs) return null;
        token = fs.readFileSync(tokenFile, 'utf8').trim();
    } catch (error) {
        return null;
    }
    if (!/^[a-f0-9]{64}$/.test(token)) return null;
    var target = voiceSwitchTarget(listenResult);
    if (target && mim && mim.mim_type === 'announcement' && !mim.rule_name &&
        Array.isArray(mim.prompts) && mim.prompts.length === 1 && mim.prompts[0] &&
        mim.prompts[0].media === 'TTS') return switchVoice(target, token, mim, log);
    var speech = speechFrom(mim, listenResult);
    if (speech.reason) {
        log.info('Royal Coral test: ineligible ' + speech.reason);
        return null;
    }
    if (speech.view && !jibo) return null;
    if (speech.animation && !jibo) return null;

    var request;
    var agent = new http.Agent({ keepAlive: true });
    var player;
    var timer;
    var resolve;
    var finished = false;
    var attention;
    var attentionReady = !jibo;
    var signalAttentionReady;
    var activeView;
    var animation;
    var animationTimer;
    var audioDone = false;
    var animationDone = !speech.animation;
    var result = new Promise(function (settle) { resolve = settle; });
    function releaseAttention(handle) {
        if (handle) Promise.resolve().then(function () { return handle.release(); }).catch(function () {
            log.info('Royal Coral test: speaking attention release failed');
        });
    }
    function finish(status) {
        if (finished) return;
        finished = true;
        clearTimeout(timer);
        clearTimeout(animationTimer);
        agent.destroy();
        releaseAttention(attention);
        if (animation && !animationDone) {
            animation.stop().then(function () {
                log.info('Royal Coral test: Santa animation stopped');
            }, function () {
                log.info('Royal Coral test: Santa animation stop failed');
            });
        }
        if (activeView && jibo.face.views.currentView === activeView) {
            Promise.resolve().then(function () {
                if (jibo.face.views.currentView === activeView) jibo.face.views.forceEyeView();
            }).catch(function () { log.info('Royal Coral test: transcript display cleanup failed'); });
        }
        log.info('Royal Coral test: ' + status);
        resolve(status);
    }
    function fail(status) {
        if (finished) return;
        finish(status || (player ? 'playback-error' : 'fallback'));
        if (request) request.abort();
        if (player) player.kill('SIGKILL');
    }

    function finishWhenDone() {
        if (audioDone && animationDone) finish('played');
    }

    function requestSpeakingAttention() {
        Promise.resolve().then(function () {
            return jibo.expression.getAttentionMode();
        }).then(function (mode) {
            if (!finished && mode !== 'OFF') return jibo.expression.pushAttentionMode('SPEAKING');
        }).then(function (handle) {
            if (finished) return releaseAttention(handle);
            attention = handle;
            attentionReady = true;
            if (signalAttentionReady) signalAttentionReady();
        }).catch(function () { fail(); });
    }

    var body = JSON.stringify({ text: speech.text });
    request = http.request({
        hostname: '127.0.0.1', port: 18785, path: '/speech', method: 'POST', agent: agent,
        headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json',
            'Content-Length': Buffer.byteLength(body) }
    }, function (response) {
        if (finished) return;
        if (response.statusCode !== 200 ||
            response.headers['content-type'] !== 'application/octet-stream') return fail();
        if (jibo) requestSpeakingAttention();
        var bytes = 0;
        var complete = false;
        var startup = [];

        function playChunk(chunk) {
            var writable = player.stdin.write(chunk);
            if (!writable) {
                response.pause();
                player.stdin.once('drain', function () {
                    if (!finished) response.resume();
                });
            }
            return writable;
        }

        function startPlayer() {
            if (finished || player) return;
            if (!attentionReady) {
                response.pause();
                signalAttentionReady = startPlayer;
                return;
            }
            clearTimeout(timer);
            if (speech.view) {
                try {
                    var views = jibo.face.views;
                    activeView = views.createView('View', speech.view);
                    views.changeView({ addView: activeView }, function () {
                        if (finished && views.currentView === activeView) views.forceEyeView();
                    }, function () { log.info('Royal Coral test: transcript display unavailable'); });
                } catch (error) {
                    return fail();
                }
            }
            if (speech.animation) {
                animation = playSanta(jibo, speech.animation, log);
                animationTimer = setTimeout(function () {
                    if (finished || animationDone) return;
                    log.info('Royal Coral test: Santa animation timed out');
                    animation.stop().catch(function () {
                        log.info('Royal Coral test: Santa animation stop failed');
                    });
                    animationDone = true;
                    finishWhenDone();
                }, 5500);
                animation.done.then(function () {
                    clearTimeout(animationTimer);
                    if (finished || animationDone) return;
                    animationDone = true;
                    log.info('Royal Coral test: Santa animation completed');
                    finishWhenDone();
                }, function () {
                    clearTimeout(animationTimer);
                    if (finished || animationDone) return;
                    animationDone = true;
                    log.info('Royal Coral test: Santa animation failed');
                    finishWhenDone();
                });
            }
            player = spawn('/usr/bin/aplay', ['-q', '-D', 'TTSOut', '-t', 'raw',
                '-f', 'S16_LE', '-c', '1', '-r', '24000'], { stdio: ['pipe', 'ignore', 'ignore'] });
            player.on('error', function () { fail('fallback'); });
            player.stdin.on('error', function () { fail(); });
            player.on('close', function (code) {
                if (!complete || code !== 0) return fail();
                audioDone = true;
                finishWhenDone();
            });
            timer = setTimeout(function () { fail('playback-timeout'); }, 32000);
            log.info('Royal Coral test: playback started');
            var writable = playChunk(Buffer.concat(startup, bytes));
            startup = [];
            if (complete) player.stdin.end();
            else if (writable) response.resume();
        }

        response.on('aborted', function () { fail(); });
        response.on('error', function () { fail(); });
        response.on('data', function (chunk) {
            if (finished || !chunk.length) return;
            bytes += chunk.length;
            if (bytes > maxPcmBytes) return fail();
            if (player) {
                playChunk(chunk);
            } else {
                startup.push(chunk);
                if (bytes >= startupPcmBytes) startPlayer();
            }
        });
        response.on('end', function () {
            if (finished) return;
            if (!bytes || bytes % 2) return fail();
            complete = true;
            if (player) player.stdin.end();
            else startPlayer();
        });
    });
    request.on('error', function () { fail(); });
    timer = setTimeout(function () { fail(); }, 8500);
    request.end(body);

    return {
        result: result,
        stop: function (wakeWord) {
            finish(wakeWord ? 'wake-interrupted' : 'stopped');
            request.abort();
            if (player) player.kill('SIGKILL');
        }
    };
}

module.exports = { start: start, getPlainSpeech: getPlainSpeech, voiceSwitchTarget: voiceSwitchTarget };

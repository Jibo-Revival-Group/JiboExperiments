'use strict';

// Nimbus runs on Node 6. The credential stays in the workstation relay.
var fs = require('fs');
var http = require('http');
var spawn = require('child_process').spawn;
var tokenFile = '/run/openjibo-coral/token';
var testDurationMs = 10 * 60 * 1000;
var maxPcmBytes = 20 * 24000 * 2;
var startupPcmBytes = 16384;
var entities = { amp: '&', lt: '<', gt: '>', apos: "'", quot: '"' };

function getPlainSpeech(mim) {
    if (!mim || mim.mim_id !== 'runtime-chat' || mim.mim_type !== 'announcement' ||
        mim.gui || mim.rule_name || !Array.isArray(mim.prompts) || mim.prompts.length !== 1) return null;
    var prompt = mim.prompts[0];
    if (!prompt || prompt.media !== 'TTS' || typeof prompt.prompt !== 'string') return null;
    // Leave authored animations, tags, and multi-step routines on the native path.
    var match = /^<speak><es cat='neutral' filter='[^']*' endNeutral='true'>([^<>]+)<\/es><\/speak>$/.exec(prompt.prompt);
    if (!match) return null;
    var text = match[1].replace(/&(amp|lt|gt|apos|quot);/g, function (_, name) { return entities[name]; }).trim();
    return text.length > 0 && text.length <= 320 ? text : null;
}

function start(mim, log) {
    var token;
    try {
        if (Date.now() - fs.statSync(tokenFile).mtime.getTime() >= testDurationMs) return null;
        token = fs.readFileSync(tokenFile, 'utf8').trim();
    } catch (error) {
        return null;
    }
    if (!/^[a-f0-9]{64}$/.test(token)) return null;
    var text = getPlainSpeech(mim);
    if (!text) return null;

    var request;
    var agent = new http.Agent({ keepAlive: true });
    var player;
    var timer;
    var resolve;
    var finished = false;
    var result = new Promise(function (settle) { resolve = settle; });
    function finish(status) {
        if (finished) return;
        finished = true;
        clearTimeout(timer);
        agent.destroy();
        log.info('Royal Coral test: ' + status);
        resolve(status);
    }
    function fail(status) {
        if (finished) return;
        finish(status || (player ? 'playback-error' : 'fallback'));
        if (request) request.abort();
        if (player) player.kill();
    }

    var body = JSON.stringify({ text: text });
    request = http.request({
        hostname: '127.0.0.1', port: 18785, path: '/speech', method: 'POST', agent: agent,
        headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json',
            'Content-Length': Buffer.byteLength(body) }
    }, function (response) {
        if (finished) return;
        if (response.statusCode !== 200 ||
            response.headers['content-type'] !== 'application/octet-stream') return fail();
        var bytes = 0;
        var complete = false;
        var startup = [];

        function playChunk(chunk) {
            if (!player.stdin.write(chunk)) {
                response.pause();
                player.stdin.once('drain', function () {
                    if (!finished) response.resume();
                });
            }
        }

        function startPlayer() {
            clearTimeout(timer);
            player = spawn('/usr/bin/aplay', ['-q', '-D', 'TTSOut', '-t', 'raw',
                '-f', 'S16_LE', '-c', '1', '-r', '24000'], { stdio: ['pipe', 'ignore', 'ignore'] });
            player.on('error', function () { fail('fallback'); });
            player.stdin.on('error', function () { fail(); });
            player.on('close', function (code) {
                if (complete && code === 0) finish('played');
                else fail();
            });
            timer = setTimeout(function () { fail('playback-timeout'); }, 24000);
            log.info('Royal Coral test: playback started');
            playChunk(Buffer.concat(startup, bytes));
            startup = [];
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
            if (!player) startPlayer();
            player.stdin.end();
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
            if (player) player.kill();
        }
    };
}

module.exports = { start: start, getPlainSpeech: getPlainSpeech };

'use strict';

// Run on the workstation with Node 22+. Forward port 18785 over SSH to Royal.
const http = require('node:http');
const { timingSafeEqual } = require('node:crypto');
const { once } = require('node:events');
const { defaultVoice, testVoices } = require('./royal-voice-config.json');

const maxPcmBytes = 28 * 24000 * 2;
const testDurationMs = 10 * 60 * 1000;

function createRelay(key, token, synthesize = fetch, initialVoice = 'coral') {
    if (!key || !/^[a-f0-9]{64}$/.test(token)) {
        throw new Error('Set OPENAI_API_KEY and a random 32-byte hex ROYAL_CORAL_TOKEN.');
    }
    if (initialVoice !== defaultVoice && !Object.hasOwn(testVoices, initialVoice)) {
        throw new Error('Choose a configured voice.');
    }
    let activeVoice = initialVoice;
    const authorization = Buffer.from('Bearer ' + token);
    const expiresAt = Date.now() + testDurationMs;
    let requestsLeft = 8;
    let busy = false;

    const server = http.createServer(async (request, response) => {
        const received = Buffer.from(request.headers.authorization || '');
        const changeVoice = request.url === '/voice';
        if (request.method !== 'POST' || (!changeVoice && request.url !== '/speech') ||
            received.length !== authorization.length || !timingSafeEqual(received, authorization)) {
            response.writeHead(404).end();
            return;
        }
        if (Date.now() >= expiresAt || (!changeVoice && activeVoice !== defaultVoice && (requestsLeft === 0 || busy))) {
            response.writeHead(503).end();
            return;
        }
        if (!changeVoice && activeVoice === defaultVoice) {
            request.resume();
            response.writeHead(204).end();
            return;
        }
        const abort = new AbortController();
        response.on('close', () => abort.abort());
        let timeout = setTimeout(() => abort.abort(), 8000);
        const voice = activeVoice;
        if (!changeVoice) busy = true;
        try {
            const chunks = [];
            let size = 0;
            for await (const chunk of request) {
                size += chunk.length;
                if (size > 2048) {
                    response.writeHead(413).end();
                    return;
                }
                chunks.push(chunk);
            }
            const payload = JSON.parse(Buffer.concat(chunks).toString('utf8'));
            if (changeVoice) {
                const requested = payload?.voice;
                if (typeof requested !== 'string' || (requested !== defaultVoice && !Object.hasOwn(testVoices, requested))) {
                    response.writeHead(400).end();
                    return;
                }
                activeVoice = requested;
                response.writeHead(204).end();
                console.log('Royal voice switched to ' + activeVoice + '.');
                return;
            }
            const input = payload?.text;
            if (typeof input !== 'string' || !input.trim() || input.length > 480) {
                response.writeHead(400).end();
                return;
            }
            requestsLeft--;
            const { speed, instructions } = testVoices[voice];
            const start = Date.now();
            const audio = await synthesize('https://api.openai.com/v1/audio/speech', {
                method: 'POST',
                headers: { Authorization: 'Bearer ' + key, 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    model: 'gpt-4o-mini-tts', voice, input, response_format: 'pcm',
                    stream_format: 'audio', speed, instructions
                }),
                signal: abort.signal,
                redirect: 'error'
            });
            if (!audio.ok) {
                console.log('Royal ' + voice + ' request rejected by speech API. HTTP ' + audio.status);
                response.writeHead(502).end();
                return;
            }
            let bytes = 0;
            for await (const chunk of audio.body) {
                if (!chunk.length) continue;
                bytes += chunk.length;
                if (bytes > maxPcmBytes) throw new Error('PCM exceeds test limit.');
                if (!response.headersSent) {
                    clearTimeout(timeout);
                    timeout = setTimeout(() => abort.abort(), 30000);
                    response.writeHead(200, { 'Content-Type': 'application/octet-stream' });
                    console.log('Royal ' + voice + ' first PCM in ' + (Date.now() - start) + ' ms.');
                }
                if (!response.write(chunk)) await once(response, 'drain', { signal: abort.signal });
            }
            if (!bytes || bytes % 2) throw new Error('Incomplete PCM.');
            response.end();
            console.log('Royal ' + voice + ' finished streaming in ' + (Date.now() - start) + ' ms.');
        } catch {
            console.log('Royal ' + voice + ' request cancelled, timed out, or invalid.');
            if (!response.headersSent && !response.destroyed) response.writeHead(502).end();
            else if (!response.destroyed) response.destroy();
        } finally {
            clearTimeout(timeout);
            if (!changeVoice) busy = false;
        }
    });
    // Royal's old HTTP client can still be draining TCP data while ALSA catches up.
    server.keepAliveTimeout = 30000;
    return server;
}

if (require.main === module) {
    const relay = createRelay(process.env.OPENAI_API_KEY, process.env.ROYAL_CORAL_TOKEN, fetch, process.argv[2]);
    relay.requestTimeout = 6000;
    relay.listen(18785, '127.0.0.1', () => console.log('Royal Coral relay ready on localhost.'));
    setTimeout(() => relay.close(), testDurationMs).unref();
}
module.exports = createRelay;

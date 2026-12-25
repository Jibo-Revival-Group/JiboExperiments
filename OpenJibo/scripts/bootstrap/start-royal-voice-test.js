'use strict';

const { randomBytes } = require('node:crypto');
const { spawn } = require('node:child_process');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { createInterface } = require('node:readline');
const createRelay = require('./royal-coral-relay');

const [target, voice = 'coral'] = process.argv.slice(2);
if (!target || !/^(?:[a-z0-9_][a-z0-9_-]*@)?[a-z0-9][a-z0-9.-]*$/i.test(target) ||
    !['coral', 'onyx'].includes(voice)) {
    console.error('Usage: node start-royal-voice-test.js <SSH alias or user@host> [coral|onyx]');
    process.exit(1);
}

const token = randomBytes(32).toString('hex');
const relay = createRelay(process.env.OPENAI_API_KEY, token, fetch, voice);
delete process.env.OPENAI_API_KEY;
const helper = readFileSync(join(__dirname, 'royal-coral-playback.js'), 'utf8');
const robotSession = `
set -eu
umask 077
test "$(id -u)" = 0
grep -Fq 'OpenJibo Royal Coral test' /opt/jibo/Jibo/Skills/@be/be/node_modules/@be/nimbus/index.js
dir=/run/openjibo-coral
test ! -L "$dir"
mkdir -p "$dir"
cd "$dir"
test ! -e token
gid=$(id -g jibo-skill)
chgrp "$gid" .
chmod 0710 .
next_token=token.$$
next_helper=playback.$$.js
enabled=0
watch=
cleanup() {
    rm -f "$next_token" "$next_helper"
    if [ "$enabled" = 1 ]; then rm -f token; fi
    if [ -n "$watch" ]; then kill "$watch" 2>/dev/null || true; fi
}
trap cleanup EXIT
trap 'exit 0' HUP INT TERM
set -C
IFS= read -r token_value
printf '%s\\n' "$token_value" > "$next_token"
cat > "$next_helper"
node --check "$next_helper"
chgrp "$gid" "$next_helper" "$next_token"
chmod 0640 "$next_helper" "$next_token"
node -e 'var r=require("http").get("http://127.0.0.1:18785/speech", function(res) { res.resume(); if(res.statusCode!==404) process.exitCode=1; }); r.setTimeout(3000,function(){r.abort();}); r.on("error",function(){process.exitCode=1;});'
mv "$next_helper" royal-coral-playback.js
tail -n 0 -f /var/log/messages &
watch=$!
kill -0 "$watch"
ln "$next_token" token
enabled=1
printf 'OPENJIBO_VOICE_READY\\n'
sleep 595 &
wait "$!"
`;

relay.requestTimeout = 6000;
relay.listen(18785, '127.0.0.1', () => {
    const tunnel = spawn('ssh', [
        '-T', '-o', 'BatchMode=yes', '-o', 'StrictHostKeyChecking=yes',
        '-o', 'ExitOnForwardFailure=yes', '-o', 'ServerAliveInterval=15',
        '-R', '127.0.0.1:18785:127.0.0.1:18785', target, robotSession
    ], { stdio: ['pipe', 'pipe', 'inherit'] });
    const timer = setTimeout(() => tunnel.kill(), 600000);
    const stop = () => tunnel.kill();
    process.once('SIGINT', stop);
    process.once('SIGTERM', stop);
    tunnel.stdin.on('error', error => { if (error.code !== 'EPIPE') console.error(error.code); });
    tunnel.stdin.end(token + '\n' + helper);
    createInterface({ input: tunnel.stdout }).on('line', line => {
        if (line === 'OPENJIBO_VOICE_READY') {
            console.log(voice + ' is enabled temporarily. Its speech is AI-generated.');
        }
        const event = line.match(/Royal Coral test: (playback started|played|wake-interrupted|stopped|fallback|unavailable|playback-error|playback-timeout)/);
        if (event) console.log(voice + ': ' + event[1]);
    });
    tunnel.on('error', error => { console.error('SSH failed: ' + error.code); process.exitCode = 1; });
    tunnel.on('close', code => {
        clearTimeout(timer);
        process.removeListener('SIGINT', stop);
        process.removeListener('SIGTERM', stop);
        relay.closeAllConnections();
        relay.close();
        if (code) process.exitCode = code;
        console.log('Voice test session closed. Griffin is the default.');
    });
});

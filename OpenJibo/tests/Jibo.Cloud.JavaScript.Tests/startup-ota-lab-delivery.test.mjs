import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { existsSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { downloadStartupLabPackage } from '../../scripts/bootstrap/startup-ota-lab-download.mjs';
import { createStartupLabDelivery, initializeStartupLabDeliveryState } from '../../scripts/bootstrap/startup-ota-lab-delivery.mjs';

const now = 1800000000000;
const device = {
    optedIn: true, converted: true, profile: 'ssm-3.8.3-int-developer',
    installedVersion: '0.3.0', confirmedSequence: 0,
};
const keys = generateKeyPairSync('ed25519');

function signedRelease(sequence, expiresAtMs = now + 60000) {
    const packageBytes = Buffer.from('detached Startup fixture');
    const metadata = Buffer.from(JSON.stringify({
        schema: 'openjibo.startup-ota-lab-offer.v1', channel: 'lab',
        profile: device.profile, component: 'openjibo-startup', fromVersion: '0.3.0', toVersion: '0.3.1',
        sequence, expiresAtMs, sizeBytes: packageBytes.length,
        sha256: createHash('sha256').update(packageBytes).digest('hex'),
    }));
    return { metadata, packageBytes, signature: sign(null, metadata, keys.privateKey), publicKey: keys.publicKey };
}

function localDeliveryFixture(t) {
    const directory = mkdtempSync(join(tmpdir(), 'openjibo-ota-delivery-state-'));
    const handles = [];
    t.after(() => {
        for (const delivery of handles) delivery.close();
        rmSync(directory, { recursive: true, force: true });
    });
    const databasePath = join(directory, 'delivery.sqlite');
    return {
        databasePath,
        open(offer) {
            const delivery = createStartupLabDelivery({ ...offer, databasePath, now: () => now });
            handles.push(delivery);
            return delivery;
        }
    };
}

const request = { method: 'GET', path: '/lab/startup/offer.json' };

test('a withdrawn delivery stays withheld across existing workers and reopen', (t) => {
    const fixture = localDeliveryFixture(t);
    const offer = signedRelease(7);
    assert.throws(() => fixture.open(offer), /Initialize the Startup lab delivery state/);
    initializeStartupLabDeliveryState(fixture.databasePath);
    const first = fixture.open(offer);
    const peer = fixture.open(offer);
    assert.equal(first.respond(request, device).status, 200);
    assert.equal(peer.respond(request, device).status, 200);
    assert.equal(first.withdraw(), true);
    assert.equal(peer.withdraw(), false);
    assert.equal(peer.respond(request, device).status, 404);
    assert.equal(peer.respond({ ...request, path: '/lab/startup/offer.sig' }, device).status, 404);
    const digest = JSON.parse(offer.metadata).sha256;
    assert.equal(peer.respond({ ...request, path: '/lab/startup/packages/' + digest, range: 'bytes=0-1' }, device).status, 404);

    first.close();
    peer.close();
    assert.throws(() => initializeStartupLabDeliveryState(fixture.databasePath), { code: 'EEXIST' });
    const reopened = fixture.open(offer);
    assert.equal(reopened.respond(request, device).status, 404);
    assert.equal(fixture.open(signedRelease(7, now + 90000)).respond(request, device).status, 404);
    assert.equal(fixture.open(signedRelease(6)).respond(request, device).status, 404);
    assert.equal(fixture.open(signedRelease(8)).respond(request, device).status, 200);
});

test('only a newer verified offer supersedes the active delivery', (t) => {
    const fixture = localDeliveryFixture(t);
    initializeStartupLabDeliveryState(fixture.databasePath);
    const active = fixture.open(signedRelease(7));
    assert.equal(fixture.open(signedRelease(8, now)).respond(request, device).status, 404);
    const tampered = signedRelease(9);
    tampered.signature[0] ^= 1;
    assert.throws(() => fixture.open(tampered), /Invalid Startup lab delivery/);
    assert.equal(fixture.open(signedRelease(7, now + 10000)).respond(request, device).status, 404);
    assert.equal(active.respond(request, device).status, 200);

    const next = fixture.open(signedRelease(8));
    assert.equal(active.respond(request, device).status, 404);
    assert.equal(active.withdraw(), false);
    assert.equal(next.respond(request, device).status, 200);
    assert.equal(fixture.open(signedRelease(7)).respond(request, device).status, 404);
});

function downloadFixture() {
    const release = signedRelease(7);
    const { sha256, sizeBytes } = JSON.parse(release.metadata);
    return {
        ...release, device, now: () => now, sha256, sizeBytes,
        partial: { sha256, bytes: release.packageBytes.subarray(0, 3) },
    };
}

function archiveResponse(fixture, { body = fixture.packageBytes, status = 200, headers = {} } = {}) {
    return new Response(body, {
        status,
        headers: { ETag: '"' + fixture.sha256 + '"', 'Content-Length': fixture.sizeBytes, ...headers },
    });
}

test('a transport that ignores cancellation cannot hang the header deadline', { timeout: 2500 }, async () => {
    const fixture = downloadFixture();
    let signal;
    let provideResponse;
    let noteCancelled;
    const cancelled = new Promise((resolve) => { noteCancelled = resolve; });
    await assert.rejects(downloadStartupLabPackage({
        ...fixture, timeoutMs: 60,
        request(_, options) {
            signal = options.signal;
            return new Promise((resolve) => { provideResponse = resolve; });
        },
    }), /download timed out/);
    assert.equal(signal.aborted, true);
    provideResponse(archiveResponse(fixture, {
        body: new ReadableStream({ cancel() { noteCancelled(); } }),
    }));
    await cancelled;
});

test('a stalled body times out even if cancellation never resolves, and the prefix can resume',
    { timeout: 2500 }, async (t) => {
        const fixture = downloadFixture();
        const directory = mkdtempSync(join(tmpdir(), 'startup-timeout-'));
        t.after(() => rmSync(directory, { recursive: true, force: true }));
        const prefix = fixture.packageBytes.subarray(0, 5);
        let signal;
        let cancelled = false;
        const stalled = new ReadableStream({
            start(controller) { controller.enqueue(prefix); },
            pull() { return new Promise(() => {}); },
            cancel() { cancelled = true; return new Promise(() => {}); },
        });
        await assert.rejects(downloadStartupLabPackage({
            ...fixture, partial: undefined, cacheDirectory: directory, timeoutMs: 100,
            request(_, options) {
                signal = options.signal;
                return archiveResponse(fixture, { body: stalled });
            },
        }), /download timed out/);
        assert.equal(signal.aborted, true);
        assert.equal(cancelled, true);
        const remainder = fixture.packageBytes.subarray(prefix.length);
        const resumed = await downloadStartupLabPackage({
            ...fixture, partial: undefined, cacheDirectory: directory,
            request(_, { headers }) {
                assert.equal(headers.Range, 'bytes=5-');
                return archiveResponse(fixture, {
                    body: remainder, status: 206,
                    headers: {
                        'Content-Range': 'bytes 5-' + (fixture.sizeBytes - 1) + '/' + fixture.sizeBytes,
                        'Content-Length': remainder.length,
                    },
                });
            },
        });
        assert.deepEqual(resumed.packageBytes, fixture.packageBytes);
    });

test('a complete response replaces a cached prefix; a different digest starts from zero', async () => {
    const fixture = downloadFixture();
    const corruptPrefix = { ...fixture.partial, bytes: Buffer.from('bad') };
    const replacement = await downloadStartupLabPackage({
        ...fixture, partial: corruptPrefix,
        request(_, { headers }) {
            assert.equal(headers.Range, 'bytes=3-');
            return archiveResponse(fixture);
        },
    });
    assert.deepEqual(replacement.packageBytes, fixture.packageBytes);

    const fresh = await downloadStartupLabPackage({
        ...fixture, partial: { ...corruptPrefix, sha256: '0'.repeat(64) },
        request(_, { headers }) {
            assert.deepEqual(headers, {});
            return archiveResponse(fixture);
        },
    });
    assert.deepEqual(fresh.packageBytes, fixture.packageBytes);
});

test('a resumed response must match the signed digest, range and final archive bytes', async () => {
    const fixture = downloadFixture();
    const remainder = fixture.packageBytes.subarray(3);
    const validHeaders = { 'Content-Range': 'bytes 3-' + (fixture.sizeBytes - 1) + '/' + fixture.sizeBytes,
        'Content-Length': remainder.length };
    for (const [changes, expected] of [
        [{ headers: { 'Content-Range': 'bytes 4-20/21' } }, /response does not match/],
        [{ headers: { ETag: '"wrong"' } }, /response does not match/],
        [{ headers: { 'Content-Encoding': 'gzip' } }, /response does not match/],
        [{ body: remainder.subarray(1) }, /ended early/],
        [{ body: Buffer.concat([remainder, Buffer.from('extra')]) }, /exceeds signed size/],
        [{ body: Buffer.alloc(remainder.length) }, /package-mismatch/],
    ]) {
        await assert.rejects(downloadStartupLabPackage({
            ...fixture,
            request: () => archiveResponse(fixture, {
                body: changes.body ?? remainder, status: 206, headers: { ...validHeaders, ...changes.headers },
            }),
        }), expected);
    }
});

test('invalid offers never reach the transport and mid-transfer expiry prevents handoff', async () => {
    const fixture = downloadFixture();
    await assert.rejects(downloadStartupLabPackage({
        ...fixture, signature: Buffer.alloc(64),
        request: () => assert.fail('unverified metadata reached transport'),
    }), /unverified-metadata/);
    let clock = now;
    await assert.rejects(downloadStartupLabPackage({
        ...fixture, now: () => clock,
        request() {
            clock += 60000;
            return archiveResponse(fixture);
        },
    }), /expired-or-stale/);
});

test('the next process resumes the prefix saved before the download process exited', async (t) => {
    const cacheDirectory = mkdtempSync(join(tmpdir(), 'openjibo-ota-checkpoint-'));
    t.after(() => rmSync(cacheDirectory, { recursive: true, force: true }));
    const fixture = downloadFixture();
    const { metadata, signature, publicKey, packageBytes, sha256, sizeBytes } = fixture;
    const client = new URL('../../scripts/bootstrap/startup-ota-lab-download.mjs', import.meta.url);
    const script = [
        'import { downloadStartupLabPackage } from ' + JSON.stringify(client.href),
        'import { readFileSync } from "node:fs"',
        'import { createPublicKey } from "node:crypto"',
        'const data = JSON.parse(readFileSync(0, "utf8"))',
        'let first = true',
        'const body = new ReadableStream({ pull(controller) {',
        '    if (!first) process.exit(17)',
        '    first = false',
        '    controller.enqueue(Buffer.from(data.prefix, "hex"))',
        '} }, { highWaterMark: 0 })',
        'await downloadStartupLabPackage({',
        '    metadata: Buffer.from(data.metadata, "hex"), signature: Buffer.from(data.signature, "hex"),',
        '    publicKey: createPublicKey(data.publicKey), device: data.device, now: () => data.now,',
        '    cacheDirectory: data.directory, request: () => new Response(body, { headers: data.headers }),',
        '})',
    ].join('\n');
    const prefixSize = 3;
    const stopped = spawnSync(process.execPath, ['--input-type=module', '-e', script], {
        input: JSON.stringify({
            directory: cacheDirectory, metadata: metadata.toString('hex'), signature: signature.toString('hex'),
            publicKey: publicKey.export({ type: 'spki', format: 'pem' }), device, now,
            prefix: packageBytes.subarray(0, prefixSize).toString('hex'),
            headers: { ETag: '"' + sha256 + '"', 'Content-Length': sizeBytes },
        }), encoding: 'utf8', timeout: 15_000,
    });
    assert.equal(stopped.status, 17, stopped.error?.message ?? stopped.stderr);

    const resumed = await downloadStartupLabPackage({
        ...fixture, partial: undefined, cacheDirectory,
        request(_, { headers }) {
            assert.equal(headers.Range, 'bytes=' + prefixSize + '-');
            assert.equal(headers['If-Range'], '"' + sha256 + '"');
            return archiveResponse(fixture, { body: packageBytes.subarray(prefixSize), status: 206, headers: {
                'Content-Length': sizeBytes - prefixSize,
                'Content-Range': 'bytes ' + prefixSize + '-' + (sizeBytes - 1) + '/' + sizeBytes,
            } });
        },
    });
    assert.deepEqual(resumed.packageBytes, packageBytes);
    assert.equal(existsSync(join(cacheDirectory, 'startup-download.partial')), false);
});

test('untrusted saved bytes cannot stage and the following request starts without the bad prefix', async (t) => {
    const cacheDirectory = mkdtempSync(join(tmpdir(), 'openjibo-ota-corrupt-prefix-'));
    t.after(() => rmSync(cacheDirectory, { recursive: true, force: true }));
    const fixture = downloadFixture();
    const { packageBytes, sha256, sizeBytes } = fixture;
    const checkpoint = join(cacheDirectory, 'startup-download.partial');
    writeFileSync(checkpoint, sha256 + 'bad', { flag: 'wx', mode: 0o600 });
    await assert.rejects(downloadStartupLabPackage({
        ...fixture, partial: undefined, cacheDirectory,
        request: () => archiveResponse(fixture, { body: packageBytes.subarray(3), status: 206, headers: {
            'Content-Length': sizeBytes - 3, 'Content-Range': 'bytes 3-' + (sizeBytes - 1) + '/' + sizeBytes,
        } }),
    }), /package-mismatch/);
    assert.equal(existsSync(checkpoint), false);

    const whole = await downloadStartupLabPackage({
        ...fixture, partial: undefined, cacheDirectory,
        request(_, { headers }) {
            assert.deepEqual(headers, {});
            return archiveResponse(fixture);
        },
    });
    assert.deepEqual(whole.packageBytes, packageBytes);
});

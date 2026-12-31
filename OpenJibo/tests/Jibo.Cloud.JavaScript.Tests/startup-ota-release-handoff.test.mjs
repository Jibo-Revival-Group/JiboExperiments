import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { cpSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { once } from 'node:events';
import { createServer } from 'node:http';
import test from 'node:test';
import { createStartupLabDelivery, initializeStartupLabDeliveryState } from '../../scripts/bootstrap/startup-ota-lab-delivery.mjs';
import { downloadStartupLabPackage } from '../../scripts/bootstrap/startup-ota-lab-download.mjs';
import { runStartupLabBoot, startupLabInstaller } from '../../scripts/bootstrap/startup-ota-lab-installer.mjs';
import { openStartupLabStore } from '../../scripts/bootstrap/startup-ota-lab-store.mjs';
import { selectStartup, systemManager } from './openjibo-ssm.fixture.mjs';

const pathFromHere = (path) => fileURLToPath(new URL(path, import.meta.url));
const sha256 = (bytes) => createHash('sha256').update(bytes).digest('hex');

async function downloadFromLoopback(release, sequence, expiresAtMs, databasePath) {
    const root = '/lab/startup';
    const packagePath = root + '/packages/' + sha256(release.packageBytes);
    const etag = '"' + sha256(release.packageBytes) + '"';
    const length = release.packageBytes.length;
    const split = Math.floor(length / 2);
    const enrolled = {
        optedIn: true, converted: true, profile: 'ssm-3.8.3-int-developer',
        installedVersion: '0.3.0', confirmedSequence: sequence - 1,
    };
    assert.equal(createStartupLabDelivery().respond({ method: 'GET', path: root + '/offer.json' }, enrolled).status, 404);
    const badPackage = Buffer.from(release.packageBytes);
    badPackage[0] ^= 1;
    assert.throws(() => createStartupLabDelivery({ ...release, packageBytes: badPackage }), /Invalid Startup lab delivery/);
    assert.throws(() => createStartupLabDelivery({ ...release, publicKey: generateKeyPairSync('ed25519').publicKey }),
        /Invalid Startup lab delivery/);

    let device;
    let nowMs = expiresAtMs - 1000;
    initializeStartupLabDeliveryState(databasePath);
    const delivery = createStartupLabDelivery({ ...release, databasePath, now: () => nowMs });
    const server = createServer((request, response) => {
        const result = delivery.respond({
            method: request.method, path: request.url, range: request.headers.range, ifRange: request.headers['if-range'],
        }, device);
        response.writeHead(result.status, result.headers);
        response.end(result.body);
    });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    const origin = 'http://127.0.0.1:' + server.address().port;
    const get = (path, options) => fetch(origin + path, options);
    async function assertWithheld(path) {
        const response = await get(path);
        assert.equal(response.status, 404);
        assert.equal(await response.text(), '');
    }
    try {
        for (const state of [undefined, { ...enrolled, optedIn: false },
            { ...enrolled, converted: false }, { ...enrolled, profile: 'other' },
            { ...enrolled, installedVersion: '0.3.1' }, { ...enrolled, confirmedSequence: sequence }]) {
            device = state;
            await assertWithheld(root + '/offer.json');
            await assertWithheld(root + '/offer.sig');
            await assertWithheld(packagePath);
        }
        device = enrolled;
        await assertWithheld(root + '/packages/' + '0'.repeat(64));

        const metadataResponse = await get(root + '/offer.json');
        assert.equal(metadataResponse.status, 200);
        const metadata = Buffer.from(await metadataResponse.arrayBuffer());
        const signatureResponse = await get(root + '/offer.sig');
        assert.equal(signatureResponse.status, 200);
        const signature = Buffer.from(await signatureResponse.arrayBuffer());
        assert.deepEqual({ metadata, signature }, { metadata: release.metadata, signature: release.signature });

        const head = await get(packagePath, { method: 'HEAD', headers: { Range: 'bytes=0-0' } });
        assert.equal(head.status, 200);
        assert.equal(head.headers.get('etag'), etag);
        assert.equal(head.headers.get('content-length'), String(length));
        assert.equal(await head.text(), '');

        const first = await get(packagePath, { headers: { Range: 'bytes=0-' + (split - 1) } });
        assert.equal(first.status, 206);
        assert.equal(first.headers.get('etag'), etag);
        assert.equal(first.headers.get('content-range'), 'bytes 0-' + (split - 1) + '/' + length);
        const prefix = await first.arrayBuffer();
        const download = { metadata, signature, publicKey: release.publicKey, device: enrolled,
            now: () => nowMs, cacheDirectory: dirname(databasePath) };
        await assert.rejects(downloadStartupLabPackage({
            ...download,
            request: () => new Response(prefix, { headers: { ETag: etag, 'Content-Length': length } }),
        }), /download ended early/);
        const verified = await downloadStartupLabPackage({
            ...download,
            request(path, options) {
                assert.equal(path, packagePath);
                assert.equal(options.headers.Range, 'bytes=' + split + '-');
                assert.equal(options.headers['If-Range'], etag);
                return get(path, options);
            },
        });
        const { packageBytes } = verified;
        assert.deepEqual(packageBytes, release.packageBytes);

        const suffix = await get(packagePath, { headers: { Range: 'bytes=-8' } });
        assert.equal(suffix.status, 206);
        assert.deepEqual(Buffer.from(await suffix.arrayBuffer()), packageBytes.subarray(-8));

        for (const headers of [
            { Range: 'bytes=20-', 'If-Range': '"stale"' },
            { Range: 'bytes=20-', 'If-Range': 'W/' + etag },
            { Range: 'bytes=0-1,3-4' },
        ]) {
            const whole = await get(packagePath, { headers });
            assert.equal(whole.status, 200);
            assert.equal(whole.headers.get('content-range'), null);
            assert.deepEqual(Buffer.from(await whole.arrayBuffer()), packageBytes);
        }

        for (const range of ['bytes=' + length + '-', 'bytes=900719925474099300-', 'bytes=-0']) {
            const refused = await get(packagePath, { headers: { Range: range } });
            assert.equal(refused.status, 416);
            assert.equal(refused.headers.get('content-range'), 'bytes */' + length);
            assert.equal(await refused.text(), '');
        }

        nowMs = expiresAtMs;
        await assertWithheld(root + '/offer.json');
        await assertWithheld(packagePath);
        nowMs -= 1000;
        assert.equal(delivery.withdraw(), true);
        await assertWithheld(root + '/offer.json');
        await assertWithheld(root + '/offer.sig');
        await assertWithheld(packagePath);
        return { metadata, signature, packageBytes };
    } finally {
        try {
            await new Promise((resolve, reject) => server.close(error => error ? reject(error) : resolve()));
        } finally {
            delivery.close();
        }
    }
}

test('carries the signed Startup bundle through resumed delivery, detached boot and rollback', async (t) => {
    const work = mkdtempSync(join(realpathSync.native(tmpdir()), 'openjibo-ota-handoff-'));
    t.after(() => rmSync(work, { recursive: true, force: true }));
    const checkout = pathFromHere('../../../');
    const revision = execFileSync('git', ['rev-parse', 'HEAD'], { cwd: checkout, encoding: 'utf8' }).trim();
    const python = process.env.PYTHON || (process.platform === 'win32' ? 'python' : 'python3');
    const builder = pathFromHere('../../scripts/bootstrap/build-startup-ota-lab.py');
    const checker = pathFromHere('../../scripts/bootstrap/check-startup-ota-signing-request.mjs');
    const options = { encoding: 'utf8', timeout: 20_000 };
    const bundle = join(work, 'Startup lab.zip');
    const source = join(work, 'Sender request');
    const transferred = join(work, 'Signer copy');
    const sequence = 17;
    const expiresAtMs = Date.now() + 3_600_000;
    execFileSync(python, ['-I', '-B', builder, bundle], options);
    const request = JSON.parse(execFileSync(python, ['-I', '-B', builder, bundle,
        '--verify-source', revision, '--prepare-offer', source,
        '--sequence', String(sequence), '--expires-at-ms', String(expiresAtMs)], options));
    assert.equal(request.sourceVerification.sourceRevision, revision);
    assert.equal(request.sourceVerification.bundleSha256, sha256(readFileSync(bundle)));
    cpSync(source, transferred, { recursive: true });
    const check = (...flags) => JSON.parse(execFileSync(process.execPath,
        [checker, transferred, request.requestSha256, ...flags], options));
    assert.equal(request.requestSha256, sha256(readFileSync(join(source, 'signing-request.json'))));
    const unsigned = check();
    assert.equal(unsigned.requestIntegrityVerified, true);
    assert.equal(unsigned.readyToDistribute, false);

    const offer = readFileSync(join(transferred, request.unsignedOfferFile));
    const candidate = readFileSync(join(transferred, request.candidateFile));
    const { privateKey, publicKey } = generateKeyPairSync('ed25519');
    const der = publicKey.export({ format: 'der', type: 'spki' });
    const signature = sign(null, offer, privateKey);
    const signaturePath = join(work, 'Returned offer.sig');
    const keyPath = join(work, 'Fixture publisher.der');
    writeFileSync(signaturePath, signature);
    writeFileSync(keyPath, der);
    const wrongPin = '0'.repeat(64);
    assert.throws(() => check('--signature', signaturePath, '--publisher-key', keyPath,
        '--publisher-key-sha256', wrongPin), { status: 2 });
    const signed = check('--signature', signaturePath, '--publisher-key', keyPath, '--publisher-key-sha256', sha256(der));
    assert.deepEqual(signed, {
        ...unsigned, publisherSignatureVerified: true, publisherKeySha256: sha256(der), signatureSha256: sha256(signature),
    });

    const baseline = execFileSync(python, ['-I', '-B', '-c', `
from sys import argv, stdout
from zipfile import ZipFile
with ZipFile(argv[1]) as lab:
    stdout.buffer.write(lab.read("openjibo-startup-0.3.0.zip"))
`, bundle], { timeout: 20_000 });
    const root = join(work, 'Detached boot lab');
    mkdirSync(root);
    const store = openStartupLabStore({
        databasePath: join(root, 'trial.sqlite'), baselinePackage: baseline, baselineSha256: sha256(baseline),
        publicKey, profile: 'ssm-3.8.3-int-developer',
    });
    try {
        const installer = startupLabInstaller({ store, root, python });
        const conditions = { optedIn: true, converted: true, nowMs: Date.now() };
        const baselineInstall = installer.beginBoot(conditions).installation;
        const baselineScreen = readFileSync(join(root, baselineInstall.relativeDirectory, 'index.html'));
        const update = await downloadFromLoopback({ metadata: offer, signature, packageBytes: candidate, publicKey },
            sequence, expiresAtMs, join(work, 'delivery.sqlite'));
        assert.equal(store.stage(update, conditions).accepted, true);
        const promoted = await runStartupLabBoot({
            installer, root, conditions,
            observe(expected) {
                const manager = systemManager([], { packageDirectories: () => [expected.loadedDirectory] });
                manager.request('POST', '/skill/refresh');
                assert.equal(selectStartup(manager, { startSkill: 'openjibo-startup', singleSkill: true }), true);
                manager.acceptInitDone(manager.openSkillSocket());
                return { bootId: expected.bootId, launchId: expected.launchId, ...manager.observeSkill() };
            },
        });
        assert.deepEqual(promoted, { accepted: true, confirmedSequence: sequence, bootVerified: true });
        assert.equal(sha256(store.selectedPackage().bytes), signed.candidateSha256);
        const restored = installer.restoreBaseline();
        assert.equal(restored.baselineRestored, true);
        assert.deepEqual(restored.installation, baselineInstall);
        assert.deepEqual(readFileSync(join(root, baselineInstall.relativeDirectory, 'index.html')), baselineScreen);
        assert.deepEqual(store.selectedPackage(), { bytes: baseline, version: '0.3.0' });
        assert.equal(store.stage(update, conditions).reason, 'expired-or-stale');
    } finally {
        store.close();
    }
});

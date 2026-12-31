import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { mkdtempSync, rmdirSync, unlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import {
    planConversionStartupOta, prepareConversionStartupDelegation, prepareConversionStartupPacket,
    verifyConversionStartupDelegation,
} from '../../scripts/bootstrap/plan-conversion-startup-ota.mjs';
import { materializeDetachedStartupFiles } from '../../scripts/bootstrap/prepare-stock-startup-ota.mjs';

const sha = bytes => createHash('sha256').update(bytes).digest('hex');
const json = object => Buffer.from(JSON.stringify(object));
const nowMs = 1800000000000;
const fingerprint = sha('fixture inventory');
const publisher = generateKeyPairSync('ed25519');
const publisherDer = publisher.publicKey.export({ type: 'spki', format: 'der' });
const profile = 'ssm-3.8.3-int-developer';

function inputs({ plan = {}, state = {}, offer = {}, packageBytes = Buffer.from('detached Startup fixture') } = {}) {
    const conversionPlan = json({
        schema: 'openjibo.conversion-preparation-plan.v1',
        releaseFamily: 'oobe',
        deviceFingerprintSha256: fingerprint,
        suppliedPreparationFieldsComplete: true,
        preparationBlockers: [],
        readyForApply: false,
        deviceWritesPerformed: false,
        networkRequestsPerformed: false,
        ...plan,
    });
    const runtimeState = json({
        schema: 'openjibo.conversion-startup-ota-state.v1',
        deviceFingerprintSha256: fingerprint,
        device: 'ab'.repeat(16),
        profile, installedVersion: '0.3.0', converted: true, optedIn: true, confirmedSequence: 1,
        baselineHashes: Object.fromEntries(['LICENSE', 'index.html', 'openjibo-hero.png',
            'package.json', 'startup.js'].map(name => [name, sha(name)])),
        ...state,
    });
    const metadata = json({
        schema: 'openjibo.startup-ota-lab-offer.v1',
        channel: 'lab', profile, component: 'openjibo-startup', fromVersion: '0.3.0', toVersion: '0.3.1',
        sequence: 2, expiresAtMs: nowMs + 10000, sizeBytes: packageBytes.length, sha256: sha(packageBytes),
        ...offer,
    });
    return {
        conversionPlan, runtimeState, runtimeStateSha256: sha(runtimeState), metadata,
        signature: sign(null, metadata, publisher.privateKey), packageBytes, publisherDer,
        publisherKeySha256: sha(publisherDer), nowMs,
    };
}

test('binds a publisher-verified offer to the conversion and independent runtime evidence for every provider mode', () => {
    for (const mode of ['isolated', 'hybrid', 'managed']) {
        const input = inputs({ plan: { target: { mode, apiOrigin: 'https://example.test' } } });
        const output = planConversionStartupOta(input);
        assert.equal(output.sequence, 2);
        assert.equal(output.conversionPlanSha256, sha(input.conversionPlan));
        assert.equal(output.runtimeStateSha256, input.runtimeStateSha256);
        assert.equal(output.candidateVersion, '0.3.1');
        assert.equal(output.deviceDelegationRequired, true);
        assert.equal(output.readyForApply, false);
        assert.equal(output.deviceWritesPerformed, false);
        assert.equal(output.networkRequestsPerformed, false);
        assert.equal(JSON.stringify(output).includes('example.test'), false);
    }
});

test('refuses an incomplete conversion plan, mismatched runtime identity, or altered independent pin', () => {
    assert.throws(() => planConversionStartupOta(inputs({ plan: { preparationBlockers: ['recovery'] } })), /conversion preparation/);
    assert.throws(() => planConversionStartupOta(inputs({ state: { deviceFingerprintSha256: sha('different robot') } })), /runtime state/);
    assert.throws(() => planConversionStartupOta({ ...inputs(), runtimeStateSha256: sha('other evidence') }), /runtime-state pin/);
    assert.throws(() => planConversionStartupOta({ ...inputs(), publisherKeySha256: sha('other key') }), /publisher key pin/);
});

test('refuses opt-out, stale sequences, expiry, and altered candidate bytes', () => {
    assert.throws(() => planConversionStartupOta(inputs({ state: { optedIn: false } })), /ineligible/);
    assert.throws(() => planConversionStartupOta(inputs({ state: { converted: false } })), /ineligible/);
    assert.throws(() => planConversionStartupOta(inputs({ state: { confirmedSequence: 2 } })), /expired-or-stale/);
    assert.throws(() => planConversionStartupOta(inputs({ offer: { expiresAtMs: nowMs } })), /expired-or-stale/);
    assert.throws(() => planConversionStartupOta({ ...inputs(), packageBytes: Buffer.from('altered') }), /package-mismatch/);
});

test('prepares exact device-bound approval bytes and verifies the returned offline RSA signature', t => {
    const scratch = mkdtempSync(join(tmpdir(), 'startup-conversion-'));
    const bundle = join(scratch, 'startup-lab.zip');
    t.after(() => {
        try { unlinkSync(bundle); }
        catch (error) { if (error.code !== 'ENOENT') throw error; }
        rmdirSync(scratch);
    });
    const python = process.platform === 'win32' ? 'python' : 'python3';
    const builder = fileURLToPath(new URL('../../scripts/bootstrap/build-startup-ota-lab.py', import.meta.url));
    execFileSync(python, ['-I', '-B', builder, bundle], { timeout: 15000 });
    const packageFor = version => execFileSync(python, ['-I', '-B', '-c',
        'import sys,zipfile; sys.stdout.buffer.write(zipfile.ZipFile(sys.argv[1]).read(sys.argv[2]))',
        bundle, 'openjibo-startup-' + version + '.zip'], { timeout: 10000 });
    const packageBytes = packageFor('0.3.1');
    const baselinePackage = packageFor('0.3.0');
    const baseline = materializeDetachedStartupFiles(baselinePackage, '0.3.0');
    const input = inputs({ packageBytes, state: {
        baselineHashes: Object.fromEntries(Object.entries(baseline).map(([name, bytes]) => [name, sha(bytes)])),
    } });
    const plan = planConversionStartupOta(input);
    const pin = sha(JSON.stringify(plan, null, 2) + '\n');
    const { approval } = prepareConversionStartupDelegation(input, pin);
    const metadata = JSON.parse(approval.metadata);
    assert.equal(metadata.device, 'ab'.repeat(16));
    assert.equal(metadata.sequence, 2);
    assert.equal(metadata.archiveSha256, sha(packageBytes));
    assert.equal(metadata.baselineSha256, sha(json(JSON.parse(input.runtimeState).baselineHashes)));
    assert.equal(metadata.files['startup.js'], sha(approval.files['startup.js']));

    const keys = generateKeyPairSync('rsa', { modulusLength: 2048 });
    const delegationKeyPem = Buffer.from(keys.publicKey.export({ type: 'spki', format: 'pem' }));
    const response = {
        approvalBytes: approval.metadata, deviceSignature: sign('RSA-SHA256', approval.metadata, keys.privateKey),
        delegationKeyPem, delegationKeySha256: sha(delegationKeyPem),
    };
    const receipt = verifyConversionStartupDelegation(input, pin, response);
    assert.equal(receipt.deviceSignatureVerified, true);
    assert.equal(receipt.readyForApply, false);
    assert.equal(receipt.approvalSha256, sha(approval.metadata));
    const packet = prepareConversionStartupPacket(input, pin, response, baselinePackage);
    assert.deepEqual(packet.baseline, baseline);
    assert.deepEqual(packet.candidate, approval.files);
    assert.equal(packet.receipt.baselineFilesVerified, true);
    assert.equal(packet.receipt.baselinePackageSha256, sha(baselinePackage));
    assert.equal(packet.receipt.readyForApply, false);

    const alteredBaseline = execFileSync(python, ['-I', '-B', '-c', [
        'import io,sys,zipfile',
        'out=io.BytesIO()',
        'with zipfile.ZipFile(io.BytesIO(sys.stdin.buffer.read())) as source, zipfile.ZipFile(out,"w") as target:',
        '    for entry in source.infolist():',
        '        data=source.read(entry)',
        '        target.writestr(entry, data+(bytes([10]) if entry.filename=="startup.js" else b""))',
        'sys.stdout.buffer.write(out.getvalue())',
    ].join('\n')], { input: baselinePackage, timeout: 10000 });
    assert.throws(() => prepareConversionStartupPacket(input, pin, response, alteredBaseline), /baseline files differ/);
    assert.throws(() => prepareConversionStartupDelegation(inputs({
        packageBytes, state: { device: 'cd'.repeat(16) },
    }), pin), /reviewed conversion OTA plan changed/);
    assert.throws(() => verifyConversionStartupDelegation(input, pin, {
        ...response, approvalBytes: json({ ...metadata, device: 'cd'.repeat(16) }),
    }), /approval bytes differ/);
    assert.throws(() => verifyConversionStartupDelegation(input, pin, {
        ...response, deviceSignature: Buffer.alloc(response.deviceSignature.length),
    }), /signature is invalid/);
    assert.throws(() => verifyConversionStartupDelegation(input, pin, {
        ...response, delegationKeySha256: sha('different RSA key pin'),
    }), /delegation key pin/);
});

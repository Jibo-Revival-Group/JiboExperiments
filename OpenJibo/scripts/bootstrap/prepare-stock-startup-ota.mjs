import { execFileSync } from 'node:child_process';
import { createHash, KeyObject, sign } from 'node:crypto';
import { mkdtempSync, readFileSync, realpathSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import robot from '../../robot/startup-launcher/stock-startup-ota.js';
import { verifyStartupLabOffer, parseStartupLabOffer } from './verify-startup-ota-lab.mjs';

const materializer = fileURLToPath(new URL('./materialize-startup-ota-lab.py', import.meta.url));
const digest = (data) => createHash('sha256').update(data).digest('hex');

export function materializeDetachedStartupFiles(packageBytes, version,
    python = process.platform === 'win32' ? 'python' : 'python3') {
    const packageSha256 = digest(packageBytes);
    const dir = mkdtempSync(join(realpathSync.native(tmpdir()), 'openjibo-stock-approval-'));
    try {
        const result = JSON.parse(execFileSync(python, ['-I', '-B', materializer, 'prepare', dir, version],
            { input: packageBytes, encoding: 'utf8', timeout: 15000 }));
        const relative = 'releases/' + packageSha256;
        if (result.relativeDirectory !== relative || result.packageSha256 !== packageSha256 ||
            result.version !== version) throw new Error('Detached materialization differs from the verified inputs.');
        return Object.fromEntries(robot.fileNames.map(name => [name, readFileSync(join(dir, relative, name))]));
    } finally {
        rmSync(dir, { recursive: true, force: true });
    }
}

// The authorized signer can sign these exact bytes without exporting a key
// to the machine that verifies the publisher offer and materializes the files.
export function prepareStockStartupApprovalRequest({ device, baselineHashes, publisherOffer,
    python = process.platform === 'win32' ? 'python' : 'python3' }) {
    if (typeof device !== 'string' || device.length !== 32 || !/^[a-f0-9]+$/.test(device) ||
        !baselineHashes || Object.keys(baselineHashes).length !== robot.fileNames.length ||
        robot.fileNames.some((name) => typeof baselineHashes[name] !== 'string' ||
            baselineHashes[name].length !== 64 || !/^[a-f0-9]+$/.test(baselineHashes[name]))) {
        throw new Error('Invalid detached Startup delegation configuration.');
    }
    const verified = verifyStartupLabOffer(publisherOffer);
    if (!verified.accepted) throw new Error('Startup publisher offer was refused.');
    const { offer } = parseStartupLabOffer(publisherOffer.metadata);
    const files = materializeDetachedStartupFiles(publisherOffer.packageBytes, offer.toVersion, python);
    const sortedBaseline = Object.fromEntries(robot.fileNames.map(name => [name, baselineHashes[name]]));
    const metadata = Buffer.from(JSON.stringify({
        schema: 'openjibo.stock-startup-approval.v1',
        device,
        profile: offer.profile,
        version: offer.toVersion,
        sequence: offer.sequence,
        expiresAtMs: offer.expiresAtMs,
        archiveSha256: offer.sha256,
        baselineSha256: digest(Buffer.from(JSON.stringify(sortedBaseline))),
        files: Object.fromEntries(robot.fileNames.map(name => [name, digest(files[name])])),
    }));
    return { metadata, files };
}

// Existing detached fixtures can keep using disposable in-process keys.
export function prepareStockStartupApproval({ delegationKey, ...request }) {
    const length = delegationKey instanceof KeyObject && delegationKey.asymmetricKeyDetails?.modulusLength;
    if (delegationKey?.type !== 'private' || delegationKey.asymmetricKeyType !== 'rsa' ||
        !Number.isInteger(length) || length < 2048 || length > 4096) {
        throw new Error('Invalid detached Startup delegation configuration.');
    }
    const { metadata, files } = prepareStockStartupApprovalRequest(request);
    return { metadata, signature: sign('RSA-SHA256', metadata, delegationKey), files };
}

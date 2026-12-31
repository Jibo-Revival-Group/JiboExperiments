import { createHash, createPublicKey } from 'node:crypto';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { checkStartupSigningRequest } from './check-startup-ota-signing-request.mjs';
import { prepareStockStartupApprovalRequest } from './prepare-stock-startup-ota.mjs';

const digest = bytes => createHash('sha256').update(bytes).digest('hex');

try {
    const [request, requestPin, signaturePath, publicKeyPath, publicKeySha256, studyPath, output, ...extra] =
        process.argv.slice(2);
    if (!output || extra.length) {
        throw new Error('Usage: prepare-study-startup-delegation.mjs REQUEST REQUEST_SHA256 SIGNATURE PUBLISHER_DER PUBLISHER_SHA256 STUDY_PROFILE_JSON NEW_OUTPUT');
    }
    const verified = checkStartupSigningRequest(request, requestPin, { signaturePath, publicKeyPath, publicKeySha256 });
    const study = JSON.parse(readFileSync(studyPath, 'utf8'));
    if (study.profile !== 'ssm-3.8.3-int-developer' || study.installedVersion !== '0.3.0' ||
        study.optedIn !== true || study.converted !== true ||
        !Number.isSafeInteger(study.confirmedSequence) || study.confirmedSequence < 0) {
        throw new Error('The trusted study profile is incomplete.');
    }
    const metadata = readFileSync(join(request, 'offer.json'));
    const signature = readFileSync(signaturePath);
    const key = readFileSync(publicKeyPath);
    const packageBytes = readFileSync(join(request, 'openjibo-startup-0.3.1.zip'));
    if (digest(metadata) !== verified.unsignedOfferSha256 || digest(signature) !== verified.signatureSha256 ||
        digest(key) !== verified.publisherKeySha256 || digest(packageBytes) !== verified.candidateSha256) {
        throw new Error('Publisher inputs changed during review.');
    }
    const approval = prepareStockStartupApprovalRequest({
        device: study.device,
        baselineHashes: study.baselineHashes,
        publisherOffer: {
            metadata, signature, packageBytes,
            publicKey: createPublicKey({ key, type: 'spki', format: 'der' }),
            optedIn: study.optedIn, converted: study.converted, profile: study.profile,
            installedVersion: study.installedVersion, confirmedSequence: study.confirmedSequence, nowMs: Date.now(),
        },
    });
    mkdirSync(output, { mode: 0o700 });
    const candidate = join(output, 'candidate');
    mkdirSync(candidate, { mode: 0o700 });
    for (const [name, bytes] of Object.entries(approval.files)) {
        writeFileSync(join(candidate, name), bytes, { flag: 'wx', mode: 0o600 });
    }
    writeFileSync(join(output, 'approval.json'), approval.metadata, { flag: 'wx', mode: 0o600 });
    console.log(JSON.stringify({ publisherSignatureVerified: true, approvalSha256: digest(approval.metadata),
        deviceSignaturePresent: false }));
} catch (error) {
    console.error('Study delegation request refused. ' + error.message);
    process.exitCode = 1;
}

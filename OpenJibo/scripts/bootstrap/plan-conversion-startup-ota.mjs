import { createHash, createPublicKey, verify } from 'node:crypto';
import { closeSync, constants, fstatSync, mkdirSync, openSync, readSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import { startupLabProfile, verifyStartupLabOffer } from './verify-startup-ota-lab.mjs';
import { materializeDetachedStartupFiles, prepareStockStartupApprovalRequest } from './prepare-stock-startup-ota.mjs';

const digest = bytes => createHash('sha256').update(bytes).digest('hex');
const isDigest = value => typeof value === 'string' && /^[0-9a-f]{64}$/u.test(value);
const jsonBytes = value => Buffer.from(JSON.stringify(value, null, 2) + '\n');
const baselineNames = ['LICENSE', 'index.html', 'openjibo-hero.png', 'package.json', 'startup.js'];

function requireMatch(condition, message) {
    if (!condition) throw new Error(message);
}

function exactFields(object, fields) {
    return object && typeof object === 'object' && !Array.isArray(object) &&
        Object.keys(object).length === fields.length && fields.every(field => Object.hasOwn(object, field));
}

function readBounded(path, limit) {
    const fd = openSync(path, constants.O_RDONLY | (constants.O_NOFOLLOW ?? 0) | (constants.O_NONBLOCK ?? 0));
    try {
        const stat = fstatSync(fd);
        requireMatch(stat.isFile() && stat.size > 0 && stat.size <= limit, 'Invalid detached OTA input file.');
        const data = Buffer.alloc(stat.size);
        let offset = 0;
        while (offset !== data.length) {
            const count = readSync(fd, data, offset, data.length - offset, offset);
            requireMatch(count > 0, 'Detached OTA input was truncated.');
            offset += count;
        }
        return data;
    } finally {
        closeSync(fd);
    }
}

function verifyConversionInputs({
    conversionPlan, runtimeState, runtimeStateSha256, metadata, signature, packageBytes,
    publisherDer, publisherKeySha256, nowMs = Date.now(),
}) {
    requireMatch(isDigest(runtimeStateSha256) && digest(runtimeState) === runtimeStateSha256,
        'The independently supplied runtime-state pin does not match.');
    requireMatch(isDigest(publisherKeySha256) && digest(publisherDer) === publisherKeySha256,
        'The independently supplied publisher key pin does not match.');

    const plan = JSON.parse(conversionPlan);
    const state = JSON.parse(runtimeState);
    requireMatch(plan?.schema === 'openjibo.conversion-preparation-plan.v1' &&
        plan.releaseFamily === 'oobe' && isDigest(plan.deviceFingerprintSha256) &&
        plan.suppliedPreparationFieldsComplete === true && Array.isArray(plan.preparationBlockers) &&
        plan.preparationBlockers.length === 0 && plan.readyForApply === false &&
        plan.deviceWritesPerformed === false && plan.networkRequestsPerformed === false,
    'Expected a complete offline OOBE conversion preparation plan.');
    requireMatch(exactFields(state, ['schema', 'deviceFingerprintSha256', 'device', 'profile',
        'installedVersion', 'converted', 'optedIn', 'confirmedSequence', 'baselineHashes']) &&
        state.schema === 'openjibo.conversion-startup-ota-state.v1' &&
        state.deviceFingerprintSha256 === plan.deviceFingerprintSha256 &&
        typeof state.device === 'string' && /^[0-9a-f]{32}$/u.test(state.device) &&
        state.profile === startupLabProfile &&
        exactFields(state.baselineHashes, baselineNames) &&
        baselineNames.every(name => isDigest(state.baselineHashes[name])),
    'The pinned runtime state does not match the conversion plan and reviewed baseline profile.');

    const publicKey = createPublicKey({ key: publisherDer, type: 'spki', format: 'der' });
    requireMatch(publicKey.asymmetricKeyType === 'ed25519' &&
        publicKey.export({ type: 'spki', format: 'der' }).equals(publisherDer), 'Expected a canonical Ed25519 SPKI key.');
    const publisherOffer = {
        metadata, signature, packageBytes, publicKey, profile: state.profile,
        installedVersion: state.installedVersion, converted: state.converted,
        optedIn: state.optedIn, confirmedSequence: state.confirmedSequence, nowMs,
    };
    const verified = verifyStartupLabOffer(publisherOffer);
    requireMatch(verified.accepted, 'Signed Startup offer refused: ' + verified.reason + '.');

    const review = {
        schema: 'openjibo.conversion-startup-ota-plan.v1',
        conversionPlanSha256: digest(conversionPlan),
        runtimeStateSha256,
        publisherKeySha256,
        signedOfferSha256: digest(metadata),
        publisherSignatureSha256: digest(signature),
        packageSha256: digest(packageBytes),
        component: 'openjibo-startup',
        sequence: verified.sequence,
        candidateVersion: verified.version,
        deviceDelegationRequired: true,
        readyForApply: false,
        deviceWritesPerformed: false,
        networkRequestsPerformed: false,
    };
    return { review, state, publisherOffer };
}

export function planConversionStartupOta(inputs) {
    return verifyConversionInputs(inputs).review;
}

export function prepareConversionStartupDelegation(inputs, reviewedPlanSha256) {
    const { review, state, publisherOffer } = verifyConversionInputs(inputs);
    requireMatch(isDigest(reviewedPlanSha256) && digest(jsonBytes(review)) === reviewedPlanSha256,
        'The reviewed conversion OTA plan changed.');
    const approval = prepareStockStartupApprovalRequest({
        device: state.device, baselineHashes: state.baselineHashes, publisherOffer,
    });
    return { approval, review };
}

function checkConversionStartupDelegation(inputs, reviewedPlanSha256, {
    approvalBytes, deviceSignature, delegationKeyPem, delegationKeySha256,
}) {
    requireMatch(isDigest(delegationKeySha256) && digest(delegationKeyPem) === delegationKeySha256,
        'The independently supplied delegation key pin does not match.');
    requireMatch(/^-----BEGIN PUBLIC KEY-----\r?\n[\s\S]+\r?\n-----END PUBLIC KEY-----\r?\n?$/u
        .test(delegationKeyPem.toString('ascii')), 'Expected an RSA SPKI public key in PEM format.');
    const key = createPublicKey({ key: delegationKeyPem, type: 'spki', format: 'pem' });
    const bits = key.asymmetricKeyDetails?.modulusLength;
    requireMatch(key.asymmetricKeyType === 'rsa' && Number.isInteger(bits) && bits >= 2048 && bits <= 4096 &&
        deviceSignature.length === Math.ceil(bits / 8),
    'Expected the pinned RSA delegation key and a signature of the corresponding size.');

    const { approval, review } = prepareConversionStartupDelegation(inputs, reviewedPlanSha256);
    requireMatch(approval.metadata.equals(approvalBytes), 'The signed approval bytes differ from the reviewed conversion.');
    requireMatch(verify('RSA-SHA256', approvalBytes, key, deviceSignature), 'The device approval signature is invalid.');
    const receipt = {
        schema: 'openjibo.conversion-startup-ota-approval-verification.v1',
        reviewedPlanSha256,
        approvalSha256: digest(approvalBytes),
        deviceSignatureSha256: digest(deviceSignature),
        delegationKeySha256,
        sequence: review.sequence,
        deviceSignatureVerified: true,
        readyForApply: false,
        deviceWritesPerformed: false,
        networkRequestsPerformed: false,
    };
    return { approval, receipt };
}

export function verifyConversionStartupDelegation(inputs, reviewedPlanSha256, signed) {
    return checkConversionStartupDelegation(inputs, reviewedPlanSha256, signed).receipt;
}

export function prepareConversionStartupPacket(inputs, reviewedPlanSha256, signed, baselinePackage) {
    const { approval, receipt } = checkConversionStartupDelegation(inputs, reviewedPlanSha256, signed);
    const baseline = materializeDetachedStartupFiles(baselinePackage, '0.3.0');
    const baselineHashes = Object.fromEntries(baselineNames.map(name => [name, digest(baseline[name])]));
    requireMatch(digest(Buffer.from(JSON.stringify(baselineHashes))) === JSON.parse(approval.metadata).baselineSha256,
        'The baseline files differ from the device approval.');

    return {
        baseline,
        candidate: approval.files,
        receipt: {
            ...receipt,
            schema: 'openjibo.conversion-startup-ota-detached-packet.v1',
            baselinePackageSha256: digest(baselinePackage),
            baselineFilesVerified: true,
        },
    };
}

function main(args) {
    const fields = ['conversion-plan', 'runtime-state', 'runtime-state-sha256', 'offer', 'signature',
        'package', 'publisher-key', 'publisher-key-sha256', 'output'];
    const signedFields = ['device-approval', 'device-signature', 'delegation-key', 'delegation-key-sha256'];
    try {
        const { values } = parseArgs({ args, options: Object.fromEntries(
            [...fields, ...signedFields, 'action', 'reviewed-plan-sha256', 'baseline-package']
                .map(name => [name, { type: 'string' }])
        ) });
        requireMatch(fields.every(field => values[field]), 'Supply all detached inputs and the new output path.');
        const action = values.action ?? 'plan';
        const signedAction = action === 'verify-delegation' || action === 'prepare-packet';
        requireMatch(action === 'plan' || action === 'prepare-delegation' || signedAction, 'Unknown conversion OTA action.');
        requireMatch(signedAction ? signedFields.every(name => values[name]) :
            signedFields.every(name => values[name] === undefined), 'Supply signed approval inputs only for signed actions.');
        requireMatch(action === 'prepare-packet' ? values['baseline-package'] :
            values['baseline-package'] === undefined, 'Supply a baseline archive only for packet preparation.');
        requireMatch(action === 'plan' ? values['reviewed-plan-sha256'] === undefined :
            isDigest(values['reviewed-plan-sha256']), 'Supply the reviewed plan pin for device approval operations.');
        const inputs = {
            conversionPlan: readBounded(values['conversion-plan'], 65536),
            runtimeState: readBounded(values['runtime-state'], 65536),
            runtimeStateSha256: values['runtime-state-sha256'],
            metadata: readBounded(values.offer, 4096),
            signature: readBounded(values.signature, 64),
            packageBytes: readBounded(values.package, 4 * 1024 * 1024),
            publisherDer: readBounded(values['publisher-key'], 128),
            publisherKeySha256: values['publisher-key-sha256'],
        };
        const writeNew = (path, content) => writeFileSync(path, content, { flag: 'wx', mode: 0o600 });
        const writeDirectory = (directory, files) => {
            mkdirSync(directory, { mode: 0o700 });
            for (const [name, bytes] of Object.entries(files)) writeNew(join(directory, name), bytes);
        };
        if (action === 'plan') {
            const result = planConversionStartupOta(inputs);
            const bytes = jsonBytes(result);
            writeNew(values.output, bytes);
            console.log(JSON.stringify({ sequence: result.sequence, reviewedPlanSha256: digest(bytes),
                deviceDelegationRequired: true, readyForApply: false }));
        } else if (action === 'prepare-delegation') {
            const { approval } = prepareConversionStartupDelegation(inputs, values['reviewed-plan-sha256']);
            mkdirSync(values.output, { mode: 0o700 });
            writeDirectory(join(values.output, 'candidate'), approval.files);
            writeNew(join(values.output, 'approval.json'), approval.metadata);
            console.log(JSON.stringify({ approvalSha256: digest(approval.metadata), deviceSignaturePresent: false }));
        } else {
            const signed = {
                approvalBytes: readBounded(values['device-approval'], 4096),
                deviceSignature: readBounded(values['device-signature'], 512),
                delegationKeyPem: readBounded(values['delegation-key'], 2048),
                delegationKeySha256: values['delegation-key-sha256'],
            };
            if (action === 'verify-delegation') {
                const result = verifyConversionStartupDelegation(inputs, values['reviewed-plan-sha256'], signed);
                writeNew(values.output, jsonBytes(result));
                console.log(JSON.stringify(result));
            } else {
                const result = prepareConversionStartupPacket(inputs, values['reviewed-plan-sha256'], signed,
                    readBounded(values['baseline-package'], 4 * 1024 * 1024));
                mkdirSync(values.output, { mode: 0o700 });
                writeDirectory(join(values.output, 'baseline'), result.baseline);
                writeDirectory(join(values.output, 'candidate'), result.candidate);
                writeNew(join(values.output, 'approval.json'), signed.approvalBytes);
                writeNew(join(values.output, 'approval.sig'), signed.deviceSignature);
                writeNew(join(values.output, 'delegation-public.pem'), signed.delegationKeyPem);
                writeNew(join(values.output, 'verification.json'), jsonBytes(result.receipt));
                console.log(JSON.stringify(result.receipt));
            }
        }
    } catch (error) {
        console.error('Detached Startup OTA planning stopped. ' + error.message);
        process.exitCode = 1;
    }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) main(process.argv.slice(2));

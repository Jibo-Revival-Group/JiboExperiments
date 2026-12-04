import { createHash, createPublicKey, verify } from 'node:crypto';
import { closeSync, constants, fstatSync, lstatSync, openSync, readdirSync, readSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import { parseStartupLabOffer } from './verify-startup-ota-lab.mjs';

const candidateFile = 'openjibo-startup-0.3.1.zip';
const requestFile = 'signing-request.json';
const offerFile = 'offer.json';
const sha256 = (bytes) => createHash('sha256').update(bytes).digest('hex');
const isDigest = (value) => typeof value === 'string' && value.length === 64 && /^[a-f0-9]{64}$/u.test(value);

function requireMatch(condition) {
    if (!condition)
        throw new Error('Startup signing request verification refused.');
}

function readBounded(path, limit) {
    requireMatch(lstatSync(path).isFile());
    const fd = openSync(path, constants.O_RDONLY | (constants.O_NOFOLLOW ?? 0) | (constants.O_NONBLOCK ?? 0));
    try {
        const file = fstatSync(fd);
        requireMatch(file.isFile() && file.size > 0 && file.size <= limit);
        const bytes = Buffer.alloc(file.size);
        let offset = 0;
        while (offset < bytes.length) {
            const size = readSync(fd, bytes, offset, bytes.length - offset, offset);
            requireMatch(size > 0);
            offset += size;
        }
        requireMatch(fstatSync(fd).size === bytes.length);
        return bytes;
    } finally {
        closeSync(fd);
    }
}

export function checkStartupSigningRequest(directory, requestSha256, returnedSignature) {
    requireMatch(isDigest(requestSha256) && lstatSync(directory).isDirectory());
    const names = readdirSync(directory).sort();
    requireMatch(names.length === 3 && names[0] === offerFile &&
        names[1] === candidateFile && names[2] === requestFile);

    const requestBytes = readBounded(join(directory, requestFile), 65536);
    requireMatch(sha256(requestBytes) === requestSha256);
    const request = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(requestBytes));
    const source = request?.sourceVerification;
    requireMatch(request?.schema === 'openjibo.startup-ota-signing-request.v1' &&
        request.readyToDistribute === false && request.candidateFile === candidateFile &&
        request.unsignedOfferFile === offerFile && isDigest(request.candidateSha256) &&
        isDigest(request.unsignedOfferSha256) && source?.bundleSourceVerified === true &&
        source.releaseSignaturesPresent === false && isDigest(source.bundleSha256) &&
        typeof source.sourceRevision === 'string' && source.sourceRevision.length === 40 &&
        /^[a-f0-9]{40}$/u.test(source.sourceRevision));

    const metadata = readBounded(join(directory, offerFile), 4096);
    requireMatch(sha256(metadata) === request.unsignedOfferSha256);
    const { offer } = parseStartupLabOffer(metadata);
    requireMatch(offer && offer.sha256 === request.candidateSha256);
    const candidate = readBounded(join(directory, candidateFile), offer.sizeBytes);
    requireMatch(candidate.length === offer.sizeBytes && sha256(candidate) === offer.sha256);

    const result = {
        requestIntegrityVerified: true,
        requestSha256,
        sourceRevision: source.sourceRevision,
        sourceBundleSha256: source.bundleSha256,
        unsignedOfferSha256: request.unsignedOfferSha256,
        candidateSha256: request.candidateSha256,
        offerExpiresAtMs: offer.expiresAtMs,
        readyToDistribute: false,
    };
    if (returnedSignature !== undefined) {
        const { signaturePath, publicKeyPath, publicKeySha256 } = returnedSignature;
        requireMatch(isDigest(publicKeySha256) && offer.expiresAtMs > Date.now());
        const keyBytes = readBounded(publicKeyPath, 128);
        requireMatch(sha256(keyBytes) === publicKeySha256);
        const publicKey = createPublicKey({ key: keyBytes, format: 'der', type: 'spki' });
        requireMatch(publicKey.asymmetricKeyType === 'ed25519' &&
            publicKey.export({ format: 'der', type: 'spki' }).equals(keyBytes));
        const signature = readBounded(signaturePath, 64);
        requireMatch(signature.length === 64 && verify(null, metadata, publicKey, signature));
        return { ...result, publisherSignatureVerified: true, publisherKeySha256: publicKeySha256,
            signatureSha256: sha256(signature) };
    }
    return result;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    try {
        const { values, positionals } = parseArgs({
            allowPositionals: true,
            options: {
                signature: { type: 'string' },
                'publisher-key': { type: 'string' },
                'publisher-key-sha256': { type: 'string' },
            },
        });
        const [directory, pin] = positionals;
        const signatureArguments = Object.keys(values).length;
        requireMatch(positionals.length === 2 && (signatureArguments === 0 || signatureArguments === 3));
        const returnedSignature = signatureArguments === 0 ? undefined : {
            signaturePath: values.signature,
            publicKeyPath: values['publisher-key'],
            publicKeySha256: values['publisher-key-sha256'],
        };
        process.stdout.write(`${JSON.stringify(checkStartupSigningRequest(directory, pin, returnedSignature))}\n`);
    } catch {
        process.stderr.write('Startup signing request verification refused.\n');
        process.exitCode = 2;
    }
}

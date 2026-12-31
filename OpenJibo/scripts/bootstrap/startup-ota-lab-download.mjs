import { randomUUID } from 'node:crypto';
import { closeSync, fstatSync, fsyncSync, lstatSync, openSync, readSync, renameSync, unlinkSync,
    writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { verifyStartupLabOffer, verifyStartupLabOfferMetadata } from './verify-startup-ota-lab.mjs';

const digestLength = 64;
const checkpointInterval = 64 * 1024;

// One downloader owns this directory. The sole checkpoint stores the digest
// and prefix together so an interrupted write cannot pair them incorrectly.
function partialCheckpoint(directory, sha256, sizeBytes) {
    if (!lstatSync(directory).isDirectory()) throw new Error('Expected a private Startup lab cache directory.');
    const path = join(directory, 'startup-download.partial');

    function read() {
        const info = lstatSync(path, { throwIfNoEntry: false });
        if (!info) return null;
        if (!info.isFile() || info.nlink !== 1) throw new Error('Unexpected Startup lab checkpoint file.');
        if (info.size <= digestLength || info.size >= digestLength + sizeBytes) return null;

        const fd = openSync(path, 'r');
        try {
            const opened = fstatSync(fd);
            if (opened.dev !== info.dev || opened.ino !== info.ino || opened.nlink !== 1 ||
                opened.size !== info.size || !opened.isFile()) throw new Error('Startup lab checkpoint changed during open.');
            const bytes = Buffer.alloc(info.size);
            let offset = 0;
            while (offset < bytes.length) {
                const count = readSync(fd, bytes, offset, bytes.length - offset);
                if (count === 0) return null;
                offset += count;
            }
            if (!bytes.subarray(0, digestLength).equals(Buffer.from(sha256))) return null;
            return { sha256, bytes: bytes.subarray(digestLength) };
        } finally {
            closeSync(fd);
        }
    }

    return {
        read,
        write(bytes) {
            const temporary = join(directory, '.startup-download-' + randomUUID());
            const fd = openSync(temporary, 'wx', 0o600);
            try {
                try {
                    writeFileSync(fd, Buffer.concat([Buffer.from(sha256), bytes]));
                    fsyncSync(fd);
                } finally {
                    closeSync(fd);
                }
                renameSync(temporary, path);
            } finally {
                if (lstatSync(temporary, { throwIfNoEntry: false })) unlinkSync(temporary);
            }
        },
        clear() {
            const info = lstatSync(path, { throwIfNoEntry: false });
            if (info?.isFile() && info.nlink === 1) unlinkSync(path);
        },
    };
}

function downloadDeadline(timeoutMs) {
    if (!Number.isInteger(timeoutMs) || timeoutMs < 1 || timeoutMs > 30_000) {
        throw new Error('Invalid Startup lab download timeout.');
    }
    const controller = new AbortController();
    const { signal } = controller;
    const timeout = new Error('Startup lab download timed out.');
    const expires = performance.now() + timeoutMs;
    const timer = setTimeout(() => controller.abort(timeout), timeoutMs);

    function check() {
        if (performance.now() >= expires) controller.abort(timeout);
        signal.throwIfAborted();
    }

    function wait(operation, discardLate) {
        check();
        return new Promise((resolve, reject) => {
            const abort = () => reject(signal.reason);
            signal.addEventListener('abort', abort, { once: true });
            Promise.resolve().then(() => {
                check();
                return operation();
            }).then((value) => {
                signal.removeEventListener('abort', abort);
                try { check(); resolve(value); }
                catch (error) {
                    discardLate?.(value);
                    reject(error);
                }
            }, (error) => {
                signal.removeEventListener('abort', abort);
                reject(error);
            });
        });
    }

    return { signal, check, wait, close: () => clearTimeout(timer) };
}

function discard(cancel) {
    // A transport's cancellation is best effort and cannot extend the deadline.
    try { Promise.resolve(cancel()).catch(() => {}); }
    catch (_) {}
}

async function readExactBody(response, length, savePrefix, deadline) {
    const reader = response.body.getReader();
    const bytes = Buffer.alloc(length);
    let offset = 0;
    let complete = false;
    let savedAt = 0;
    try {
        while (true) {
            const { done, value } = await deadline.wait(() => reader.read());
            if (done) break;
            if (value.byteLength > length - offset) throw new Error('Startup lab response exceeds signed size.');
            bytes.set(value, offset);
            offset += value.byteLength;
            if (offset > 0 && offset < length && (!savedAt || offset - savedAt >= checkpointInterval)) {
                savePrefix?.(bytes.subarray(0, offset));
                savedAt = offset;
            }
        }
        complete = true;
        if (offset !== length) throw new Error('Startup lab download ended early.');
        return bytes;
    } finally {
        if (!complete) discard(() => reader.cancel());
        reader.releaseLock();
    }
}

// The host binds request to its delivery origin and supplies local trust and
// enrollment. Partial bytes are untrusted until the entire archive verifies.
export async function downloadStartupLabPackage({
    metadata, signature, publicKey, device, request, partial, cacheDirectory, now = Date.now, timeoutMs = 10_000,
}) {
    const context = { ...device, metadata, signature, publicKey };
    const candidate = verifyStartupLabOfferMetadata({ ...context, nowMs: now() });
    if (!candidate.accepted) throw new Error('Startup lab offer refused: ' + candidate.reason);

    context.metadata = Buffer.from(metadata);
    context.signature = Buffer.from(signature);

    const { sha256, sizeBytes } = candidate.offer;
    const checkpoint = cacheDirectory === undefined ? null : partialCheckpoint(cacheDirectory, sha256, sizeBytes);
    const saved = checkpoint?.read() ?? partial;
    const etag = '"' + sha256 + '"';
    const prefix = saved?.sha256 === sha256 && Buffer.isBuffer(saved.bytes) &&
        saved.bytes.length < sizeBytes ? Buffer.from(saved.bytes) : Buffer.alloc(0);
    const offset = prefix.length;
    const headers = offset ? { Range: 'bytes=' + offset + '-', 'If-Range': etag } : {};
    const deadline = downloadDeadline(timeoutMs);
    try {
        const response = await deadline.wait(() => request('/lab/startup/packages/' + sha256, {
            method: 'GET', headers, redirect: 'error', signal: deadline.signal,
        }), (lateResponse) => discard(() => lateResponse.body?.cancel()));
        const resumed = offset > 0 && response.status === 206;
        const length = resumed ? sizeBytes - offset : sizeBytes;
        const expectedRange = resumed ? 'bytes ' + offset + '-' + (sizeBytes - 1) + '/' + sizeBytes : null;
        const encoding = response.headers.get('content-encoding');
        if ((!resumed && response.status !== 200) || !response.body ||
            response.headers.get('etag') !== etag || response.headers.get('content-range') !== expectedRange ||
            response.headers.get('content-length') !== String(length) || (encoding !== null && encoding !== 'identity')) {
            discard(() => response.body?.cancel());
            throw new Error('Startup lab download response does not match the signed offer.');
        }

        const bytes = await readExactBody(response, length, checkpoint && ((received) => {
            checkpoint.write(resumed ? Buffer.concat([prefix, received]) : received);
        }), deadline);
        const packageBytes = resumed ? Buffer.concat([prefix, bytes], sizeBytes) : bytes;
        const verified = verifyStartupLabOffer({ ...context, packageBytes, nowMs: now() });
        checkpoint?.clear();
        if (!verified.accepted) throw new Error('Startup lab package refused: ' + verified.reason);
        deadline.check();
        return { metadata: context.metadata, signature: context.signature, packageBytes };
    } finally {
        deadline.close();
    }
}

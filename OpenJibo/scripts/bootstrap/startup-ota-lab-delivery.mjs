import { createHash } from 'node:crypto';
import { closeSync, lstatSync, openSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { parseStartupLabOffer, verifyStartupLabOffer, verifyStoredStartupLabPackage } from './verify-startup-ota-lab.mjs';

const root = '/lab/startup';
const empty = Buffer.alloc(0);

function emptyResponse(status, headers = {}) {
    return { status, headers: { 'Cache-Control': 'private, no-store', 'Content-Length': 0, ...headers }, body: empty };
}

function representation(bytes, contentType, method, headers = {}) {
    return {
        status: 200,
        headers: { 'Cache-Control': 'private, no-store', 'Content-Type': contentType,
            'Content-Length': bytes.length, ...headers },
        body: method === 'HEAD' ? empty : Buffer.from(bytes)
    };
}

// A malformed or unsupported range is ignored. A valid range that falls
// outside the artifact has a distinct result so clients can detect EOF.
function byteRange(value, length) {
    if (typeof value !== 'string' || value.length > 128) return null;
    const match = /^bytes=(\d*)-(\d*)$/iu.exec(value.trim());
    if (!match || (!match[1] && !match[2])) return null;
    const size = BigInt(length);
    if (!match[1]) {
        const suffix = BigInt(match[2]);
        if (suffix === 0n) return false;
        return [suffix >= size ? 0 : Number(size - suffix), length - 1];
    }
    const start = BigInt(match[1]);
    const end = match[2] ? BigInt(match[2]) : size - 1n;
    if (match[2] && end < start) return null;
    if (start >= size) return false;
    return [Number(start), end >= size ? length - 1 : Number(end)];
}

export function initializeStartupLabDeliveryState(databasePath) {
    // Initialization is explicit and never overwrites a prior withdrawal record.
    closeSync(openSync(databasePath, 'wx', 0o600));
    const db = new DatabaseSync(databasePath);
    try {
        db.exec(`
            PRAGMA synchronous = FULL;
            CREATE TABLE startup_delivery (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                sequence INTEGER NOT NULL CHECK (sequence > 0),
                offer_digest TEXT NOT NULL CHECK (length(offer_digest) = 64),
                withdrawn INTEGER NOT NULL CHECK (withdrawn IN (0, 1))
            );
        `);
    } finally {
        db.close();
    }
}

function openDeliveryState(databasePath, release, offer, nowMs) {
    if (typeof databasePath !== 'string' || !lstatSync(databasePath, { throwIfNoEntry: false })?.isFile()) {
        throw new Error('Initialize the Startup lab delivery state before opening a release.');
    }
    const db = new DatabaseSync(databasePath);
    try {
        db.exec('PRAGMA busy_timeout = 5000; PRAGMA synchronous = FULL;');
        const digest = createHash('sha256').update(release.metadata).digest('hex');
        const current = db.prepare(`
            SELECT 1 FROM startup_delivery
            WHERE id = 1 AND sequence = ? AND offer_digest = ? AND withdrawn = 0
        `);
        const withdraw = db.prepare(`
            UPDATE startup_delivery SET withdrawn = 1
            WHERE id = 1 AND sequence = ? AND offer_digest = ? AND withdrawn = 0
        `);
        if (Number.isSafeInteger(nowMs) && nowMs >= 0 && nowMs < offer.expiresAtMs) {
            db.prepare(`
                INSERT INTO startup_delivery (id, sequence, offer_digest, withdrawn) VALUES (1, ?, ?, 0)
                ON CONFLICT(id) DO UPDATE SET sequence = excluded.sequence,
                    offer_digest = excluded.offer_digest, withdrawn = 0
                WHERE startup_delivery.sequence < excluded.sequence
            `).run(offer.sequence, digest);
        }

        return {
            isCurrent: () => current.get(offer.sequence, digest) !== undefined,
            withdraw: () => withdraw.run(offer.sequence, digest).changes === 1,
            close: () => db.close()
        };
    } catch (error) {
        db.close();
        throw error;
    }
}

// The host supplies trusted enrollment state after authenticating the caller.
// This detached lab handler owns no listener, device registry, or credentials.
export function createStartupLabDelivery({ metadata, signature, packageBytes, publicKey, databasePath, now = Date.now } = {}) {
    let release;
    let state;
    if (metadata !== undefined || signature !== undefined || packageBytes !== undefined) {
        const { offer } = parseStartupLabOffer(metadata);
        if (!offer || !Buffer.isBuffer(signature) || signature.length !== 64 ||
            !Buffer.isBuffer(packageBytes) || packageBytes.length !== offer.sizeBytes) {
            throw new Error('Invalid Startup lab delivery release.');
        }
        release = { metadata: Buffer.from(metadata), signature: Buffer.from(signature),
            packageBytes: Buffer.from(packageBytes), publicKey };
        if (!verifyStoredStartupLabPackage(release).accepted) {
            throw new Error('Invalid Startup lab delivery release.');
        }
        state = openDeliveryState(databasePath, release, offer, now());
        release.packagePath = root + '/packages/' + offer.sha256;
        release.etag = '"' + offer.sha256 + '"';
    }

    return {
        respond({ method, path, range, ifRange }, device) {
            if (!release || (method !== 'GET' && method !== 'HEAD')) return emptyResponse(404);
            if (path !== root + '/offer.json' && path !== root + '/offer.sig' &&
                path !== release.packagePath) return emptyResponse(404);

            const { optedIn, converted, profile, installedVersion, confirmedSequence } = device ?? {};
            if (!verifyStartupLabOffer({ ...release, optedIn, converted, profile, installedVersion,
                confirmedSequence, nowMs: now() }).accepted || !state.isCurrent()) return emptyResponse(404);

            if (path === root + '/offer.json') return representation(release.metadata, 'application/json', method);
            if (path === root + '/offer.sig') return representation(release.signature, 'application/octet-stream', method);

            const bytes = release.packageBytes;
            const headers = { ETag: release.etag, 'Accept-Ranges': 'bytes' };
            const selected = method === 'GET' && (ifRange === undefined || ifRange === release.etag)
                ? byteRange(range, bytes.length) : null;
            if (selected === false) return emptyResponse(416, { ...headers, 'Content-Range': 'bytes */' + bytes.length });
            if (!selected) return representation(bytes, 'application/zip', method, headers);

            const [start, end] = selected;
            const partial = representation(bytes.subarray(start, end + 1), 'application/zip', method,
                { ...headers, 'Content-Range': 'bytes ' + start + '-' + end + '/' + bytes.length });
            return { ...partial, status: 206 };
        },
        withdraw() {
            return state?.withdraw() ?? false;
        },
        close() {
            state?.close();
            state = undefined;
            release = undefined;
        }
    };
}

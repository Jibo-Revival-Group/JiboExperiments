'use strict';

var crypto = require('crypto');
var fs = require('fs');
var https = require('https');
var net = require('net');

var pollTarget = 'OpenJiboBackup_1.Poll';
var authorizeTarget = 'OpenJiboBackup_1.AuthorizeUpload';
var uploadPrefix = '/v1/robot-backup/uploads/';
var maxReplyBytes = 4096;

function sha256(input) {
    return crypto.createHash('sha256').update(input).digest('hex');
}

function hmac(key, value) {
    return crypto.createHmac('sha256', key).update(value).digest();
}

function isHex(value) {
    return typeof value === 'string' && value.length === 64 && /^[a-f0-9]+$/.test(value);
}

function isUploadId(id) {
    return typeof id === 'string' && id.length === 36 &&
        /^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/.test(id) &&
        id !== '00000000-0000-0000-0000-000000000000';
}

function signatureHeaders(host, target, body, accessKey, secretKey) {
    var timestamp = new Date().toISOString().replace(/[:-]|\.\d{3}/g, '');
    var date = timestamp.slice(0, 8);
    var scope = date + '/api/jibo/aws4_request';
    var payload = sha256(body);
    var signed = 'host;x-amz-content-sha256;x-amz-date;x-amz-target';
    var canonical = ['POST', '/', '', 'host:' + host, 'x-amz-content-sha256:' + payload,
        'x-amz-date:' + timestamp, 'x-amz-target:' + target, '', signed, payload].join('\n');
    var key = hmac(hmac(hmac(hmac('AWS4' + secretKey, date), 'api'), 'jibo'), 'aws4_request');
    var signature = hmac(key, ['AWS4-HMAC-SHA256', timestamp, scope, sha256(canonical)].join('\n')).toString('hex');
    return {
        Host: host,
        'X-Amz-Target': target,
        'X-Amz-Date': timestamp,
        'X-Amz-Content-Sha256': payload,
        Authorization: 'AWS4-HMAC-SHA256 Credential=' + accessKey + '/' + scope +
            ', SignedHeaders=' + signed + ', Signature=' + signature,
        'Content-Type': 'application/x-amz-json-1.1',
        'Content-Length': body.length
    };
}

function createScheduledBackupTransport(options) {
    var endpoint = typeof options.origin === 'string' &&
        /^https:\/\/(\[[a-fA-F0-9:.]+\]|[a-zA-Z0-9.-]+)(?::([0-9]{1,5}))?\/?$/.exec(options.origin);
    var timeoutMs = options.timeoutMs;
    if (!endpoint || endpoint[0] !== options.origin ||
        (endpoint[2] && (+endpoint[2] < 1 || +endpoint[2] > 65535)) ||
        !Number.isSafeInteger(timeoutMs) || timeoutMs < 1 || timeoutMs > 2147483647 ||
        typeof options.accessKey !== 'string' || !options.accessKey.length ||
        /[^A-Za-z0-9_.-]/.test(options.accessKey) || typeof options.secretKey !== 'string' || !options.secretKey.length) {
        throw new TypeError('Scheduled backup requires a trusted HTTPS origin, credentials and a deadline.');
    }

    var host = endpoint[1].toLowerCase();
    var port = endpoint[2] ? Number(endpoint[2]) : 443;
    var hostname = host;
    if (host[0] === '[') {
        hostname = host.slice(1, -1);
        if (net.isIP(hostname) !== 6) throw new TypeError('The backup HTTPS host is invalid.');
    }
    var authority = host + (port === 443 ? '' : ':' + port);

    function request(method, route, headers, body, file) {
        return new Promise(function (resolve, reject) {
            var source;
            var req;
            var done = false;
            var timer;

            function finish(error, value) {
                if (done) return;
                done = true;
                clearTimeout(timer);
                if (source) source.destroy();
                if (error) {
                    if (req) req.abort();
                    reject(error);
                } else {
                    resolve(value);
                }
            }

            req = https.request({
                hostname: hostname, port: port, method: method, path: route,
                headers: headers, ca: options.ca, agent: false
            }, function (response) {
                var chunks = [];
                var bytes = 0;
                response.on('data', function (chunk) {
                    if (done) return;
                    bytes += chunk.length;
                    if (bytes > maxReplyBytes) {
                        finish(new Error('The backup service response exceeded its size limit.'));
                    } else {
                        chunks.push(chunk);
                    }
                });
                response.on('aborted', function () { finish(new Error('The backup service response was interrupted.')); });
                response.on('error', function () { finish(new Error('The backup service response failed.')); });
                response.on('end', function () {
                    if (file && !req.finished) {
                        finish(new Error('The backup service replied before upload finished.'));
                        return;
                    }
                    finish(null, { status: response.statusCode, body: Buffer.concat(chunks).toString('utf8') });
                });
            });
            req.on('error', function () { finish(new Error('The backup transport request failed.')); });
            timer = setTimeout(function () { finish(new Error('The backup transport deadline expired.')); }, timeoutMs);

            if (file) {
                source = fs.createReadStream(file, { start: 0, end: headers['Content-Length'] - 1 });
                source.on('error', function () { finish(new Error('The private backup spool could not be read.')); });
                source.pipe(req);
            } else {
                req.end(body);
            }
        });
    }

    function post(target, body) {
        return request('POST', '/', signatureHeaders(authority, target, body,
            options.accessKey, options.secretKey), body);
    }

    function replyObject(response) {
        if (response.status !== 200) throw new Error('The backup service did not accept the request.');
        try { return JSON.parse(response.body); }
        catch (_) { throw new Error('The backup service returned invalid JSON.'); }
    }

    function poll() {
        return post(pollTarget, Buffer.alloc(0)).then(function (response) {
            if (response.status === 204) return null;
            var reply = replyObject(response);
            if (!reply || !isUploadId(reply.uploadId)) throw new Error('The backup poll response was invalid.');
            return { uploadId: reply.uploadId };
        });
    }

    function upload(candidate) {
        if (!isUploadId(candidate.uploadId) || !Number.isSafeInteger(candidate.bytes) ||
            candidate.bytes < 1 || !isHex(candidate.sha256) || typeof candidate.archivePath !== 'string') {
            return Promise.reject(new Error('The backup upload manifest was invalid.'));
        }
        var body = Buffer.from(JSON.stringify({
            uploadId: candidate.uploadId, bytes: candidate.bytes, sha256: candidate.sha256
        }));
        return post(authorizeTarget, body).then(function (response) {
            var grant = replyObject(response);
            if (!grant || !isHex(grant.uploadToken)) throw new Error('The backup upload authorization was invalid.');
            return request('PUT', uploadPrefix + candidate.uploadId, {
                Authorization: 'Bearer ' + grant.uploadToken,
                'Content-Type': 'application/octet-stream',
                'Content-Length': candidate.bytes
            }, null, candidate.archivePath);
        }).then(replyObject).then(function (receipt) {
            if (!receipt || receipt.uploadId !== candidate.uploadId || receipt.bytes !== candidate.bytes ||
                receipt.sha256 !== candidate.sha256) throw new Error('The backup upload receipt was invalid.');
            return { uploadId: receipt.uploadId, bytes: receipt.bytes, sha256: receipt.sha256 };
        });
    }

    return { poll: poll, upload: upload };
}

module.exports = { createScheduledBackupTransport: createScheduledBackupTransport };

'use strict';

var randomBytes = require('crypto').randomBytes;
var observeRestoredStartupWaiting = require('./ssm-startup-health-observer.js').observeRestoredStartupWaiting;
var protocol = 'openjibo-startup-waiting-rollback.v1';
var nonce = /^[0-9a-f]{32}$/;

function matchesLaunch(expected, message) {
    return message && message.bootId === expected.bootId && message.launchId === expected.launchId &&
        message.systemBootId === expected.systemBootId;
}

function send(channel, message, completed) {
    try {
        if (channel.connected === false) { completed(new Error('Waiting owner IPC disconnected')); return; }
        channel.send(message, completed);
    } catch (error) { completed(error); }
}

// Attach to the waiting window's owner before starting rollback. Use a
// dedicated channel whose peer is the trusted local rollback coordinator.
function bindStartupWaitingOwner(channel, options) {
    var expected = {
        bootId: options.expected.bootId, launchId: options.expected.launchId, systemBootId: options.expected.systemBootId
    };
    var observationId;
    var pending;
    var report;
    var stopped = false;
    var release = observeRestoredStartupWaiting({
        expected: expected, waitingDocumentUrl: options.waitingDocumentUrl,
        timeoutMs: options.timeoutMs, getWaitingWindow: options.getWaitingWindow
    }, function (observed) {
        report = observed;
        if (pending) {
            var request = pending;
            pending = null;
            reply(request);
        }
    });

    function stop() {
        if (stopped) return;
        stopped = true;
        pending = null;
        release();
        channel.removeListener('message', receive);
        channel.removeListener('disconnect', stop);
    }

    function reply(request) {
        send(channel, {
            protocol: protocol, direction: 'reply', phase: request.phase,
            observationId: observationId, requestId: request.requestId,
            bootId: expected.bootId, launchId: expected.launchId, systemBootId: expected.systemBootId,
            current: !!report && report.isCurrent() === true
        }, function (error) { if (error) stop(); });
    }

    function receive(message) {
        if (stopped || !matchesLaunch(expected, message) || message.protocol !== protocol ||
            message.direction !== 'request' || typeof message.observationId !== 'string' ||
            !nonce.test(message.observationId) || typeof message.requestId !== 'string' ||
            !nonce.test(message.requestId)) return;

        if (message.phase === 'observe' && !observationId) {
            observationId = message.observationId;
            if (report === undefined) pending = message;
            else reply(message);
        } else if (message.observationId === observationId) {
            if (message.phase === 'release') stop();
            else if (message.phase === 'recheck' && report !== undefined) reply(message);
        }
    }

    channel.on('message', receive);
    channel.on('disconnect', stop);
    return stop;
}

// The caller's rollback deadline supplies the AbortSignal for observation,
// recheck, and release. Recheck replies must match their own request ID.
function observeStartupWaitingOwner(channel) {
    return function (expected, signal) {
        if (signal.aborted) return Promise.resolve(null);
        var observationId = randomBytes(16).toString('hex');

        function requestMessage(phase) {
            return {
                protocol: protocol, direction: 'request', phase: phase,
                observationId: observationId, requestId: randomBytes(16).toString('hex'),
                bootId: expected.bootId, launchId: expected.launchId, systemBootId: expected.systemBootId
            };
        }

        function release() {
            signal.removeEventListener('abort', release);
            send(channel, requestMessage('release'), function () {});
        }

        function request(phase) {
            if (signal.aborted || channel.connected === false) return Promise.resolve(false);
            var outgoing = requestMessage(phase);
            return new Promise(function (resolve) {
                function stop() { finish(false); }

                function finish(current) {
                    channel.removeListener('message', receive);
                    channel.removeListener('disconnect', stop);
                    channel.removeListener('error', stop);
                    signal.removeEventListener('abort', stop);
                    resolve(current);
                }

                function receive(message) {
                    if (!matchesLaunch(expected, message) || message.protocol !== protocol ||
                        message.direction !== 'reply' || message.phase !== phase ||
                        message.observationId !== observationId || message.requestId !== outgoing.requestId) return;
                    finish(message.current === true);
                }

                channel.on('message', receive);
                channel.on('disconnect', stop);
                channel.on('error', stop);
                signal.addEventListener('abort', stop, { once: true });
                send(channel, outgoing, function (error) { if (error) stop(); });
            });
        }

        signal.addEventListener('abort', release, { once: true });
        return request('observe').then(function (current) {
            if (!current || signal.aborted) return null;
            return {
                bootId: expected.bootId, launchId: expected.launchId, systemBootId: expected.systemBootId,
                waitingScreenVisible: true,
                isCurrent: function () { return request('recheck'); }
            };
        });
    };
}

module.exports = {
    bindStartupWaitingOwner: bindStartupWaitingOwner,
    observeStartupWaitingOwner: observeStartupWaitingOwner
};

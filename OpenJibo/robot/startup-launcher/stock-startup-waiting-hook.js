'use strict';

var ownerSocket = require('./ssm-startup-owner-socket.js');
var owner = require('./ssm-startup-waiting-rollback-ipc.js');
var registration;

// Called from the waiting process for each new stock window. The supervisor
// adapter in that process is the only caller allowed to arm an observation.
function registerWaitingWindow(getWindow, documentUrl) {
    if (typeof getWindow !== 'function' || typeof documentUrl !== 'string' || !/^file:\/\/\/.+/.test(documentUrl)) {
        throw new TypeError('Expected the stock waiting window and its local document.');
    }
    registration = { getWindow: getWindow, documentUrl: documentUrl };
}

function createWaitingAdapter(directory, timeoutMs) {
    function arm(expected, cancellation, visible, bind) {
        var active = registration;
        var listener;
        var signal = cancellation.signal;

        function currentWindow() {
            return registration === active && active ? active.getWindow() : null;
        }

        function close() {
            signal.removeEventListener('abort', close);
            if (listener) listener.close();
        }

        function verifyWindow() {
            var window = currentWindow();
            var contents = window && window.webContents;
            if (signal.aborted || !contents || (window.isDestroyed && window.isDestroyed()) ||
                (contents.isDestroyed && contents.isDestroyed()) || contents.getURL() !== active.documentUrl ||
                contents.isLoadingMainFrame() || contents.isCrashed() || window.isVisible() !== visible) {
                throw new Error('Stock waiting document is unavailable for the requested transition.');
            }
        }

        return Promise.resolve().then(function () {
            verifyWindow();
            return ownerSocket.listen(directory, timeoutMs);
        }).then(function (endpoint) {
            listener = endpoint;
            signal.addEventListener('abort', close);
            verifyWindow();
            return ownerSocket.connect(endpoint.address, timeoutMs);
        }).then(function (localChannel) {
            try {
                verifyWindow();
                bind(localChannel, { expected: expected, timeoutMs: timeoutMs,
                    getWaitingWindow: currentWindow, waitingDocumentUrl: active.documentUrl });
            } catch (error) {
                localChannel.close();
                throw error;
            }
            return listener.peer;
        }).then(function (peer) {
            if (!peer || !peer.connected || signal.aborted) throw new Error('Stock waiting observer connection expired.');
            peer.once('disconnect', close);
            return peer;
        }).catch(function (error) {
            close();
            throw error;
        });
    }

    return {
        armLaunchWaiting: function (expected, cancellation) {
            return arm(expected, cancellation, true, owner.bindStartupLaunchWaitingOwner);
        },
        armRestoreWaiting: function (expected, cancellation) {
            return arm(expected, cancellation, false, owner.bindStartupWaitingOwner);
        }
    };
}

module.exports = { registerWaitingWindow: registerWaitingWindow, createWaitingAdapter: createWaitingAdapter };

'use strict';

var path = require('path');
var fs = require('fs');
var ownerSocket = require('./ssm-startup-owner-socket.js');
var stockProcess = require('./stock-startup-process.js');
var ota = require('./stock-startup-ota.js');
var socketName = 'stock-owner.sock';

function describe(root, indexPath, timeoutMs) {
    if (!path.isAbsolute(root) || path.normalize(root) !== root || root === '/') {
        throw new Error('Expected a local stock OTA state root.');
    }
    var match = /^([a-f0-9]{32})\/skill\/index\.html$/.exec(path.relative(root, indexPath));
    if (!match || path.join(root, match[0]) !== indexPath) return null;
    var boot = stockProcess.currentBootId();
    return {
        address: path.join(root, match[1], socketName), timeoutMs: timeoutMs,
        expected: { bootId: boot, systemBootId: boot, launchId: match[1],
            skillName: 'openjibo-startup', version: '0.3.1', loadedDirectory: path.dirname(indexPath) }
    };
}

function forSkillHost(options, indexPath, timeoutMs) {
    var root = options.root;
    var descriptor = describe(root, indexPath, timeoutMs);
    if (descriptor) {
        var phase = ota.open(options).verifySkillLaunch(descriptor.expected.loadedDirectory, descriptor.expected.systemBootId);
        return phase === 'trial' ? descriptor : null;
    }
    if (indexPath === path.join(root, 'baseline', 'index.html')) {
        ota.open(options).verifySkillLaunch(path.dirname(indexPath), stockProcess.currentBootId());
        return null;
    }
    function belowRoot(file) {
        var relative = path.relative(root, file);
        return relative === '' || (!path.isAbsolute(relative) && relative !== '..' && relative.indexOf('../') !== 0);
    }
    var resolved;
    try { resolved = fs.realpathSync(indexPath); }
    catch (error) { if (error.code !== 'ENOENT' && error.code !== 'ENOTDIR') throw error; }
    if (belowRoot(indexPath) || (resolved && belowRoot(resolved))) {
        throw new Error('Expected the exact managed Startup index path.');
    }
    return null;
}

// dispatch is the trusted adapter that registers the approved directory and
// asks the stock service to start it. It needs no owner address or extra context.
function createLaunchAdapter(root, timeoutMs, dispatch) {
    return function startSkillPaused(expected, cancellation) {
        var indexPath = path.join(expected.loadedDirectory, 'index.html');
        var descriptor = describe(root, indexPath, timeoutMs);
        if (!descriptor || Object.keys(descriptor.expected).some(function (key) {
            return descriptor.expected[key] !== expected[key];
        }) || cancellation.cancelled) {
            return Promise.reject(new Error('Stock skill launch does not match the approved candidate.'));
        }
        return ownerSocket.listen(path.dirname(descriptor.address), timeoutMs, socketName).then(function (listener) {
            var signal = cancellation.signal;
            function close() {
                signal.removeEventListener('abort', close);
                listener.close();
            }
            signal.addEventListener('abort', close);
            var launched = Promise.resolve().then(function () {
                if (signal.aborted) throw new Error('Stock skill launch expired before dispatch.');
                return dispatch(expected, cancellation);
            }).then(function () { return listener.peer; }).catch(function (error) {
                close();
                throw error;
            });
            return Promise.race([listener.peer, launched]).then(function (peer) {
                if (!peer || !peer.connected || signal.aborted) {
                    close();
                    throw new Error('Stock skill owner did not attach.');
                }
                peer.once('disconnect', close);
                return peer;
            });
        });
    };
}

module.exports = { describe: describe, forSkillHost: forSkillHost, createLaunchAdapter: createLaunchAdapter };
